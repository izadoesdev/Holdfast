using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null)
        {
            bool over=Hitbox(r,action,help,id);
            Paint(r,over?raised:slate);
            Text(label,r.center.x,r.center.y,15,over?white:color,Type.Heavy,Align.Center,max:r.width-10);
        }

        void StationHeader(Rect r,string title,string state,Color32 tint)
        {
            Text(title,r.x+4,r.y+17,20,white,Type.Heavy,max:134);
            Text(state,r.xMax-77,r.y+17,14,tint,Type.Heavy,Align.Right,max:93);
            StationButton(new Rect(r.xMax-70,r.y+1,70,31),"Back",Action.Back,0,paper,"Back to orders   Esc");
        }

        void PostOrders(Rect r)
        {
            var post=Outpost;
            bool plan=post==null;
            var watch=WatchJob?.Watch ?? play.Watch;
            int capacity=plan?PostRoster.Capacity:post.Host.Capacity;
            int free=plan?capacity-watch.Seats:Game.PostVacancies(Game.Company,post);
            StationHeader(r,post?.Name ?? (PlanningWatch?"Outpost plan":"Building outpost"),
                Join(Pair(free,capacity)," seats free"),free==0?amber:ice);
            int inside=plan?0:Known(post.Host).held;
            int reserved=Mathf.Max(0,capacity-free-inside);
            float seat=r.width/capacity;
            for (int i=0;i<capacity;i++)
                Block(r.x+i*seat,r.y+37,seat-2,5,i<inside?calm:i<capacity-free?ice:steel);

            float bar=r.y+49;
            if (plan)
            {
                StationButton(new Rect(r.x,bar,74,31),"Clear",Action.WatchPreset,0,quiet,"Leave the ring empty");
                StationButton(new Rect(r.x+78,bar,78,31),"Infantry",Action.WatchPreset,1,paper,"Request one infantry squad when the ring opens");
                if (PlanningWatch)
                    StationButton(new Rect(r.x+160,bar,r.width-160,31),"Find open ground",Action.FindGround,0,ice);
                else
                {
                    Text(WorkLabel(WatchJob),r.xMax-5,bar+14,14,ice,Type.Heavy,Align.Right,max:r.width-167);
                    Block(r.x+161,bar+28,(r.width-162)*WatchJob.Progress,3,calm);
                }
            }
            else
            {
                int id=Game.Sites.IndexOf(post);
                string priority=post.Priority==Urgency.Normal?"Normal":post.Priority==Urgency.High?"High":"Paused";
                StationButton(new Rect(r.x,bar,143,31),Join("Road  /  ",priority),Action.Route,id,
                    post.Priority==Urgency.Paused?amber:paper,"Change automatic road priority");
                StationButton(new Rect(r.x+147,bar,r.width-147,31),"Add supply truck",Action.SupplyPost,id,ice,
                    "Preview a shuttle from a stocked pickup site");
            }
            string occupancy=plan?"Request on completion":Join(Phrase("{0} inside",inside),reserved>0?Phrase(" / {0} reserved",reserved):null);
            Text(occupancy,r.x+4,r.y+98,16,paper,Type.Heavy,max:r.width-79);
            Text("Per team",r.xMax-6,r.y+98,14,quiet,align:Align.Right);
            var roles=Skirmish.WatchRoles;
            // An outpost in service keeps a strip under the teams for its runners.
            float pitch=Mathf.Min(76,(r.height-(plan?161:203))/roles.Length);
            for (int i=0;i<roles.Length;i++)
            {
                var row=new Rect(r.x,r.y+114+i*pitch,r.width,pitch);
                var role=roles[i];
                var unit=Profile.Roster[(int)role];
                bool on=plan?watch.Has(role):Game.PostRequested(post,role);
                bool locked=!Game.Company.CanRecruit(role);
                string name=unit.Name;
                string state=locked?Join("Study  /  ",ResearchNode.RequiredFor(role).Name):
                    plan?Phrase("{0} seats",unit.Members):Game.PostStatus(post,role);
                var team=plan?null:Game.PostGroup(post,role);
                int eta=plan || state==null?-1:Game.PostEta(post,role);
                if (eta>0) state=Join(state,team==null?"  /  ":"  /  ~",Minutes(eta));
                else if (eta==0) state=Join(team.Call,"  /  On duty");
                var toggle=row;
                if (team!=null) toggle.width-=86;
                bool over=Hitbox(toggle,Action.PostTeam,null,(int)role);
                if (over)
                    hint=locked?Join(plan?"Research required  /  ":"Open research  /  ",ResearchNode.RequiredFor(role).Name):
                        on?plan?"Remove from the plan":"Stop replacements and recall the automatic team":
                        Join("Request ",name,Phrase("  /  {0} seats",unit.Members),"  /  One unit slot");
                if (over || on) Paint(row,over?raised:slate);
                float y=row.center.y;
                if (locked) Padlock(row.x+5,y,quiet);
                else
                {
                    Dot(new Vector2(row.x+11,y),16,on?calm:quiet,true);
                    if (on) Dot(new Vector2(row.x+11,y),8,calm);
                }
                bool compact=pitch<34;
                float size=Mathf.Min(46,pitch-1);
                Portrait(Bust(role),r.x+22,y-size/2,size,locked?.55f:1);
                float x=r.x+26+size;
                float width=r.xMax-x-92;
                float statusX=compact && state!=null ? x+width*.46f : x;
                Text(name,x,compact || state==null?y:y-7,15,locked?quiet:paper,Type.Heavy,
                    max:statusX==x?width:statusX-x-4);
                if (state!=null)
                {
                    if (compact && over) hint=Join(state,"  /  ",hint);
                    Text(state,statusX,compact?y:y+7,13,locked?ice:eta==0 || plan && on?calm:plan?quiet:amber,
                        max:r.xMax-statusX-92);
                }
                if (team!=null)
                    StationButton(new Rect(r.xMax-84,row.y+2,84,pitch-4),"Locate",Action.LocateTeam,team.Id,ice,team.Call);
                else
                {
                    Icon(11,r.xMax-86,y-8,16,amber);
                    Code(Number(Game.Company.UnitCost(role)),r.xMax-67,y,paper,13);
                    Icon(12,r.xMax-37,y-8,16,ice);
                    Code(Number(unit.Personnel),r.xMax-18,y,paper,13);
                }
                Block(row.x,row.yMax-1,row.width,1,steel);
            }
            float end=r.y+114+roles.Length*pitch;
            if (!plan)
            {
                // People already posted here carry stores on foot from the
                // nearest stocked site. The count is the player's; nobody is bought.
                string runners=Game.RunnerStatus(post);
                bool trouble=post.RunnersOut==0 && post.Runners>0 &&
                    post.RunnerKey.wait is not (RunnerState.Ready or RunnerState.Full or RunnerState.Inbound);
                Text("Supply runners",r.x+4,end+13,16,paper,Type.Heavy);
                Text(Pair(post.RunnersPosted,post.Runners),r.x+126,end+13,14,post.RunnersPosted<post.Runners?amber:ice,Type.Heavy);
                Text(runners ?? "Assign posted people to carry stores",r.x+4,end+31,13,
                    runners==null?quiet:trouble?amber:calm,max:r.width-84);
                if (post.Runners>0)
                    StationButton(new Rect(r.xMax-74,end+5,35,31),"-",Action.PostRunners,post.Runners-1,paper,
                        "Remove a runner  /  A trip under way is finished first");
                StationButton(new Rect(r.xMax-35,end+5,35,31),"+",Action.PostRunners,post.Runners+1,ice,
                    Phrase("Add a runner from the teams posted here  /  {0} stores a trip",Skirmish.RunnerLoad));
                Block(r.x,end+41,r.width,1,steel);
                end+=42;
            }
            string bill=Join(Phrase("{0} supplies",watch.Cost(Game.Company)),Phrase("   /   {0} people",watch.Personnel),
                watch.Slots==1?"   /   1 slot":Phrase("   /   {0} slots",watch.Slots));
            Text(plan?bill:Join(post.Parent?.Name??"No supply FOB","   /   ",StockReport(post)),r.x+4,end+15,15,ice,Type.Heavy,max:r.width-8);
            Text(plan?"Teams are charged when queued after construction.":"Lost teams are replaced at the listed cost.",
                r.x+4,end+35,14,quiet,max:r.width-8);
        }

        internal int CarePage;
        readonly List<(Group group,int hurt,float distance)> wounded=new();

        // Sort only reported groups. A distant injury is a navigation aid,
        // not evidence that someone has already reached treatment.
        void MedbayOrders(Rect r)
        {
            var ward=Game.Medbay(Clinic);
            int reach=Game.Company.CareReach(Clinic);
            float x=r.x,y=r.y;
            StationHeader(r,Clinic.Name,Phrase("{0} m radius",reach),ice);
            Paint(new Rect(x,y+41,r.width,81),slate);
            Text(Clinic.Capture>0?"Care paused":ward.Treating==0?"Ready for patients":Phrase("{0} in care",ward.Treating),
                x+10,y+60,17,Clinic.Capture>0?accent:calm,Type.Heavy,max:172);
            Text(Phrase("{0} recovered",ward.Recovered),r.xMax-10,y+60,14,paper,Type.Heavy,Align.Right,max:111);
            Text(ward.Patient??(Clinic.Capture>0?"Treatment resumes when the site is safe.":"Wounded inside the ring heal out of fire."),
                x+10,y+87,15,paper,max:ward.Patient==null?r.width-20:r.width-110);
            if (ward.Patient!=null)
                Text(Percent(ward.Progress),r.xMax-10,y+87,14,ice,align:Align.Right);
            Block(x+10,y+106,r.width-20,5,steel);
            Block(x+10,y+106,(r.width-20)*Mathf.Clamp01(ward.Progress),5,calm);

            var medic=Profile.Roster[(int)Role.Medic];
            Portrait(Bust(Role.Medic),x,y+131,48);
            Text("Medic team",x+54,y+144,17,white,Type.Heavy);
            string status=ward.Order==null?ward.Status:Join(ward.Status,"  /  ",Minutes(ward.Order.Seconds));
            Text(status,x+54,y+165,14,ward.Requested?ice:quiet,max:r.width-58);
            if (ward.Team!=null)
                StationButton(new Rect(r.xMax-110,y+127,110,29),ward.Team.Call,Action.LocateTeam,ward.Team.Id,ice,"Locate team");
            if (ward.Order!=null) Block(x+54,y+176,(r.width-60)*ward.Order.Progress,3,calm);
            var b=new Rect(x,y+185,r.width,37);
            StationButton(b,ward.Requested?ward.Order!=null?"Cancel and refund":"End automatic cover":"Request medic team",
                Action.CareTeam,0,ward.Requested?amber:calm,
                ward.Requested?"Stop replacement orders and release this squad":"Train a squad at the FOB and send it here");
            Text(Join(Phrase("{0} supplies",Game.Company.UnitCost(Role.Medic)),Phrase("   /   {0} people",medic.Personnel),"   /   1 slot per team"),
                x+4,y+239,14,paper,Type.Heavy,max:r.width-8);
            Text("Move wounded here. Medics carry those who can't walk.",x+4,y+260,14,quiet,max:r.width-8);
            Text("Losses trigger a new order. Manual orders end cover.",x+4,y+279,14,quiet,max:r.width-8);
            wounded.Clear();
            foreach (var g in Units)
            {
                if (!Current(g) || g.People==null || !g.Stats.Human) continue;
                int hurt=0;
                float distance=float.PositiveInfinity;
                foreach (var p in g.People)
                {
                    if (p.Condition is not (Condition.Injured or Condition.Unable)) continue;
                    float away=Vector2.Distance(p.Position,Clinic.Position);
                    if (away<reach) continue;
                    ++hurt;
                    distance=Mathf.Min(distance,away);
                }
                if (hurt>0) wounded.Add((g,hurt,distance));
            }
            wounded.Sort((a,b)=>a.distance.CompareTo(b.distance));
            Text("Outside care range",x+4,y+308,17,paper,Type.Heavy);
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-324)/36));
            int pages=Mathf.Max(1,(wounded.Count+rows-1)/rows);
            CarePage=Mathf.Clamp(CarePage,0,pages-1);
            if (pages>1)
            {
                Code(Pair(CarePage+1,pages),r.xMax-57,y+308,quiet,14,Align.Center);
                if (CarePage>0) StationButton(new Rect(r.xMax-112,y+293,32,30),"<",Action.CarePage,CarePage-1,ice);
                if (CarePage+1<pages) StationButton(new Rect(r.xMax-32,y+293,32,30),">",Action.CarePage,CarePage+1,ice);
            }
            else Text(wounded.Count==1?"1 group":Phrase("{0} groups",wounded.Count),r.xMax-6,y+308,14,quiet,align:Align.Right);
            if (wounded.Count==0) Text("No wounded reported outside the ring",x+5,y+340,15,quiet);
            for (int i=0;i<rows && CarePage*rows+i<wounded.Count;i++)
            {
                var (group,hurt,distance)=wounded[CarePage*rows+i];
                var row=new Rect(x,y+324+i*36,r.width,35);
                if (Hitbox(row,Action.LocateTeam,"Locate group",group.Id)) Paint(row,raised);
                Text(group.Call,x+5,row.center.y,15,paper,Type.Heavy,max:105);
                Text(Phrase("{0} hurt",hurt),x+117,row.center.y,14,amber);
                Text(Phrase("{0} m",Mathf.CeilToInt(distance)),r.xMax-88,row.center.y,14,quiet,align:Align.Right);
                if (Game.CanOrder(group))
                    StationButton(new Rect(r.xMax-80,row.y+2,80,31),"Send here",Action.SendToCare,group.Id,ice,
                        "Move the whole group to this medbay. Incapacitated people still need a carrier.");
                Block(x,row.yMax,r.width,1,steel);
            }
        }
    }
}
