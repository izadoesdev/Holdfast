using UnityEngine;

namespace Siltline
{
    // The guided battle. What happens in the battle finishes a lesson, never a click on its card, and nothing here
    // gives the player's army an order. The card has the words and the marks.
    internal sealed class Training
    {
        internal enum Step { Look, Select, Move, Recruit, House, Score, Tank, Supply, Done }
        // What a button of the card or the guide asks for. From First on, the lesson to go to.
        internal const int Resume=0, Replay=1, Skip=2, Leave=3, Show=4, Hurry=5, Dismiss=6, First=10;
        internal const string SoloOnly="Training is available in solo battles only.";
        const string Key="TrainingStep";
        // Seconds to read the four words of a finished lesson, at 238 words a minute.
        const float Nod=1.2f;
        // How long into any other battle its opening line may stand, in seconds.
        const int OpeningSeconds=180;

        readonly FieldGame play;
        Skirmish.Ambush ambush;
        Skirmish.TankGlimpse glimpse;
        bool running, hurried, sent, metEnemy;
        Vector2 focus;
        float praise, reading;
        int blocked, blockedAt, looked;

        internal Step Lesson { get; private set; }
        internal int Completed => (int)Lesson;
        internal int Count => (int)Step.Done;
        internal bool Available => play.Lan.Stage==LanStage.Idle;
        internal bool Active => running && Available;
        // This battle was made for the lessons. It stays so when they are over.
        internal bool Guided => ambush!=null;
        // The card still shows the lesson before this one, with its tick.
        internal bool Praising => praise>0;
        internal bool Panned { get; private set; }
        internal bool Zoomed { get; private set; }
        internal bool ScoreSeen { get; private set; }

        internal Training(FieldGame play)
        {
            this.play=play;
            Lesson=(Step)Mathf.Clamp(SavedOptions.Read(Key,0),0,Count);
        }

        // The enemy is one whose tank every army's launcher team stops in about a minute (docs/FORMULAS.md).
        internal static MatchRules Rules(Faction army) => new(BattleMode.TownControl,rival:Difficulty.Easy,
            alderFaction:army,thornFaction:army==Faction.FreeTowns ? Faction.Frontier : Faction.FreeTowns,guided:true);

        internal void Start()
        {
            if (!Available) return;
            if (!Guided) Lay();
            running=true;
            Go(Lesson);
        }

        void Lay() => ambush=new Skirmish.Ambush(play.Game,play.Game.Towns[0]);

        internal void Stop()
        {
            running=false;
            Slow();
        }

        // The battle is over or goes away.
        internal void End()
        {
            running=hurried=sent=metEnemy=false;
            ambush=null;
            glimpse=null;
        }

        internal void Go(Step step)
        {
            // A lesson with the tank needs one that still drives.
            if (step<=Step.Tank && ambush is { Stopped: true }) Lay();
            Lesson=step;
            Panned=Zoomed=ScoreSeen=false;
            praise=0;
            blocked=looked=0;
            // Two lines stay as long as two messages.
            reading=2*play.Prefs.Notices.Value;
            if (play.Rig!=null) focus=play.Rig.Focus;
            SavedOptions.Write(Key,(int)step);
            SavedOptions.Save();
        }

        // On to the next lesson that needs nothing from this one.
        internal void Pass()
        {
            // The score and the tank only have to be read. Then the lesson is done, not skipped.
            if (ToRead) { reading=0; return; }
            Go(Lesson switch
            {
                Step.Select => Step.Recruit,
                Step.Recruit => Step.Score,
                Step.Done => Step.Done,
                _ => Lesson+1
            });
        }

        // Time runs fast until the wait on the card is over.
        internal void Rush()
        {
            hurried=true;
            play.Act(Action.Speed,FieldGame.MaxSpeed);
        }

        void Slow()
        {
            if (hurried) play.Act(Action.Speed,1);
            hurried=false;
        }

        internal void Update(float dt)
        {
            if (play.Menu!=Panel.Field || play.Game.Winner!=0) return;
            if (Opening!=Cue.None) Begin();
            if (!Guided) return;
            ambush.Step();
            glimpse?.Step();
            if (!Active) return;
            // The house can fall. Another one has to do, or none is left that sees the road.
            if (Lesson<=Step.Tank && !ambush.Stopped && House is { Collapsed: true }) Lay();
            if (!play.Display.LessonWaits) Slow();
            if (Praising) praise-=dt;
            else if (Finished(dt))
            {
                if (Lesson==Step.Done) { running=false; return; }
                Go(Lesson+1);
                praise=Nod;
            }
        }

        // The two things that get a battle without lessons going: people into the first town, then the first reinforcement.
        internal enum Cue { None, Town, Recruit }
        internal Cue Opening
        {
            get
            {
                if (!Available || Active || play.Watching || metEnemy || play.Game.Seconds>=OpeningSeconds) return Cue.None;
                // Losing sight doesn't make this the opening again. Keep the preference for the next battle.
                var desk=play.Game.OwnDesk;
                metEnemy=desk.Contacts.Count>0 || desk.Units.Exists(static g=>g.Contact || g.UnderFire || g.LastFireReport>=0);
                return metEnemy || !play.Prefs.Tips.Enabled ? Cue.None : sent ? Cue.Recruit : Cue.Town;
            }
        }

        void Begin()
        {
            var game=play.Game;
            sent|=game.Rules.Towns ? Sent : game.OwnDesk.Units.Exists(static g=>g.Stats.CanCapture && g.Issued>0);
            if (sent && (game.Own.Count>game.OpeningCount || game.Own.Queue.Exists(static order=>order.Request==null && order.Destination==null)))
                DropCue();
        }

        // Whoever has done both, or doesn't want to be told, isn't told again. The settings bring the line back.
        internal void DropCue()
        {
            play.Prefs.Tips.Choose(0);
            SavedOptions.Save();
        }

        bool Finished(float dt)
        {
            var game=play.Game;
            switch (Lesson)
            {
                case Step.Look:
                    var rig=play.Rig;
                    Panned|=rig.Steered && rig.Focus!=focus;
                    Zoomed|=rig.ManuallyZoomed;
                    focus=rig.Focus;
                    return Panned && Zoomed;
                case Step.Select: return play.HasCombatInfantry || Marching().squad!=null;
                case Step.Move:
                    if (!Sent) return false;
                    // On the way they see what the next two lessons are for.
                    glimpse??=new Skirmish.TankGlimpse(game,ambush);
                    return Sighted ? (reading-=dt)<=0 : glimpse.Over;
                case Step.Recruit: return Team!=null || Ordered(Weapon)!=null;
                case Step.House: return House==null || Posted;
                case Step.Score:
                    ScoreSeen|=play.Display.ScoreOpen;
                    return ScoreSeen && (reading-=dt)<=0;
                case Step.Tank:
                    if (House==null || ambush.Stopped) return true;
                    if (!Posted) return false;
                    var gunner=Gunner(Team);
                    if (ambush.Tank==null)
                    {
                        if (gunner.AtPost) ambush.Send();
                    }
                    else if (game.Ticks-looked>=10)
                    {
                        looked=game.Ticks;
                        if (ambush.Masked(gunner)) { ++blocked; blockedAt=game.Ticks; }
                    }
                    return false;
                case Step.Supply:
                    foreach (var g in game.OwnDesk.Units) if (g.Supply is { Target: not null }) return true;
                    return false;
                default: return (reading-=dt)<=0;
            }
        }

        // Three seconds of holding fire because of our own people, and the last look at them is fresh.
        internal bool Blocked => blocked>=6 && play.Game.Ticks-blockedAt<6*Production.TicksPerSecond;

        internal static Profile Weapon => Profile.Orders[(int)Role.AntiArmor];
        internal Structure House => ambush.House;
        // The squads on their way to the first town have reported the enemy's tank.
        internal bool Sighted => glimpse is { Reported: true };
        internal Sighting? Glimpsed => glimpse?.Report;
        internal Section Distant => glimpse?.Tank;
        internal bool ToRead => ScoreSeen || Lesson==Step.Move && Sighted && Sent;
        // As many squads as the town takes have their order.
        bool Sent => Marching() is { squad: not null, more: false };
        internal Section Tank => ambush.Tank;

        // The street of a town a squad holds or is on its way to.
        internal static int Street(Group g,Town town) =>
            g.Stats.CanCapture && g.Ready ? town.BlockAt(g.Pending || g.EnRoute ? g.Destination : g.Position) : -1;

        // The town the player's infantry goes for, first one that is not theirs yet, and whether it takes a squad in
        // another street as well. Before anybody goes it is the first town.
        internal (int town,Group squad,bool more) Marching()
        {
            (int town,Group squad,bool more) found=default;
            var game=play.Game;
            for (int i=0;i<game.Towns.Count;i++)
            {
                var town=game.Towns[i];
                Group first=null;
                int streets=0;
                foreach (var g in game.OwnDesk.Units)
                {
                    int street=Street(g,town);
                    if (street<0) continue;
                    first??=g;
                    streets|=1<<street;
                }
                bool theirs=town.Owner==game.Viewer;
                if (first==null && (i>0 || theirs)) continue;
                bool more=!theirs && (streets&(streets-1))==0 && play.View.Observe(town).Required(game.Viewer)>1;
                if (first!=null && !theirs) return (i,first,more);
                found=(i,first,more);
            }
            return found;
        }

        // The next squad for that town: riflemen who are not on their way there, the nearest first.
        internal Group Squad
        {
            get
            {
                Group squad=null;
                var town=play.Game.Towns[Marching().town];
                foreach (var g in play.Game.OwnDesk.Units)
                    if (g.Role==Role.Line && play.Game.CanOrder(g) && Street(g,town)<0 && (squad==null ||
                        (g.Position-town.Center).sqrMagnitude<(squad.Position-town.Center).sqrMagnitude)) squad=g;
                return squad;
            }
        }

        // The launcher team whose gunner can still fire, first the one sent to the house.
        internal Group Team
        {
            get
            {
                Group team=null;
                foreach (var g in play.Game.OwnDesk.Units)
                    if (g.Role==Role.AntiArmor && play.Game.CanOrder(g) && Gunner(g)!=null &&
                        (team==null || g.Target==House?.Id)) team=g;
                return team;
            }
        }

        internal Person Gunner(Group team) =>
            System.Array.Find(play.Game.Sections(team.Side)[team.Id].People,static p=>p.Launcher && p.Mobile);

        // The team has its order for a house that looks down the road.
        internal bool Posted => Team is { Target:>=0 } team && ambush.Accept(play.Game.Map.Structures[team.Target]);

        internal Production Ordered(Profile unit)
        {
            foreach (var order in play.Game.Own.Queue)
                if (order.Stats==unit && order.Request==null && order.Destination==null) return order;
            return null;
        }
    }
}
