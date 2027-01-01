namespace Siltline
{
    // Saves and the lobby know a land by its number, so a number never moves and never comes back. 0 to 3 are taken.
    // A land is a number here, a row below and its survey, Field/<name>.
    public enum District { RedSalt=4, Foundry=5, Fallujah=6, Rimewater=7 }

    // What tells one land from another besides its survey.
    internal sealed class Land
    {
        internal readonly District Id;
        internal readonly string[] Towns;
        internal readonly string Route; // The three towns between the ends, in words.
        internal string Title, FirstOrder, Farm, Mill;
        // Sand and packed earth, or else asphalt, slabs and lawns.
        internal bool Desert;
        // It snows all day, and the falling flakes are what limits its Visibility.
        internal bool Snows;
        // Degrees north, the sun's own on 21 March or 15 October, and the hour a battle starts. Both suns then stand 12 to 13 degrees high.
        internal float Latitude, Declination, Morning, Celsius;
        // Metres one can see on such a day: light haze over the desert, more in an autumn city. And the share of its light
        // that the ground gives back in the picture, the median over its whole ground image.
        internal float Visibility, GroundShare;
        // Its colour, the mean of the same image at luminance 1.
        internal UnityEngine.Color Earth;
        // What walls get back from the ground before them. In a town that is paving and trodden earth, never a meadow.
        internal float GivenBack => UnityEngine.Mathf.Max(Laws.GivenBack,GroundShare);
        // The dry cut under one arterial road, how far it runs to either side, how far in from its start it reaches its depth,
        // and where a hull no longer gets across. Its twin lies opposite.
        internal (UnityEngine.Vector2 center,UnityEngine.Vector2 axis,int side,float start,float end,float ramp,float lip) Cut;

        Land(District id,params string[] towns) => (Id,Towns,Route)=(id,towns,$"{towns[1]}, {towns[2]} or {towns[3]}");
        internal static readonly Land[] All=System.Array.ConvertAll((District[])System.Enum.GetValues(typeof(District)),Row);
        // The summer clock has always turned at six. The winter sun sets
        // hours before that, so use its actual horizon for both halves of the clock.
        internal float Sunset { get; private set; }=18;
        static Land()
        {
            foreach (var field in All)
                if (field.Snows) field.Sunset=Laws.HourAt(field.Latitude,field.Declination,0);
        }
        internal float Dawn => 24-Sunset;
        internal float DayHour => Vale.DaylightSeconds/(Sunset-Dawn);
        internal float NightHour => (Vale.Day-Vale.DaylightSeconds)/(2*Dawn);
        internal bool Daytime(float hour) => hour>=Dawn && hour<Sunset;

        static Land Row(District id) => id switch
        {
            District.RedSalt => new(id,"West Wells","Quarry","Salt Market","Kilns","East Gate")
            {
                Title="Red Salt", FirstOrder="Select two squads, then right-click a town.", Farm="Well House", Mill="Salt Works",
                Desert=true, Celsius=30, Latitude=31, Morning=7, Visibility=10000, GroundShare=.376f, Earth=new(1.31f,.95f,.57f),
                // Span the two Salt Market side roads clear of the opening marches to the bazaar.
                Cut=(new(454,531),new(11,5),1,-34,44,11,5)
            },
            District.Foundry => new(id,"South Works","North Park","Union Square","Rail Yard","Heights")
            {
                Title="Foundry", FirstOrder="Take the town ahead, then bring more units.", Farm="Pump house", Mill="Machine shop",
                Celsius=12, Latitude=50, Declination=-8.4f, Morning=8, Visibility=5000, GroundShare=Laws.DarkLand, Earth=new(1.02f,1.02f,.72f),
                // The drain runs up to the retaining wall below the tower.
                Cut=(new(615,281),new(5,1),-1,-9,37,4,1)
            },
            District.Rimewater => new(id,"Hearth","Sawmill","High Bridge","Rail Halt","North Fold")
            {
                Title="Rimewater", FirstOrder="Take your village, then a crossing.", Farm="Forester’s house", Mill="Saw shed",
                // Midwinter. Reflected light and tint are measured by Art/rimewater.py.
                Celsius=-15, Latitude=51.56f, Declination=-23.44f, Morning=10.5f, Visibility=5000, Snows=true, GroundShare=.784f, Earth=new(.935f,1.013f,1.063f)
            },
            District.Fallujah => new(id,"West Bank","Old Bridge","Market Street","New Bridge","East Bank")
            {
                Title="Fallujah", FirstOrder="Take the nearest town, then both bridges.", Farm="Courtyard", Mill="Workshop",
                Desert=true, Celsius=30, Latitude=33.347f, Morning=7, Visibility=10000, GroundShare=.421f, Earth=new(1.25f,.97f,.59f)
            }
        };

        // A number from an old save or a packet that is no land any more opens the first one.
        internal static Land Of(District id)
        {
            foreach (var land in All) if (land.Id==id) return land;
            return All[0];
        }
    }

    public sealed partial class Vale
    {
        [System.Serializable]
        public partial struct Place
        {
            public float x,y;
            [System.NonSerialized] internal string name;
        }
        public Place[] towns;
        internal Land Land => Land.Of(Id);
        public static District Normalize(District id) => Land.Of(id).Id;
        public static string Title(District id) => Land.Of(id).Title;
        internal static UnityEngine.Vector3 Sun(District id,float hour) => Laws.SunAt(Land.Of(id).Latitude,Land.Of(id).Declination,hour);
        internal static float HourAt(District id,float height) => Laws.HourAt(Land.Of(id).Latitude,Land.Of(id).Declination,height);
    }

    // The first three ordinals are persisted in existing player preferences.
    public enum Faction { Union, Frontier, FreeTowns, China }
    public enum Difficulty { Easy, Regular, Veteran }
    // The weather of a battle as it is chosen: left to the draw, a clear day, or the land's own fog or dust wall for certain.
    public enum Sky { Drawn, Clear, Foul }
    public enum Ending { None, BasesLost, BasesTaken, AlderLost, ThornTaken, Held, Expired, TownsWon, TownsLost, GaveUp }

    public readonly struct MatchRules
    {
        public static readonly int FactionCount=System.Enum.GetValues(typeof(Faction)).Length;
        public static string FactionName(Faction faction) => faction switch
        {
            Faction.Union => "U.S.", Faction.Frontier => "Russia",
            Faction.FreeTowns => "Rebels", Faction.China => "China"
        };
        public readonly BattleMode Mode;
        public readonly Sky Sky;
        internal Skirmish.Contest Contest => Skirmish.Contest.Of(Mode);
        public readonly Difficulty Rival;
        public readonly bool Versus;
        // Two armies against two: west against east, each with the neighbour whose yard is nearest. Only with four armies.
        public readonly bool Pairs;
        public readonly Faction AlderFaction;
        readonly Faction thorn, birch, flint;
        readonly int extraTeams;
        public int TeamCount => 2+extraTeams;
        public readonly int AiMask;
        internal readonly int PreviousOpening;
        // Made for Learn to play.
        internal readonly bool Guided;
        internal bool RemembersOpening => Towns && TeamCount==2 && IsAI(-1);
        public bool FreeTowns => AlderFaction==Faction.FreeTowns;
        public static int SideAt(int index) => index switch { 0=>1, 1=>-1, 2=>2, 3=>-2, _=>0 };
        public static int IndexOf(int side) => side switch { 1=>0, -1=>1, 2=>2, -2=>3, _=>-1 };
        // An army alone is its own alliance. A pair has one number for both.
        internal static int Alliance(int side,bool pairs) => pairs ? System.Math.Sign(side) : side;
        public int Alliance(int side) => Alliance(side,Pairs);
        // Who fights whom. Everything that shoots, spots, storms, makes way or helps asks this.
        public bool Hostile(int a,int b) => Alliance(a)!=Alliance(b);
        // How many can win.
        internal int Parties => Pairs ? 2 : TeamCount;
        // The seats of a whole alliance, one bit each.
        internal int Friends(int side)
        {
            int seats=0;
            for (int i=0;i<TeamCount;i++) if (!Hostile(SideAt(i),side)) seats|=1<<i;
            return seats;
        }
        static readonly string[,] numbered=new string[FactionCount,4];
        public string ArmyName(int side)
        {
            if (!HasSide(side)) return "Neutral";
            var faction=FactionFor(side);
            int count=0,number=0;
            for (int i=0;i<TeamCount;i++)
            {
                int other=SideAt(i);
                if (FactionFor(other)!=faction) continue;
                ++count;
                if (other==side) number=count;
            }
            string name=FactionName(faction);
            return count<=1 ? name : numbered[(int)faction,number-1]??=$"{name} {number}";
        }
        internal string AllianceName(int alliance) => Pairs && alliance!=0 ?
            ArmyName(alliance)+" and "+ArmyName(2*alliance) : ArmyName(alliance);
        public bool HasSide(int side) => (uint)IndexOf(side)<TeamCount;
        public bool IsAI(int side) => (AiMask & (1<<IndexOf(side)))!=0;
        public Faction FactionFor(int side) => side switch
        {
            1=>AlderFaction, -1=>thorn, 2=>birch, -2=>flint, _=>throw new System.ArgumentOutOfRangeException(nameof(side))
        };

        internal bool SameArmies(in MatchRules other)
        {
            if (TeamCount!=other.TeamCount || Pairs!=other.Pairs) return false;
            for (int i=0;i<TeamCount;i++) if (FactionFor(SideAt(i))!=other.FactionFor(SideAt(i))) return false;
            return true;
        }

        public MatchRules With(BattleMode? mode=null, int? minutes=null, int? supplies=null, Difficulty? rival=null,
            int? townTarget=null, bool? versus=null, Faction? alderFaction=null, Faction? thornFaction=null, int? previousOpening=null,
            Sky? sky=null) =>
            new(mode??Mode, minutes??ChosenMinutes,
                supplies??Supplies, rival??Rival, townTarget??TownPreset,
                versus??Versus, alderFaction??AlderFaction, TeamCount, versus.HasValue ? -1 : AiMask,
                thornFaction ?? (alderFaction.HasValue && !Versus ? (Faction?)null : thorn), birch, flint, Pairs, previousOpening??PreviousOpening, Guided,
                sky??Sky);

        internal MatchRules Armies(int count,int ai,bool pairs=false) =>
            new(Mode,Minutes,Supplies,Rival,TownPreset,ai!=2,AlderFaction,count,ai,thorn,birch,flint,pairs,PreviousOpening,Guided,Sky);

        internal MatchRules WithFaction(int side,Faction faction) =>
            new(Mode,Minutes,Supplies,Rival,TownPreset,Versus,side==1?faction:AlderFaction,TeamCount,AiMask,
                side==-1?faction:thorn,side==2?faction:birch,side==-2?faction:flint,Pairs,PreviousOpening,Guided,Sky);

        public const Difficulty DefaultDifficulty=Difficulty.Regular;
        public static int DefaultMinutes(BattleMode mode) => Skirmish.Contest.Of(mode).DefaultMinutes;
        // Stock the yard with the stores that would arrive with a full reserve.
        public static int DefaultSupplies(BattleMode mode) =>
            DeliverySchedule.YardBeds*DeliverySchedule.Stores/DeliverySchedule.Recruits;
        // Carry a custom limit across mode changes. A preset follows the new mission.
        int? ChosenMinutes => Minutes==DefaultMinutes(Mode) ? null : Minutes;
        internal Difficulty DifficultyFor(int side) => IsAI(side) ? Rival : Difficulty.Veteran;
        public static float SupplyFraction(Difficulty difficulty) => difficulty switch
        {
            Difficulty.Easy=>.31f, Difficulty.Regular=>.63f, _=>1
        };
        // An Easy computer gets few people and no carrier. Neither side of the guided battle does.
        internal bool FullOpening(int side) => TeamCount==2 && !Guided && DifficultyFor(side)!=Difficulty.Easy;
        internal bool OpeningCarrier(Vale layout,int side) => FullOpening(side) && Contest.Carrier(layout);
        internal bool OpeningLauncher(Vale layout,int side) => FullOpening(side) && Contest.Launcher(layout);
        internal int OpeningRecruits => Supplies>=DefaultSupplies(Mode) ? DeliverySchedule.YardBeds :
            Supplies>=Profile.Roster[(int)Role.Line].Cost ? DeliverySchedule.FirstRecruits : 0;
        internal int OpeningSquads(int side) => Contest.OpeningSquads(this,side);
        internal int Share(int side,int full) => (int)System.Math.Round(full*SupplyFraction(DifficultyFor(side)));
        // The battle clock counts ticks in an int.
        internal const int ClockMinutes=int.MaxValue/1200;
        public readonly int Minutes, Supplies;
        // Saves and the lobby carry the two-army preset. Only the active target changes with seats.
        public readonly int TownPreset, TownTarget;
        internal readonly string FirstGoal, LastGoal, TownObjective;
        public bool Towns => Contest.Towns;
        internal bool ProtectedYards => Contest.ProtectedYards;
        internal static bool Supports(BattleMode mode,int armies) =>
            Skirmish.Contest.Of(mode) is { } contest && (armies==2 || !contest.Timed && !contest.Sandbox);
        public int Deadline => Contest.Timed ? Minutes*1200 : 0;
        public static string Title(BattleMode mode) => Skirmish.Contest.Of(mode).Title;
        internal string ObjectiveFor(int side,Vale layout) => Contest.Objective(this,side,layout);

        public MatchRules(BattleMode mode, int? minutes = null, int? supplies = null, Difficulty rival = Difficulty.Veteran,
            int townTarget = Town.Default, bool versus = false, Faction alderFaction = Faction.Union,
            int teamCount=2, int aiMask=-1, Faction? thornFaction=null, Faction birchFaction=Faction.FreeTowns,
            Faction flintFaction=Faction.China, bool pairs=false, int previousOpening=-1, bool guided=false, Sky sky=Sky.Drawn)
        {
            if (teamCount is <2 or >4) throw new System.ArgumentOutOfRangeException(nameof(teamCount));
            extraTeams=teamCount-2;
            Pairs=pairs && teamCount==4;
            Guided=guided;
            Sky=sky;
            TownPreset=townTarget is Town.Short or Town.Medium or Town.Long ? townTarget : Town.Standard;
            TownTarget=Town.GoalFor(TownPreset,Pairs ? 2 : teamCount);
            Versus = versus || teamCount>2;
            AiMask=aiMask<0 ? (Versus ? 0 : 2) : aiMask;
            thorn=thornFaction??(alderFaction==Faction.Union ? Faction.Frontier : Faction.Union);
            birch=birchFaction;
            flint=flintFaction;
            AlderFaction = alderFaction;
            Rival = rival;
            Mode = Supports(mode,teamCount) ? mode : BattleMode.TownControl;
            (FirstGoal,LastGoal)=Skirmish.Contest.Of(Mode).Goals(TownTarget);
            TownObjective=FirstGoal==null ? null : FirstGoal+" "+LastGoal;
            Minutes = minutes??DefaultMinutes(Mode);
            Supplies = supplies??DefaultSupplies(Mode);
            PreviousOpening=-1;
            if (RemembersOpening) PreviousOpening=previousOpening;
        }

        internal int FirstTown => Contest.FirstTown;
        internal int TownCount(Vale layout) => Contest.TownCount(layout.towns.Length);
    }
}
