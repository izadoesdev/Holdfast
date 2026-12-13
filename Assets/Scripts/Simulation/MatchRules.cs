namespace Siltline
{
    public enum BattleMode { Conquest, Holdout, Breakthrough }
    public enum Difficulty { Easy, Regular, Veteran }
    public enum Ending { None, BasesLost, BasesTaken, AlderLost, ThornTaken, Held, Expired }

    public readonly struct MatchRules
    {
        public readonly BattleMode Mode;
        public readonly Difficulty Rival;
        // Ticks at 20 Hz. Veteran preserves the original commander's timing and roster.
        internal int ReviewInterval => Rival switch { Difficulty.Easy=>200, Difficulty.Regular=>150, _=>100 };
        internal int StaffDelay => Rival switch { Difficulty.Easy=>40, Difficulty.Regular=>20, _=>0 };
        internal int Excavators => (int)Rival;
        public readonly int Minutes, Supplies;
        public int Deadline => Mode == BattleMode.Conquest ? 0 : Minutes*1200;
        public string Objective => Mode switch
        {
            BattleMode.Holdout => "Hold FOB Alder until time runs out.",
            BattleMode.Breakthrough => "Take FOB Thorn before time runs out.",
            _ => "Take every enemy FOB. Keep at least one."
        };

        public MatchRules(BattleMode mode, int minutes = 15, int supplies = 100, Difficulty rival = Difficulty.Veteran)
        {
            Rival = rival;
            Mode = mode;
            Minutes = minutes;
            Supplies = supplies;
        }

        // Resolve captures together, before the clock. Losing the last friendly
        // base (or Alder in Holdout) takes precedence on simultaneous captures.
        internal Ending Resolve(int ticks, Force company, Force rival)
        {
            if (Mode == BattleMode.Holdout && company.Sites[0].Lost) return Ending.AlderLost;
            if (company.Bases == 0) return Ending.BasesLost;
            if (Mode == BattleMode.Breakthrough && rival.Sites[0].Lost) return Ending.ThornTaken;
            if (rival.Bases == 0) return Ending.BasesTaken;
            if (Deadline == 0 || ticks < Deadline) return Ending.None;
            return Mode == BattleMode.Holdout ? Ending.Held : Ending.Expired;
        }
    }
}
