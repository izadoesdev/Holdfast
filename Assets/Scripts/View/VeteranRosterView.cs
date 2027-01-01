using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        VeteranRoster veterans;
        internal VeteranRoster Veterans => veterans?.BelongsTo(Film?.Record ?? Game)==true ? veterans : null;
    }

    public sealed partial class FieldHud
    {
        // The survivors and the dead of earlier battles. Today's dead stand before them, each with a way to the moment.
        readonly List<(string name,string state,string story,bool fell)> roll=new();
        readonly List<(string story,string help)> fallenRows=new();
        readonly List<(BattleEvent entry,string name,string deed,bool fell)> deeds=new();
        // The deeds of the page first, then the fallen.
        internal BattleEvent? DeedAt(int i) => (uint)i<deeds.Count ? deeds[i].entry :
            (uint)(i-deeds.Count)<fallenRows.Count ? report.Fallen[i-deeds.Count].entry : null;

        void MusterRoll()
        {
            PickDeeds();
            roll.Clear();
            fallenRows.Clear();
            var roster=play.Veterans;
            var seen=new HashSet<VeteranRoster.Veteran>();
            var dead=new HashSet<int>();
            foreach (var (e,cause) in report.Fallen)
            {
                var man=e.Victim;
                var v=roster?.At(man.Key) ?? roster?.At(man.Key,e.Seat);
                if (v!=null) seen.Add(v);
                dead.Add(man.Key);
                string story=Join(v!=null ? $"{Profile.Grades[v.Rank].name} {v.Name}" : man.Name," · ",
                    Join(man.Call," · ",Join(cause ?? "Cause unknown"," · ",BattleFilm.PlaceName(Game,e.At))));
                fallenRows.Add((story,v is { Battles:>0 } ? Join(story," · ",v.Bio) : story));
            }
            if (roster?.Summary==null)
            {
                // LAN and older recordings have only the battle record.
                foreach (var team in Game.Teams(Game.Viewer))
                    if (team.Stats.Human)
                        foreach (var p in team.People)
                        {
                            if (dead.Contains(p.Key)) continue;
                            bool fell=p.Health==Condition.Dead;
                            roll.Add((p.Name,fell?"Fell":team.Surrendered?"Missing":"Back",team.Call,fell));
                        }
                return;
            }
            void Add(VeteranRoster.Veteran v,string state)
            {
                if (!seen.Add(v)) return;
                roll.Add(($"{Profile.Grades[v.Rank].name} {v.Name}",$"{state} · {v.Battles} {(v.Battles==1?"battle":"battles")}",v.Bio,state=="Fell"));
            }
            var served=roster.Served;
            if (served.Ready.Count>0) Add(served.Ready[0],"Back");
            if (served.Memorial.Count>0) Add(served.Memorial[0],"Fell");
            if (served.Missing.Count>0) Add(served.Missing[0],"Missing");
            foreach (var v in served.Ready) Add(v,"Back");
            foreach (var v in served.Memorial) Add(v,"Fell");
            foreach (var v in served.Missing) Add(v,"Missing");
            foreach (var v in roster.FileRoll.Ready) Add(v,"Reserve");
            foreach (var v in roster.FileRoll.Memorial) Add(v,"Fell");
            foreach (var v in roster.FileRoll.Missing) Add(v,"Missing");
        }

        // A crew shares a hull's service key. Only a deed with an individual actor gets a face.
        void PickDeeds()
        {
            deeds.Clear();
            var log=Game.BattleEvents;
            var eligible=log.Where(e=>e.Actor.Side==Game.Viewer && BattleReport.Deed(Game,e) &&
                Profile.Roster[(int)e.Actor.Role.Value].Human).ToArray();
            var turn=report.Turned;
            bool Nearby(BattleEvent e) => turn is { } t && Mathf.Abs(e.Tick-t.tick)<=60*Production.TicksPerSecond &&
                (e.At-t.at).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius;
            bool Add(BattleEvent e)
            {
                var actor=e.Actor;
                if (deeds.Any(d=>d.entry.Actor.Key==actor.Key)) return false;
                string name=play.Veterans?.At(actor.Key) is { } v ? $"{Profile.Grades[v.Rank].name} {v.Name}" : actor.Name;
                string deed=e.Kind switch
                {
                    BattleOutcome.Saved=>"Saved "+e.Victim.Name,
                    BattleOutcome.VehicleDestroyed=>"Destroyed "+e.Victim.Model,
                    _=>"Killed "+e.Victim.Name
                };
                deeds.Add((e,name,deed,log.Any(a=>a.Kind==BattleOutcome.Killed && a.Victim.Key==actor.Key && a.Victim.Side==actor.Side)));
                return true;
            }

            foreach (var e in eligible.OrderByDescending(Nearby).ThenByDescending(e=>e.Kind))
            {
                if (!Add(e)) continue;
                if (e.Kind==BattleOutcome.Saved && deeds.Count<3)
                    foreach (var later in eligible)
                        if (later.Tick>e.Tick && later.Actor.Side==e.Victim.Side && later.Actor.Key==e.Victim.Key && Add(later)) break;
                if (deeds.Count==3) break;
            }
            deeds.Sort((a,b)=>a.entry.Tick.CompareTo(b.entry.Tick));
        }

        void Deeds(Rect row,bool small,float u)
        {
            float width=row.width/(small ? 2 : 3),dy=(small ? 18 : 23)*u,size=(small ? 56 : 88)*u;
            for (int i=0;i<Mathf.Min(deeds.Count,small ? 2 : 3);i++)
            {
                var (e,name,deed,fell)=deeds[i];
                var tile=new Rect(row.x+width*i,row.y,width,row.height);
                bool hot=MenuHit(tile,Action.FilmClip,~i,Join(name," · ",deed));
                if (hot) Paint(tile,fieldHover);
                float y=tile.center.y,x=tile.x+size+Gap,room=tile.xMax-x-Gap;
                SoldierPicture(new Rect(tile.x,y-size/2,size,size),e.Actor.Equipment,(play.Film?.Record ?? Game).BattleEvents.Face(e.Actor.Key),e.Actor.Role,e.Actor.Slot,true);
                Sign("play",new Vector2(x+Cell(Signs.Small)/2,y-dy),Signs.Small,paper);
                Text(Join(Moment(e.Tick),fell ? "  ·  FALLEN" : ""),x+Cell(Signs.Small)+Gap,y-dy,Letters.Small,plain,Type.Heavy);
                Text(name,x,y,small ? Letters.Body : Letters.Head,white,Type.Heavy,max:room);
                Text(deed,x,y+dy,Letters.Body,plain,max:room);
            }
        }

        void FullRoll()
        {
            float pitch=ControlHeight*unit;
            int lines=Mathf.Clamp((int)((h-2*Edge-2*DeskPad)/pitch)-2,1,12);
            int fallen=fallenRows.Count,count=fallen+roll.Count;
            int start=Mathf.Min(ReportPage-1,(count-1)/lines)*lines;
            var panel=new Rect(Edge,Edge,Mathf.Min(w-2*Edge,960*unit),(lines+2)*pitch+2*DeskPad);
            Plate(panel,desk,rim);
            var line=new Rect(panel.x+DeskPad,panel.y+DeskPad,panel.width-2*DeskPad,pitch);
            Text("Full roll",line.x,line.center.y,Letters.Head,white,Type.Heavy);
            Text(play.Veterans?.Summary ?? "This battle",line.xMax,line.center.y,Letters.Body,paper,align:Align.Right);
            float status=Points(184,152);
            for (int i=start;i<Mathf.Min(count,start+lines);i++)
            {
                line.y+=pitch;
                Block(line.x,line.y,line.width,Hairline,fieldRule);
                if (i<fallen)
                {
                    var (story,help)=fallenRows[i];
                    var e=report.Fallen[i].entry;
                    var man=e.Victim;
                    if (MenuHit(line,Action.FilmClip,~(deeds.Count+i),help)) Paint(line,fieldHover);
                    SoldierPicture(new Rect(line.x,line.y+1,pitch-2,pitch-2),man.Equipment,man.Key,man.Role,man.Slot,true);
                    Text(story,line.x+pitch+Gap,line.center.y,Letters.Body,white,max:line.width-pitch-status-2*Gap);
                    Text(Join("Fell ",Moment(e.Tick)),line.xMax,line.center.y,Letters.Body,paper,align:Align.Right,max:status);
                    continue;
                }
                var entry=roll[i-fallen];
                Text(entry.story,line.x,line.center.y,Letters.Body,white,max:line.width-status-Gap);
                Text(entry.state,line.xMax,line.center.y,Letters.Body,entry.fell?muted:paper,align:Align.Right,max:status);
                Hitbox(line,Action.Block,entry.story);
            }
            line.y=panel.yMax-DeskPad-pitch;
            line.width=(line.width-2*Gap)/3;
            Button(line,"Previous",start==0?Action.Block:Action.ReportPage,id:ReportPage-1);
            line.x+=line.width+Gap;
            Button(line,"Back to report",Action.ReportPage,true);
            line.x+=line.width+Gap;
            Button(line,"Next",start+lines>=count?Action.Block:Action.ReportPage,id:ReportPage+1);
        }

        void VeteranHint(Group group)
        {
            if (play.Veterans is not VeteranRoster roster || !group.HasReports) return;
            for (int i=0;i<(group.Stats.Human ? group.Reports.Length : group.CrewSize);i++)
            {
                var veteran=group.Stats.Human ? roster.Biography(group.Reports[i].Key) : roster.Biography(group.Reports[0].Key,i);
                if (veteran==null) continue;
                hint=Join(hint," · ",veteran);
                return;
            }
        }
    }
}
