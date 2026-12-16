using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null)
        {
            bool over=Hitbox(r,action,help,id);
            ControlFace(r,over);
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
            int inside=plan?0:Known(post.Host).held;
            int capacity=plan?PostRoster.Capacity:post.Host.Capacity;
            int free=plan?capacity-watch.Seats:Game.PostVacancies(Game.Company,post);
            string seats=free==1 ? "1 seat free" : Phrase("{0} seats free",free);
            StationHeader(r,post?.Name ?? (PlanningWatch?"Outpost plan":"Building outpost"),seats,free==0?amber:ice);
            if (plan)
            {
                StationButton(new Rect(r.x,r.y+40,104,31),"Clear teams",Action.WatchPreset,0,paper);
                if (PlanningWatch)
                    StationButton(new Rect(r.x+108,r.y+40,r.width-108,31),"Find open ground",Action.FindGround,0,ice);
                else
                {
                    Text(WorkLabel(WatchJob),r.xMax-4,r.y+54,14,ice,Type.Heavy,Align.Right,max:r.width-116);
                    Block(r.x+110,r.y+68,(r.width-110)*WatchJob.Progress,3,calm);
                }
            }
            else
            {
                int reserved=capacity-free-inside;
                Text("Teams",r.x+4,r.y+50,16,paper,Type.Heavy);
                Text(Join(Phrase("{0} inside",inside),reserved>0?Phrase(", {0} reserved",reserved):null),
                    r.xMax-4,r.y+50,14,quiet,align:Align.Right);
            }

            var roles=Skirmish.WatchRoles;
            float top=plan?80:64;
            float footer=plan?54:138;
            float pitch=Mathf.Min(60,(r.height-top-footer)/roles.Length);
            for (int i=0;i<roles.Length;i++)
                PostTeamRow(new Rect(r.x,r.y+top+i*pitch,r.width,pitch),roles[i],post,watch);

            float end=r.y+top+roles.Length*pitch;
            if (plan)
            {
                string bill=watch.Slots==0 ? "No teams requested" :
                    Join(Phrase("{0} supplies, ",watch.Cost(Game.Company)),Phrase("{0} people, ",watch.Personnel),
                        watch.Slots==1?"1 slot":Phrase("{0} slots",watch.Slots));
                Text(bill,r.x+4,end+15,15,paper,Type.Heavy,max:r.width-8);
                Text(watch.Slots==0?"Send your own teams when the outpost opens.":"You pay when each team enters the queue.",
                    r.x+4,end+35,14,quiet,max:r.width-8);
                return;
            }
            PostSupplies(new Rect(r.x,end,r.width,footer),post,inside);
        }

        void PostTeamRow(Rect row,Role role,Site post,PostRoster watch)
        {
            var unit=Profile.Roster[(int)role];
            bool plan=post==null;
            bool requested=plan?watch.Has(role):Game.PostRequested(post,role);
            bool locked=!Game.Company.CanRecruit(role);
            var team=plan?null:Game.PostGroup(post,role);
            string cost=Join(Phrase("{0} supplies, ",Game.Company.UnitCost(role)),Phrase("{0} people",unit.Personnel));
            string state=locked?ResearchNode.RequiredFor(role).Name:plan?null:Game.PostStatus(post,role);
            if (!plan && !locked && state!=null)
            {
                int eta=Game.PostEta(post,role);
                if (eta>0) state=Join(state,"  ",Minutes(eta));
                else if (eta==0) state=team.Call;
            }
            string label=locked?(plan?"Locked":"Research"):plan?(requested?"Remove":"Add"):
                requested?(team==null?"Cancel":"Stop"):"Request";
            string help=locked?Join("Requires ",state):requested?
                (plan?"Remove this team from the plan":"Cancel replacements and recall any team sent by this request."):
                Join(cost," and 1 unit slot. Replacements cost the same.");
            float y=row.center.y, height=Mathf.Min(32,row.height-4);
            Text(Game.Company.UnitName(unit),row.x+4,y,15,locked?quiet:paper,Type.Heavy,max:84);
            Text(state??cost,row.x+88,y,14,requested?calm:quiet,max:team==null?132:86);
            if (team!=null)
                StationButton(new Rect(row.xMax-134,y-height/2,46,height),"Find",Action.LocateTeam,team.Id,ice,team.Call);
            StationButton(new Rect(row.xMax-84,y-height/2,84,height),label,Action.PostTeam,(int)role,
                locked?quiet:requested?paper:ice,help);
            Block(row.x,row.yMax-1,row.width,1,steel);
        }

        void PostSupplies(Rect r,Site post,int inside)
        {
            int id=Game.Sites.IndexOf(post);
            Text("Replacements cost full price.",r.x+4,r.y+11,14,quiet,max:r.width-8);
            Text("Supplies",r.x+4,r.y+36,16,paper,Type.Heavy);
            Text(StockReport(post),r.xMax-4,r.y+36,14,quiet,align:Align.Right,max:r.width-80);
            string road=post.Priority==Urgency.Normal?"Normal priority":post.Priority==Urgency.High?"High priority":"Road paused";
            float half=(r.width-4)*.5f;
            StationButton(new Rect(r.x,r.y+49,half,30),road,Action.Route,id,post.Priority==Urgency.Paused?amber:paper,
                Join("Change truck priority from ",post.Parent?.Name??"the supply base",". Runners can still go on foot."));
            var supply=TruckAction(post,null);
            StationButton(new Rect(r.x+half+4,r.y+49,half,30),supply.label,Action.SupplyPost,id,ice,supply.help);
            bool recall=post.Runners.fetching>0;
            float send=recall?r.width-192:half;
            StationButton(new Rect(r.x,r.y+83,send,30),recall?"Send another":"Send runner",
                Action.PostRunners,1,ice,Phrase("One person will bring back up to {0} supplies on foot.",Skirmish.RunnerLoad));
            StationButton(new Rect(r.x+send+4,r.y+83,recall?100:half,30),post.RepeatRunner?"Repeat on":"Repeat off",
                Action.PostRunners,2,post.RepeatRunner?calm:paper,post.RepeatRunner ?
                    "Stop sending runners after the current trips." : "Keep one runner collecting supplies when needed.");
            string idle=inside==0?"Send a team here first.":post.RunnerStores>0?
                Phrase("Runners delivered {0} supplies in total.",post.RunnerStores):post.RepeatRunner?"Ready to collect supplies.":"Each runner makes one trip.";
            Text(RunnerStatus(post)??idle,r.x+4,r.y+126,14,
                post.Runners.problem!=null?amber:post.Runners==default?quiet:calm,max:r.width-8);
            if (recall)
                StationButton(new Rect(r.xMax-84,r.y+83,84,30),"Recall all",Action.PostRunners,0,paper,
                    "Turn off repeat and call back everyone heading out. Returning loads will arrive.");
        }

        string RunnerStatus(Site post)
        {
            var trip=post.Runners;
            if (trip.problem!=null) return trip.problem;
            if (trip.fetching>0 && trip.returning>0)
                return Join(Phrase("{0} heading out, ",trip.fetching),Phrase("{0} returning",trip.returning));
            if (trip.carry>0) return Phrase("Bringing back {0} supplies",trip.carry);
            if (trip.fetching>0) return trip.fetching==1 ? Join("Heading to ",trip.source.Name) :
                Phrase("{0} runners collecting supplies",trip.fetching);
            if (trip.returning>0) return trip.returning==1 ? "Runner returning" : Phrase("{0} runners returning",trip.returning);
            return null;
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
