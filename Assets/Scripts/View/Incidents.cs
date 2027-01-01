using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What changed around a town while the player looked elsewhere. On his return the town's own label lists the worst of it
    // until he has had the time to read it. While he watches nothing is listed. It holds only what the desk was told and
    // the public flags.
    internal sealed class CatchUp
    {
        // Real seconds. After a shorter absence the player still has the place in mind (docs/FORMULAS.md).
        internal const float Away=30;
        // Shorter than this, a town that slides through the picture has not been looked at.
        internal const float Glance=1;
        internal const int Rows=3;

        internal sealed class Front
        {
            internal readonly List<Dispatch> Missed=new();
            internal readonly List<string> Lines=new(Rows);
            // Listed on the label right now, for this many more seconds.
            internal bool Open;
            internal float Left;
            internal float Seen, Looked;
            // Who held the town when it was last watched, who holds it now and since when.
            internal int Before, Holder, Turned;

            internal void Read(float now)
            {
                Open=false;
                Missed.Clear();
                Looked=0;
                Seen=now;
                Before=Holder;
            }
        }

        internal readonly List<Front> Fronts=new();
        // How long the player wants a text to stay.
        readonly System.Func<string,float> reading;
        float looked;

        internal CatchUp(System.Func<string,float> reading) => this.reading=reading;

        internal void Forget() => Fronts.Clear();

        internal Front At(int town) => town<Fronts.Count ? Fronts[town] : null;

        // `field` is false while the map, a menu or the supply flight covers the ground.
        internal void Look(Skirmish game,Vector2 focus,float span,bool field,float now)
        {
            float step=Mathf.Clamp(now-looked,0,.25f);
            looked=now;
            if (Fronts.Count!=game.Towns.Count)
            {
                Fronts.Clear();
                foreach (var town in game.Towns) Fronts.Add(new Front { Seen=now, Before=town.Owner, Holder=town.Owner });
            }
            for (int i=0;i<Fronts.Count;i++)
            {
                var front=Fronts[i];
                var town=game.Towns[i];
                if (town.Owner!=front.Holder) (front.Holder,front.Turned)=(town.Owner,game.Ticks);
                float reach=Town.SearchRadius+span*.5f;
                if (!field || (town.Center-focus).sqrMagnitude>reach*reach)
                {
                    // What he had no time to read waits for the next visit.
                    front.Open=false;
                    front.Looked=0;
                    continue;
                }
                // Only on arrival. What happens after it he sees for himself.
                if (!front.Open && front.Looked==0 && now-front.Seen>=Away) Open(game,i);
                if (front.Open)
                {
                    front.Left-=step;
                    if (front.Left<=0) front.Read(now);
                    continue;
                }
                front.Looked+=step;
                if (front.Looked>=Glance) front.Read(now);
            }
        }

        void Open(Skirmish game,int index)
        {
            var front=Fronts[index];
            var town=game.Towns[index];
            var missed=front.Missed;
            int flag=FieldHud.FlagSerial(index);
            missed.RemoveAll(item => item.Serial==flag || FieldHud.Settled(game,item));
            if (front.Holder!=front.Before)
            {
                var kind=game.Relative(front.Before)==1 ? DeskUpdate.TownLost : game.Relative(front.Holder)==1 ? DeskUpdate.TownTaken : DeskUpdate.Taken;
                string text=kind==DeskUpdate.TownLost ? "Town lost" : kind==DeskUpdate.TownTaken ? "Town taken" :
                    front.Holder==0 ? "Enemy lost the town" : "Enemy took the town";
                missed.Add(new Dispatch(front.Turned,kind,text,false,flag,town.Center,front.Turned));
            }
            if (missed.Count==0) return;
            missed.Sort((a,b) => Rank(b.Kind)!=Rank(a.Kind) ? Rank(b.Kind)-Rank(a.Kind) : b.At!=a.At ? b.At-a.At : b.Serial-a.Serial);
            if (missed.Count>Rows) missed.RemoveRange(Rows,missed.Count-Rows);
            front.Open=true;
            front.Left=0;
            front.Lines.Clear();
            foreach (var item in missed)
            {
                string line=FieldHud.MissedLine(game,item);
                front.Lines.Add(line);
                front.Left+=reading(line);
            }
        }

        // A flag that changed hands weighs the same whoever won it.
        static int Rank(DeskUpdate kind) => CommandPost.Severity(kind is DeskUpdate.TownTaken or DeskUpdate.Taken ? DeskUpdate.TownLost : kind);

        internal void Note(Skirmish game,in Dispatch item)
        {
            // The list reads a lost town off its flag.
            if (item.Kind==DeskUpdate.TownLost || !item.Critical && item.Kind is not (DeskUpdate.Pinned or DeskUpdate.ManDown or DeskUpdate.Killed or DeskUpdate.Incoming or DeskUpdate.EnemyVehicle or DeskUpdate.EnemyAircraft) ||
                item.Position is not { } at) return;
            int nearest=-1;
            float best=CommandPost.FightReach*CommandPost.FightReach;
            for (int i=0;i<Fronts.Count;i++)
            {
                float d=(game.Towns[i].Center-at).sqrMagnitude;
                if (d<best) (best,nearest)=(d,i);
            }
            // With the list open he is there and sees it himself.
            if (nearest<0 || Fronts[nearest].Open) return;
            var missed=Fronts[nearest].Missed;
            // One line for a unit, with its worst news, and one each for enemy armour and aircraft, with the latest.
            for (int i=0;i<missed.Count;i++)
            {
                var old=missed[i];
                bool hull=item.Kind is DeskUpdate.EnemyVehicle or DeskUpdate.EnemyAircraft;
                if (hull ? old.Kind!=item.Kind : old.Kind is DeskUpdate.EnemyVehicle or DeskUpdate.EnemyAircraft || item.Unit<0 || old.Unit!=item.Unit) continue;
                if (Rank(item.Kind)>=Rank(old.Kind)) missed[i]=item;
                return;
            }
            missed.Add(item);
        }

        internal Dispatch? Find(int serial)
        {
            foreach (var front in Fronts)
                if (front.Open) foreach (var item in front.Missed) if (item.Serial==serial) return item;
            return null;
        }

        internal void Visited(int serial,float now)
        {
            foreach (var front in Fronts)
            {
                int i=front.Open ? front.Missed.FindIndex(item => item.Serial==serial) : -1;
                if (i<0) continue;
                front.Missed.RemoveAt(i);
                front.Lines.RemoveAt(i);
                if (front.Missed.Count==0) front.Read(now);
            }
        }
    }

    // News that must not pass unseen. A loss stays marked where it happened until the player has been there, and what our
    // people saw is written over the place it happened. Everything here comes from the desk's log, never from the battle.
    public sealed partial class FieldHud
    {
        internal sealed class Notice
        {
            internal Dispatch Item;
            internal string Label;
            // Reading time left in the alert rail. It runs only while the row is on screen.
            internal float Left;
            internal float Drawn=float.NegativeInfinity, Looked;
        }

        // Written over the field for a moment. Losses wait until their place is in view.
        struct Remark
        {
            internal Dispatch Item;
            internal string Text;
            internal bool Good;
            internal float From;
        }

        internal readonly List<Notice> unread=new();
        readonly List<Remark> remarks=new();
        CatchUp catchUp;
        internal CatchUp CatchUp => catchUp??=new(text => play.Prefs.ReadingSeconds(text));
        internal readonly List<(Vector2 from,Vector2 to,float strength)> LossLines=new();
        int newsRead;
        float lookedAt;
        const float LineSeconds=3, PulseSeconds=.6f;

        // The first fire of a fight: one row, for as long as it takes to read. After that the signs of the units show who
        // is under fire. A fight begins where the desk sounds its alarm for one.
        readonly Dictionary<int,float> firstFireUntil=new();
        CommandPost overheard;

        void Overhear(CommandPost desk)
        {
            if (overheard==desk) return;
            if (overheard!=null) overheard.Reported-=FirstFire;
            if (desk!=null) desk.Reported+=FirstFire;
            overheard=desk;
        }

        void FirstFire(DeskUpdate kind,Vector2 at,int unit)
        {
            if (kind==DeskUpdate.UnderFire && (uint)unit<Units.Count)
                firstFireUntil[unit]=FilmTime.Now+play.Prefs.ReadingSeconds("Under fire",Units[unit].Call)+NewsFade;
        }

        Town FightTown(in Dispatch item)
        {
            if (item.Position is Vector2 at)
                foreach (var town in Game.Towns)
                    if (item.Kind==DeskUpdate.Contested ? town.Center==at : town.BlockAt(at)>=0) return town;
            return null;
        }

        string FightPlace(in Dispatch item)
        {
            if (item.Position is not Vector2 at || !FightNews(item.Kind) && item.Kind!=DeskUpdate.Contested) return null;
            var town=FightTown(item);
            return town==null ? GridName(at) : Dense ? columns[town.Index-Game.Rules.FirstTown] : town.Name;
        }

        string FireReport(Group g)
        {
            string from=null;
            for (int i=0;i<Group.Octants;i++)
                if ((g.FireFrom&(1<<i))!=0)
                    from=from==null ? Group.Compass[i] : Join(from," + ",Group.Compass[i]);
            return from==null ? "Under fire" : Join("Fire from ",from);
        }

        static int WarningRank(in Dispatch item) => item.Kind==DeskUpdate.Incoming ? int.MaxValue :
            item.Kind==DeskUpdate.EnemyAircraft ? CommandPost.Severity(DeskUpdate.SiteOverrun) :
            Mathf.Max(CommandPost.Severity(item.Kind),item.Damage.HasValue ? CommandPost.Severity(DeskUpdate.Hull) : 0);

        void ForgetNews()
        {
            Overhear(null);
            firstFireUntil.Clear();
            unread.Clear();
            remarks.Clear();
            LossLines.Clear();
            CatchUp.Forget();
            newsRead=0;
        }

        internal static bool GoodNews(DeskUpdate kind) => kind is DeskUpdate.EnemyDestroyed or DeskUpdate.EnemyAbandoned or DeskUpdate.EnemyDisabled or DeskUpdate.Impact or DeskUpdate.EnemyDown or DeskUpdate.EnemySurrender;

        // Runs with every picture of the match, whatever panel covers the field.
        internal void ReadNews()
        {
            Overhear(Game.OwnDesk);
            if (!play.Watching)
                CatchUp.Look(Game,play.Rig.SoundFocus,play.Rig.SoundSpan,!ExpandedMap && !play.Modal && !play.InAir,FilmTime.Now);
            var log=Game.OwnDesk.Log;
            int newest=log.Count==0 ? 0 : log[0].Serial;
            for (int i=log.Count-1;i>=0 && newest!=newsRead;i--)
            {
                var item=log[i];
                // The log of a match that was already running holds old news.
                if (item.Serial<=newsRead || newsRead==0 && Game.Ticks-item.At>LineSeconds*Production.TicksPerSecond || item.Position==null) continue;
                CatchUp.Note(Game,item);
                // The central announcement can be waiting behind a town change or an aimed order.
                if (item.Critical) Mark(item,item.Kind switch
                {
                    // A town that fell for want of a second block says why.
                    DeskUpdate.TownLost => item.Text.Contains("second block") ? DisplayFacts(item.Text) : item.Text.Split(" / ")[0],
                    DeskUpdate.Destroyed or DeskUpdate.SquadLost => Join("Lost · ",LossLine(item.Cause)),
                    _ => StyleOf(item.Kind).Label
                });
                bool good=GoodNews(item.Kind);
                string text=good ? Words(item) : item.Critical && item.Cause is { } cause ? HitSummary(cause) : null;
                if (text!=null) remarks.Add(new Remark { Item=item, Text=text, Good=good, From=float.NegativeInfinity });
            }
            newsRead=newest;
            unread.RemoveAll(notice => Settled(Game,notice.Item));
        }

        string LossLine(LossReport? report)
        {
            const string unseen="Nobody saw where from";
            if (report is not { } loss) return unseen;
            if (loss.From is { } from && from!=loss.At)
                return Join(loss.Weapon," from the ",Group.Compass[Group.Octant(from-loss.At)]);
            return loss.Face==null ? loss.Weapon : Join(loss.Weapon," · ",unseen);
        }

        string HitSummary(in LossReport cause) => cause.Face==null ? cause.Weapon : Join(cause.Weapon," · ",cause.Face);

        // Serials below zero are the HUD's own, like those of its live conditions.
        internal static int FlagSerial(int town) => -town*16-16;

        // Our own unit has said the rest of the line with its name.
        string Words(in Dispatch item)
        {
            int split=item.Unit>=0 ? item.Text.IndexOf(" / ",System.StringComparison.Ordinal) : -1;
            return DisplayFacts(split<0 ? item.Text : item.Text[(split+3)..]);
        }

        void Mark(Dispatch item,string label)
        {
            unread.RemoveAll(old => item.Unit>=0 ? old.Item.Unit==item.Unit : old.Item.Unit<0 && old.Item.Position==item.Position);
            unread.Add(new Notice { Item=item, Label=label, Left=play.Prefs.ReadingSeconds(label,ReportSource(item)?.Call)+NewsFade });
        }

        // Put right since, so there is nothing left to see.
        internal static bool Settled(Skirmish game,in Dispatch item)
        {
            switch (item.Kind)
            {
                case DeskUpdate.Disabled:
                    var unit=game.OwnDesk.Units[item.Unit];
                    return !unit.Disabled && unit.LostAt<0;
                case DeskUpdate.Pinned:
                    return !game.OwnDesk.Units[item.Unit].PinnedDown;
                case DeskUpdate.TownLost:
                    foreach (var town in game.Towns) if (town.Center==item.Position) return game.Relative(town.Owner)==1;
                    return false;
                case DeskUpdate.SiteLost:
                    foreach (var site in game.Sites) if (site.Position==item.Position && !site.Lost) return true;
                    return false;
                default: return false;
            }
        }

        internal Notice Unread(int serial)
        {
            foreach (var notice in unread) if (notice.Item.Serial==serial) return notice;
            return null;
        }

        // A report about something that already has its own mark.
        bool Covered(in Dispatch item)
        {
            foreach (var notice in unread)
                if (notice.Item.Serial==item.Serial || item.Damage.HasValue && notice.Item.Unit==item.Unit ||
                    notice.Item.Kind==DeskUpdate.TownLost && notice.Item.Position==item.Position) return true;
            return false;
        }

        internal void Acknowledge(int serial)
        {
            unread.RemoveAll(notice => notice.Item.Serial==serial);
            CatchUp.Visited(serial,FilmTime.Now);
        }

        // The report the headline is telling just now, which the rail leaves to it.
        int Headline => !play.Aiming && moments.Count>0 ? moments[0].Report.Serial : 0;

        void UnreadWarnings()
        {
            // Keep the jump destination, but spend the row's reading time only after its headline.
            int headline=Headline;
            foreach (var notice in unread)
            {
                bool show=notice.Left>0 && notice.Item.Serial!=headline;
                warnings.Add((notice.Item,ReportSource(notice.Item),show ? StyleOf(notice.Item.Kind).Sign : null,notice.Label));
            }
        }

        float RowLeft(Notice notice)
        {
            float now=FilmTime.Now;
            notice.Left-=Mathf.Clamp(now-notice.Drawn,0,.25f);
            notice.Drawn=now;
            return now+notice.Left;
        }

        static bool FightNews(DeskUpdate kind) =>
            kind is DeskUpdate.UnderFire or DeskUpdate.ManDown or DeskUpdate.Killed or DeskUpdate.Hull or
                DeskUpdate.Incoming or DeskUpdate.Pinned or DeskUpdate.EnemyInfantry or DeskUpdate.EnemyVehicle or
                DeskUpdate.EnemyAirDefence or DeskUpdate.EnemyAircraft;

        internal static string MissedLine(Skirmish game,in Dispatch item)
        {
            if (item.Kind is DeskUpdate.TownLost or DeskUpdate.TownTaken or DeskUpdate.Taken) return item.Text;
            string facts=item.Cause is { } cause ? item.Text[..^(cause.Text.Length+3)] : item.Text;
            string news=item.Kind switch
            {
                DeskUpdate.Incoming=>"Shelled",
                DeskUpdate.Pinned or DeskUpdate.ManDown or DeskUpdate.Killed=>facts[(facts.LastIndexOf('/')+1)..].TrimStart(),
                _=>StyleOf(item.Kind).Label
            };
            var units=game.OwnDesk.Units;
            return item.Kind is not (DeskUpdate.EnemyVehicle or DeskUpdate.EnemyAircraft) && (uint)item.Unit<units.Count ? units[item.Unit].Call+" · "+news : news;
        }

        float MissedStep => ReportStep+6;
        CatchUp.Front MissedAt(int town) => !play.Watching && CatchUp.At(town) is { Open:true } front ? front : null;

        float MissedWidth(CatchUp.Front front)
        {
            float width=0;
            for (int i=0;i<front.Lines.Count;i++)
                width=Mathf.Max(width,Length(front.Lines[i],Letters.Small)+Gap+Length(ReportAge(front.Missed[i],compact:true),Letters.Small));
            return width+37;
        }

        // The foot of the town's own label. Each line goes to the place it tells of.
        void PaintMissed(Rect r,CatchUp.Front front)
        {
            float step=MissedStep, top=r.yMax-front.Lines.Count*step, prior=opacity;
            Block(r.x,top,r.width,1,white);
            for (int i=0;i<front.Lines.Count;i++)
            {
                var item=front.Missed[i];
                var row=new Rect(r.x,top+i*step,r.width,step);
                bool hot=LabelHit(row,play.CanVisit ? Action.VisitReport : Action.Block,item.Serial);
                if (hot)
                {
                    front.Left=Mathf.Max(front.Left,CatchUp.Glance);
                    hint=Join("While you were away · ",ReportText(item),Join(" · ",ReportAge(item),play.CanVisit ? " · Go to report" : null));
                    Paint(row,fieldHover);
                }
                opacity=prior*Mathf.Clamp01(front.Left/NewsFade);
                var tint=hot ? white : item.Kind==DeskUpdate.TownTaken ? friendlyMark : white;
                Sign(item.Kind switch
                {
                    DeskUpdate.Pinned=>"bearing", DeskUpdate.ManDown=>"wounded", DeskUpdate.TownTaken or DeskUpdate.Taken=>"town",
                    var kind=>StyleOf(kind).Sign
                },new Vector2(r.x+15,row.center.y),Signs.Small,tint);
                Text(front.Lines[i],r.x+29,row.center.y,Letters.Small,tint);
                Text(ReportAge(item,compact:true),r.xMax-8,row.center.y,Letters.Small,muted,align:Align.Right);
                opacity=prior;
            }
        }

        // One fight takes one row, headed by its worst news. The other units keep their place on the way through the alerts.
        void GatherFights()
        {
            for (int i=0;i<warnings.Count;i++)
            {
                int fight=FightOf(i);
                if (fight<0) continue;
                int head=i;
                for (int j=i+1;j<warnings.Count;j++)
                {
                    if (FightOf(j)!=fight) continue;
                    int hidden=j;
                    if (WarningRank(warnings[j].item)>WarningRank(warnings[head].item)) (head,hidden)=(j,head);
                    var row=warnings[hidden];
                    warnings[hidden]=(row.item,row.group,null,row.label);
                }
            }

            // A town and a casualty there share a line. Keep both destinations in the visit order.
            for (int i=0;i<warnings.Count;i++)
            {
                var report=warnings[i];
                if (report.item.Kind!=DeskUpdate.Contested || report.sign==null || FightTown(report.item) is not Town town) continue;
                if (!town.Contested) report.label="Was contested";
                else for (int j=0;j<warnings.Count;j++)
                {
                    var fight=warnings[j];
                    if (fight.sign==null || !FightNews(fight.item.Kind) || FightTown(fight.item)!=town) continue;
                    fight.label=Join(fight.label," · ",report.label);
                    warnings[j]=fight;
                    report.sign=null;
                    break;
                }
                warnings[i]=report;
            }

            int FightOf(int i)
            {
                var (item,_,sign,_)=warnings[i];
                return sign!=null && FightNews(item.Kind) && item.Position is { } at ? Game.OwnDesk.FightAt(at) : -1;
            }
        }

        // ---- on the field ----

        void HudIncidents()
        {
            float now=FilmTime.Now, step=Mathf.Clamp(now-lookedAt,0,.25f);
            lookedAt=now;
            Notice seen=null;
            foreach (var notice in unread)
            {
                var at=notice.Item.Position.Value;
                if (!Project(at.World(Game.Map.Elevation(at)+1),out var ground)) continue;
                var middle=FieldArea;
                if (new Rect(middle.x+middle.width*.25f,middle.y+middle.height*.25f,middle.width*.5f,middle.height*.5f).Contains(ground)) notice.Looked+=step;
                // He has the place in the middle of the picture and has had the time to read it.
                if (notice.Looked>=play.Prefs.ReadingSeconds(notice.Label)) seen=notice;
                var p=ground+Vector2.down*32;
                if (notice.Item.Unit>=0)
                {
                    // A lost unit's place shows the loss first, then one sign: its own, its crew's or this one, clear of the hull.
                    if (JustLost(notice.Item.Unit) || PlaceTaken(ground) || HullMarked(at)) continue;
                    if (tracks[notice.Item.Unit].Hull is { width:>0 } hull) (p,ground)=(new(hull.center.x,hull.y-24),new(hull.center.x,hull.y));
                }
                var badge=new Rect(p.x-14,p.y-14,28,28);
                if (!Clear(badge,true)) continue;
                reserved.Add(badge);
                Stroke(ground,p,1.5f,Fade(white,.8f));
                UnreadBadge(p,notice,28);
                if (play.Mode==Tool.Select && Hitbox(badge,play.CanVisit ? Action.VisitReport : Action.Block,null,notice.Item.Serial)) hint=IncidentHint(notice);
            }
            if (seen!=null) unread.Remove(seen);
            Remarks(now);
            Pulse(false);
        }

        void HudIncidentsOnMap()
        {
            float size=Cell(Signs.Small)*1.4f;
            incidentMarks.Clear();
            foreach (var notice in unread)
            {
                var p=MapPoint(notice.Item.Position.Value);
                if (!chart.Contains(p)) continue;
                var badge=IncidentPlace(p,size);
                incidentMarks.Add(badge);
                UnreadBadge(badge.center,notice,size);
                if (Hitbox(badge,play.CanVisit ? Action.VisitReport : Action.Block,null,notice.Item.Serial)) hint=IncidentHint(notice);
            }
            Pulse(true);
        }

        // Beside what already stands there, names too. Where a crowd leaves no room it may lie on a unit, but never on a town's letter or another mark.
        readonly List<Rect> incidentMarks=new();
        Rect IncidentPlace(Vector2 p,float size)
        {
            Rect place=default;
            for (int pass=0;pass<2;pass++)
            {
                int first=reserved.Count;
                // On the large map the names and the units still hold their places.
                insetStart=pass==0 && ExpandedMap ? 0 : first;
                reserved.AddRange(incidentMarks);
                for (int i=0;i<Game.Towns.Count;i++) reserved.Add(Grow(TownSpot(MapPoint(Game.Towns[i].Center)),3));
                if (pass==0 && !ExpandedMap) foreach (var (badge,_) in cornerTargets) reserved.Add(badge);
                place=FitMapGrid(p,size,size,ChartInterior,pass==0 ? 2*size : float.PositiveInfinity);
                bool free=Clear(place);
                reserved.RemoveRange(first,reserved.Count-first);
                insetStart=-1;
                if (free) break;
            }
            return place;
        }

        void UnreadBadge(Vector2 p,Notice notice,float size)
        {
            Dot(p,size,ink);
            Dot(p,size,white,true);
            Sign(StyleOf(notice.Item.Kind).Sign,p,Signs.Small,white);
        }

        string IncidentHint(Notice notice) => Join(ReportText(notice.Item)," · ",ReportAge(notice.Item),play.CanVisit ? " · Go to report" : null);

        void Remarks(float now)
        {
            LossLines.Clear();
            for (int i=0;i<remarks.Count;i++)
            {
                var remark=remarks[i];
                var at=remark.Item.Position.Value;
                bool shown=Project(at.World(Game.Map.Elevation(at)+1),out var p);
                if (float.IsNegativeInfinity(remark.From))
                {
                    if (!remark.Good && (!shown || JustLost(remark.Item.Unit))) continue;
                    remark.From=now;
                    remarks[i]=remark;
                }
                float life=remark.Good ? play.Prefs.ReadingSeconds(remark.Text) : LineSeconds, age=now-remark.From;
                if (age>=life) { remarks.RemoveAt(i--); continue; }
                float strength=Mathf.Clamp01(Mathf.Min(age/NewsFade,(life-age)/NewsFade));
                if (!remark.Good && remark.Item.Cause is { From:{ } shooter } cause) LossLines.Add((cause.At,shooter,strength));
                if (!shown) continue;
                // Several can come from one street. Each finds the next free line above the last.
                p.y+=26;
                var box=TagBox(remark.Text,p,Letters.Body,FieldArea);
                for (int row=0;row<4 && !Clear(box);row++) { p.y+=box.height+2; box.y+=box.height+2; }
                if (!Clear(box,true)) continue;
                reserved.Add(box);
                opacity=strength;
                Tag(remark.Text,p,remark.Good ? friendlyMark : white,Letters.Body);
                opacity=1;
            }
        }

        // One ring from the unit's counter and from its place on the map, on the first frame of the tone.
        void Pulse(bool map)
        {
            if (play.Sounds?.Sounded is not { } cue) return;
            float t=play.Sounds.SinceSignal/PulseSeconds;
            if (t<0 || t>=1) return;
            Vector2 p;
            if (map) { p=MapPoint(cue.at); if (!chart.Contains(p)) return; }
            else if ((uint)cue.unit<(uint)tracks.Length && tracks[cue.unit].Shown && tracks[cue.unit].Rect.width>0) p=tracks[cue.unit].Rect.center;
            else if (!Project(cue.at.World(Game.Map.Elevation(cue.at)+1),out p)) return;
            float size=Mathf.Lerp(map ? 8 : 30,map ? 30 : 84,1-(1-t)*(1-t));
            Dot(p,size,Fade(CommandPost.Severity(cue.kind)>0 ? white : friendlyMark,1-t),true);
        }
    }
}

namespace Siltline
{
    // What only the player's eye runs by, fades and reading times: real time in play, the film's own clock while pictures are taken.
    static class FilmTime
    {
        static int frame;
        static double now, real;

        internal static double Double
        {
            get
            {
                int f=UnityEngine.Time.frameCount;
                if (f!=frame)
                {
                    int rate=UnityEngine.Time.captureFramerate;
                    now+=rate>0 ? (f-frame)/(double)rate : UnityEngine.Time.unscaledTimeAsDouble-real;
                    (frame,real)=(f,UnityEngine.Time.unscaledTimeAsDouble);
                }
                return now;
            }
        }

        internal static float Now => (float)Double;
        internal static float Step => UnityEngine.Time.captureFramerate>0 ? 1f/UnityEngine.Time.captureFramerate : UnityEngine.Time.unscaledDeltaTime;
    }
}
