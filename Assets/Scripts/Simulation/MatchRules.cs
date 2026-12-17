namespace Siltline
{
    public enum Faction { Union, Frontier, FreeTowns }
    public enum BattleMode { Conquest, Holdout, Breakthrough, TownControl }
    public enum Difficulty { Easy, Regular, Veteran }
    public enum Ending { None, BasesLost, BasesTaken, AlderLost, ThornTaken, Held, Expired, TownsWon, TownsLost }

    public readonly struct MatchRules
    {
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
            Faction Next(int side) => side==change ? (Faction)(((int)current.FactionFor(side)+1)%3) : current.FactionFor(side);
            return new MatchRules(Mode,Minutes,Supplies,Rival,TownTarget,count>2 || ai!=2,
                Next(1),count,ai,Next(-1),Next(2),Next(-2));
        }

        // Ticks at 20 Hz. Veteran uses the original command timing.
        internal int ReviewInterval => Rival switch { Difficulty.Easy=>200, Difficulty.Regular=>150, _=>100 };
        internal int StaffDelay => Rival switch { Difficulty.Easy=>40, Difficulty.Regular=>20, _=>0 };
        public readonly int Minutes, Supplies;
        public readonly int TownTarget;
        readonly string townObjective;
        public bool Towns => Mode==BattleMode.TownControl;
        public int Deadline => Mode is BattleMode.Holdout or BattleMode.Breakthrough ? Minutes*1200 : 0;
        public static string Title(BattleMode mode) => mode==BattleMode.TownControl ? "Town Control" : mode.ToString();
        public string Objective => Mode switch
        {
            BattleMode.TownControl => townObjective,
            BattleMode.Holdout => "Hold FOB Alder until time runs out.",
            BattleMode.Breakthrough => "Take FOB Thorn before time runs out.",
            _ when TeamCount>2 => "Be the last army with a base.",
            _ => "Take every enemy FOB. Keep at least one."
        };

        public MatchRules(BattleMode mode, int minutes = 15, int supplies = 100, Difficulty rival = Difficulty.Veteran,
            int townTarget = Town.Standard, bool versus = false, Faction alderFaction = Faction.Union,
            int teamCount=2, int aiMask=-1, Faction? thornFaction=null, Faction birchFaction=Faction.FreeTowns,
            Faction flintFaction=Faction.Union)
        {
            TownTarget=townTarget is Town.Short or Town.Medium or Town.Long ? townTarget : Town.Standard;
            townObjective=$"Hold towns to score {TownTarget} points.";
            if (teamCount is <2 or >4) throw new System.ArgumentOutOfRangeException(nameof(teamCount));
            extraTeams=teamCount-2;
            Versus = versus || teamCount>2;
            AiMask=aiMask<0 ? (Versus ? 0 : 2) : aiMask;
            thorn=thornFaction??(alderFaction==Faction.Union ? Faction.Frontier : Faction.Union);
            birch=birchFaction;
            flint=flintFaction;
            AlderFaction = alderFaction;
            Rival = rival;
            Mode = teamCount>2 && mode is BattleMode.Breakthrough or BattleMode.Holdout ? BattleMode.TownControl : mode;
            Minutes = minutes;
            Supplies = supplies;
        }

        // Resolve captures together, before the clock. Losing the last friendly
        // base (or Alder in Holdout) takes precedence on simultaneous captures.
        internal Ending Resolve(int ticks, Force company, Force rival, int blueScore=0, int redScore=0)
        {
            if (Towns)
            {
                // Compare the complete second. A tie at the target plays on.
                if (blueScore==redScore || blueScore<TownTarget && redScore<TownTarget) return Ending.None;
                return blueScore>redScore ? Ending.TownsWon : Ending.TownsLost;
            }
            if (Mode == BattleMode.Holdout && company.Sites[0].Lost) return Ending.AlderLost;
            if (company.Bases == 0) return Ending.BasesLost;
            if (Mode == BattleMode.Breakthrough && rival.Sites[0].Lost) return Ending.ThornTaken;
            if (rival.Bases == 0) return Ending.BasesTaken;
            if (Deadline == 0 || ticks < Deadline) return Ending.None;
            return Mode == BattleMode.Holdout ? Ending.Held : Ending.Expired;
        }
    }
}
