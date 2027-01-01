using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Siltline
{
    // The player's "Radio chatter" choice.
    public enum Chatter : byte { Full, Reduced, Urgent }

    // The company net, heard. Every report that reaches the command post is
    // news until somebody has told it. Teams in one fight share their news, so
    // what one has said the next leaves out, and what turns untrue or stale is
    // never said: the map and the alerts already show it.
    //
    // The net is kept free. The worst news goes first and cuts in on small
    // talk, routine waits for a quiet moment, and no wording comes back within
    // two minutes. Only the answer to the player's own order comes at once and
    // every time, in other words than the answer before it. The field's alert signals share the headset: a signal comes
    // first and the call about the same thing follows its tail. The command
    // post asks back when that tells the player something: where the fire
    // comes from, whether they can move, how bad the wound is. The caption is
    // what was said, in English.
    public sealed class SquadVoices
    {
        // Player's "Radio voices" level, 0 to 1.
        public static float Volume=1;
        public static Chatter Chatter=Chatter.Full;

        // Seconds, except the last two. Teams this many metres apart are in one
        // fight, and nobody calls for shells on an enemy nearer than Danger.
        const float Never=-1000, Window=(float)CommandPost.FightQuiet/Production.TicksPerSecond, RepeatAfter=120, NameAfter=10, NameAgainUnderFire=25, TakenFor=20, Neighbours=CommandPost.FightReach, Danger=80;
        // A line whose recording isn't there by then is left out. The net has moved on, and the next one must not wait for it.
        const float Late=2;
        const int RangeStep=50;

        // What one team has to say, and what it last said.
        sealed class Team
        {
            public readonly List<News> News=new();
            public float SpokeAt=Never, NamedAt=Never, DirectionAt=Never;
            public Say Said;
            public string Voice;
            public float UnheardSince=Never;
            // When a squad was last reported riding in this unit.
            public float CarriedAt=Never;
            public int Direction=-1, OrderedAt=-1;
            // The enemy vehicle this crew called last, and when.
            public (int? key,float at) Called=(null,Never);
            // Its latest order was a trip of its own: a supply run, a call for help, the way back.
            public bool ByItself;
        }

        internal sealed class News
        {
            public RadioCall Call;
            public int Caller;
            // Nobody has the key in his hand the moment something happens.
            public float From, Until;
            public Say Say => Call.Say;
            // Shots at a place nobody has spoken of just now.
            public bool Opens;
            // A passing round is a single event. Sustained fire ends when the squad reports quiet.
            public bool LiveFire => Say==Say.TakingFire && !Sharp(Call);
            public int Priority => Opens ? 4 : Sharp(Call) ? 5 : SquadVoices.Priority(Call.Say);
            public int? WoundedSpeaker;
            // The unit's answer to an order from the player's own hand.
            public bool Prompt;
            // Whoever is out of a lost vehicle calls for his mate, who isn't in his own report.
            public bool SamePatient(Group g) => g.LostAt<0 && (g.Wounded>0 || g.Stats==Profile.Crewman) && WoundedCaller(g)==WoundedSpeaker;
        }

        sealed class Fight
        {
            public Vector2 At;
            public float HeardAt=Never, AnsweredAt=Never, WorstAt=Never;
            public int Lost;
            public readonly List<(Say say,int unit,int direction,float at)> Told=new();
        }

        // One key press: who speaks, his recordings in order, and what they tell.
        internal sealed class Turn
        {
            internal int Unit=-1, Priority, Caller=-1;
            internal string Speaker, Heading, Caption, Man, Mood, TownNews;
            internal readonly List<VoiceBank.Take> Takes=new();
            internal readonly List<string> Wordings=new();
            internal readonly List<int> Serials=new();
            internal float Seconds;
            internal bool Reply, Introduced, Untidy, We, Question;
            // The slots are filled from the report, the team spoken to or about,
            // and a place.
            internal RadioCall Call;
            internal int Named=-1;
            internal Vector2? Place;
            internal readonly StringBuilder Words=new();
            internal readonly List<ResourceRequest> Loading=new();
            // The report it tells, and when it is too late to begin.
            internal News News;
            internal float Until;
        }

        readonly Skirmish game;
        readonly BattleBus bus;
        readonly VoiceBank bank;
        readonly Faction army;
        readonly List<RadioCall> pending=new();
        readonly Dictionary<int,Team> teams=new();
        // Whom each man last spoke for, and when he had finished.
        readonly Dictionary<string,(int unit,float at)> spokeFor=new();
        readonly List<Fight> fights=new();
        readonly Dictionary<string,float> said=new();
        readonly List<(float from,float to,int unit,int? target,Vector2 place)> air=new();
        // Orders that already had one answer or arrival, by the tick they were given.
        readonly HashSet<(int at,Say say)> answered=new();
        readonly HashSet<int> arrived=new();
        // What follows the words now on the air, and the pause before each.
        readonly Queue<(float before,System.Func<Turn> say)> plan=new();
        readonly List<(string key,Vector2 at,float from,int unit,bool armour)> bulletins=new();
        // What a signal has just announced: a team and its news, or a place.
        (int unit,Say about,Vector2 at,float until) announced=(-1,default,default,Never);
        readonly int[] owners;
        readonly bool[] contested;
        // On the air, about to be, and the last that was: the HUD may still show its words.
        Turn turn, waiting, latest;
        RadioSet.Station station, leaving;
        float clock, lineEnd=Never, freeAt, answerAt, leaveAt, armourAt=Never, askedAgainAt=Never, routineAt=Never;
        int heardTo;
        Turn left;
        // Until when an order that goes out is the player's, and how the last answer was worded.
        float orderedUntil=Never;
        string answer;
        // Whether a signal of the field waited for the headset in the last frame, and whether the battle is over.
        bool pausedLastFrame, signalWaits, closed;

        // What is being said now, for the HUD: who, and the words.
        internal FieldBanter Nearby;
        public string Speaker => Shown?.Speaker ?? Nearby?.Speaker;
        public string Heading => Shown?.Heading ?? Nearby?.Heading;
        public string Caption => Shown?.Caption ?? Nearby?.Caption;
        internal string CutCaption { get; private set; }
        public bool Urgent => Shown is { Priority:>=3 };
        Turn Shown => Film ?? turn;
        // A film with a sound track of its own brings its own lines.
        internal Turn Film;
        internal int Spoken { get; private set; }
        internal int Dropped { get; private set; }
        internal bool Ready => bank.Ready;
        internal bool Quiet => Shown==null && waiting==null && plan.Count==0 && pending.Count==0 &&
            !signalWaits && (bus ? !bus.Net.Open : clock>=lineEnd+(station?.SquelchTail ?? 0));
        // A group has already keyed a report even while the speaker is taking a breath.
        internal bool NewsWaiting()
        {
            if (bulletins.Count>0) return true;
            foreach (var team in teams.Values) if (team.News.Count>0) return true;
            return false;
        }
        // The next line is still being read from disk. A film stops its clock for it.
        internal bool Preparing => waiting!=null && !Loaded(waiting);
        // Every key press as it goes out.
        internal System.Action<Turn> Aired;

        public SquadVoices(Skirmish game,Transform parent)
            : this(game,parent.GetComponentInChildren<BattleBus>(),VoiceBank.Load(game.Of(game.Viewer).Faction)) { }

        // The net and its captions also run without a sound device.
        internal SquadVoices(Skirmish game,BattleBus bus,VoiceBank bank)
        {
            this.game=game;
            this.bus=bus;
            this.bank=bank;
            army=game.Of(game.Viewer).Faction;
            heardTo=game.Ticks;
            owners=new int[game.Towns.Count];
            contested=new bool[owners.Length];
            for (int i=0;i<owners.Length;i++) (owners[i],contested[i])=(game.Towns[i].Owner,game.Towns[i].Contested);
            if (bus) bus.Tune(army);
            game.OwnDesk.Net.Sent+=pending.Add;
        }

        public void Update(bool paused) => Update(paused,Time.deltaTime);

        internal void Update(bool paused,float elapsed)
        {
            // A paused game holds the sentence and the age of every report.
            if (!paused && !pausedLastFrame) clock+=elapsed;
            pausedLastFrame=paused;
            if (bus) bus.NetGain=Volume;
            // A local menu can leave a LAN match running. Its reports are old
            // by the time the menu closes.
            bool skipped=paused && heardTo!=game.Ticks;
            heardTo=game.Ticks;
            if (skipped) { Skip(); return; }
            if (paused) return;
            foreach (var g in game.OwnDesk.Units)
                if (g.Riding is { } hull) Of(hull.Id).CarriedAt=clock;
            if (game.Winner!=0) { if (!closed) Close(); }
            else
            {
                foreach (var call in pending) Take(call);
                pending.Clear();
                Towns();
                Forget();
            }
            if (leaving!=null && (clock>=leaveAt || !CanSpeak(left))) { leaving.Release(); leaving=null; }
            if (turn!=null && clock>=lineEnd) End();
            else if (turn!=null && (!CanSpeak(turn) || turn.Call.Say==Say.Silent && Obsolete(turn.Call)))
            {
                // A higher-priority call already loading owns its own replies.
                if (waiting==null) plan.Clear();
                answerAt=0;
                ReleaseKey();
            }
            // A shell can land or a casualty report can arrive while a recording loads.
            if (waiting!=null && (clock>waiting.Until || !CanSpeak(waiting) || Obsolete(waiting.Call) ||
                waiting.Call.ContactKey is int target && game.OwnDesk.Lost(target) ||
                waiting.News is { } told && !Stands(told) || waiting.We && !CanSayWe(waiting)))
            {
                waiting=null;
                plan.Clear();
                ++Dropped;
            }
            if (waiting==null) Next();
            else if (Loaded(waiting)) Air(waiting);
            signalWaits=false;
            if (bus) bus.Net.Expecting=clock>=answerAt && (waiting is { Reply:true } || plan.Count>0 && plan.Peek().before<1.6f);
        }

        void Skip()
        {
            foreach (var call in pending)
                if (call.Say==Say.Order) Of(call.Unit).OrderedAt=call.At;
            Dropped+=pending.Count;
            pending.Clear();
            foreach (var team in teams.Values) { Dropped+=team.News.Count; team.News.Clear(); }
            bulletins.Clear();
            Hush();
        }

        // The battle is decided and nobody has anything left to report. The field keeps a second to itself, then
        // headquarters has the last word, in whatever tone it still finds.
        void Close()
        {
            closed=true;
            Skip();
            lineEnd=clock;
            plan.Enqueue((1.2f,() => Command(game.Relative(game.Winner)==1 ? "BattleWon" : "BattleLost",-1,default,mood:"over")));
        }

        // Every key up now, and nobody answers what was cut short.
        void Hush()
        {
            plan.Clear();
            answerAt=0;
            waiting=null;
            if (bus) bus.Net.Expecting=false;
            leaving?.Release();
            leaving=null;
            if (turn!=null) ReleaseKey();
        }

        // A cut-off call has stopped speaking and may never have named the target.
        void CutShort()
        {
            air[^1]=(air[^1].from,clock,turn.Unit,null,default);
            if (turn.Unit>=0) Of(turn.Unit).SpokeAt=clock;
        }

        void ReleaseKey()
        {
            CutCaption=turn.Caption;
            station.Release();
            CutShort();
            End();
            freeAt=clock;
        }

        // ---- news ----

        internal static int Priority(Say say) => say switch
        {
            Say.Incoming => 6,
            Say.Swarmed or Say.Surrounded or Say.Losses or Say.Gone or Say.Silent or Say.Duel or Say.Hit or Say.Burning => 5,
            Say.Overhead or Say.Pinned or Say.Flanked or Say.ManDown or Say.Wounded or Say.FallBack => 4,
            Say.Contact or Say.TakingFire or Say.Killed or Say.AmmoOut => 3,
            Say.Order or Say.Ack or Say.Unable or Say.Back => 2,
            _ => 1
        };

        // Equal priorities still have a worse and a better.
        static int Rank(Say say) => Priority(say)*10+say switch
        {
            Say.Gone => 6,
            Say.Swarmed or Say.Burning => 5,
            Say.Losses or Say.Wounded or Say.Hit => 4,
            Say.Surrounded or Say.ManDown or Say.Duel => 3,
            Say.TakingFire => 2,
            Say.Flanked or Say.Unable => 1,
            _ => 0
        };

        // Cuts in on everything milder, a casualty too. By the end of that sentence it would be over. A crew that fails to
        // answer has been silent for long already.
        static bool BreaksIn(Say say) => Priority(say)>=5 && say!=Say.Silent;
        static bool BreaksIn(in RadioCall call) => BreaksIn(call.Say) || Sharp(call);

        // A tank nobody has told of yet, or a rocket that has just missed.
        static bool Sharp(in RadioCall call) => call.Urgency==2 && call.Say is (Say.Contact or Say.TakingFire);
        static bool NewArmour(in RadioCall call) => Sharp(call) && call.Say==Say.Contact;

        // Words that stay on the screen after they were said make room as well, even if nobody has words for the news.
        void Outdate() { if (latest is { Priority:<5 }) CutCaption=latest.Caption; }

        // One situation getting worse. The later step says all the earlier would.
        static bool Replaces(Say worse,Say milder) => worse==milder || worse switch
        {
            Say.Pinned or Say.Flanked => milder is Say.TakingFire or Say.Contact,
            Say.Surrounded or Say.Swarmed => milder is Say.TakingFire or Say.Contact or Say.Pinned or Say.Flanked,
            Say.Wounded => milder==Say.ManDown,
            Say.Losses => milder is Say.ManDown or Say.Wounded or Say.Killed,
            Say.Duel => milder is Say.Contact or Say.TakingFire,
            Say.Hit => milder==Say.Duel,
            Say.Burning => milder is Say.Hit or Say.Duel,
            Say.AmmoOut => milder==Say.AmmoLow,
            Say.Quiet => milder is Say.TakingFire or Say.Pinned or Say.Flanked or Say.Surrounded or Say.Swarmed or Say.Contact or Say.FallBack,
            Say.Ack or Say.Unable or Say.Paused => milder is Say.Ack or Say.Unable or Say.Paused or Say.InPosition,
            _ => false
        };

        // Only armour, or a shot from it, says all that a call of new armour would.
        static bool Replaces(in RadioCall worse,in RadioCall milder) => Replaces(worse.Say,milder.Say) &&
            (!NewArmour(milder) || NewArmour(worse) || worse.Say==Say.Duel);

        Team Of(int unit)
        {
            if (!teams.TryGetValue(unit,out var team)) teams.Add(unit,team=new Team());
            return team;
        }

        Group Unit(int unit) => game.OwnDesk.Units[unit];

        // Keep the man who made this report, even if another takes his slot.
        int Caller(Group g) => g.HasReports ? g.Reports[g.LeaderSlot].Key : game.Teams(g.Side)[g.Id].Leader.Key;

        bool CanSpeak(Turn t) => CanSpeak(t.Caller,t.Call.Say==Say.Hit && !t.Reply);

        // `hit`: from a vehicle that is done for comes only the call that it is hit, from whoever is still at the radio.
        bool CanSpeak(int key,bool hit=false)
        {
            if (key<0) return true; // Command, regardless of whom it addresses.
            int index=game.PersonIndex(key);
            return index>=0 && game.People[index] is { } p &&
                (p.HullFinished ? hit && p.LeavingHull(game.Ticks) : p.Health is not (Condition.Dead or Condition.Unable));
        }

        // An injured man can still report. An incapacitated man next to the
        // sole fit caller also counts as wounded, but is a different patient.
        static int? WoundedCaller(Group g) =>
            g.Present==1 && g.Wounded==1 && g.Reports[g.LeaderSlot].Condition==Condition.Injured
                ? g.Reports[g.LeaderSlot].Key : null;

        // The player has just clicked an order. In a network match it comes back from the host a moment later.
        internal void Ordered() => orderedUntil=clock+1;

        void Take(RadioCall call)
        {
            if (call.Unit<0 || call.Unit>=game.OwnDesk.Units.Count) return;
            var team=Of(call.Unit);
            if (call.Say==Say.Order)
            {
                // The player knows what he ordered. Only the answer is news.
                team.OrderedAt=call.At;
                bool waited=call.Count>0, fresh=!waited && clock<=orderedUntil;
                team.ByItself=!waited && !fresh;
                // A drive that waited for passengers is answered when it leaves, and takes nothing from what was ordered since.
                if (fresh && waiting?.News is { Prompt:true, Say:Say.Ack }) waiting=null;
                // Nobody still owes an answer to an earlier order of the player's.
                if (fresh)
                    foreach (var other in teams.Values)
                        if (other.OrderedAt!=call.At) Dropped+=other.News.RemoveAll(static n => n.Prompt);
                Dropped+=team.News.RemoveAll(n => n.Say is Say.Ack or Say.Unable or Say.Paused or Say.InPosition);
                return;
            }
            // Only the player gets an answer. A unit on a trip of its own speaks up when it has news.
            if (team.ByItself && call.Say is (Say.Ack or Say.Unable or Say.Paused or Say.InPosition)) { ++Dropped; return; }
            // Of a whole selection the first to get the order answers, and the first who can't carry it out.
            bool prompt=team.OrderedAt>=0 && !team.ByItself && call.Say is (Say.Ack or Say.Unable or Say.Paused);
            if (prompt && (Chatter==Chatter.Urgent && call.Say!=Say.Unable || answered.Contains((team.OrderedAt,call.Say)) || Owed(team.OrderedAt,call.Say)))
            {
                ++Dropped;
                return;
            }
            // Whom it has just called it doesn't call again when he fires.
            if (call.Say==Say.Duel && (clock-team.Called.at<Window && team.Called.key==call.ContactKey ||
                turn?.Unit==call.Unit && turn.Call.ContactKey==call.ContactKey))
            {
                ++Dropped;
                return;
            }
            if (BreaksIn(call)) Outdate();
            Dropped+=team.News.RemoveAll(n => Replaces(call,n.Call));
            // The milder report can also arrive behind the worse one.
            foreach (var other in team.News)
                if (Replaces(other.Call,call)) { ++Dropped; return; }
            var place=Unit(call.Unit).Position;
            var news=new News
            {
                Call=call, Prompt=prompt,
                Opens=call.Say==Say.TakingFire && Chatter!=Chatter.Urgent && !fights.Exists(fight => clock-fight.HeardAt<12 && (fight.At-place).sqrMagnitude<Neighbours*Neighbours),
                Caller=Caller(Unit(call.Unit)),
                WoundedSpeaker=call.Say==Say.ManDown ? WoundedCaller(Unit(call.Unit)) : null
            };
            news.From=prompt || call.Say is Say.Incoming or Say.Duel ? clock :
                clock+(news.Priority>=5 ? .1f : .2f)+Fraction(Hash((uint)call.Serial,17))*(news.Priority>=4 ? .3f : .6f);
            news.Until=clock+(prompt && call.Say==Say.Unable ? 8 : news.Priority switch { >=4 => 8, 3 => 6, _ => 5 });
            if (prompt && call.Say==Say.Ack)
            {
                news.Until=clock+Late-(call.At-team.OrderedAt)*Skirmish.Step;
                if (clock>=news.Until) { ++Dropped; return; }
            }
            if (prompt && waiting!=null && !Casualty(waiting.Call.Say))
            {
                if (waiting.News is { LiveFire:true } fire) Of(fire.Call.Unit).News.Add(fire);
                else ++Dropped;
                waiting=null;
                plan.Clear();
            }
            team.News.Add(news);

            bool Owed(int order,Say answer)
            {
                foreach (var other in teams.Values)
                    if (other.OrderedAt==order && other.News.Exists(n => n.Prompt && n.Say==answer)) return true;
                return false;
            }
        }

        // Flags are public. The command post tells the company when one changes
        // hands, and when somebody starts to fight for one it holds.
        void Towns()
        {
            for (int i=0;i<owners.Length;i++)
            {
                var town=game.Towns[i];
                if (town.Owner==owners[i] && town.Contested==contested[i]) continue;
                string key=town.Owner!=owners[i] ? game.Relative(town.Owner)==1 ? "TownTaken" : game.Relative(owners[i])==1 ? "TownLost" : null :
                    town.Contested && !contested[i] && game.Relative(town.Owner)==1 ? "TownContested" : null;
                (owners[i],contested[i])=(town.Owner,town.Contested);
                // A fight may end without a change of owner, even while the recording loads.
                if (waiting?.TownNews!=null && waiting.Place==town.Center && (key!=null || waiting.TownNews=="TownContested")) waiting=null;
                for (int j=bulletins.Count-1;j>=0;j--)
                    if (bulletins[j].unit<0 && bulletins[j].at==town.Center && (key!=null || bulletins[j].key=="TownContested")) bulletins.RemoveAt(j);
                if (key==null) continue;
                bulletins.Add((key,town.Center,clock+.2f,-1,false));
            }
        }

        // Headquarters says it to everybody while the wall is still a minute off, right after its signal.
        internal void DustWall() => bulletins.Add(("DustWall",game.Map.Size.Center,clock+1,-1,false));

        // When nobody recorded the place name, address a squad on the flag and put the town in the heading.
        Turn ThankCaptors(Vector2 at)
        {
            foreach (var town in game.Towns)
            {
                if (town.Center!=at) continue;
                foreach (var g in game.OwnDesk.Units)
                {
                    if (!g.Ready || !g.Stats.CanCapture || !town.Contains(g.Position)) continue;
                    var report=Command("WellDone",g.Id,default,at);
                    if (report!=null) report.Heading=(report.Heading ?? report.Speaker)+" / "+town.Name;
                    return report;
                }
            }
            return null;
        }

        // Somebody saw an enemy vehicle knocked out, and Command praises the squad if it was one of ours. For armour at once.
        internal void Praise(int unit,Vector2 at)
        {
            bool armour=false;
            foreach (var wreck in game.Picture(game.Viewer).Wrecks) armour|=wreck.Motion.Position==at && wreck.Vehicle.Armored;
            if (armour) Outdate();
            if (unit<0) return;
            if (armour) bulletins.RemoveAll(static b => b.unit>=0);
            foreach (var bulletin in bulletins) if (bulletin.unit>=0) return;
            bulletins.Add(("WellDone",at,armour ? clock : clock+1,unit,armour));
        }

        bool Obsolete(in RadioCall call) => call.Say switch
        {
            Say.Silent => !RadioNet.Missing(Unit(call.Unit),call.At),
            Say.TakingFire => !Sharp(call) && !Unit(call.Unit).UnderFire,
            _ => call.ImpactTick>0 && game.Ticks>=call.ImpactTick
        };

        // Whether a report still stands, from what the command post knows now.
        bool Stands(News news)
        {
            if (!news.LiveFire && clock>news.Until || Obsolete(news.Call)) return false;
            var g=Unit(news.Call.Unit);
            if (news.Say==Say.Silent) return true;
            if (news.Say==Say.Gone) return g.LostAt>=0;
            if (g.LostAt>=0 || g.Safe && news.Say!=Say.Home || !CanSpeak(news.Caller,news.Say==Say.Hit)) return false;
            switch (news.Say)
            {
                case Say.Contact or Say.Duel:
                    if (news.Call.AtPlayback(game.OwnDesk) is not { } call) return false;
                    if (call.ContactKey is int key && !Sighting.Recent(call.At,
                        game.OwnDesk.Contacts.TryGetValue(key,out var seen) ? seen.At : -1,game.Ticks)) return false;
                    news.Call=call;
                    return true;
                case Say.Overhead: return game.NoticesDrone(game.Teams(g.Side)[g.Id]);
                case Say.Pinned: return g.PinnedDown;
                case Say.Quiet: return !g.UnderFire;
                case Say.ManDown: return news.SamePatient(g);
                case Say.InPosition: return !g.EnRoute && !g.UnderFire;
                case Say.AmmoLow or Say.AmmoOut: return g.LowAmmo;
                default: return true;
            }
        }

        void Forget()
        {
            foreach (var team in teams.Values)
                for (int i=team.News.Count-1;i>=0;i--)
                    if (!Stands(team.News[i])) { team.News.RemoveAt(i); ++Dropped; }
            for (int i=fights.Count-1;i>=0;i--)
                if (clock-fights[i].HeardAt>Window) fights.RemoveAt(i);
            for (int i=air.Count-1;i>=0;i--)
                if (air[i].to<clock-Window) air.RemoveAt(i);
            for (int i=bulletins.Count-1;i>=0;i--)
                if (clock-bulletins[i].from>20) bulletins.RemoveAt(i);
        }

        Fight FightOf(Vector2 at)
        {
            foreach (var fight in fights)
                if ((fight.At-at).sqrMagnitude<Neighbours*Neighbours) return fight;
            var fresh=new Fight { At=at, HeardAt=clock };
            fights.Add(fresh);
            return fresh;
        }

        // What a neighbour in the same fight has just said about the same side.
        bool Known(Fight fight,Say say,int unit,int direction,float within)
        {
            foreach (var told in fight.Told)
                if (told.say==say && told.unit!=unit && clock-told.at<within &&
                    (direction<0 || told.direction<0 || Mathf.Abs(Mathf.DeltaAngle(direction*45,told.direction*45))<=45)) return true;
            return false;
        }

        // ---- the net ----

        // The share of the last half minute that was talk, with this much more.
        float Busy(float more)
        {
            float sum=more;
            foreach (var (from,to,_,_,_) in air) sum+=Mathf.Min(to,clock)-Mathf.Max(from,clock-Window);
            return sum/Window;
        }

        bool Allowed(int priority)
        {
            if (Chatter==Chatter.Urgent && priority<4) return false;
            float share=priority switch { >=5 => 2, 4 => .56f, 3 => .42f, 2 => .35f, _ => .25f };
            // Full lets more small talk through, but a heavy fight still leaves the net free half the time.
            if (Chatter==Chatter.Full) share=Mathf.Max(share,Mathf.Min(share+.15f,.5f));
            return Busy(2.5f)<share;
        }

        static bool Casualty(Say say) => say is Say.Hit or Say.Burning or Say.ManDown or Say.Wounded or Say.Killed or Say.Losses or Say.Gone;

        News Worst()
        {
            News worst=null, receipt=null, casualty=null;
            foreach (var team in teams.Values)
                foreach (var news in team.News)
                    if ((clock>=news.From || Announced(news)) && (news.Say==Say.Unable || news.Prompt ||
                        news.LiveFire && Chatter!=Chatter.Urgent || Allowed(news.Priority) && !(news.Priority<=2 && Mistaken(news.Call.Unit))))
                    {
                        if (Better(news,worst)) worst=news;
                        if (news.Prompt && Better(news,receipt)) receipt=news;
                        if (Casualty(news.Say) && Better(news,casualty)) casualty=news;
                    }
            return receipt==null ? worst : casualty ?? receipt;

            bool Better(News news,News other) => other==null || Weight(news)>Weight(other) ||
                Weight(news)==Weight(other) && news.Call.Serial<other.Call.Serial;

            int Weight(News news) => Rank(news.Say)+(news.Priority>=5 || news.Prompt || Announced(news) ? 10 : 0);
        }

        bool Announced(News news) => clock<announced.until && announced.unit==news.Call.Unit && Tells(news.Say,announced.about);
        bool Announced(Vector2 town) => clock<announced.until && announced.unit<0 && announced.at==town;

        // Whether a report holds what a signal stands for. An answer to an order
        // is about that order alone.
        static bool Tells(Say report,Say signal) => report==signal || Priority(signal)>=3 && Replaces(report,signal);

        // What a signal of the field hears when it asks for the headset.
        internal enum Headset : byte { Busy, Free, Told }

        // The field asks before it sounds a signal, every frame until it may or
        // the signal is old. Busy: somebody is talking. Told: he has just said
        // as much himself. Free: sound it now. The headset is held for its
        // length, and the call about the same thing is the next on the air.
        internal Headset Signal(int team,Say about,float seconds) => Volume<=0 ? Headset.Free :
            Of(team) is var they && clock-they.SpokeAt<3 && Tells(they.Said,about) ? Headset.Told :
            Signal(team,about,default,BreaksIn(about) ? 4 : Priority(about)>=4 ? 2 : 0,seconds);

        // Give a squad a gap to speak first. If the channel stays busy, its short
        // directional tone can sit under speech rather than cutting a caller off.
        internal Group Unheard()
        {
            if (closed || pausedLastFrame) return null;
            Group oldest=null;
            float longest=0;
            foreach (var g in game.OwnDesk.Units)
            {
                if (!g.Commandable || !g.UnderFire)
                {
                    if (teams.TryGetValue(g.Id,out var quiet)) quiet.UnheardSince=Never;
                    continue;
                }
                if (!g.RecentFire(game.Ticks)) continue;
                var team=Of(g.Id);
                if (team.UnheardSince==Never) team.UnheardSince=clock;
                float age=clock-Mathf.Max(team.UnheardSince,team.SpokeAt);
                if (age>longest) { longest=age; oldest=g; }
            }
            // Leave half a second of the ten for two short tones that fall due together.
            float due=turn==null ? Group.FireQuietTicks*Skirmish.Step : 9.5f;
            return longest>=due ? oldest : null;
        }

        internal void Signalled(int unit) => Of(unit).UnheardSince=clock;

        // The same for a place: a town that changed hands, a building that stands.
        internal Headset Signal(Vector2 place,bool urgent,float seconds) => Volume<=0 ? Headset.Free : Signal(-1,default,place,urgent ? 2 : 0,seconds);

        // `over`: cuts in on calls up to this priority, zero for none.
        Headset Signal(int unit,Say about,Vector2 at,int over,float seconds)
        {
            // Worse news cuts in, and sounds when the squelch has shut.
            if (turn==null && clock<answerAt && over<4) return Headset.Busy;
            if ((waiting ?? turn)?.News is { Prompt:true } && !Casualty(about)) return Headset.Busy;
            if (over>0 && ((waiting ?? turn)?.Priority ?? 0)<=over) Hush();
            // Only urgent news can break a planned exchange. A waiting tone must not block it.
            if (plan.Count>0) return Headset.Busy;
            signalWaits=turn!=null || waiting!=null || bus && bus.Net.Open;
            if (signalWaits) return Headset.Busy;
            announced=(unit,about,at,clock+seconds+1);
            lineEnd=clock+seconds;
            freeAt=lineEnd+.1f;
            air.Add((clock,lineEnd,unit,null,default));
            return Headset.Free;
        }

        void Next()
        {
            var worst=Worst();
            if (worst is { Prompt:true })
            {
                if (turn!=null && Casualty(turn.Call.Say)) return;
                plan.Clear();
                Prepare(Tell(worst),false,worst);
                return;
            }
            if (turn?.News is { Prompt:true } && (worst==null || !Casualty(worst.Say))) return;
            int priority=worst?.Priority ?? 0, town=-1;
            bool breaks=worst!=null && BreaksIn(worst.Call);
            // Enemy armour knocked out ranks with a wounded man, and what is on the air hears of it first.
            int kill=breaks ? -1 : bulletins.FindIndex(static b => b.armour);
            if (kill>=0) (town,priority,breaks)=(kill,5,true);
            else if (priority<4)
                for (int i=0;i<bulletins.Count;i++)
                    if (Announced(bulletins[i].at) ||
                        bulletins[i].key=="TownTaken" && clock>=bulletins[i].from && Allowed(3))
                    { town=i; break; }
            // Reserve the next opening even while the current speaker can be interrupted.
            if (signalWaits && !breaks) return;
            if (worst?.Say==Say.Incoming)
            {
                // Finish a warning already on air or a tone that owns the headset.
                if (turn!=null ? turn.Priority>=priority : clock<lineEnd) return;
            }
            else if (turn!=null)
            {
                // Worse news doesn't wait for small talk to end, and the worst for nobody's. Nor does a shot from the tank that is just being called out.
                bool fires=worst?.Say==Say.Duel && NewArmour(turn.Call) && worst.Call.ContactKey==turn.Call.ContactKey;
                if (!fires && turn.Priority>(breaks ? 4 : priority>=5 ? 3 : priority==4 ? 2 : 0) || !breaks && lineEnd-clock<.8f) return;
            }
            else if (clock<answerAt && !breaks) return;
            else if (plan.Count>0 && (priority<4 || priority==4 && plan.Peek().before<1))
            {
                if (clock<lineEnd+plan.Peek().before) return;
                Prepare(plan.Dequeue().say(),true);
                if (waiting==null) plan.Clear();
                return;
            }
            else if (clock<freeAt+(town>=0 || worst!=null && Announced(worst) ? 0 :
                priority switch { >=4 => 0, 3 => .9f, 2 => 1.2f, _ => 2.2f })) return;
            plan.Clear();
            if (worst!=null && town<0) Prepare(Tell(worst),false,worst);
            else if (bulletins.Count>0 && (town>=0 || clock>=bulletins[0].from) && Allowed(kill>=0 ? 5 : town>=0 ? 3 : 2))
            {
                town=Mathf.Max(town,0);
                var (key,at,_,unit,_)=bulletins[town];
                bulletins.RemoveAt(town);
                var report=Command(key,unit,default,at,priority:kill>=0 ? 4 : 3);
                if (report==null && key=="TownTaken") report=ThankCaptors(at);
                if (report!=null && unit<0) report.TownNews=key;
                Prepare(report,false);
            }

            void Prepare(Turn next,bool reply,News news=null)
            {
                waiting=next;
                if (next==null) return;
                next.Reply=reply;
                next.News=news;
                next.Until=clock+Late;
                next.Heading??=next.Speaker;
                next.Caption=next.Words.ToString();
                if (bus) foreach (var take in next.Takes) next.Loading.Add(take.Load());
            }
        }

        static bool Loaded(Turn next)
        {
            // Outside play mode nothing finishes a load between two calls.
            if (!Application.isPlaying) return true;
            bool ready=true;
            foreach (var request in next.Loading)
            {
                if (!request.isDone) { ready=false; continue; }
                if (request.asset is not AudioClip clip) continue;
                if (clip.loadState==AudioDataLoadState.Unloaded) clip.LoadAudioData();
                ready&=clip.loadState is AudioDataLoadState.Loaded or AudioDataLoadState.Failed;
            }
            return ready;
        }

        // Carrier over noise in dB. Every recording is chosen to be understood over the poorest link. Nobody reports from
        // where he cannot be heard, so it gets no worse. The strongest is the command post's own set.
        const float Poorest=16, Strongest=27;

        // How a squad comes through at the command post, or at a radio station that hears it better: what the distance, the
        // hills on the way and the walls round the caller leave.
        internal float Link(Group g)
        {
            if (game.RadioOverride(g.Side,g.Position) is bool wired) return wired ? Strongest : Poorest;
            const float step=5;
            var from=g.Position;
            var sites=game.Own.Sites;
            float best=Poorest, start=game.Map.Elevation(from)+Laws.Aerial;
            foreach (var site in sites)
            {
                if (site.Lost || site!=sites[0] && site.Type!=Works.Relay) continue;
                float metres=Vector2.Distance(from,site.Position), end=game.Map.Elevation(site.Position)+Laws.Aerial, hill=0;
                for (float at=step;at<metres;at+=step)
                    hill=Mathf.Max(hill,Laws.Hill(game.Map.Elevation(Vector2.Lerp(from,site.Position,at/metres))-Mathf.Lerp(start,end,at/metres),at,metres-at));
                best=Mathf.Max(best,Laws.Carrier(metres*metres,!g.Stats.Human,g.Reports[g.LeaderSlot].Building>=0)-hill);
            }
            return Mathf.Min(best,Strongest);
        }

        void Air(Turn next)
        {
            waiting=null;
            uint seed=Hash((uint)next.Call.Serial,(uint)Spoken);
            var g=next.Unit>=0 ? Unit(next.Unit) : null;
            if (turn!=null)
            {
                // Two men on one frequency for a moment, then the first gives up.
                leaving=station;
                left=turn;
                leaveAt=clock+.22f;
                CutShort();
                // Asking for the interrupted report can bury the casualty that follows.
                if (next.News is not { Prompt:true } && next.Call.Say is not (Say.Incoming or Say.Duel or Say.Hit or Say.Burning or Say.Gone)) AskAgain(turn);
            }
            bool vehicle=g is { Stats: { Human:false } };
            var mount=g==null ? RadioSet.Mount.Desk : vehicle ? RadioSet.Mount.Vehicle : RadioSet.Mount.Handset;
            float signal=g==null ? Strongest : Link(g);
            ref var speech=ref speeches[Spoken%speeches.Length];
            int length=Speech(next,seed,ref speech);
            station=new RadioSet.Station(speech,length,army,mount,signal,Mathf.Max(.05f,.3f-.03f*(signal-Poorest)),g==null ? 0 : vehicle ? .55f : 1,seed);
            next.Seconds=station.Seconds;
            if (bus)
            {
                bus.Microphone=g?.Position;
                bus.Net.Key(station);
            }
            lineEnd=clock+next.Seconds;
            freeAt=lineEnd+.25f+Fraction(seed)*.5f;
            // After a question let the receiver close, then listen for one second.
            answerAt=next.Question ? lineEnd+station.SquelchTail+1 : 0;
            air.Add((clock,lineEnd,next.Unit,next.Reply ? null : next.Call.ContactKey,
                g==null ? default : g.Position+next.Call.Toward));
            turn=latest=next;
            foreach (var wording in next.Wordings) said[wording]=clock;
            if (next.Takes.Count==1) said[next.Caption]=clock;
            foreach (var take in next.Takes) said[take.Name]=clock;
            if (g!=null)
            {
                var team=Of(next.Unit);
                team.SpokeAt=lineEnd;
                if (next.Call.Say!=Say.Overhead) team.Voice??=next.Man;
                if (!next.Reply) team.Said=next.Call.Say;
                if (!next.Reply && next.Call.Say is (Say.Contact or Say.TakingFire or Say.Duel) && next.Call.Toward!=Vector2.zero)
                    (team.Direction,team.DirectionAt)=(Direction(next.Call.Toward),clock);
                if (next.Introduced) team.NamedAt=lineEnd;
                if (next.Man!=null) spokeFor[next.Man]=(next.Unit,lineEnd);
            }
            ++Spoken;
            Aired?.Invoke(next);
        }

        void End()
        {
            turn=null;
            lineEnd=Mathf.Min(lineEnd,clock);
            if (!bus) return;
            bus.Microphone=null;
            bus.Net.Key(null);
        }

        // The command post wants the call that was talked over, once in a while.
        void AskAgain(Turn cut)
        {
            string again=cut.Call.Say switch
            {
                Say.Pinned => "AgainPinned", Say.TakingFire => "AgainFire",
                Say.ManDown when WoundedCaller(Unit(cut.Call.Unit))==null => "AgainManDown",
                Say.Contact => Kind(cut.Call).target is "tank" or "armour" ? "AgainArmour" : "AgainContact", _ => null
            };
            if (cut.Unit<0 || cut.Reply || again==null || clock-askedAgainAt<90) return;
            askedAgainAt=clock;
            Then(.35f,() => CanSpeak(cut.Caller) ? Command("AskAgain",cut.Unit,cut.Call) : null);
            Then(.3f,() => Unit(cut.Unit).LostAt>=0 ? null : Reply(cut.Unit,again,cut.Call));
        }

        // The call on the air, the one it cut off, and the one that had cut that off a moment before.
        readonly float[][] speeches={new float[0],new float[0],new float[0]};

        // The bursts of one key press with a breath between them, never the same twice.
        int Speech(Turn next,uint seed,ref float[] speech)
        {
            // A match without sound loads nothing and still keeps the time of every sentence.
            AudioClip Clip(int i) => i<next.Loading.Count ? next.Loading[i].asset as AudioClip : null;
            int Samples(int i) => Clip(i) is { } clip ? clip.samples : (int)(next.Takes[i].Seconds*RadioSet.SpeechRate);
            const float breath=.1f, longer=.22f;
            int length=0, count=next.Takes.Count;
            for (int i=0;i<count;i++) length+=Samples(i)+(int)(RadioSet.SpeechRate*(breath+longer));
            if (speech.Length<length) speech=new float[length];
            else System.Array.Clear(speech,0,length);
            length=0;
            for (int i=0;i<count;i++)
            {
                if (i>0) length+=(int)(RadioSet.SpeechRate*(breath+longer*Fraction(seed=Hash(seed,7))));
                int samples=Samples(i);
                if (Clip(i) is { } clip)
                {
                    Debug.Assert(clip.channels==1 && clip.frequency==RadioSet.SpeechRate);
                    if (clip.loadState==AudioDataLoadState.Loaded) clip.GetData(new System.Span<float>(speech,length,samples),0);
                    if (Application.isPlaying) Resources.UnloadAsset(clip);
                }
                length+=samples;
            }
            return length;
        }

        // ---- who says what ----

        Turn Drop() { ++Dropped; return null; }

        // The report as one key press of at most three bursts, the worst first.
        internal Turn Tell(News news)
        {
            var call=news.Call;
            int unit=call.Unit;
            var team=Of(unit);
            team.News.Remove(news);
            if (news.Say==Say.Silent) return Missing(call);
            if (news.Say==Say.Gone) return Loss(call);
            var g=Unit(unit);
            bool human=g.Stats.Human, armed=g.UnderFire || g.PinnedDown;
            var t=New(unit,call,news.Priority,g.PinnedDown ? "pinned" : armed || news.Say==Say.Contact && call.Range<150 ? "contact" : g.EnRoute ? "moving" : "calm");
            t.Caller=news.Caller;
            if (news.Priority<=2 && news.Say!=Say.Quiet) return Routine(t,team,news.Say,human,news.Prompt);
            int direction=Direction(call.Toward);
            var fight=FightOf(g.Position);
            // Rather in words the net has heard than not at all.
            bool spoken=false, again=news.Opens || Sharp(call);
            switch (news.Say)
            {
                case Say.Quiet:
                    if (Known(fight,Say.Quiet,unit,-1,Window)) return Drop();
                    t.Mood="relief";
                    Introduce(t,team);
                    spoken=Add(t,"Quiet");
                    break;
                case Say.Contact:
                    // An urgent warning or a move of half a spoken range step is fresh news.
                    if (!again && call.ContactKey is int key)
                        foreach (var heard in air)
                            if (heard.unit!=unit && heard.target==key && clock-heard.from<Window &&
                                (heard.place-(g.Position+call.Toward)).sqrMagnitude<RangeStep*RangeStep/4) return Drop();
                    if (call.ContactKey==null && !call.Armour && (Known(fight,Say.Contact,unit,direction,Window) || Known(fight,Say.TakingFire,unit,direction,12)))
                    {
                        if (Chatter!=Chatter.Full || armed || !Add(t,"SeeThem")) return Drop();
                        return t;
                    }
                    if (!armed) Introduce(t,team);
                    spoken=!human && g.Stats.DirectArmor && Add(t,"VehicleContact",again) || Add(t,Kind(call).key,again);
                    if (spoken && !Add(t,call.Range<25 ? "WhereClose" : "Where")) Add(t,"From");
                    if (armed) Introduce(t,team);
                    break;
                case Say.Duel:
                    if (Known(fight,Say.Duel,unit,direction,10)) return Drop();
                    t.Mood="contact";
                    spoken=g.Stats.DirectArmor && Add(t,"VehicleContact") || Add(t,Kind(call).key);
                    if (spoken && !Add(t,call.Range<25 ? "WhereClose" : "Where")) Add(t,"From");
                    Introduce(t,team);
                    break;
                case Say.TakingFire:
                    if (direction>=0 && team.Direction==direction && clock-team.DirectionAt<12) return Drop();
                    if (!again && (Known(fight,Say.TakingFire,unit,direction,Window) || Known(fight,Say.Pinned,unit,direction,12)))
                    {
                        if (Busy(2)>.3f) return Drop();
                        spoken=Add(t,"JointFire");
                    }
                    else spoken=Add(t,direction>=0 ? "TakingFire" : "TakingFireUnknown",again);
                    if (!spoken && direction>=0 && !Known(fight,Say.TakingFire,unit,direction,Window)) spoken=Add(t,"From");
                    Introduce(t,team);
                    break;
                case Say.Pinned when Known(fight,Say.Pinned,unit,-1,Window):
                    if (Busy(2)>.42f) return Drop();
                    spoken=Add(t,"JointStuck");
                    break;
                case Say.Pinned:
                    spoken=Add(t,"Pinned");
                    Introduce(t,team);
                    Need(t,call.Range<Danger || (Hash((uint)call.Serial,3)&1)==0 ? "NeedSmoke" : "NeedFire");
                    break;
                case Say.Flanked or Say.Surrounded or Say.Swarmed or Say.Losses:
                    t.Mood="desperate";
                    spoken=Add(t,news.Say==Say.Losses ? Half(g) : news.Say.ToString());
                    if (news.Say==Say.Flanked && !(call.Range<25 && Add(t,"WhereClose"))) Add(t,"From");
                    Introduce(t,team);
                    Need(t,news.Say==Say.Flanked && call.Range>=Danger ? "NeedFire" : "NeedHelp");
                    break;
                case Say.Overhead:
                    t.Mood="hit";
                    bool alternate=bank["OtherWarning"].Count>0 &&
                        LastSaid(bank["OtherWarning"][0].Wording)<LastSaid(bank["Overhead"][0].Wording);
                    t.Man=alternate ? bank.OtherLookout : bank.Lookout;
                    spoken=Add(t,alternate ? "OtherWarning" : "Overhead",true);
                    break;
                case Say.Incoming:
                    if (Known(fight,Say.Incoming,unit,-1,10)) return Drop();
                    t.Mood="hit";
                    spoken=Add(t,"Incoming");
                    break;
                case Say.ManDown when news.WoundedSpeaker!=null:
                    t.Mood="hit";
                    spoken=Add(t,"SelfHit");
                    Introduce(t,team);
                    break;
                case Say.ManDown or Say.Wounded:
                    t.Mood="hit";
                    spoken=news.Say==Say.Wounded ? Wounded(t) : Add(t,"ManDown");
                    Introduce(t,team);
                    if (g.Role!=Role.Medic && Medic(g)<0) Need(t,"NeedMedic");
                    break;
                case Say.Killed:
                    t.Mood="grief";
                    if (!armed) Introduce(t,team);
                    spoken=Add(t,call.Count>1 ? "KilledMore" : "Killed");
                    break;
                case Say.Hit or Say.Burning:
                    t.Mood=news.Say==Say.Hit ? "hit" : "desperate";
                    // Better a worn phrase than a hit without a word.
                    spoken=Add(t,news.Say==Say.Hit ? "VehicleHit" : "VehicleBurning",true,news.Say==Say.Hit && call.Urgency==2 ? false : call.Count==0 ? true : null);
                    Introduce(t,team);
                    break;
                default:
                    spoken=Add(t,news.Say.ToString());
                    Introduce(t,team);
                    break;
            }
            // Every wording that fits has been used in the last two minutes.
            if (!spoken) return Drop();
            bool opening=fight.Told.Count==0;
            if (news.Say is not (Say.Incoming or Say.Overhead)) Second(t,team,fight);
            fight.HeardAt=clock;
            fight.Told.Add((news.Say,unit,direction,clock));
            if (call.Armour) team.Called=(call.ContactKey,clock);
            if (news.Priority>=4) fight.WorstAt=clock;
            React(news,g,fight,opening);
            return t;
        }

        // Answers and arrivals are for a quiet net, one for each order given.
        // In between, the field's own signal says that the order has arrived.
        Turn Routine(Turn t,Team team,Say say,bool human,bool prompt)
        {
            bool full=Chatter==Chatter.Full, quiet=full || prompt || clock-routineAt>=14;
            if (say is Say.Ack or Say.Paused or Say.Unable && team.OrderedAt>=0 && !answered.Add((team.OrderedAt,say))) return Drop();
            if (say==Say.InPosition && team.OrderedAt>=0 && !arrived.Add(team.OrderedAt)) return Drop();
            if (say is Say.Ack or Say.InPosition or Say.AmmoLow or Say.Spent && !quiet) return Drop();
            if (say==Say.Spent) t.Mood="tired";
            else if (say is Say.Home or Say.Back) t.Mood="relief";
            // Where he is going has a name only inside a town.
            if (say==Say.Ack)
                foreach (var town in game.Towns)
                    if (town.Contains(Unit(t.Unit).Destination)) t.Place=town.Center;
            // A correction while the same squad is still saying “moving” already
            // has its own card receipt. Finish the words if they still fit.
            if (prompt && say==Say.Ack && turn?.News is { Prompt:true, Say:Say.Ack } &&
                turn.Unit==t.Unit && turn.Call.Task==t.Call.Task && turn.Place==t.Place) return Drop();
            // The player knows whom he ordered. Everybody else has to be told now and then.
            if (say!=Say.Ack || clock-team.NamedAt>=60 && (Hash((uint)t.Call.Serial,7)&1)==0) Introduce(t,team);
            if (!Add(t,say switch
            {
                Say.Ack when t.Call.Task==Tasking.Move && !human => "VehicleAckMove",
                Say.Ack => "Ack"+t.Call.Task,
                Say.InPosition when !human => "VehicleInPosition",
                _ => say.ToString()
            },prompt)) return Drop();
            routineAt=clock;
            if (prompt) answer=t.Wordings[^1];
            return t;
        }

        // "Half of us" would be wrong from the last one or two.
        static string Half(Group g) => g.Present>2 ? "Losses" : g.Present==1 ? "LastMan" : "LastMen";

        // Nobody has recorded a number past the last of Numbers. That many are more
        // than half of any team, so he says that instead.
        bool Wounded(Turn t)
        {
            if (Add(t,"Wounded")) return true;
            if (Slot(t,"count")!=null) return false;
            t.Mood="desperate";
            return Add(t,Half(Unit(t.Unit)));
        }

        // His thumb is on the key anyway, so he adds the next worst thing.
        void Second(Turn t,Team team,Fight fight)
        {
            if (t.Takes.Count>2 || t.Untidy) return;
            News other=null;
            // A company told to report only what is urgent adds nothing else to it either.
            int least=Chatter==Chatter.Urgent ? 4 : 3;
            foreach (var news in team.News)
                if (news.Priority>=least && (other==null || Rank(news.Say)>Rank(other.Say))) other=news;
            string key=other?.Say switch
            {
                // Leave his own injury on the net for a reply in the first person.
                Say.ManDown when other.WoundedSpeaker!=null => null,
                Say.Pinned or Say.ManDown or Say.Wounded or Say.Flanked or Say.Killed or Say.AmmoOut => other.Say.ToString(),
                Say.Contact => Kind(other.Call).key,
                Say.TakingFire when other.Call.Toward!=Vector2.zero => "TakingFire",
                _ => null
            };
            if (key==null) return;
            var first=t.Call;
            t.Call=other.Call;
            if (other.Say==Say.Wounded ? Wounded(t) : Add(t,key))
            {
                team.News.Remove(other);
                t.Serials.Add(other.Call.Serial);
                fight.Told.Add((other.Say,t.Unit,Direction(other.Call.Toward),clock));
            }
            t.Call=first;
        }

        // One plea a minute from the whole company for each kind of help.
        void Need(Turn t,string key)
        {
            if (t.Takes.Count is 0 or >2 || t.Untidy || said.TryGetValue(key,out float at) && clock-at<60) return;
            if (Add(t,key)) said[key]=clock;
        }

        // ---- who answers ----

        void Then(float before,System.Func<Turn> say) => plan.Enqueue((before,say));

        void React(News news,Group g,Fight fight,bool opening)
        {
            if (Chatter==Chatter.Urgent && news.Priority<4) return;
            var call=news.Call;
            int unit=call.Unit;
            uint draw=Hash((uint)call.Serial,11);
            float quick=.2f+Fraction(draw)*.35f;
            // A cry for help is answered on a fuller net than a report, and a wounded man always.
            bool free=Busy(6)<(news.Priority>=4 ? .62f : .5f) && clock-fight.AnsweredAt>(news.Say is Say.ManDown or Say.Wounded ? 4 : 40);
            switch (news.Say)
            {
                case Say.Contact or Say.Duel when clock-armourAt>90 && Kind(call).target is "tank" or "armour":
                    armourAt=clock;
                    Then(.6f,() => Command(Kind(call).target=="tank" ? "WarnTank" : "WarnArmour",-1,call,g.Position+call.Toward));
                    break;
                // The first word of a fight gets one calm answer.
                case Say.Contact when opening && Busy(4)<.3f:
                    Then(quick,() => Command("CopyContact",unit,call));
                    break;
                case Say.TakingFire when free && call.Toward==Vector2.zero:
                    Ask("AskWhere",() =>
                    {
                        // By now he may have seen a flash.
                        var from=Threat(g);
                        return from==Vector2.zero ? Reply(unit,"AnswerNoIdea",call) :
                            Reply(unit,"AnswerWhere",new RadioCall(call.At,unit,call.Serial,Say.TakingFire,1,toward:from,range:from.magnitude));
                    });
                    break;
                case Say.ManDown when news.WoundedSpeaker!=null:
                    if (free) Ask("AskSelf",() => Reply(unit,"AnswerSelf",call,"hit"));
                    break;
                case Say.ManDown or Say.Wounded when Medic(g) is >=0 and var medic && clock-Of(medic).SpokeAt>45:
                    Then(quick,() => Unit(medic).LostAt>=0 || Unit(medic).PinnedDown ? null : Reply(medic,"MedicHere",call,"calm"));
                    break;
                // The question is about one man.
                case Say.ManDown when free:
                    Ask("AskHurt",() => Reply(unit,"AnswerHurt",call,"hit"));
                    break;
                case Say.Wounded when free:
                    Ask("CopyWounded");
                    break;
                case Say.Incoming when free:
                    Ask("CopyIncoming");
                    break;
                case Say.Pinned or Say.Flanked when free && Stuck(fight)>1:
                    fight.AnsweredAt=clock;
                    Then(quick,() => Command("GroupPinned",-1,call,g.Position) ?? Command("CopyUrgent",unit,call));
                    break;
                case Say.Pinned or Say.Flanked when free:
                    if (Neighbour(90)) break;
                    if ((draw&4)==0) Ask("AskMove",() => Unit(unit).PinnedDown ? Reply(unit,"AnswerCant",call) : null);
                    else Ask("CopyUrgent");
                    break;
                case Say.Surrounded or Say.Swarmed or Say.Losses when clock-fight.AnsweredAt>20:
                    if (!Neighbour(400)) Ask("CopyUrgent");
                    break;
                case Say.Quiet when Busy(3)<.12f:
                    Then(.7f,() => Command("WellDone",unit,call));
                    break;
            }

            // Whoever is nearest says whether he can do anything.
            bool Neighbour(float within)
            {
                int friend=Nearest(g,null,within);
                if (friend<0 || !Unit(friend).Stats.Human || (draw&3)==0) return false;
                fight.AnsweredAt=clock;
                Then(quick,() =>
                {
                    var near=Unit(friend);
                    float apart=(near.Position-g.Position).magnitude;
                    return near.LostAt>=0 ? null : near.UnderFire ? Reply(friend,"Engaged",call) :
                        Reply(friend,apart<90 ? "Near" : "Distant",call,apart<60 ? "contact" : "calm");
                });
                return true;
            }

            void Ask(string question,System.Func<Turn> answer=null)
            {
                // "Copy" tells the player nothing new. On Urgent only a question that gets an answer is worth the time.
                if (answer==null && Chatter==Chatter.Urgent) return;
                fight.AnsweredAt=clock;
                bool Changed() => news.Say==Say.ManDown && !news.SamePatient(g);
                Then(quick,() =>
                {
                    if (Changed()) return null;
                    var prompt=Command(question,unit,call);
                    if (prompt==null) return news.WoundedSpeaker==null ? null : Command("CopyUrgent",unit,call);
                    if (answer!=null) Then(.25f+Fraction(Hash(draw,5))*.4f,() => g.LostAt>=0 || Changed() ? null : answer());
                    return prompt;
                });
            }
        }

        // The command post calls the team that went quiet, waits, and says it is gone.
        Turn Missing(RadioCall call)
        {
            Then(2.2f,() => Obsolete(call) ? null : Command("CheckAgain",call.Unit,call));
            Then(2.4f,() => Obsolete(call) ? null : Command("Lost",call.Unit,call));
            return Command("Check",call.Unit,call,priority:5);
        }

        Turn Loss(RadioCall call)
        {
            var gone=Unit(call.Unit);
            // A crew that is getting out is not dead. It says itself that it was hit, and if nobody heard that, Command misses it.
            bool alive=!gone.Stats.Human && game.Teams(gone.Side)[gone.Id].Leader.CrewSurvives;
            // Riders are still climbing out, or their reports have only just said so. Nobody calls them all dead.
            int witness=alive || clock-Of(call.Unit).CarriedAt<Window ? -1 : Nearest(gone,null,120);
            var reply=witness>=0 ? Reply(witness,"Gone",call) : null;
            if (reply!=null) reply.Priority=5;
            bool more=++FightOf(gone.Position).Lost==2;
            if (alive && Of(call.Unit) is { Said: Say.Hit } crew && clock-crew.SpokeAt<Window) return more ? Command("GroupLost",-1,call,gone.Position) : null;
            // "They're all dead" without a name could mean the enemy. Few men recorded the
            // names of other branches, so the command post says who it was, and then he speaks.
            // With nobody near enough to see it, the command post is the one that misses them.
            if (reply is null or { Heading: not null } && Command("Lost",call.Unit,call,priority:5) is { } named)
            {
                Then(.3f,() => witness>=0 && Unit(witness).LostAt<0 ? Reply(witness,"Gone",call) : null);
                if (more) Then(1.4f,() => Command("GroupLost",-1,call,gone.Position));
                return named;
            }
            if (!more) return reply;
            if (reply==null) return Command("GroupLost",-1,call,gone.Position);
            Then(1.4f,() => Command("GroupLost",-1,call,gone.Position));
            return reply;
        }

        int Stuck(Fight fight)
        {
            int count=0;
            foreach (var g in game.OwnDesk.Units)
                if (g.PinnedDown && g.LostAt<0 && (g.Position-fight.At).sqrMagnitude<Neighbours*Neighbours) ++count;
            return count;
        }

        int Medic(Group from)
        {
            int medic=from.Role==Role.Medic ? -1 : Nearest(from,Role.Medic,250);
            return medic>=0 && !Unit(medic).PinnedDown ? medic : -1;
        }

        int Nearest(Group from,Role? role,float within)
        {
            int best=-1;
            float closest=within*within;
            var units=game.OwnDesk.Units;
            for (int i=0;i<units.Count;i++)
            {
                var g=units[i];
                if (g==from || !g.Ready || !g.HasReports || g.LostAt>=0 || g.Party>=0 || g.Role==Role.Drone || role!=null && g.Role!=role) continue;
                float d=(g.Position-from.Position).sqrMagnitude;
                if (d<closest) { closest=d; best=i; }
            }
            return best;
        }

        // Towards the nearest enemy anybody in the team can name now.
        Vector2 Threat(Group g)
        {
            Vector2 nearest=default;
            float closest=260*260;
            foreach (ref readonly var man in g.Reports)
            {
                if (!man.CanReport) continue;
                See(man.Direct);
                See(man.Shared);
            }
            return nearest;

            void See(Sighting? report)
            {
                if (report is not { } seen || !game.OwnDesk.IsContact(seen,game.Ticks)) return;
                var toward=seen.Position-g.Position;
                if (toward.sqrMagnitude<closest) { closest=toward.sqrMagnitude; nearest=toward; }
            }
        }

        internal Turn Reply(int unit,string key,RadioCall call,string mood=null)
        {
            var g=Unit(unit);
            var t=New(unit,call,3,mood ?? (g.PinnedDown ? "pinned" : g.UnderFire ? "contact" : "calm"));
            t.Caller=Caller(g);
            t.Named=call.Unit;
            return Add(t,key) ? t : null;
        }

        internal Turn Command(string key,int unit,RadioCall call,Vector2? place=null,int priority=3,string mood=null)
        {
            bool pressed=false;
            foreach (var fight in fights) pressed|=clock-fight.WorstAt<20;
            var t=New(-1,call,priority,mood ?? (pressed ? "command_urgent" : "command"));
            t.Named=unit;
            t.Place=place;
            return Add(t,key) ? t : null;
        }

        Turn New(int unit,RadioCall call,int priority,string mood)
        {
            var g=unit<0 ? null : Unit(unit);
            var t=new Turn { Unit=unit, Call=call, Priority=priority, Mood=mood, Named=unit,
                Speaker=g?.Call ?? "Command", Man=g==null ? bank.Man("Command",1) : VoiceFor(g) };
            t.Serials.Add(call.Serial);
            return t;
        }

        string ManOf(Group g) => Of(g.Id).Voice ?? bank.Man(Post(g),Serial(g.Call));
        static string Post(Group g) => g.Stats==Profile.Crewman ? "Survivor" : g.Stats.RadioPost;

        // Cast once, when he actually speaks. A different team may have the same number.
        string VoiceFor(Group g)
        {
            var first=ManOf(g);
            if (Of(g.Id).Voice!=null || first==null || !spokeFor.TryGetValue(first,out var recent) || clock-recent.at>=TakenFor) return first;
            int serial=Serial(g.Call);
            string rested=first;
            for (int i=1; ;i++)
            {
                var man=bank.Man(Post(g),serial+i);
                if (man==first) return rested;
                if (!spokeFor.TryGetValue(man,out var last)) return man;
                if (last.at<recent.at) { rested=man; recent=last; }
            }
        }

        // One man answers for several teams. For a while he is taken for the one he
        // last spoke for, so small talk stays off the net and news comes with the name.
        bool Mistaken(int unit) => ManOf(Unit(unit)) is { } man && spokeFor.TryGetValue(man,out var last) && last.unit!=unit && clock-last.at<TakenFor;

        static int Serial(string call) =>
            int.TryParse(System.MemoryExtensions.AsSpan(call,call.LastIndexOf(' ')+1),out int serial) ? serial : 1;

        // His own name, unless everybody knows who is talking. Under fire it
        // comes after the news, or not at all.
        void Introduce(Turn t,Team team)
        {
            bool first=t.Takes.Count==0;
            if (t.Takes.Count>2 || !Mistaken(t.Unit) && (clock-team.SpokeAt<NameAfter || !first && clock-team.NamedAt<NameAgainUnderFire) ||
                Name(t,t.Unit,t.Mood) is not { } name) return;
            t.Takes.Add(name);
            Append(t,first ? "{unit}." : "{unit}!");
            t.Introduced=true;
            t.Question=false;
        }

        // ---- the words ----

        static readonly string[] Winds={ "E","NE","N","NW","W","SW","S","SE" };
        static readonly string[] Numbers={ "two","three","four","five","six" };

        // World +y is north on the map. Bearings are told in eight points.
        static int Direction(Vector2 toward) => toward==Vector2.zero ? -1 :
            Mathf.RoundToInt((Mathf.Atan2(toward.y,toward.x)*Mathf.Rad2Deg+360)%360/45)%8;

        (string key,string target) Kind(in RadioCall call)
        {
            if (!call.Armour) return ("ContactInfantry","infantry");
            if (call.ContactKey is not int key || !game.OwnDesk.Contacts.TryGetValue(key,out var seen)) return ("ContactArmour","armour");
            return seen.Shape==Role.Tank ? ("ContactTank","tank") : seen.Armored ? ("ContactArmour","armour") : ("ContactTruck","truck");
        }

        // The deliveries that suit a moment. Nobody is relaxed under fire.
        static bool Fits(string state,string mood) => mood switch
        {
            "pinned" => state is "pinned" or "hit" or "contact" or "desperate",
            "contact" => state is "contact" or "hit" or "running",
            "moving" => state is "moving" or "calm",
            "calm" => state is "calm" or "relief",
            // Headquarters may stay calm when nobody else does.
            "command_urgent" => state is "command_urgent" or "command",
            _ => state==mood
        };

        float LastSaid(string words) => said.TryGetValue(words,out float at) ? at : Never;

        // One way to say it that suits the moment and that this man recorded with
        // these words in it: whichever the net has not heard for longest, and
        // none from the last two minutes, or, for news that can't wait, any but the
        // last answer's. The draw depends on the match and the
        // report alone, so a dry run picks the same line and another match others.
        bool Add(Turn t,string key,bool again=false,bool? held=null)
        {
            var all=bank[key];
            bool suited=false;
            VoiceBank.Line best=null;
            float oldest=0;
            uint highest=0;
            for (int i=0;i<all.Count;i++)
            {
                var line=all[i];
                bool fits=Fits(line.State,t.Mood);
                if (suited && !fits || again && line.Wording==answer || held is bool holds && line.Holds!=holds || !CanUse(t,line)) continue;
                // A recorded match rules out fallback moods even during its repeat pause.
                if (fits && !suited) { suited=true; best=null; }
                float last=LastSaid(line.Wording);
                // Two different reports can have exactly the same recorded words.
                if (line.English.Length==1) last=Mathf.Max(last,LastSaid(line.English[0]));
                if (!again && clock-last<RepeatAfter) continue;
                // One stumble in a transmission is a man, two are an act.
                if (line.Untidy && t.Wordings.Count>0) continue;
                uint draw=Hash((uint)(game.MatchSeed+t.Call.Serial)*31+(uint)key.Length,(uint)line.Variant);
                if (best!=null && (last>oldest || last==oldest && draw<highest)) continue;
                (best,oldest,highest)=(line,last,draw);
            }
            if (best==null) return false;
            // Some men recorded just one call per bearing. On renewed fire use the shorter bearing
            // if the same man's full report was heard more recently. Never drop the warning.
            if (again && key=="TakingFire" && Take(t,best,0) is { } full)
            {
                float last=LastSaid(full.Name);
                if (clock-last<RepeatAfter)
                    foreach (var brief in bank["From"])
                        if (CanUse(t,brief) && Take(t,brief,0) is { } take && LastSaid(take.Name)<last)
                        {
                            best=brief;
                            break;
                        }
            }
            for (int i=0;i<best.Spoken.Length;i++)
            {
                if (Take(t,best,i) is not { } take)
                {
                    // Only the name may be absent. A caller already has his own heading.
                    if (t.Named>=0 && t.Named!=t.Unit) t.Heading=$"{t.Speaker} to {Unit(t.Named).Call}";
                    continue;
                }
                t.Takes.Add(take);
                Append(t,best.English[i]);
                t.Question=best.Spoken[i][^1] is '?' or '？';
            }
            t.Wordings.Add(best.Wording);
            t.Untidy|=best.Untidy;
            t.We|=best.We;
            return true;
        }

        // Use the speaker's latest roll call. A vehicle reports one hull however many crew are fit.
        // What hits it hits the wounded man beside him as well.
        bool CanSayWe(Turn t)
        {
            if (t.Unit<0) return true; // Command.
            var g=Unit(t.Unit);
            return g.Stats.Human ? g.Present>1 : t.Call.Say==Say.Hit ? g.CrewSize>1 : !g.Reports.IsEmpty && g.CrewSize-g.Reports[0].Crew.Wounded>1;
        }

        bool CanUse(Turn t,VoiceBank.Line line)
        {
            if (line.We && !CanSayWe(t)) return false;
            if (line.Squad && Unit(t.Unit).Role is not (Role.Line or Role.Guard)) return false;
            if (line.Drives && Unit(t.Unit).Stats.Helicopter) return false;
            // A missing name can move to the heading if there are words left to say.
            for (int i=0;i<line.Spoken.Length;i++)
                if (Take(t,line,i)==null && (line.Spoken.Length==1 || !line.IsName(i))) return false;
            return true;
        }

        // This man saying one burst of a line with the words of this report in
        // it, or null if the report lacks a word or he never said it.
        VoiceBank.Take Take(Turn t,VoiceBank.Line line,int burst)
        {
            if (line.IsName(burst)) return Name(t,t.Named,line.State);
            return VoiceBank.Value(line.Spoken[burst],slot => Slot(t,slot)) is { } value ? bank.Find(t.Man,line,burst,value) : null;
        }

        // A unit's name that the net has not heard for two minutes, in the mood of the
        // words around it or the nearest this man recorded. The caption shows who
        // speaks, so a team does without. The command post has to say whom it means.
        VoiceBank.Take Name(Turn t,int unit,string mood)
        {
            if (unit<0) return null;
            string value=Unit(unit).Call.Replace(" ","");
            mood=mood switch { "hit" or "pinned" or "running" => "contact", "relief" or "tired" or "grief" or "moving" or "driving" => "calm", _ => mood };
            VoiceBank.Take found=null;
            (bool rested,int near,float rest) best=default;
            foreach (var line in bank["Name"])
            {
                if (line.State.StartsWith("command",System.StringComparison.Ordinal)!=t.Unit<0 || bank.Find(t.Man,line,0,value) is not { } take) continue;
                bool alike=(line.State is "calm" or "command")==(mood is "calm" or "command");
                float rest=t.Takes.Contains(take) ? -1 : clock-LastSaid(take.Name);
                var fit=(rested:rest>=RepeatAfter,near:line.State==mood ? 2 : alike ? 1 : 0,rest);
                if (found==null || fit.CompareTo(best)>0) (found,best)=(take,fit);
            }
            return best.rested || t.Unit<0 ? found : null;
        }

        // The word that goes into a gap of a line. Null when the report doesn't
        // hold it, which rules the wording out.
        string Slot(Turn t,string name)
        {
            float range=t.Call.Range;
            switch (name)
            {
                case "dir": return Direction(t.Call.Toward) is >=0 and var wind ? Winds[wind] : null;
                // Distances are told in steps of fifty metres. Halfway counts as the longer one.
                case "range": return range is >=25 and <275 ? (Mathf.FloorToInt(range/RangeStep+.5f)*RangeStep).ToString() : null;
                case "count": return t.Call.Count>=2 && t.Call.Count-2<Numbers.Length ? t.Call.Count.ToString() : null;
                case "target": return Kind(t.Call).target;
                case "place" when t.Place is { } point:
                    Town nearest=null;
                    foreach (var town in game.Towns)
                        if (nearest==null || (town.Center-point).sqrMagnitude<(nearest.Center-point).sqrMagnitude) nearest=town;
                    return nearest!=null && (nearest.Center-point).sqrMagnitude<200*200 ? nearest.Name.Replace(" ","") : null;
                default: return null;
            }
        }

        // The caption is what he said, spelled the way the map spells it.
        void Append(Turn t,string words)
        {
            if (t.Words.Length>0) t.Words.Append(' ');
            int start=t.Words.Length;
            VoiceBank.Fill(t.Words,words,slot => slot switch
            {
                "unit" => Unit(t.Named).Call,
                "dir" => Group.Compass[Direction(t.Call.Toward)],
                "range" => Slot(t,slot)+" m",
                "count" => Numbers[t.Call.Count-2],
                _ => bank.Caption(Slot(t,slot))
            });
            // A line whose opening name was left out begins with its second part.
            if (start<2 || t.Words[start-2] is '.' or '!' or '?') t.Words[start]=char.ToUpperInvariant(t.Words[start]);
        }

        static uint Hash(uint a,uint b)
        {
            uint h=a*2654435761u^b*2246822519u;
            h^=h>>15; h*=3266489917u; h^=h>>13; h*=668265263u;
            return h^h>>16;
        }

        static float Fraction(uint hash) => (hash>>8)*(1f/16777216f);

        public void Dispose()
        {
            game.OwnDesk.Net.Sent-=pending.Add;
            Hush();
        }
    }
}
