using UnityEngine;
using Step = Siltline.Training.Step;

namespace Siltline
{
    // The words and marks of the guided battle. Training.cs knows when a lesson is over; here it is one task and
    // one reason, read from the battle as it stands. What a lesson still lacks is asked for again.
    public sealed partial class FieldHud
    {
        internal string OpeningTip => Game.Rules.Contest.FirstOrder(BriefingSide,Game.Map.Layout);

        // The last line shown, and how much of it is left while it fades.
        string cue;
        float cueShown;
        // Where it stood last, so that the pointer to a town keeps clear of it.
        Rect cueBox;
        const float CueFade=.5f;

        string CueLine(Training.Cue next)
        {
            if (Game.Rules.Contest.Sandbox) return next!=Training.Cue.None && play.CanStage && Game.Own.Count+Game.Foe.Count==0 ? OpeningTip : null;
            // The first half of it is done once two squads are in hand.
            if (next!=Training.Cue.Recruit) return next==Training.Cue.Town && play.Selection.Count<2 ? OpeningTip : null;
            var squad=Profile.Orders[(int)Role.Line];
            if (RecruitQuote(squad).result.Success) return Join("Click Infantry, then ",Game.Own.UnitName(squad),".");
            var (hold,clock)=DeliveryTiming;
            return hold ?? Join("Supplies come in ",clock,". Then recruit a squad.");
        }

        // One line. Clicks go through all of it but the cross.
        void OpeningCue()
        {
            cueBox=default;
            string next=CueLine(play.Training.Opening);
            cueShown=Mathf.MoveTowards(cueShown,next==null ? 0 : 1,FilmTime.Step/CueFade);
            cue=next ?? cue;
            if (cueShown<=0 || cue==null || Station!=null || play.House!=null || Dispatches || play.Mode!=Tool.Select || play.Aiming) return;
            float prior=opacity;
            const Letters size=Letters.Small;
            opacity*=cueShown;
            // The free line under the score. On the open map and beside the wider scores it stands above the messages.
            if (TwoScores && !ScoreOpen && !ExpandedMap && !LowView)
            {
                // A headline takes this place for as long as it stands.
                if (moments.Count>0) { opacity=prior; return; }
                var under=TagBox(cue,new Vector2(ObjectiveCenter,HeaderBottom+Tall(size)),size,FieldArea);
                // An open list on a low window reaches in here.
                if (Mathf.Abs(under.center.x-ObjectiveCenter)>1) { opacity=prior; return; }
                Tag(cue,under.center,paper,size);
                cueBox=under;
                if (next!=null) Cross(new Rect(under.xMax+2,under.y,under.height,under.height),true);
                opacity=prior;
                return;
            }
            var at=ToastAt+34*Vector2.down;
            // On a short window the drawer reaches down here. Its cards come first, the line returns when it shuts.
            if (OrdersOpen && TagBox(cue,at,size,FeedbackArea).Overlaps(orderBounds)) { opacity=prior; return; }
            Tag(cue,at,paper,size,bounds:FeedbackArea);
            if (next!=null)
            {
                var line=TagBox(cue,at,size,FeedbackArea);
                Cross(new Rect(line.xMax+2,line.y,line.height,line.height),true);
            }
            opacity=prior;

            void Cross(Rect cross,bool plate)
            {
                bool hot=Hitbox(cross,Action.Training,"Don't show this again",Training.Dismiss);
                if (plate || hot) Plate(cross,hot ? smokeHot : smoke,rim);
                var arm=cross.height*.18f*Vector2.one;
                var tint=hot ? white : muted;
                Stroke(cross.center-arm,cross.center+arm,2,tint);
                Stroke(cross.center+new Vector2(-arm.x,arm.y),cross.center+new Vector2(arm.x,-arm.y),2,tint);
            }
        }

        internal bool TrainingVisible => play.Training.Active && !play.Minimal && !play.Modal && !play.Away && !play.InAir && !SupplyOpen;
        Rect TrainingBounds => new(Edge,ExpandedMap ? objectiveBounds.yMax+VoteSpace+Gap : RailTop,354,104);
        // Nothing to do on this card until the battle has run on.
        internal bool LessonWaits { get; private set; }
        // What the card points at in the field, while that is out of sight.
        internal (Vector2 at,float span)? LessonPlace { get; private set; }
#if UNITY_EDITOR || SILTLINE_CHECKS
        // For the check that plays the lessons by the card alone: its line, and the corners in screen pixels.
        internal string LessonTask { get; private set; }
        internal (Action action,Vector2 at)? LessonMark { get; private set; }
        // The card and another panel lie on each other.
        internal bool LessonCovered
        {
            get
            {
                if (TrainingVisible)
                    foreach (var panel in fieldPanels)
                        if (panel!=TrainingBounds && panel!=helpArea && panel.Overlaps(TrainingBounds)) return true;
                return false;
            }
        }
#endif

        static string LessonTitle(Step step) => step switch
        {
            Step.Look => "Move the view",
            Step.Select => "Select a squad",
            Step.Move => "Take a town",
            Step.Recruit => "Order an AT team",
            Step.House => "Use a house",
            Step.Score => "Read the score",
            Step.Tank => "Stop a tank",
            _ => "Call supplies"
        };

        string AntiTank => play.Training.Sighted ? "An AT (anti-tank) team stops that tank." : "An AT (anti-tank) team stops tanks.";

        // For the list in the field guide, which is also there to look things up.
        string LessonLine(Step step) => step switch
        {
            Step.Look => Join(play.Prefs.Keys.PanLabel," moves the view. The wheel zooms."),
            Step.Select => "Click the sign above it, or drag a box around several.",
            Step.Move => Join("Right-click a town. Two squads take it in ",TimeLabel.Seconds(Town.Seconds),"."),
            Step.Recruit => "Open Infantry, then AT team. It stops tanks.",
            Step.House => "Right-click a house. It's safer inside.",
            Step.Score => "Each town gives 1 point a second.",
            Step.Tank => "An AT team at a window fires by itself.",
            _ => "Click the ammunition on its card. A truck brings more."
        };

        // Amber corners around what the card asks for. They never take a click.
        void GuideCorners(Rect box,Action action)
        {
#if UNITY_EDITOR || SILTLINE_CHECKS
            LessonMark=(action,new Vector2(box.center.x,h-box.center.y)*Scale);
#endif
            for (int corner=0;corner<4;corner++)
            {
                bool left=(corner&1)==0,top=(corner&2)==0;
                var tip=new Vector2(left ? box.x : box.xMax,top ? box.y : box.yMax);
                var across=tip+(left ? 9 : -9)*Vector2.right;
                var down=tip+(top ? 9 : -9)*Vector2.up;
                Stroke(tip,across,5,ink);
                Stroke(tip,down,5,ink);
                Stroke(tip,across,3,white);
                Stroke(tip,down,3,white);
            }
        }

        // On the real control, as long as a click there would reach it.
        bool GuideMark(Action action,int id=0)
        {
            int end=action==Action.TownLabel && !ExpandedMap ? fieldHits : hits.Count;
            for (int i=end-1;i>=0;i--)
            {
                if (hits[i].action!=action || hits[i].id!=id) continue;
                var open=OpenPart(i);
                if (open.width<32) continue;
                GuideCorners(Grow(open,action==Action.Town && TwoScores ? -3 : 3),action);
                return true;
            }
            return false;
        }

        // The whole control when a click on its middle reaches it, otherwise the widest part that others leave free.
        // On the score that is the player's own number, because the towns lie on the middle.
        Rect OpenPart(int control)
        {
            const float step=4;
            var box=hits[control].rect;
            bool Free(float x) => HitIndex(new Vector2(x,box.center.y),true)==control;
            if (Free(box.center.x)) return box;
            Rect open=default;
            for (float x=box.x,from=x;x<box.xMax;x+=step)
                if (!Free(x+step*.5f)) from=x+step;
                else if (x+step-from>open.width) open=new Rect(from,box.y,x+step-from,box.height);
            return open;
        }

        // Around a house in the field: the four corners of its foot, and its height.
        bool GuideMark(System.ReadOnlySpan<Vector2> foot,float height)
        {
            if (ExpandedMap) return false;
            float ground=Game.Map.Natural((foot[0]+foot[2])*.5f);
            Vector2 low=Vector2.positiveInfinity,high=Vector2.negativeInfinity;
            for (int i=0;i<2*foot.Length;i++)
            {
                if (!Place(foot[i/2].World(ground+(i&1)*height),out var at)) return false;
                low=Vector2.Min(low,at);
                high=Vector2.Max(high,at);
            }
            if (!OnField((low+high)*.5f)) return false;
            GuideCorners(Grow(Rect.MinMaxRect(low.x,low.y,high.x,high.y),4),Action.Structure);
            return true;
        }

        // Around the sign of an enemy vehicle, whether it is seen or only reported.
        bool GuideMark(Section enemy)
        {
            if (ExpandedMap) return false;
            for (int i=0;i<drawnEnemies;i++)
                if (enemies[i].First==enemy.Leader.Key && enemies[i].Plate.width>0)
                {
                    GuideCorners(Grow(enemies[i].Plate,3),Action.Enemy);
                    return true;
                }
            return false;
        }

        void LookAt(Vector2 at,float span) => LessonPlace=(at,span);

        (string task,string why) AskLesson()
        {
            var training=play.Training;
            var step=training.Lesson;
            if (play.Mode!=Tool.Select && step!=Step.Look) return ("Press Esc to stop placing.",null);
            if (ExpandedMap && step==Step.Look) return AskClose();
            var lesson=step switch
            {
                Step.Look => ("Move the view.",null),
                Step.Select => AskUnit(training.Squad,SeesSquads ? "Or drag a box around several squads." : "Its soldiers take orders together."),
                Step.Move => AskTown(),
                Step.Recruit => AskOrder(Training.Weapon,AntiTank),
                Step.House => AskHouse(),
                Step.Score => AskScore(),
                Step.Tank => AskTank(),
                Step.Supply => AskSupply("After a fight it needs new ammunition."),
                _ => Farewell()
            };
            // The card can't point at what lies behind the open map or a page.
            if (LessonPlace!=null && PageOpen) return AskClose();
            if (!play.Paused || !LessonWaits && step!=Step.Tank) return lesson;
            GuideMark(Action.Pause);
            return ("The battle is paused.",Join(Shortcut(Action.Pause)," starts it again."));
        }

        bool PageOpen => ExpandedMap || OrdersOpen;

        (string,string) AskClose()
        {
            LessonPlace=null;
            GuideMark(ExpandedMap ? Action.Chart : Action.Back);
            return ExpandedMap ? ("Close the map.",Join(Shortcut(Action.Chart)," opens and closes it.")) :
                (Join("Close ",tabs[Tab].title,"."),"Esc closes it too.");
        }

        (string,string) AskUnit(Group unit,string why)
        {
            if (unit==null) return AskOrder(Profile.Orders[(int)Role.Line],"A squad can take a town.");
            if (GuideMark(Action.Unit,unit.Id) || GuideMark(Action.Group,unit.Id)) return (Join("Click ",unit.Call,"."),why);
            // From Opening outwards one sign over the roof stands for all who are inside. It lists them while the pointer is on it.
            // From nearer every team keeps its own, so the lens goes there when the list finds no room.
            int house=unit.Garrison;
            if (hover!=(Action.Structure,house) && GuideMark(Action.Structure,house))
                return ("Point at the marked sign.",Join(unit.Call," is in this house."));
            LookAt(unit.Position,house<0 ? FieldCamera.Opening : .8f*FieldCamera.Opening);
            return (Join("Find ",unit.Call,"."),why);
        }

#if UNITY_EDITOR
        // The sign a lesson marks when it needs this team: what a click between the corners would take.
        internal (Action action,int id) CheckLessonSign(int team)
        {
            LessonMark=null;
            AskUnit(Units[team],null);
            return LessonMark is (_,Vector2 at) ? Hit(at,out _) : (Action.Ground,0);
        }
#endif

        // A box takes several squads at once, where the view shows more than one.
        bool SeesSquads
        {
            get
            {
                int seen=0;
                foreach (var g in Game.OwnDesk.Units) if (g.Stats.CanCapture && Project(play.View.Anchor(g),out _)) ++seen;
                return seen>1;
            }
        }

        // As many squads as the rules want in the town, each in a street of its own.
        (string,string) AskTown()
        {
            var training=play.Training;
            var (index,squad,more)=training.Marching();
            var town=Game.Towns[index];
            if (squad!=null && !more) return training.Sighted ? AskGlimpse() : AskMarch(town);
            int free=0;
            foreach (var g in play.Selection) if (g.Stats.CanCapture && Training.Street(g,town)<0) ++free;
            if (free==0) return AskUnit(training.Squad,squad==null ? "A squad can take a town." : Join(town.Name," needs two squads."));
            bool marked=GuideMark(Action.TownLabel,index);
            if (!marked)
            {
                marked=!PageOpen && GuideMark(Action.Town,index);
                LookAt(town.Center,2*Town.SearchRadius);
            }
            return (Join(marked ? "Right-click " : "Find ",town.Name,"."),
                more && squad==null && free==1 ? "It needs two squads, and this is the first." :
                Join(more ? "Two squads take it in " : "Soldiers inside take it in ",TimeLabel.Seconds(Town.Seconds),"."));
        }

        // Open its page, then click its card. Or wait for the truck that pays for it, and until it arrives.
        (string,string) AskOrder(Profile unit,string why)
        {
            var own=Game.Own;
            string name=own.UnitName(unit);
            var order=play.Training.Ordered(unit);
            if (order!=null)
            {
                LessonWaits=true;
                var (seconds,held)=own.DispatchEstimate(order);
                return (Join(name," is on its way."),held ?? Join("It arrives in ",Minutes(seconds),"."));
            }
            int tab=unit.Family==Role.Hauler ? SupportTab : 2;
            if (!Keys || Tab!=tab)
            {
                GuideMark(Action.Tab,tab);
                return (Join("Open ",tabs[tab].title,"."),why);
            }
            var quote=RecruitQuote(unit);
            if (quote.result.Success)
            {
                GuideMark(Action.Buy,unit.OrderId);
                return (Join("Click ",name,"."),OrderCost(quote.price,quote.staff));
            }
            LessonWaits=true;
            if (!quote.result.Shortage) return (quote.result.Error,why);
            bool people=quote.result.Missing==MissingResource.Personnel;
            var (hold,clock)=DeliveryTiming;
            return ("Wait for the next truck.",hold ?? Join(people ? Phrase("It brings {0} people in ",own.NextRecruits) :
                Phrase("It brings {0} supplies in ",own.NextSupplies),clock,"."));
        }

        bool Alone(Group unit) => play.First==unit && play.Selection.Count==1;

        // The team into the house that looks down the enemy's road.
        (string,string) AskHouse()
        {
            var training=play.Training;
            // Without one the lesson is over with the next frame.
            if (training.House is not Structure house) return default;
            if (training.Team is not Group team) return AskOrder(Training.Weapon,AntiTank);
            if (!Alone(team)) return AskUnit(team,"It is safer in a house.");
            bool marked=GuideMark(stackalloc[]{house.Corner(0),house.Corner(1),house.Corner(2),house.Corner(3)},house.Height);
            if (!marked) LookAt(house.Center,FieldCamera.Opening);
            return (marked ? "Right-click the marked house." : "Find the marked house.",team.Target>=0 ? "The other house can't see the road." :
                training.Sighted ? "Its windows look down that tank's road." : "Its windows look down the enemy's road.");
        }

        string ToGo(float metres) => Join(Metres(10*Mathf.Ceil(metres/10))," to go. ");

        (string,string) AskScore()
        {
            var training=play.Training;
            if (training.ScoreSeen) return ("Each town gives 1 point a second.",Game.Rules.FirstGoal);
            var (index,squad,more)=training.Marching();
            var town=Game.Towns[index];
            if (squad==null || town.Owner==Game.Viewer)
            {
                GuideMark(Action.ToggleScore);
                return ("Click the score.","It shows who is winning.");
            }
            return more ? AskTown() : AskMarch(town);
        }

        // Both squads have their order.
        (string,string) AskMarch(Town town)
        {
            LessonWaits=true;
            float way=0;
            foreach (var g in Game.OwnDesk.Units)
                if (g.EnRoute && Training.Street(g,town)>=0) way=Mathf.Max(way,Vector2.Distance(g.Position,g.Destination));
            var claim=play.View.Observe(town).Claim;
            return claim==null ?
                (Join("Your squads walk to ",town.Name,"."),Join(ToGo(way),"Then it takes ",TimeLabel.Seconds(Town.Seconds),".")) :
                (Join("Your squads take ",town.Name,"."),town.Contested || claim.Claimant!=Game.Viewer ? TownStatus(town) :
                    Join("Each squad takes one block. ",TimeLabel.Seconds(claim.PhaseLeft)," left."));
        }

        // The tank far down its road. The next two lessons answer it.
        (string,string) AskGlimpse()
        {
            var training=play.Training;
            var tank=training.Distant;
            if (!GuideMark(tank) && training.Glimpsed is { } seen &&
                (ExpandedMap || !Project(seen.Position.World(Game.Map.Natural(seen.Position)),out _))) LookAt(seen.Position,FieldCamera.Opening);
            return (Join("An enemy ",tank.Stats.NameFor(Game.Of(tank.Side).Faction)," tank, far down the road."),"Rifles can't stop it. An AT team can.");
        }

        (string,string) AskTank()
        {
            var training=play.Training;
            if (!training.Posted) return AskHouse();
            var team=training.Team;
            var gunner=training.Gunner(team);
            if (gunner.Ammo==0) return AskSupply("It has no ammunition left.");
            var house=training.House;
            if (training.Tank is not Section tank)
            {
                LessonWaits=true;
                return (Join(team.Call," walks to the house."),
                    Join(ToGo(Vector2.Distance(team.Position,house.Center)),"Then an enemy tank comes."));
            }
            string name=tank.Stats.NameFor(Game.Of(tank.Side).Faction);
            var at=tank.Position;
            // Before anybody sees or hears it, the road where it drives has to be in view. Then the two take up half the height.
            if (!GuideMark(tank) && (ExpandedMap || !Project(at.World(Game.Map.Natural(at)),out _)))
                LookAt(Vector2.Lerp(house.Center,at,.5f),Vector2.Distance(house.Center,at)*1.8f);
            if (training.Blocked) return ("Your squad is in the line of fire.",Join("Move it away from the ",name,"."));
            bool guided=LauncherSpec.For(Game.Own.Faction).Guided;
            return (Join("An enemy ",name," tank is coming."),gunner.LoadStopped(Game.Ticks) ?
                "Reloading has stopped. They go on when nobody shoots at them." : gunner.ChangingTube ?
                Join(guided ? "Next missile in " : "Next rocket in ",TimeLabel.Seconds(SecondsUntil(gunner.NextRound)),".") :
                Join(team.Call,gunner.Loading==Person.Tube.Ready ? " fires by itself." : " reloads."));
        }

        (string,string) AskSupply(string why)
        {
            var unit=play.Training.Team ?? play.Training.Marching().squad ?? play.Training.Squad;
            if (unit!=null && Game.Serving(null,unit) is SupplyLine line)
            {
                LessonWaits=true;
                return (Join(line.Truck.Call," is on its way."),"It brings the team new ammunition.");
            }
            if (unit==null || !Alone(unit)) return AskUnit(unit,why);
            if (Game.SupplyTruck(Game.SupplyPickup(null,unit),null,unit)==null)
                return AskOrder(Profile.Orders[(int)Role.Hauler],"No truck is free.");
            GuideMark(Action.SupplyGroup,unit.Id);
            return ("Click its ammunition.",Join("A truck drives from HQ to ",unit.Call,"."));
        }

        // What to do in the battle that goes on: the nearest town that isn't theirs yet, without losing the first.
        (string,string) Farewell()
        {
            Town next=null;
            float Way(Town town) => (town.Center-Game.Towns[0].Center).sqrMagnitude;
            foreach (var town in Game.Towns)
                if (town.Owner!=Game.Viewer && (next==null || Way(town)<Way(next))) next=town;
            if (next!=null) GuideMark(Action.Town,next.Index);
            return (next==null ? "That's all you need." : Join("That's all. Now take ",next.Name,"."),
                Join("An empty town is lost after ",TimeLabel.Seconds(Town.Grace),"."));
        }

        void Tick(Vector2 center,float size,Color32 tint)
        {
            var low=center+new Vector2(-.12f,.32f)*size;
            Stroke(center+new Vector2(-.45f,.02f)*size,low,.17f*size,tint);
            Stroke(low,center+new Vector2(.45f,-.36f)*size,.17f*size,tint);
        }

        void TrainingCard()
        {
            LessonWaits=false;
            LessonPlace=null;
#if UNITY_EDITOR || SILTLINE_CHECKS
            LessonTask=null;
            LessonMark=null;
#endif
            if (!TrainingVisible) return;
            var training=play.Training;
            var box=TrainingBounds;
            PanelPlate(box,desk);
            // One piece for each lesson.
            const float gap=3;
            float piece=(box.width-gap*(training.Count-1))/training.Count;
            for (int i=0;i<training.Count;i++)
                Block(box.x+i*(piece+gap),box.y,piece,4,i<training.Completed ? friendlyMark : i==training.Completed ? white : keyline);
            float x=box.x+14;
            if (training.Praising)
            {
                Tick(new Vector2(x+9,box.center.y),19,friendlyMark);
                Text(LessonTitle(training.Lesson-1),x+28,box.center.y,Letters.Body,friendlyMark,Type.Heavy);
                return;
            }
            var (task,why)=AskLesson();
#if UNITY_EDITOR || SILTLINE_CHECKS
            LessonTask=Join(task," ",why);
#endif
            int before=ellipses;
            Text(task,x,box.y+23,Letters.Body,white,Type.Heavy,max:box.width-28);
            float second=box.y+46;
            if (training.Lesson!=Step.Look) Text(why,x,second,Letters.Body,paper,max:box.width-28);
            else if (!ExpandedMap)
            {
                void Part(float left,string text,string key,bool done)
                {
                    if (done) Tick(new Vector2(left+7,second),15,friendlyMark);
                    Text(text,left+(done ? 20 : 0),second,Letters.Body,done ? friendlyMark : paper,Type.Heavy);
                    if (!done) KeyLabel(key,left+Length(text,Letters.Body,Type.Heavy)+KeySpace(key),second);
                }
                Part(x,"Move",PanHint,training.Panned);
                Part(x+150,"Zoom","Wheel",training.Zoomed);
            }
            Debug.Assert(before==ellipses,"The lesson lost text");
            if (training.Lesson==Step.Done) return;
            var button=new Rect(x,box.yMax-38,124,32);
            bool show=LessonPlace!=null,read=training.ToRead;
            if (show || read || LessonWaits && !play.Fast && !play.Paused)
            {
                ActionBand(button,Hitbox(button,Action.Training,id:show ? Training.Show : read ? Training.Skip : Training.Hurry));
                Text(show ? "Show me" : read ? "Next" : BattleKeys.Caption(Action.Speed),button.center.x,button.center.y,Letters.Body,ink,
                    Type.Heavy,Align.Center);
            }
            // From the margin inwards, each as wide as its words.
            float right=box.xMax-6;
            void Link(string label,int id,Color32 tint,string help)
            {
                float width=Length(label,Letters.Body)+16;
                TextLink(new Rect(right-=width,button.y,width,button.height),label,Action.Training,id,tint,help);
            }
            Link("End training",Training.Leave,muted,"The battle goes on. You can start the lessons again from the field guide.");
            if (!read) Link("Skip",Training.Skip,paper,"Go on to the next lesson");
        }

        void TrainingPage(Rect page)
        {
            var training=play.Training;
            bool open=training.Available && (play.AtTitle || training.Guided),over=training.Lesson==Step.Done;
            Text(!training.Available ? Training.SoloOnly : open ? "Eight short lessons in a battle of their own." :
                "You start them with Learn to play in the main menu.",page.x,page.y+12,Letters.Body,white,Type.Heavy,max:page.width-80);
            Text(Join(Number(training.Completed)," of ",Number(training.Count)),page.xMax,page.y+12,Letters.Body,muted,align:Align.Right);
            float y=page.y+28+Gap,pitch=(page.yMax-PlayHeight-Gap-y)/training.Count;
            for (int i=0;i<training.Count;i++)
            {
                var row=new Rect(page.x-DeskPad+Gap,y+i*pitch,page.width+2*(DeskPad-Gap),pitch);
                bool done=i<training.Completed,next=i==training.Completed;
                bool hot=open && Hitbox(row,Action.Training,id:Training.First+i);
                if (hot || next) Paint(row,Fade(friendlyMark,next?.11f:.06f));
                if (next) Block(row.x,row.y,2,row.height,friendlyMark);
                float cy=row.center.y-11;
                Text(Number(i+1),page.x+8,cy,Letters.Body,next?friendlyMark:muted,Type.Heavy,Align.Center);
                Text(LessonTitle((Step)i),page.x+30,cy,Letters.Body,hot || next?white:paper,Type.Heavy);
                Text(LessonLine((Step)i),page.x+30,cy+22,Letters.Body,next?paper:muted,max:page.width-30);
                if (done) Tick(new Vector2(page.xMax-9,cy),16,friendlyMark);
            }
            if (!open) return;
            bool again=!over && training.Completed>0;
            float half=(page.width-Gap)*.5f;
            if (again) Button(new Rect(page.x,page.yMax-PlayHeight,half,PlayHeight),"Replay from start",Action.Training,id:Training.Replay);
            Button(new Rect(again?page.xMax-half:page.x,page.yMax-PlayHeight,again?half:page.width,PlayHeight),
                over ? "Replay" : again ? "Resume" : "Start",Action.Training,true,over ? Training.Replay : Training.Resume,"Enter");
        }
    }
}
