namespace Siltline
{
    // The first three ordinals are persisted in existing player preferences.
    public enum Faction { Union, Frontier, FreeTowns, China }
    public enum BattleMode { Conquest, Holdout, Breakthrough, TownControl }
    public enum Difficulty { Easy, Regular, Veteran }
    public enum Ending { None, BasesLost, BasesTaken, AlderLost, ThornTaken, Held, Expired, TownsWon, TownsLost }

    public readonly struct MatchRules
    {
        public const int FactionCount=(int)Faction.China+1;
        public static string FactionName(Faction faction) => faction switch
        {
            Faction.Union => "U.S.", Faction.Frontier => "Russia",
            Faction.FreeTowns => "Rebels", Faction.China => "China",
            _ => throw new System.ArgumentOutOfRangeException(nameof(faction))
        };
        public readonly BattleMode Mode;
        public readonly Difficulty Rival;
        public readonly bool Versus;
        public readonly Faction AlderFaction;
        readonly Faction thorn, birch, flint;
        readonly int extraTeams;
        public int TeamCount => 2+extraTeams;
        public readonly int AiMask;
        public bool FreeTowns => AlderFaction==Faction.FreeTowns;
        public static int SideAt(int index) => index switch { 0=>1, 1=>-1, 2=>2, 3=>-2, _=>0 };
        public static int IndexOf(int side) => side switch { 1=>0, -1=>1, 2=>2, -2=>3, _=>-1 };
        public static string TeamName(int side) => side switch
        {
            1=>"Alder", -1=>"Thorn", 2=>"Birch", -2=>"Flint", _=>"Neutral"
        };
        public bool HasSide(int side) => (uint)IndexOf(side)<TeamCount;
        public bool IsAI(int side) => (AiMask & (1<<IndexOf(side)))!=0;
        public Faction FactionFor(int side) => side switch
        {
            1=>AlderFaction, -1=>thorn, 2=>birch, -2=>flint, _=>throw new System.ArgumentOutOfRangeException(nameof(side))
        };

        public MatchRules With(BattleMode? mode=null, int? minutes=null, int? supplies=null, Difficulty? rival=null,
            int? townTarget=null, bool? versus=null, Faction? alderFaction=null, Faction? thornFaction=null) =>
            new(mode??Mode, minutes??Minutes, supplies??Supplies, rival??Rival, townTarget??TownTarget,
                versus??Versus, alderFaction??AlderFaction, TeamCount, versus.HasValue ? -1 : AiMask,
                thornFaction ?? (alderFaction.HasValue && !Versus ? (Faction?)null : thorn), birch, flint);

        internal MatchRules Armies(int count,int ai,int change=0)
        {
            var current=this;
            Faction Next(int side) => side==change ? (Faction)(((int)current.FactionFor(side)+1)%FactionCount) : current.FactionFor(side);
            return new MatchRules(Mode,Minutes,Supplies,Rival,TownTarget,count>2 || ai!=2,
                Next(1),count,ai,Next(-1),Next(2),Next(-2));
        }

        // Ticks at 20 Hz. Veteran uses the original command timing.
        internal int ReviewInterval => Rival switch { Difficulty.Easy=>200, Difficulty.Regular=>150, _=>100 };
        internal int StaffDelay => Rival switch { Difficulty.Easy=>40, Difficulty.Regular=>20, _=>0 };
        public const int MaxMinutes=90, MaxSupplies=1000;
        public readonly int Minutes, Supplies;
        public readonly int TownTarget;
        readonly string townObjective;
        public bool Towns => Mode==BattleMode.TownControl;
        internal bool ProtectedYards => Mode!=BattleMode.Conquest;
        static bool Timed(BattleMode mode) => mode is BattleMode.Holdout or BattleMode.Breakthrough;
        // The pickup windows and East Gate crossing each have one attacker and one defender.
        internal static bool Supports(BattleMode mode,int armies) => armies==2 || !Timed(mode);
        public int Deadline => Timed(Mode) ? Minutes*1200 : 0;
        public static string Title(BattleMode mode) => mode==BattleMode.TownControl ? "Town Control" : mode.ToString();
        public string Objective => ObjectiveFor(1);
        internal string ObjectiveFor(int side,Vale layout=null) => Mode switch
        {
            BattleMode.TownControl => townObjective,
            BattleMode.Holdout => side==1 ? $"Bring two groups from {Town.District(layout)[0].name} to Alder by truck." :
                $"Stop Alder bringing two groups home from {Town.District(layout)[0].name}.",
            BattleMode.Breakthrough => side==1 ? $"Hold a route and get two squads through {Town.District(layout)[4].name}." :
                $"Block the crossing at {Town.District(layout)[4].name} or cut Alder’s route.",
            _ when TeamCount>2 => "Be the last army with a headquarters.",
            _ => "Seize the enemy headquarters. Keep yours."
        };

        public MatchRules(BattleMode mode, int minutes = 15, int supplies = 100, Difficulty rival = Difficulty.Veteran,
            int townTarget = Town.Standard, bool versus = false, Faction alderFaction = Faction.Union,
            int teamCount=2, int aiMask=-1, Faction? thornFaction=null, Faction birchFaction=Faction.FreeTowns,
            Faction flintFaction=Faction.China)
        {
            TownTarget=townTarget is Town.Short or Town.Medium or Town.Long ? townTarget : Town.Standard;
            townObjective=$"Lead in blocks to score. First to {TownTarget} wins.";
            if (teamCount is <2 or >4) throw new System.ArgumentOutOfRangeException(nameof(teamCount));
            extraTeams=teamCount-2;
            Versus = versus || teamCount>2;
            AiMask=aiMask<0 ? (Versus ? 0 : 2) : aiMask;
            thorn=thornFaction??(alderFaction==Faction.Union ? Faction.Frontier : Faction.Union);
            birch=birchFaction;
            flint=flintFaction;
            AlderFaction = alderFaction;
            Rival = rival;
            Mode = Supports(mode,teamCount) ? mode : BattleMode.TownControl;
            Minutes = minutes;
            Supplies = supplies;
        }

        internal int FirstTown => Mode==BattleMode.Breakthrough ? 1 : 0;
        internal int TownCount(Vale layout) => Mode switch
        {
            BattleMode.Conquest=>0,
            BattleMode.Holdout=>1,
            _=>Town.District(layout).Length-FirstTown
        };
    }

    public sealed partial class Force
    {
        internal const int RallySeconds=90;
        internal int OverrunAt=-1;
        internal int CommandLeft(int ticks) => !Sites[0].Lost ? RallySeconds : Bases==0 ? 0 :
            System.Math.Max(0,RallySeconds-System.Math.Max(0,ticks-OverrunAt)/20);
        internal bool InCommand(int ticks)
        {
            if (!Sites[0].Lost) OverrunAt=-1;
            else if (OverrunAt<0) OverrunAt=ticks;
            return CommandLeft(ticks)>0;
        }
    }
}
