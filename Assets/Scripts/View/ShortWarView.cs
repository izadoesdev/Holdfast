using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    internal enum WarStep { Open, Push, Regroup, Abandon, Keep, Confirm, Fleet, Watch, Veterans, Fallen, Prisoners, Continue, StartOver }

    public sealed partial class FieldGame
    {
        internal void WarOrder(WarStep step)
        {
            if (step==WarStep.Open)
            {
                if (Menu!=Panel.Setup && !(Menu==Panel.Main && War.Active) && !(Menu==Panel.Report && WarBattle)) return;
                if (Menu==Panel.Setup && !War.Active)
                {
                    StartWar();
                    if (!War.Active) hud.warError="Could not save the war.";
                    return;
                }
                hud.OpenWar(Menu==Panel.Report);
                Push(Panel.War);
                return;
            }
            // My army pages through the same names.
            if (Menu!=Panel.War && !(Menu==Panel.Army && step is WarStep.Veterans or WarStep.Fallen or WarStep.Prisoners)) return;
            switch (step)
            {
                case WarStep.Fleet: hud.NextFleet(); break;
                case WarStep.Veterans or WarStep.Fallen or WarStep.Prisoners: hud.NextNames(step); break;
                case WarStep.Abandon: hud.Abandoning=true; break;
                case WarStep.Keep: hud.Abandoning=false; hud.warError=null; break;
                case WarStep.Confirm when hud.Abandoning:
                    if (War.Abandon()) { warBattle?.Forget(); Act(Action.Main); }
                    else hud.warError="Could not remove the save.";
                    break;
                case WarStep.Watch when War.Finished && CanWatch:
                    Back();
                    WatchBattle();
                    break;
                case WarStep.Continue when WarSaved is { } saved:
                    Resume(saved);
                    break;
                // The page offers the choices again. The saved battle stays until another one begins.
                case WarStep.StartOver: hud.StartingOver=true; break;
                case WarStep.Push or WarStep.Regroup when War.Active:
                    ContinueWar(step==WarStep.Regroup,Reinforcements);
                    break;
            }
        }
    }

    public sealed partial class FieldHud
    {
        bool warResult,fromReport,fromTitle;
        internal bool Abandoning,StartingOver;
        internal string warError;
        int fleetPage;
        Faction rollArmy;
        const int FleetColumns=3;
        readonly List<(Role role,Faction kit,int count)>[] fleets={new(),new()};
        readonly List<(VeteranRoster.Veteran person,string name,string note)>[] honours={new(),new(),new()};

        readonly int[] firstName=new int[3];
        internal void NextNames(WarStep step)
        {
            int i=step-WarStep.Veterans;
            firstName[i]=firstName[i]+3<honours[i].Count ? firstName[i]+3 : 0;
        }

        void WarEntry(Rect box)
        {
            bool saved=play.War.Active;
            if (!saved)
            {
                float width=box.width*.36f;
                Button(new Rect(box.xMax-width,box.y,width,box.height),"Choose army",Action.OpenArmy,id:(int)YardVisit.NewWar);
                box.xMax-=width+Gap;
            }
            bool hot=MenuHit(box,Action.War,help:ShortWar.Rule);
            if (WarFirst)
            {
                Plate(box,hot ? white : friendlyMark,Lit(Action.War) ? white : rim);
                Sign("flag",new Vector2(box.x+box.height*.42f,box.center.y),Signs.Middle,ink);
                float left=box.x+box.height*.8f;
                Text("Continue the war",left,box.center.y-box.height*.18f,Letters.Head,ink,Type.Heavy);
                Text(Join(Number(play.War.Stage+1)," of ",Number(ShortWar.Stages.Count),Join(" · ",play.War.NextMapName)),
                    left,box.center.y+box.height*.19f,Letters.Body,ink);
                return;
            }
            Plate(box,hot?smokeHot:smoke,saved?rimLit:rim);
            Sign("flag",new Vector2(box.x+box.height/2,box.center.y),Signs.Middle,friendlyMark);
            float x=box.x+box.height;
            string title=saved?"Continue the war":"Short war";
            Text(title,x,box.center.y,Letters.Body,white,Type.Heavy);
            x+=Length(title,Letters.Body,Type.Heavy)+Gap;
            Text(saved ? play.War.NextMapName : warError ?? "3 battles",box.xMax-Gap,box.center.y,Letters.Body,paper,align:Align.Right,max:box.xMax-x-Gap);
        }

        internal void OpenWar(bool report)
        {
            fromReport=report;
            fromTitle=play.Menu==Panel.Main;
            var war=play.War;
            warResult=report && war.Finished;
            veil=0;
            Show(SavedPicture(warResult ? war.LastMap : ShortWar.Stages[war.Stage],war.Player));
            Abandoning=StartingOver=false;
            warError=null;
            fleetPage=0;
            foreach (var row in fleets) row.Clear();
            ShowRoll(null,war.Player);
            if (war.Stage==0) return;

            for (int side=0;side<2;side++)
                foreach (var set in war.Fleet(side==1).GroupBy(v=>v).OrderBy(set=>set.Key.role).ThenBy(set=>set.Key.equipment))
                    fleets[side].Add((set.Key.role,set.Key.equipment,set.Count()));

            ShowRoll(war.Roster,war.Player,warResult,Vale.Title(war.LastMap),warResult ? 3 : int.MaxValue);
        }

        // The names a roll plate shows, three at a time in each column: the war page's and My army's. `best` puts the longest serving first.
        internal void ShowRoll(VeteranRoster.Roll roll,Faction army,bool best=false,string last=null,int most=int.MaxValue)
        {
            rollArmy=army;
            foreach (var row in honours) row.Clear();
            System.Array.Clear(firstName,0,firstName.Length);
            if (roll==null) return;
            Remember(0,roll.Ready);
            Remember(1,roll.Memorial);
            Remember(2,roll.Missing);

            void Remember(int column,List<VeteranRoster.Veteran> people)
            {
                var names=best ? people.OrderByDescending(v=>v.Battles).ThenByDescending(v=>v.Kills).Take(most) :
                    people.OrderByDescending(v=>column==0 ? v.Health==Condition.Injured : v.FellAt==last)
                        .ThenByDescending(v=>v.Health==Condition.Unable)
                        .ThenByDescending(v=>v.Kills).ThenByDescending(v=>v.Battles);
                foreach (var v in names)
                {
                    string name=Profile.Grades[v.Rank].name+" "+v.Name;
                    string service=v.Battles==1 ? "1 battle" : $"{v.Battles} battles";
                    string note=column==1 ? v.FellAt==null?"Fell in battle":"Fell at "+v.FellAt :
                        column==2 ? v.Call : v.Health==Condition.Injured ? "Wounded" :
                        v.Health==Condition.Unable ? "Out of action" : v.Kills==0 ? service : $"{v.Kills} {(v.Kills==1?"kill":"kills")} · {service}";
                    honours[column].Add((v,name,note));
                }
            }
        }

        int FleetCount => Mathf.Max(fleets[0].Count,fleets[1].Count);
        internal void NextFleet() => fleetPage=fleetPage+FleetColumns>=FleetCount ? 0 : fleetPage+FleetColumns;

        internal void LeaveWar()
        {
            Show(null);
            warError=null;
        }

        void WarPage()
        {
            var war=play.War;
            int stage=war.Stage;
            bool lost=warResult && !war.Won(stage-1);
            if (picture) Backdrop(lost ? new Color32(140,152,177,255) : white);
            else
            {
                PaintedLand(warResult ? war.LastMap : ShortWar.Stages[stage]);
                if (lost) Paint(new Rect(0,0,w,h),smoke);
            }

            float pad=Points(20,10),gap=Points(12,6),row=Points(36,32);
            float width=Mathf.Min(w*.47f,Points(592,382));
            float left=Mathf.Min(Points(712,456),w-width-2*Edge-gap);
            float bottom=h-Edge-row;
            WarRoute(new Rect(Edge,Edge,left,Points(194,142)),pad,stage);
            if (warResult)
            {
                WarEnd(width,pad,gap);
                return;
            }

            if (stage>0)
            {
                float height=Points(244,154);
                WarRoll(new Rect(Edge,bottom-gap-height,left,height),pad);
            }
            var saved=StartingOver ? null : play.WarSaved;
            string resume=saved==null ? null : saved.Minute>0 ? Phrase("Continue at minute {0}",saved.Minute) : "Continue the battle";
            // A battle under way has its army: reinforcements wait until it is started over.
            bool reinforce=war.CanReinforce && saved==null;
            int slots=reinforce || saved!=null ? 4 : 3;
            float third=Mathf.Min((left+gap)/slots-gap,Points(140,114));
            var button=new Rect(Edge,bottom,third,row);
            Button(button,fromReport?"Report":fromTitle?"Back":"Setup",Action.Back);
            button.x+=third+gap;
            if (Abandoning)
            {
                Button(button,"End war?",Action.War,id:(int)WarStep.Confirm);
                button.x+=third+gap;
                Button(button,"Keep war",Action.War,id:(int)WarStep.Keep);
            }
            else
            {
                if (!fromTitle)
                {
                    Button(button,"Main menu",Action.Main);
                    button.x+=third+gap;
                }
                Button(button,"Abandon war",Action.War,id:(int)WarStep.Abandon);
                if (reinforce)
                {
                    button.x+=third+gap;
                    Button(button,"My army",Action.OpenArmy,id:(int)YardVisit.Reinforce);
                }
                if (saved!=null)
                {
                    button.x+=third+gap;
                    Button(button,"Start over",Action.War,id:(int)WarStep.StartOver);
                }
            }

            float high=stage==0 ? Points(176,124) : Mathf.Min(h-2*Edge,Points(568,360));
            var panel=new Rect(w-Edge-width,(h-high)/2,width,high);
            Plate(panel,smoke,rim);
            var body=Grow(panel,-pad);
            float x=body.x,y=body.y;
            Text(war.EnemyLeader,x,y+Tall(Letters.Head)/2,Letters.Head,white,Type.Heavy);
            Text("ENEMY COMMANDER",body.xMax,y+Tall(Letters.Head)/2,Letters.Body,enemyMark,align:Align.Right);
            y+=Tall(Letters.Head)+gap;
            if (stage==0)
            {
                Text(Join(MatchRules.FactionName(war.Player)," vs ",MatchRules.FactionName(war.Rival)),x,y+Tall(Letters.Body)/2,Letters.Body,paper);
                Button(new Rect(x,body.yMax-row,body.width,row),resume ?? "Start at Foundry",Action.War,true,
                    (int)(saved==null ? WarStep.Push : WarStep.Continue));
                return;
            }
            if (!string.IsNullOrEmpty(war.LessonLine)) y+=Paragraph(war.LessonLine,x,y,body.width,Letters.Body,white);
            if (!string.IsNullOrEmpty(war.Expect)) y+=Paragraph(war.Expect,x,y,body.width,Letters.Body,friendlyMark);
            float orders=body.yMax-Points(212,134);
            WarFleet(Rect.MinMaxRect(x,Mathf.Max(y+gap,body.y+body.height*.19f),body.xMax,orders-gap),gap);
            float heading=orders+Tall(Letters.Body)/2;
            Text(Join("ON TO ",Upper(war.NextMapName)),x,heading,Letters.Body,white,Type.Heavy);
            Text(Join(Number(war.CarriedVehicles),war.CarriedVehicles==1?" vehicle against ":" vehicles against ",Number(war.EnemyVehicles)),
                body.xMax,heading,Letters.Body,white,Type.Heavy,Align.Right);
            orders+=Tall(Letters.Body)+gap;
            if (saved!=null)
            {
                Button(new Rect(x,body.yMax-row,body.width,row),resume,Action.War,true,(int)WarStep.Continue);
                return;
            }
            float half=(body.width-gap)/2;
            WarChoice(new Rect(x,orders,half,body.yMax-orders),false);
            WarChoice(new Rect(x+half+gap,orders,half,body.yMax-orders),true);
        }

        void WarEnd(float width,float pad,float gap)
        {
            var war=play.War;
            bool won=war.Won(war.Stage-1);
            var roll=war.Roster;
            var names=honours[won ? 0 : 1];
            float height=Points(440,286),row=Points(52,40);
            var panel=new Rect(w-Edge-width,h-Edge-height,width,height);
            Plate(panel,smoke,rim);
            var area=Grow(panel,-pad);
            float y=area.y,line=Tall(Letters.Head);
            Text(won ? "Back from Fallujah" : "In memory",area.x,y+line/2,Letters.Head,won?friendlyMark:enemyMark,Type.Heavy);
            y+=line+gap;
            float baseY=area.yMax-row-gap;
            float high=(baseY-y-Tall(Letters.Body)-gap*2)/3;
            if (names.Count==0)
                Text(won?"No veterans returned":"No one fell",area.x,y+high/2,Letters.Body,paper);
            foreach (var item in names)
            {
                WarPerson(new Rect(area.x,y,area.width,high),item,true);
                y+=high;
            }
            Block(area.x,baseY-gap*2-Tall(Letters.Body),area.width,Hairline,fieldRule);
            Text($"{roll.Ready.Count} returned  ·  {roll.Memorial.Count} fell  ·  {roll.Missing.Count} missing",
                area.x,baseY-gap-Tall(Letters.Body)/2,Letters.Body,paper,max:area.width);
            float back=area.width*.3f;
            Button(new Rect(area.x,baseY,back,row),"Report",Action.Back);
            var watch=new Rect(area.x+back+gap,baseY,area.width-back-gap,row);
            if (play.CanWatch) Button(watch,"Watch the last battle",Action.War,true,(int)WarStep.Watch);
            else Text("Replay unavailable",watch.center.x,watch.center.y,Letters.Body,paper,align:Align.Center);
        }

        void WarRoute(Rect box,float pad,int stage)
        {
            var war=play.War;
            Plate(box,smoke,rim);
            var area=Grow(box,-pad);
            float y=area.y+Tall(Letters.Title)/2;
            string title=warResult ? war.Won(stage-1)?"You won the war":"You lost the war" : "Short war";
            Text(title,area.x,y,Letters.Title,white,Type.Heavy,max:area.width);
            float size=Cell(Signs.Large),step=area.width/ShortWar.Stages.Count;
            float cy=area.center.y-Tall(Letters.Body)*.18f,dy=Tall(Letters.Head)*.52f;
            for (int i=0;i<ShortWar.Stages.Count;i++)
            {
                bool played=i<stage, won=played && war.Won(i), next=i==stage;
                var tint=played ? won?friendlyMark:enemyMark : next?friendlyMark:plain;
                float x=area.x+i*step;
                var centre=new Vector2(x+size/2,cy);
                Dot(centre,size,tint,ring:!next);
                if (played) Sign(won?"ready":"close",centre,Signs.Small,tint);
                else Text(Number(i+1),centre.x,cy,Letters.Body,next?ink:tint,Type.Heavy,Align.Center);
                x+=size+Gap;
                Text(played ? won?"WON":"LOST" : next?"NEXT":i==2?"DECIDER":"THEN",x,cy-dy,Letters.Small,tint);
                var name=Vale.Title(ShortWar.Stages[i]);
                Text(name,x,cy+dy,Letters.Head,white,Type.Heavy,max:step-size-Gap);
                float after=x+Length(name,Letters.Head,Type.Heavy)+Gap;
                if (i<2 && after+Gap<area.x+(i+1)*step) Block(after,cy,area.x+(i+1)*step-after-Gap,Hairline,fieldRule);
            }
            string note=warError ?? ShortWar.Rule;
            if (warResult)
                note=Join(war.Won(stage-1)?"You beat "+war.EnemyLeader:war.EnemyLeader+" won"," · ",resultLine);
            Paragraph(note,area.x,area.yMax-2*ParagraphPitch(Letters.Body),area.width,Letters.Body,paper);
        }

        void WarRoll(Rect box,float pad)
        {
            Plate(box,smoke,rim);
            var area=Grow(box,-pad);
            int columns=honours[2].Count==0 ? 2 : 3;
            float pitch=area.width/columns,line=Tall(Letters.Body),high=(area.height-line*1.6f)/3;
            for (int i=0;i<columns;i++)
            {
                int count=honours[i].Count;
                string label=i switch
                {
                    0 => count==1 ? "VETERAN" : "VETERANS",
                    1 => "FALLEN",
                    _ => count==1 ? "PRISONER" : "PRISONERS"
                };
                float x=area.x+i*pitch;
                if (i>0) Block(x-Gap/2,area.y,Hairline,area.height,fieldRule);
                float room=pitch-Gap;
                if (count>3)
                {
                    bool more=firstName[i]+3<count;
                    var header=new Rect(x,area.y,room,line*1.6f);
                    bool hot=MenuHit(header,Action.War,(int)WarStep.Veterans+i,more?"Next names":"First names");
                    room-=Cell(Signs.Small)+Gap;
                    Sign("back",new Vector2(x+room+Cell(Signs.Small)/2,area.y+line/2),Signs.Small,hot?white:friendlyMark,mirrored:more);
                }
                Text(Join(Number(count),"  ",label),x,area.y+line/2,Letters.Body,i==0?friendlyMark:paper,Type.Heavy,max:room);
                float y=area.y+line*1.6f;
                if (count==0)
                    Text(i==0 ? "None returning" : i==1 ? "No one fell" : "None captured",x,y+high/2,Letters.Body,plain,max:pitch-Gap);
                for (int j=firstName[i];j<Mathf.Min(count,firstName[i]+3);j++)
                {
                    WarPerson(new Rect(x,y,pitch-Gap,high),honours[i][j],false);
                    y+=high;
                }
            }
        }

        void WarPerson(Rect row,(VeteranRoster.Veteran person,string name,string note) item,bool large)
        {
            var person=item.person;
            float size=Mathf.Min(row.height-2,Cell(Signs.Large)*(large?3:1.5f));
            var face=new Rect(row.x,row.center.y-size/2,size,size);
            // Crew share a hull key. Use the name and seat to keep their faces distinct across battles.
            int key=person.PortraitKey;
            if (key<0)
            {
                key=person.Seat;
                foreach (char c in person.Name) key=unchecked(key*31+c);
            }
            SoldierPicture(face,rollArmy,key,person.Role,person.Slot,true);
            float x=face.xMax+Gap,dy=Tall(Letters.Body)*(large?.72f:.56f);
            Text(item.name,x,row.center.y-dy,large?Letters.Head:Letters.Body,white,Type.Heavy,max:row.xMax-x);
            string detail=item.note;
            if (Length(detail,Letters.Body)>row.xMax-x && detail.Contains(" · "))
                detail=detail.Substring(0,detail.IndexOf(" · ",System.StringComparison.Ordinal));
            if (person.FellAt!=null && Length(detail,Letters.Body)>row.xMax-x) detail=person.FellAt;
            Text(detail,x,row.center.y+dy,Letters.Body,paper,max:row.xMax-x);
            Hitbox(row,Action.Block,person.Bio);
        }

        void WarFleet(Rect box,float gap)
        {
            var war=play.War;
            Block(box.x,box.y,box.width,Hairline,fieldRule);
            Block(box.x,box.yMax,box.width,Hairline,fieldRule);
            float label=Tall(Letters.Body)+gap*2;
            Text("SURVIVING VEHICLES",box.x,box.y+label/2,Letters.Body,plain);
            if (FleetCount>FleetColumns)
            {
                var more=new Rect(box.xMax-box.width*.36f,box.y,box.width*.36f,label);
                Button(more,fleetPage+FleetColumns<FleetCount?"More vehicles":"First vehicles",Action.War,id:(int)WarStep.Fleet);
            }
            float high=(box.height-label-gap)/2,step=box.width*.72f/FleetColumns;
            for (int side=0;side<2;side++)
            {
                int total=side==0 ? war.CarriedVehicles : war.EnemyVehicles;
                float cy=box.y+label+(side+.5f)*high;
                string country=MatchRules.FactionName(side==0?war.Player:war.Rival);
                Text(country,box.x,cy-Tall(Letters.Head)/2,Letters.Body,side==0?friendlyMark:enemyMark,Type.Heavy,max:box.width*.28f);
                Text(Join(Number(total),total==1?" vehicle":" vehicles"),box.x,cy+Tall(Letters.Body)/2,Letters.Body,paper,max:box.width*.28f);
                var row=fleets[side];
                float x=box.xMax-FleetColumns*step;
                for (int i=fleetPage;i<row.Count && i<fleetPage+FleetColumns;i++,x+=step)
                {
                    var (role,kit,count)=row[i];
                    var profile=Profile.Find(role);
                    var art=new Rect(x,cy-high*.5f,step-Cell(Signs.Middle),high*.85f);
                    CardArt(art,profile,false,kit);
                    Text(Number(count),art.xMax+2,cy,Letters.Body,white);
                    Hitbox(new Rect(x,art.y,step,high),Action.Block,profile.OrderName(kit));
                }
            }
        }

        void WarChoice(Rect box,bool regroup)
        {
            var war=play.War;
            bool hot=MenuHit(box,Action.War,(int)(regroup?WarStep.Regroup:WarStep.Push));
            Plate(box,hot?steel:raised,hot?white:rimLit);
            float pad=Points(16,8),head=Tall(Letters.Head)+pad*1.5f,line=(box.height-head-pad*.5f)/3;
            Plate(new Rect(box.x,box.y,box.width,head),hot?white:friendlyMark,rim);
            float x=box.x+pad,y=box.y+head,room=box.width-pad*2;
            Text(regroup?"Regroup":"Push on",x,y-head/2,Letters.Head,ink,Type.Heavy);
            ArrowHead(new Vector2(box.xMax-pad,y-head/2),Vector2.right,ink,Cell(Signs.Small)*.5f);
            int damaged=war.DamagedVehicles,wounded=war.Wounded;
            string hulls=damaged==0 ? "No repairs needed" : Join(Number(damaged),damaged==1?" vehicle ":" vehicles ",regroup?"repaired":"damaged");
            string men=wounded==0 ? "No wounded" : Join(Number(wounded),
                !regroup ? " still wounded" : wounded==1 ? " wounded returns" : " wounded return");
            Text(hulls,x,y+line*.5f,Letters.Body,damaged==0?paper:regroup?friendlyMark:enemyMark,max:room);
            Text(men,x,y+line*1.5f,Letters.Body,wounded==0?paper:regroup?friendlyMark:enemyMark,max:room);
            Text(regroup?"Foe fortifies 1 town":"No extra enemy town",x,y+line*2.5f,Letters.Body,regroup?enemyMark:friendlyMark,Type.Heavy,max:room);
        }
    }
}
