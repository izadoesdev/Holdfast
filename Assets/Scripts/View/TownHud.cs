using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal static Color32 OpponentTint(int side,int viewer,Color32 first) => RivalSlot(side,viewer) switch
        {
            -1=>new Color32(211,199,182,255),
            1=>new Color32(200,158,248,255),
            2=>new Color32(247,201,99,255),
            _=>first
        };
        Color32 OwnerTint(int side) => Game.Relative(side)==1 ? friendlyMark :
            side==0 ? muted : OpponentTint(Game.Rules.Alliance(side),play.ViewerAlliance,enemyMark);
        Color32 ContactTint(in Sighting report,Color32 fallback,bool live) =>
            ReportInk(report,Game.Ticks,live,RivalCount>1 ? OpponentTint(Game.ContactSide(report.Key),Game.Viewer,fallback) : fallback);
        Color32 TownTint(Town town) => Game.Rules.Contest.Pickup || Game.IsGate(town) ? contested :
            Game.Rules.Contest.EndsAtGate && town.RouteHeld ? OwnerTint(1) :
            town.Contested ? contested : OwnerTint(town.Owner);
        string OwnerName(int side) => Game.Relative(side) switch
        {
            0=>"Neutral",
            1=>Game.Rules.Pairs ? "Ours" : "Yours",
            _=>Game.Rules.Pairs || Game.Rules.TeamCount==2 ? "Enemy" : Game.Rules.ArmyName(side)
        };

        // A new flag belongs to its captor one second before the block starts scoring.
        // Count only visible flags, never the simulation's unseen streets.
        (int side,int held,int need) Race(Town town,Town.Observation intel,Town.BlockState claim)
        {
            bool taking=claim!=null;
            int side=taking ? claim.Claimant : town.Owner;
            // Somebody else's town still says how far the player's own capture has come.
            if (!taking && side!=play.ViewerAlliance)
                for (int i=0;i<Town.BlockCount;i++)
                    if (intel.Block(i) is { Owner:not 0 } block && (side==0 || block.Owner==play.ViewerAlliance)) side=block.Owner;
            int held=0;
            for (int i=0;side!=0 && i<Town.BlockCount;i++)
                if (intel.Block(i)?.Owner==side) ++held;
            return (side,held,intel.Required(side));
        }

        // Who is about to take the town, and which part of his way he has behind him.
        (int side,float share) NextOwner(Town town)
        {
            if (!Game.Rules.Towns || town.Contested) return default;
            var intel=play.View.Observe(town);
            var claim=intel.Claim is { Receding:false } moving ? moving : null;
            var (side,held,need)=Race(town,intel,claim);
            if (side==0 || side==town.Owner) return default;
            float going=claim==null ? 0 : 1-(float)claim.PhaseLeft/Town.Seconds;
            return (side,Mathf.Min(1,(held+going)/need));
        }

        string BlockRace(Town town,Town.Observation intel,Town.BlockState claim,bool compact)
        {
            bool taking=claim!=null;
            var (side,held,need)=Race(town,intel,claim);
            if (side==0) return OwnerName(0);
            if (!taking && town.Owner==side && held<need) return OwnerName(side);
            if (held>need) return Join(OwnerName(side)," · ",Number(held)," blocks");
            string who=side==play.ViewerAlliance && !Game.Rules.Pairs ? "You" : OwnerName(side);
            string line=Join(who," ",Pair(held,need),compact ? null : " blocks");
            return taking ? Join(line," · ",TimeLabel.Seconds(claim.PhaseLeft)) : line;
        }

        internal string TownState(Town town,Town.Observation intel,bool compact=false)
        {
            if (town.Contested) return "Contested";
            if (!Game.Rules.Towns && intel.Empty) return Join("Empty ",TimeLabel.Seconds(Town.Grace-intel.VacantSeconds+1));
            var claim=intel.Claim;
            if (Game.Rules.Towns && (claim==null || claim.Receding || claim.Owner==0))
                return BlockRace(town,intel,claim is { Receding:false } ? claim : null,compact);
            if (claim==null) return OwnerName(town.Owner);
            if (claim.Receding)
                return Join(claim.Scoring!=0 ? "Recovery " : "Fading ",TimeLabel.Seconds(claim.PhaseLeft));
            if (claim.Owner!=0)
                return Join(Game.Relative(claim.Owner)==1 ? "Losing block · " : "Clearing block · ",TimeLabel.Seconds(claim.PhaseLeft));
            return Game.Relative(claim.Claimant)==1 ? Join("Taking block · ",TimeLabel.Seconds(claim.PhaseLeft)) :
                Join(OwnerName(claim.Claimant)," · ",TimeLabel.Seconds(claim.PhaseLeft));
        }

        // Fog changes which streets can be described, never the flag or the score.
        internal static string TownVisibility(Town.Observation intel,int viewer)
        {
            if (intel.Seen==Town.AllBlocks) return null;
            for (int i=0;i<Town.BlockCount;i++)
                if ((intel.Block(i) ?? intel.Last(i).State) is { } b && (b.Contested || b.Owner!=0 && b.Owner!=viewer ||
                    b.Claimant!=0 && b.Claimant!=viewer)) return "You can't see all of it";
            return "No enemy seen";
        }

        bool PickupBlocked => Game.Rules.Contest.Pickup && Game.EvacuationTruck<0 &&
            !Game.EvacuationDelivered && Game.PickupDenied;

        internal string MissionOrder(float width=float.PositiveInfinity)
        {
            if (Game.Rules.Contest.EndsAtGate)
            {
                if (Game.Viewer!=1) return Game.RouteOpen ? "Cut routes or guard both exits" : "Keep all routes closed";
                if (Game.RouteOpen) return "Hold one exit with infantry";
                string route=Join("Take a block in ",Game.Map.Layout.Land.Route);
                // Match TownDiamond's letters. The gate itself cannot open a route.
                return Length(route,Letters.Body,Type.Heavy)<=width ? route :
                    Join("Take a block in towns ",columns[0],"–",columns[Game.CaptureTowns-1]);
            }
            if (PickupBlocked)
            {
                string action=Join(Game.Viewer==1 ? "Contest " : "Hold ",Game.Wells.Name);
                string order=Join(action,Game.Viewer==1 ? " so the group can board" : " so nobody can board");
                return Length(order,Letters.Body,Type.Heavy)<=width ? order : action;
            }
            if (Game.Viewer!=1) return Join("Stop the trucks from ",Game.Wells.Name);
            if (play.EvacuationCarrier is Group truck)
                return truck.Disabled ? Join(Phrase("Group {0} aboard ",Game.EvacuationLoad),truck.Call," at ",GridName(truck.Position)) :
                    Join("Return ",truck.Call," to HQ");
            return Game.EvacuationDelivered ? Join("Hold ",Game.Wells.Name," for the next pickup") : Join("Park an empty truck by infantry at ",Game.Wells.Name);
        }

        string MissionStatus(float width)
        {
            if (Game.Rules.Contest.EndsAtGate)
                return Join(Game.EastGate.Name,Game.RouteOpen ? " · Route open" : " · Route closed");
            string home=Phrase("{0}/2 HOME",Game.Evacuated);
            if (PickupBlocked)
            {
                string time=TownTime(Game.EvacuationLeft);
                string status=Join(home,Game.LastPickup ? " · Last pickup blocked · " : " · Pickup blocked · ",time);
                if (Length(status,Letters.Body,Type.Heavy)<=width) return status;
                string brief=Join(Pair(Game.Evacuated,2)," · Blocked · ",time);
                return Length(brief,Letters.Body,Type.Heavy)<=width ? brief : Join("No pickup · ",time);
            }
            if (play.EvacuationCarrier is { Disabled:false })
                return Join(home,Phrase("  ·  GROUP {0} ABOARD  ·  ",Game.EvacuationLoad),Game.LastPickup ? "LAST PICKUP   " : null,TownTime(Game.EvacuationLeft));
            return Join(home,Game.EvacuationDelivered ? "   ·   NEXT IN   " : Game.LastPickup ? "   ·   LAST PICKUP   " :
                Phrase("   ·   PICKUP {0}   ",Game.EvacuationRun),TownTime(Game.EvacuationLeft));
        }

        string TownStatus(Town town,bool compact=false)
        {
            var intel=play.View.Observe(town);
            if (Game.Rules.Towns) return TownState(town,intel,compact);
            if (Game.Rules.Contest.Pickup) return PickupBlocked ? "No pickup" : Phrase("{0} of 2 home",Game.Evacuated);
            if (town.Gate) return Game.Viewer==1 ? "Hold either exit" : "Guard both exits";
            if (Game.Rules.Contest.EndsAtGate && town.RouteHeld) return "Route open";
            if (town.Contested || intel.Empty || intel.Claim!=null) return TownState(town,intel);
            if (intel.Seen!=Town.AllBlocks)
            {
                int unseen=0;
                for (int i=0;i<Town.BlockCount;i++)
                    if (intel.Block(i)==null && intel.Last(i).State==null) ++unseen;
                return Join(OwnerName(town.Owner),unseen>0?Phrase(" · {0} unseen",unseen):" · Not all in view");
            }
            int holder=town.Owner, held=0;
            for (int i=0;i<Town.BlockCount;i++)
            {
                int side=intel.Block(i).Owner;
                if (side==0) continue;
                if (holder==0) holder=side;
                if (side==holder) ++held;
                else if (town.Owner==0) return "Split";
            }
            return holder==0 ? "Unclaimed" : Join(OwnerName(holder)," · ",held==1 ? "1 block" : Phrase("{0} blocks",held));
        }

        string TownHint(Town town,bool labeled=false)
        {
            string here=play.Mode switch
            {
                Tool.Rally=>play.Arrival is { } job ? Join(job.Name," · Click to send them here") : "Click to send new units here",
                Tool.Build or Tool.AirStation=>"Click to look here", _=>null
            };
            if (here!=null) return labeled ? here : Join(town.Name," · ",here);
            string tip=Game.Rules.Contest switch
            {
                _ when town.Gate && Game.Viewer!=1=>"Keep infantry in both exits, or close every road here.",
                _ when town.Gate=>Join("Two healthy soldiers or an armed vehicle take an empty exit in ",
                    TimeLabel.Seconds(Town.Seconds),". They have to stay there, and one road has to be open."),
                _ when PickupBlocked=>Game.Viewer==1 ?
                    "The enemy holds the town. Take streets back so the group can board." :
                    "The group can't board while you hold the town.",
                { Pickup:true }=>Game.Viewer==1 ? "Stop a supply truck here beside infantry. Then drive it back to HQ." :
                    "Keep them from boarding, or stop the truck on its way home.",
                _ when play.Mode==Tool.OuterStreets=>"Click to send them to the outer streets.",
                { EndsAtGate:true }=>Game.Viewer==1 ? Join("Hold one block to open a route to ",Game.EastGate.Name,".") :
                    "Go into the enemy's block here to close this road.",
                _ when play.First!=null && !play.HasGuards=>play.GuardHint,
                _ when play.First is Group first && first.Stats.Human && !Profile.Indirect(first.Role)=>
                    "Right-click to send squads in.",
                _ when play.View.Observe(town).Required(play.ViewerAlliance)==1=>"Hold one block to earn 1 point a second.",
                _=>"Right-click to send squads in. Hold 2 blocks to earn 1 point a second."
            };
            if (Game.Rules.Towns && Game.Relative(town.Owner)!=1 && TownVisibility(play.View.Observe(town),play.ViewerAlliance) is string sight)
                tip=Join(sight," · ",tip);
            if (TownSwing(town) is string swing) tip=Join(swing," · ",tip);
            if (selectionInfo.HeldTown==town)
                tip=Join(play.First.Call," holds ",selectionInfo.HeldStreet,Join(" · ",tip));
            if (town.Contested)
                tip=Join(play.TownFight(town,play.View.Observe(town))!=null ? "Click to see the fight" : "Click to see the town"," · ",tip);
            return labeled ? tip : Join(Join(town.Name," · ",TownStatus(town))," · ",tip);
        }

        // What this town would change, from the public scores and what the flags pay now.
        string TownSwing(Town town)
        {
            if (!Game.Rules.Towns || Game.Relative(town.Owner)==1 || Game.TownWinner()!=0) return null;
            int count=Game.Rules.TeamCount, mine=MatchRules.IndexOf(play.ViewerAlliance);
            System.Span<int> rates=stackalloc int[count], scores=stackalloc int[count];
            Game.TownForecast(rates,play.View.RevealEnemies);
            // A pair keeps one score between them, under the first of the two.
            for (int i=0;i<count;i++) scores[i]=MatchRules.SideAt(i) is var side && Game.Rules.Alliance(side)==side ? Game.Score(side) : -1;
            if (town.Income!=0) --rates[MatchRules.IndexOf(town.Income)];
            ++rates[mine];
            var (ahead,seconds)=Swing(scores,rates,mine,Game.Rules.TownTarget);
            string take=Join("Take ",town.Name,": ");
            return Join(take,ahead ? seconds==0 ? "holds the lead" : "ahead in " : seconds==0 ? "not enough by itself" : "lead lasts ",seconds==0 ? null : TownTime(seconds));
        }

        // Seconds until the lead changes hands at these rates. Zero when it doesn't, or when a rival has won before that.
        internal static (bool ahead,int seconds) Swing(System.ReadOnlySpan<int> scores,System.ReadOnlySpan<int> rates,int mine,int goal)
        {
            int pass=0, passed=int.MaxValue, beaten=int.MaxValue;
            bool behind=false;
            for (int i=0;i<scores.Length;i++)
            {
                if (i==mine) continue;
                int gap=scores[i]-scores[mine], gain=rates[mine]-rates[i];
                if (rates[i]>0) beaten=Mathf.Min(beaten,Mathf.Max(0,goal-scores[i]+rates[i]-1)/rates[i]);
                if (gap>=0)
                {
                    behind=true;
                    pass=gain>0 ? Mathf.Max(pass,gap/gain+1) : int.MaxValue;
                    if (gain<=0) break;
                }
                else if (gain<0) passed=Mathf.Min(passed,(gap+gain+1)/gain); // Level is no longer ahead.
            }
            if (behind) return pass<=beaten && pass<passed ? (true,pass) : (false,0);
            return passed==int.MaxValue ? (true,0) : (false,passed);
        }

        string TownTime(int seconds) => seconds<3600 ? Minutes(seconds) :
            Join(Number(seconds/60),seconds%60<10 ? ":0" : ":",Number(seconds%60));

        string TownOutlook(int winner,int seconds)
        {
            int own=Game.OwnScore, other=Game.FoeScore, goal=Game.Rules.TownTarget;
            if (Mathf.Max(own,other)>=goal && Game.TownWinner()==0)
            {
                if (own==other) return "Tied · Get ahead and hold more towns";
                return own>other ? "Hold the most towns to win" : "Last stand · Don't let them hold the most towns";
            }
            if (winner!=0)
                return Join(Game.Relative(winner)==1 ? "You win in " : Join(OwnerName(winner)," wins in "),TownTime(seconds)," at this pace");
            if (seconds>0) return "Nobody wins like this";
            if (own==0 && other==0) return "Nobody holds a town yet";
            for (int i=0;i<Game.Towns.Count;i++)
                if (play.View.Observe(Game.Towns[i]).Empty)
                    return "An empty town gets lost";
            return "Nobody scores right now";
        }

        Color32 BlockTint(Town.BlockState b) => b.Contested ? contested : OwnerTint(b.Owner);

        void TownProgress(Town town,float x,float y,float width)
        {
            const float height=2;
            if (Game.Rules.Contest.Pickup) return;
            var intel=play.View.Observe(town);
            int count=0;
            for (int i=0;i<Town.BlockCount;i++) if (town.IsGoal(i)) ++count;
            float step=width/count;
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (!town.IsGoal(i)) continue;
                var b=intel.Block(i);
                float left=x;
                x+=step;
                if (selectionInfo.HeldTown==town && selectionInfo.HeldBlock==i)
                    Border(Grow(new Rect(left,y,step-1,height),Hairline),white,Hairline);
                if (b==null)
                {
                    // Preserve a remembered owner, never an old capture countdown.
                    var old=intel.Last(i).State;
                    if (old==null) Block(left+step*.25f,y,step*.5f,Mathf.Max(1,Hairline),muted);
                    else Block(left,y,step-1,height,Fade(BlockTint(old),.5f));
                    continue;
                }
                Block(left,y,step-1,height,b.Owner==0 && !b.Contested ? steel : BlockTint(b));
                if (b.Claimant!=0)
                    Block(left,y,(step-1)*Mathf.Abs(b.Claim)/Town.Seconds,height,OwnerTint(b.Claimant));
            }
        }

        (Town town,bool defend,double until) objective;

        // A flag changes future income. Capturing it never awards an instant lead.
        internal static (Town town,bool defend) ScoreObjective(Skirmish game)
        {
            int ours=game.Rules.Alliance(game.Viewer);
            Town best=null;
            var rank=(int.MaxValue,float.PositiveInfinity);
            foreach (var town in game.Towns)
            {
                var streets=town.Watched(game.Viewer,game.Ticks);
                int taking=streets.Claim is { Receding:false } claim ? claim.Claimant : 0;
                bool held=town.Owner==ours;
                bool defend=held && (town.Contested || taking!=0 && taking!=ours || FieldGame.ReportedThreat(game,town)!=null);
                bool advancing=streets.Held(ours)>0 || taking==ours;
                int priority=defend ? 0 : held ? 4 : advancing || town.Contested ? 1 : town.Owner==0 ? 2 : 3;
                var next=(priority,(town.Center-game.Own.Yard).sqrMagnitude);
                if (next.CompareTo(rank)>=0) continue;
                (rank,best)=(next,town);
            }
            return (best,rank.Item1==0);
        }

        void ScoreAdvice(Rect box)
        {
            var town=objective.town;
            string verb=objective.defend ? "Reinforce " : "Secure ";
            string line=Upper(Join(verb,columns[town.Index]," · Goal ",Number(Game.Rules.TownTarget)));
            float width=Length(line,Letters.Small)+2*Gap;
            var target=new Rect(box.center.x-width*.5f,box.y+box.height*.61f,width,box.height*.39f);
            // The score and an intercepted order for the same town share a return trip.
            bool hot=play.CanVisit && !LowView && Hitbox(target,Action.OverheardTown,
                play.Visiting(Action.OverheardTown,town.Index) ? "Back to the previous view" : Join("Go to ",town.Name),town.Index);
            Text(line,box.center.x,box.yMax-box.height*.22f,Letters.Small,hot?white:plain,align:Align.Center);
        }

        // A–E follow district order, independent of the viewer or the current owner.
        void TownDiamond(int index,Vector2 p,Signs size,Color32? tint=null,bool threatened=false)
        {
            var town=Game.Towns[index];
            bool mission=Game.Rules.Contest.Pickup || Game.IsGate(town);
            int side=town.Gate ? 0 : Game.Rules.Contest.EndsAtGate && town.RouteHeld ? 1 : town.Owner;
            var (taker,share)=mission ? default : NextOwner(town);
            TownSign(index,p,size,side,play.ViewerAlliance,mission,mission ? tint : threatened ? contested : null,
                town.Contested && !mission ? (white,1) : (OwnerTint(taker),share));
        }

        // A free town is a thin ring, one that somebody holds is filled with the holder's colour. The band around it says that
        // this is about to change: white while they fight for it, and filling with the colour of the one who takes it.
        void TownSign(int index,Vector2 p,Signs size,int side,int viewer,bool goal=false,Color32? tint=null,(Color32 color,float share) band=default)
        {
            float wide=Cell(size);
            bool free=side==0 && !goal;
            var face=tint ?? (goal ? white : side==viewer ? friendlyMark : OpponentTint(side,viewer,enemyMark));
            Dot(p,wide+2*Hairline,free ? tileFace : Fade(ink,.8f));
            Dot(p,wide,free ? plain : face,free);
            if (band.share>0) Band(p,wide*.5f+3,3,band.color,band.share);
            Text(columns[index],p.x,p.y,size==Signs.Large?Letters.Body:Letters.Small,free ? white : ink,free ? Type.Book : Type.Heavy,Align.Center);
        }

        void Band(Vector2 p,float radius,float wide,Color32 color,float share)
        {
            const int steps=24;
            float inner=radius-wide*.5f, outer=radius+wide*.5f, end=steps*share;
            for (int i=0;i<end;i++)
            {
                Vector2 a=RingOffset(i).normalized, b=RingOffset(Mathf.Min(i+1,end)).normalized;
                Quad(p+a*outer,p+b*outer,p+b*inner,p+a*inner,color,default);
            }
        }

        // Keep the same flag and score hit boxes when the forecast opens.
        readonly int[] townRates=new int[4];
        WrappedLine townPrediction;
        float townStripHeight;
        string townStanding, extraGoal;
        Color32 outlookInk;

        void MeasureTownStrip()
        {
            var (winner,seconds)=Game.TownForecast(townRates,play.View.RevealEnemies);
            // Held counts ownership. A contested flag remains owned but stops paying.
            int held=0;
            for (int i=0;i<Game.Towns.Count;i++) if (Game.Relative(Game.Towns[i].Owner)==1) ++held;
            int goal=Game.Rules.TownTarget;
            string limits=Join("Goal ",Number(goal));
            string status=Join(Pair(held,Game.Towns.Count)," held");
            townStanding=Join(status," · ",limits);
            float width=ScoreWidth-2*Gap;
            float sides=TwoScores?2*(Length(Phrase("+{0}/s",Game.Towns.Count),Letters.Body,Type.Heavy)+Gap):0;
            extraGoal=null;
            if (Length(townStanding,Letters.Body,Type.Heavy)>width-sides)
            {
                townStanding=status;
                extraGoal=limits;
            }
            var lines=townPrediction.Fit(this,TownOutlook(winner,seconds),width,Letters.Body);
            Debug.Assert(Length(townStanding,Letters.Body,Type.Heavy)<=width-sides &&
                Length(extraGoal,Letters.Body,Type.Heavy)<=width,"Town limits must fit between the two income figures");
            outlookInk=winner==0 || Mathf.Max(Game.OwnScore,Game.FoeScore)>=goal ? paper : OwnerTint(winner);
            int rows=2+(extraGoal!=null?1:0)+(lines.second!=null?1:0);
            townStripHeight=Gap+rows*(Tall(Letters.Body)+Gap);
        }

        void TownStrip()
        {
            var strip=new Rect(objectiveBounds.x,Edge+ControlHeight+Gap,ScoreWidth,townStripHeight);
            TopPlate(strip,Hitbox(strip,Action.ToggleScore,"Hide objective details",shortcut:"Esc"));
            float x=strip.center.x,y=strip.y+Gap+Tall(Letters.Body)*.5f,pitch=Tall(Letters.Body)+Gap;
            if (TwoScores)
                for (int i=0;i<2;i++)
                {
                    int side=Game.Rules.Alliance(ScoreArmy(i).Side);
                    Text(Phrase("+{0}/s",townRates[MatchRules.IndexOf(side)]),i==0?strip.x+Gap:strip.xMax-Gap,y,Letters.Body,OwnerTint(side),Type.Heavy,i==0?Align.Left:Align.Right);
                }

            Text(townStanding,x,y,Letters.Body,paper,Type.Heavy,Align.Center);
            if (extraGoal!=null) Text(extraGoal,x,y+=pitch,Letters.Body,paper,Type.Heavy,Align.Center);
            var (first,second)=townPrediction.Lines;
            Text(first,x,y+pitch,Letters.Body,outlookInk,align:Align.Center,max:strip.width-2*Gap);
            if (second!=null) Text(second,x,y+2*pitch,Letters.Body,outlookInk,align:Align.Center,max:strip.width-2*Gap);
        }

        static Rect TownPin(Vector2 p) => new(p.x-16,p.y-16,32,32);

        void ObjectiveBearing()
        {
            if (Game.Rules.Contest.Pickup && play.EvacuationCarrier!=null) return;
            bool exit=Game.Rules.Contest.EndsAtGate && (Game.Viewer!=1 || Game.RouteOpen);
            int nearest=-1;
            float best=float.PositiveInfinity;
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                if (town.Gate!=exit || Game.Relative(town.Owner)==1) continue;
                float distance=(town.Center-play.Rig.Focus).sqrMagnitude;
                if (distance>=best) continue;
                nearest=i;
                best=distance;
            }
            if (nearest<0) return;
            var goal=Game.Towns[nearest];
            if (Place(goal.Center.World(Game.Map.Elevation(goal.Center)),out var point) && FieldArea.Contains(point) ||
                !EdgeBearing(point,out var at,out var dir,objective:true) || rollBox.Overlaps(TownPin(at))) return;
            // The row above and the map name the town too. A house and who is in it stand only here.
            foreach (int id in notedHouses) if (garrisons[id].folded && garrisons[id].sign.Overlaps(TownPin(at))) return;
            var tip=at+dir*ControlHeight;
            var root=at+dir*(ControlHeight/2-Gap/2);
            void Pointer(float halfWidth,Vector2 end,Color32 color)
            {
                var side=Vector2.Perpendicular(dir)*halfWidth;
                Quad(root+side,root-side,end,end,color,default);
            }
            Pointer(6,tip,ink);
            Pointer(4.5f,tip-dir*4,paper);
            TownDiamond(nearest,at,Signs.Large,TownTint(goal));
            bool hoverPin=Hitbox(Grow(TownPin(at),Gap),Action.TownLabel,id:nearest);
            if (Hitbox(Grow(TownPin(tip-dir*Gap),-Gap),Action.TownLabel,id:nearest) || hoverPin) hint=TownHint(goal);
        }

        void TownMarkers() =>
            Frame.Each(this,Game.Towns.Count,static (h,i) => h.TownMarker(i),static (h,i) => (h.Game.Towns[i].Name,h.Game.Towns[i].Center));

        void TownMarker(int i)
        {
            var bounds=LabelArea;
            var town=Game.Towns[i];
            if (!Project(town.Center.World(Game.Map.Elevation(town.Center)),out var p)) return;

            // Keep clicks on the shared label so the ground and units stay
            // selectable. If the centre is occupied, move the ID to the label.
            var pin=TownPin(p);
            bool clear=bounds.Contains(pin.min) && bounds.Contains(pin.max) && Clear(pin);
            if (clear) reserved.Add(pin);
            string title=clear ? town.Name : Join(columns[i],"  ",town.Name);
            var tint=TownTint(town);
            Marker(p,title,MarkerStatus(town),"town",tint,Action.TownLabel,i,bounds,10<<16|i);
            if (clear) { TownDiamond(i,p,Signs.Middle,tint); InterceptMark(i,p); }
        }

        // While the pointer sends the selection into a town, its plate says when that is too few.
        string TownNeed(Town town)
        {
            bool into=play.Aiming ? town.Contains(play.AimPoint) : play.Mode==Tool.Select &&
                (hover==(Action.TownLabel,town.Index-Game.Rules.FirstTown) || !play.OverHud && town.Contains(play.WorldMouse));
            return into && play.UnitsShort(town) is >0 and var need ? Phrase("Takes {0} units",need) : null;
        }

        // On the district map the exits are too close for separate street captions.
        string MarkerStatus(Town town)
        {
            if (!town.Gate) return TownNeed(town) ?? TownStatus(town);
            string exits=null;
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (!town.IsGoal(i)) continue;
                string caption=BlockCaption(town,i);
                exits=exits==null ? caption : Join(exits," · ",caption);
            }
            return exits;
        }

        // Town.Index is the district index. Breakthrough omits its first town.
        (int holder,int seen) StreetReport(Town town,int block) => KnownBlock(town.Index-Game.Rules.FirstTown,block);

        string BlockCaption(Town town,int i)
        {
            var b=play.View.Observe(town).Block(i);
            var street=StreetReport(town,i);
            // A dot separates exits on the shared marker. Keep the clock with its street.
            string gap=town.Gate ? " " : " · ";
            string state=street.seen<0 ? "Unobserved" :
                street.seen<Game.Ticks ? Join(zones[street.holder],town.Gate ? " seen " : " · seen ",TimeLabel.Seconds(ReportAge(street.seen))," ago") :
                b==null || street.holder==FrontLine.Fought ? zones[street.holder] :
                b.Receding ? Join("Fading",gap,TimeLabel.Seconds(b.PhaseLeft)) :
                b.Claimant!=0 ? Join(Game.Relative(b.Claimant)!=1 ? OwnerName(b.Claimant) :
                    b.Owner==0 ? "Taking" : "Clearing",gap,TimeLabel.Seconds(b.PhaseLeft)) :
                b.Empty ? Join(TimeLabel.Seconds(Town.Grace-b.VacantSeconds+1)," left") :
                Game.Relative(b.Owner)==1 && b.GraceUsed>0 ? Join("Grace",gap,TimeLabel.Seconds(Town.Grace-b.GraceUsed)) : OwnerName(b.Owner);
            if (selectionInfo.HeldTown==town && selectionInfo.HeldBlock==i)
                state=Join(state," · ",play.First.Call);
            return Join(town.BlockName(i),"   ",state);
        }

        // Draw in ground coordinates. The block captions are ink only so an
        // order on a street, building or trench still reaches that location.
        void DrawBlocks(Town town,bool map,FieldMarks ground=null)
        {
            var bounds=map ? chart : FieldArea;
            bool gate=Game.IsGate(town);
            bool pickup=Game.Rules.Contest.Pickup;
            bool captions=!pickup && (map ? layer==MapLayer.Control && DistrictWindow.width<=320 : play.Rig.Span<=245);
            var intel=play.View.Observe(town);
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (!town.IsGoal(i)) continue;
                var street=StreetReport(town,i);
                var b=street.seen==Game.Ticks ? intel.Block(i) : null;
                var points=town.Outline(i);
                var tint=pickup ? contested : street.seen<0 ? gate ? contested : muted :
                    b!=null ? BlockTint(b) : ZoneInk(street.holder);
                if (ground!=null)
                {
                    // The land already contains block outlines. Field edges are depth-tested.
                    var (start,stop)=pickup ? town.OuterLots(i) : (0,points.Count);
                    Debug.Assert(start!=0 || points[0].Equals(town.Center));
                    var a=points[start];
                    for (int j=start+1;j<=stop;j++)
                    {
                        var to=points[j==points.Count?start:j];
                        ground.TownEdge(a,to,tint);
                        a=to;
                    }
                    continue;
                }
                if (play.Mode==Tool.OuterStreets)
                {
                    var edge=SupportScreen(town.OuterPost(i),map);
                    if (bounds.Contains(edge) && Clear(new Rect(edge.x-6,edge.y-6,12,12)))
                    {
                        Dot(edge,12,ink);
                        Dot(edge,8,contested);
                        Dot(edge,4,ink);
                    }
                }
                if (!captions || map && (gate || b==null || !b.Contested && b.Claimant==0 && !b.Empty && b.GraceUsed==0)) continue;
                var p=SupportScreen(town.BlockCenter(i),map);
                float top=p.y-36;
                if (p.x<bounds.xMin || p.x>=bounds.xMax || top<bounds.yMin || top+22>=bounds.yMax) continue;
                string caption=gate && bounds.Contains(SupportScreen(town.Center,map)) ? town.BlockName(i) : BlockCaption(town,i);
                float width=Length(caption,Letters.Body,Type.Heavy)+18;
                var box=new Rect(p.x-width*.5f,top,width,22);
                if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(box)) continue;
                Tag(caption,box.center,b!=null && b.Claimant!=0 && !b.Contested ? OwnerTint(b.Claimant) : tint,Letters.Body);
                reserved.Add(box);
            }
        }

        bool ShowStreets => FieldLayer==MapLayer.Control || play.Mode==Tool.OuterStreets;
        bool ShowTownBounds => ShowStreets || Game.Rules.Contest.EndsAtGate;

        internal void GroundTownBounds(FieldMarks marks)
        {
            if (!ShowTownBounds || ExpandedMap) return;
            foreach (var town in Game.Towns)
                if (ShowStreets || town.Gate) DrawBlocks(town,false,marks);
        }

        void TownBounds()
        {
            var area=Grow(FieldArea,(Town.SearchRadius+10)*h/play.Rig.Span);
            foreach (var town in Game.Towns)
                if ((ShowStreets || town.Gate) && area.Contains(SupportScreen(town.Center,false))) DrawBlocks(town,false);
        }
    }
}
