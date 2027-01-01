using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Lesson=Siltline.Commander.Lesson;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        ShortWar war;
        ShortWar.Opening warOpening;
        internal ShortWar War => war??=new ShortWar(SavedOptions.File("ShortWar.json"));
        internal bool WarBattle => warOpening is { Solo:false };
        internal MyArmy ChosenArmy { get; set; }

        internal void StartWar()
        {
            if (Lan.Active) return;
            SaveSetup();
            if (War.Start(SoloMatch(Setup),Environment.TickCount,ChosenArmy)) ContinueWar(false);
            else Notify("Could not save the war.");
        }

        internal void ContinueWar(bool regroup,MyArmy additions=null)
        {
            if (!War.Active || Lan.Active) return;
            district=ShortWar.Stages[War.Stage];
            StartChoice=BattleStart.Standard;
            Load(War.PrepareNextRules(),Panel.Field,opening:War.Continue(regroup,additions));
        }
    }

    internal sealed class ShortWar
    {
        internal static readonly IReadOnlyList<District> Stages=new[]{District.Foundry,District.RedSalt,District.Fallujah};
        internal const string Rule="The first two battles decide what each army brings to Fallujah, where victory wins the war.";

        [JsonObject(ItemRequired=Required.Always)]
        internal sealed class Vehicle
        {
            public int Order, Damage, CabHits;
            public Faction Equipment;
            public bool Captured;
            public HullPart Drive;
            public byte Wounds;
            internal Profile Model => Profile.Orders[Order];
            internal VehicleCrew Crew
            {
                get
                {
                    var crew=new VehicleCrew { Drive=Drive,CabHits=CabHits };
                    for (int seat=0;(Wounds>>seat)!=0;seat++) if ((Wounds&(1<<seat))!=0) crew.Wound(seat);
                    return crew;
                }
            }
            internal int Points => Crew.Repairs(Damage);
            internal bool Valid => (uint)Order<Profile.Orders.Length && (uint)Equipment<MatchRules.FactionCount &&
                !Model.Human && !Model.Attached && Model.Serves(Equipment) && CabHits>=0 &&
                (uint)Damage<Model.VehicleFor(Equipment).Durability && Wounds<1<<Model.PersonnelFor(Equipment) &&
                VehicleCrew.WheelIndex(Drive)<(Model.VehicleFor(Equipment).Plates?.Tyres ?? byte.MaxValue);

            internal void Deploy(Skirmish game,Force army,bool repaired)
            {
                var front=(game.Map.Layout.Middle-army.Yard).normalized;
                if (!game.FindBay(army,Model.Family,out var at,front:front,returning:true))
                    throw new InvalidOperationException("No room for "+Model.Name);
                var team=game.Add(army.Side,Model,Skirmish.NextCall(army,Model.Family,Model,Equipment),at,yardFront:front,
                    equipment:Equipment,damage:repaired ? 0 : Damage,crew:repaired ? default : Crew);
                if (Captured) team.EquipmentSide=-army.Side;
            }

            internal static Vehicle[] Survivors(Skirmish game,int side) => game.Teams(side)
                .Where(t=>!t.Stats.Human && !t.Stats.Attached && !t.Wiped && !t.Surrendered && !t.Safe &&
                    !t.Leader.HullFinished && !t.Leader.Scrapped && t.Leader.Flight?.Falling!=true)
                .Select(t=>new Vehicle { Order=t.Stats.OrderId,Equipment=t.Equipment,Captured=t.EquipmentSide!=side,Damage=t.Leader.Injuries,
                    Drive=t.Leader.Crew.Drive,CabHits=t.Leader.Crew.CabHits,Wounds=t.Leader.Crew.Wounds }).ToArray();
        }

        [JsonObject(ItemRequired=Required.Always)]
        internal sealed class Squad
        {
            public int Order, Vacant, Wounded;
            public string Call;
            internal Profile Model => Profile.Orders[Order];
            internal bool Valid => (uint)Order<Profile.Orders.Length && Model.Human && !Model.Attached &&
                !string.IsNullOrEmpty(Call) && (uint)(Vacant|Wounded)<1<<Model.Members &&
                Vacant!=(1<<Model.Members)-1 && (Vacant&Wounded)==0;

            internal static Squad[] Survivors(Skirmish game,int side)
            {
                var squads=new List<Squad>();
                foreach (var t in game.Teams(side))
                {
                    if (!t.Stats.Human || t.Stats.Attached || t.Party>=0 || t.Surrendered) continue;
                    var squad=new Squad { Order=t.Stats.OrderId,Call=t.Call };
                    foreach (var p in t.People)
                        if (p.Health is Condition.Dead or Condition.Unable) squad.Vacant|=1<<p.Slot;
                        else if (p.Health==Condition.Injured) squad.Wounded|=1<<p.Slot;
                    if (squad.Valid) squads.Add(squad);
                }
                return squads.ToArray();
            }
        }

        // The opening is immutable for the duration of a battle, including retries and films.
        [JsonObject(ItemRequired=Required.Always)]
        internal sealed class Opening
        {
            public Commander.Habit Leader;
            public Lesson Learned;
            public Vehicle[] Ours, Theirs;
            public VeteranRoster.Roll Roll;
            public bool Regroup;
            [JsonProperty(Required=Required.AllowNull)] public string Message;
            [JsonProperty(Required=Required.Default,DefaultValueHandling=DefaultValueHandling.Ignore)] public bool Solo;
            [JsonProperty(Required=Required.Default,NullValueHandling=NullValueHandling.Ignore)] public MyArmy.Plan Army;
            [JsonProperty(Required=Required.Default,NullValueHandling=NullValueHandling.Ignore)] public Squad[] Squads, EnemySquads;
            internal VeteranRoster Veterans;
            internal static Opening Battle(MyArmy army,MatchRules rules,Vale land)
            {
                var plan=army?.Snapshot();
                return plan?.Open(rules,land)==null ? null : new Opening { Solo=true,Army=plan,Roll=new(),
                    Ours=Array.Empty<Vehicle>(),Theirs=Array.Empty<Vehicle>() };
            }
            internal bool Continuing => Squads!=null;
            internal bool Valid => (uint)Leader<=(uint)Commander.Habit.Vale && (uint)Learned<=(uint)Lesson.Infantry &&
                (!Solo || Army!=null && !Continuing) && (Army==null || Army.Valid) &&
                (Continuing ? Army!=null && EnemySquads!=null && Squads.Concat(EnemySquads).All(s=>s?.Valid==true) : EnemySquads==null) &&
                Ours!=null && Theirs!=null && Ours.Concat(Theirs).All(v=>v?.Valid==true) && Roll?.Valid==true;

            internal Skirmish Build(Vale land,MatchRules rules,int seed,Battlefield ground,out VeteranRoster roster)
            {
                if (!Solo && (!rules.Towns || rules.Versus || rules.AiMask!=2 || rules.TeamCount!=2))
                    throw new InvalidOperationException("A short war needs two solo armies");
                var chosen=Army?.Open(rules,land,Continuing ? this : null);
                if (Army!=null && chosen==null) throw new InvalidDataException("Invalid opening army");
                var game=new Skirmish(land,rules,seed,ground,Regroup,chosen==null ? null : Deploy,campaign:!Solo);
                if (Solo) { roster=null; return game; }
                game.Resident.Style=Leader;
                game.Resident.Learned=Learned;
                if (Message!=null) game.OwnDesk.LogAt(0,DeskUpdate.Info,Message);
                if (chosen==null)
                {
                    foreach (var v in Ours) v.Deploy(game,game.Company,Regroup);
                    foreach (var v in Theirs) v.Deploy(game,game.Rival,false);
                }
                // A muster changes careers. Leave the pre-battle roll in the checkpoint and the film untouched.
                var roll=JsonConvert.DeserializeObject<VeteranRoster.Roll>(JsonConvert.SerializeObject(Roll));
                roster=new VeteranRoster(game,null,roll,Regroup,Squads);
                return game;

                void Deploy(Skirmish match,Force force,Town held)
                {
                    bool ours=force.Side==1;
                    var yard=ours ? chosen : MyArmy.EnemyYard(Solo ? match.Planner(force).Style : Leader,
                        force.Faction,rules,match.Map.Layout,Continuing);
                    if (Continuing)
                    {
                        foreach (var s in ours ? Squads : EnemySquads)
                            match.Muster(force,s.Model,vacant:s.Vacant,wounded:ours && Regroup ? 0 : s.Wounded);
                        foreach (var v in ours ? Ours : Theirs) v.Deploy(match,force,ours && Regroup);
                    }
                    yard.Deploy(match,force,held);
                }
            }
        }

        [JsonObject(ItemRequired=Required.Always)]
        sealed class Save
        {
            public int Version, Seed;
            public Faction Player, Rival;
            public Difficulty Difficulty;
            public List<bool> Wins;
            public Opening Next;
            internal MatchRules Rules => new(BattleMode.TownControl,rival:Difficulty,alderFaction:Player,thornFaction:Rival);
            internal bool Valid => Version==1 && (uint)Player<MatchRules.FactionCount && (uint)Rival<MatchRules.FactionCount &&
                (uint)Difficulty<=(uint)Difficulty.Veteran && Wins!=null && Wins.Count<=Stages.Count && Next?.Valid==true &&
                !Next.Solo && (Next.Army==null || Next.Army.Faction==Player && Next.Continuing==(Wins.Count>0) &&
                    (!Next.Continuing || Next.Army.Orders.Length==0 && Next.Squads.All(s=>s.Model.Serves(Player)) &&
                        Next.EnemySquads.All(s=>s.Model.Serves(Rival)))) &&
                (Wins.Count!=0 || Next.Learned==Lesson.None && Next.Ours.Length==0 && Next.Theirs.Length==0);
        }

        readonly string path;
        Save state;
        internal string Problem { get; private set; }
        readonly bool unread;
        internal ShortWar(string path)
        {
            this.path=path;
            state=VeteranRoster.ReadSave(path,"short war",Parse,out var problem,out unread);
            Problem=problem;

            static Save Parse(string text)
            {
                var saved=JsonConvert.DeserializeObject<Save>(text);
                if (saved?.Valid!=true || saved.Next.Army!=null && saved.Wins.Count==0 &&
                    saved.Next.Army.Open(saved.Rules,Vale.Load(Stages[0]))==null) return null;
                saved.Next.Roll.Counted();
                return saved;
            }
        }

        internal bool Active => state!=null && !Finished;
        internal int Stage => state?.Wins.Count ?? 0;
        internal bool Finished => Stage==Stages.Count;
        internal bool Won(int stage) => state.Wins[stage];
        internal District LastMap => Stages[Stage-1];
        internal string NextMapName => Active ? Vale.Title(Stages[Stage]) : null;
        internal Faction Player => state.Player;
        internal Faction Rival => state.Rival;
        internal int Seed => unchecked(state.Seed+Stage);
        internal string EnemyLeader => Commander.NameOf(state.Next.Leader);
        internal VeteranRoster.Roll Roster => state.Next.Roll;
        internal int Wounded => Roster.Ready.Count(v=>v.Health==Condition.Injured);
        internal int DamagedVehicles => state.Next.Ours.Count(v=>v.Points>0);
        internal int RepairPoints => state.Next.Ours.Sum(v=>v.Points);
        internal int CarriedVehicles => state.Next.Ours.Length;
        internal int EnemyVehicles => state.Next.Theirs.Length;
        internal IEnumerable<(Role role,Faction equipment)> Fleet(bool enemy) =>
            (enemy ? state.Next.Theirs : state.Next.Ours).Select(v=>(v.Model.Family,v.Equipment));
        internal IEnumerable<Role> Vehicles(bool enemy) => Fleet(enemy).Select(v=>v.role);
        internal Lesson Learned => state.Next.Learned;
        internal string LessonLine => state.Next.Message;
        static string Arm(Lesson lesson) => lesson switch
        {
            Lesson.Air=>"aircraft", Lesson.Armour=>"armour", Lesson.Artillery=>"artillery", _=>"infantry"
        };
        internal string Expect => Commander.Counter(Learned) switch
        {
            Role.AirDefense=>"Expect air defence.", Role.AntiArmor=>"Expect anti-tank teams.",
            Role.Specialist=>"Expect raiders after your guns.", Role.Guard=>"Expect more gunners.", _=>null
        };

        internal bool Start(MatchRules rules,int seed,MyArmy army=null)
        {
            var leader=Commander.DrawHabit(seed,0);
            var save=new Save { Version=1,Player=rules.AlderFaction,Rival=rules.FactionFor(-1),Difficulty=rules.Rival,
                Seed=seed,Wins=new(),Next=new Opening { Army=army?.Snapshot(),Leader=leader,Ours=Array.Empty<Vehicle>(),Theirs=Array.Empty<Vehicle>(),Roll=new() } };
            return (army==null || save.Next.Army.Open(save.Rules,Vale.Load(Stages[0]))!=null) && Store(save);
        }

        internal MatchRules PrepareNextRules() => state.Rules;
        internal bool CanReinforce => Active && state.Next.Continuing;
        internal MyArmy Yard() => CanReinforce ?
            new MyArmy(Player,PrepareNextRules(),carry:state.Next) { Name=state.Next.Army.Name } : null;

        internal Opening Continue(bool regroup,MyArmy additions=null)
        {
            if (!Active) throw new InvalidOperationException("No battle left");
            var next=state.Next;
            var army=next.Continuing && additions!=null ? additions.Snapshot() : next.Army;
            return new Opening { Army=army,Squads=next.Squads,EnemySquads=next.EnemySquads,Leader=next.Leader,Learned=next.Learned,Ours=next.Ours,Theirs=next.Theirs,
                Roll=next.Roll,Regroup=Stage>0 && regroup,Message=next.Message };
        }

        static Lesson Cause(BattleEvent e)
        {
            if (e.Cause is BattleCause.Drone or BattleCause.AirStrike || e.Actor.Role is Role.Apache or Role.BlackHawk) return Lesson.Air;
            if (e.Cause is BattleCause.Mortar or BattleCause.Artillery || e.Actor.Role is Role r && Profile.Indirect(r)) return Lesson.Artillery;
            return e.Actor.Role is Role role && !Profile.Find(role).Human ? Lesson.Armour : Lesson.Infantry;
        }

        internal bool RecordResult(Skirmish game,VeteranRoster roster)
        {
            if (!Active || game.Winner==0 || game.Map.Layout.Id!=Stages[Stage] || game.MatchSeed!=Seed ||
                game.Viewer!=1 || !game.Rules.Equals(PrepareNextRules()) || !roster.BelongsTo(game)) return false;
            if (roster.Summary==null && !roster.Finish(game)) return false;
            var lesson=game.BattleEvents.Where(e=>e.Actor.Side==1 && e.Victim.Side==-1 &&
                e.Kind is BattleOutcome.Killed or BattleOutcome.VehicleDestroyed)
                .GroupBy(Cause).OrderByDescending(g=>g.Count()).Select(g=>g.Key).FirstOrDefault();
            return Store(new Save { Version=state.Version,Seed=state.Seed,Player=Player,Rival=Rival,Difficulty=state.Difficulty,
                Wins=new(state.Wins){game.Winner==1},Next=new Opening { Leader=state.Next.Leader,Learned=lesson,
                    Message=lesson==Lesson.None ? null : $"{EnemyLeader.Split(' ')[1]} lost the most to your {Arm(lesson)} at {NextMapName}.",
                    Army=state.Next.Army==null ? null : new MyArmy.Plan { Version=1,Faction=Player,Name=state.Next.Army.Name,Orders=Array.Empty<int>() },
                    Squads=state.Next.Army==null ? null : Squad.Survivors(game,1),
                    EnemySquads=state.Next.Army==null ? null : Squad.Survivors(game,-1),
                    Ours=Vehicle.Survivors(game,1),Theirs=Vehicle.Survivors(game,-1),Roll=roster.FileRoll } });
        }

        internal bool Abandon() => Store(null);
        bool Store(Save next)
        {
            if (unread) return false;
            try
            {
                if (path!=null)
                {
                    if (next==null)
                    {
                        File.Delete(path+".bak");
                        File.Delete(path);
                    }
                    else VeteranRoster.Write(path,JsonConvert.SerializeObject(next));
                }
                state=next;
                Problem=null;
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
        }
    }
}
