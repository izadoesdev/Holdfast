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
        // Thorn fields Union against either Frontier or the Free Towns.
        public readonly Faction AlderFaction;
        public bool FreeTowns => AlderFaction==Faction.FreeTowns;
        public Faction FactionFor(int side) => side>0 ? AlderFaction :
            AlderFaction==Faction.Union ? Faction.Frontier : Faction.Union;

        public MatchRules With(BattleMode? mode=null, int? minutes=null, int? supplies=null, Difficulty? rival=null,
            int? townTarget=null, bool? versus=null, Faction? alderFaction=null) =>
            new(mode??Mode, minutes??Minutes, supplies??Supplies, rival??Rival, townTarget??TownTarget,
                versus??Versus, alderFaction??AlderFaction);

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
            _ => "Take every enemy FOB. Keep at least one."
        };

        public MatchRules(BattleMode mode, int minutes = 15, int supplies = 100, Difficulty rival = Difficulty.Veteran,
            int townTarget = Town.Standard, bool versus = false, Faction alderFaction = Faction.Union)
        {
            TownTarget=townTarget is Town.Short or Town.Medium or Town.Long ? townTarget : Town.Standard;
            townObjective=$"Hold towns to score {TownTarget} points.";
            Versus = versus;
            AlderFaction = alderFaction;
            Rival = rival;
            Mode = mode;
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
