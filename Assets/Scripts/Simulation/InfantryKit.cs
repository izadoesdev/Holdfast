using UnityEngine;
using Arm = Siltline.Weapon;

namespace Siltline
{
    // Values used by the injury roll are game choices, not penetration tests. See ROSTER.md.
    internal sealed class Cartridge
    {
        internal readonly float Plated, Bare;

        internal Cartridge(float plated,float bare)
        {
            Plated=plated; Bare=bare;
        }
    }

    internal sealed class SmallArm
    {
        internal readonly string Name;
        internal readonly Cartridge Round;
        internal readonly int Capacity, Rpm;
        // Suppressed, or shut in by a muzzle cover: nobody finds the shooter by his flash.
        internal readonly bool Quiet;
        readonly (int threshold,int capacity) reserve;

        internal SmallArm(string name,Cartridge round,int capacity,int rpm=0,(int,int) reserve=default,bool quiet=false)
        {
            Name=name; Round=round; Capacity=capacity; Rpm=rpm; Quiet=quiet;
            this.reserve=reserve;
        }

        // Specialist issue uses the same handling and wound profile as the corresponding squad weapon.
        internal SmallArm(string name,SmallArm model) : this(name,model.Round,model.Capacity,model.Rpm,model.reserve,quiet:true) { }

        internal (int capacity,int swap) Feed(int stock) =>
            FireClock.Feed(reserve.capacity>0 && stock<=reserve.threshold ? reserve.capacity : Capacity);
    }

    internal enum NightAid : byte { None, Tube, Thermal }

    internal sealed class InfantryKit
    {
        // Low end of each scope for search. Binoculars scan two rows in
        // the recon sector, four when the observer must watch both flanks.
        internal static readonly Laws.Optic Binoculars=new(7,14), Watch=new(7,28),
            GunSight=new(3.4f,7), Mounted=new(3.4f,4), Guided=new(4,5,true);
        internal readonly Laws.Optic Scope, Rested;
        internal readonly float RiflePower,AimPower;
        internal readonly string Sight;
        internal readonly bool Plates;
        enum NightIssue { Individual, Selected, Shared }
        readonly NightIssue night;
        internal readonly SmallArm Rifle, SquadGun, MachineGun, Marksman;
        internal readonly LauncherSpec Launcher, LightLauncher;
        internal readonly LauncherSpec AirLauncher;
        readonly (string call,string unit) teamName;
        readonly SmallArm firstGun,raid,alternate;
        readonly Role alternateRole;
        readonly RifleFire rhythm;
        enum RifleFire { Aimed, Short, Pairs, Irregular }

        InfantryKit((string call,string unit) teamName,string sight,float riflePower,float scopePower,float aimPower,bool plates,NightIssue night,
            SmallArm rifle,RifleFire rhythm,SmallArm squadGun,SmallArm machineGun,SmallArm marksman,
            LauncherSpec launcher,LauncherSpec lightLauncher,LauncherSpec airLauncher,string raid,SmallArm firstGun=null,string raidMarksman=null,bool thermalRifle=false)
        {
            RiflePower=riflePower;
            Scope=new(scopePower,Mathf.CeilToInt(scopePower));
            Rested=new(scopePower,Mathf.CeilToInt(scopePower)-1);
            Sight=sight; AimPower=aimPower; Plates=plates; this.night=night;
            Rifle=rifle; this.rhythm=rhythm; SquadGun=squadGun; MachineGun=machineGun;
            this.firstGun=firstGun ?? machineGun;
            Marksman=marksman; Launcher=launcher; LightLauncher=lightLauncher; AirLauncher=airLauncher;
            this.teamName=teamName;
            this.raid=new SmallArm(raid,rifle);
            alternate=thermalRifle ? rifle : raidMarksman==null ? null : new SmallArm(raidMarksman,marksman);
            alternateRole=raidMarksman==null ? Role.Line : Role.Sniper;
        }

        static readonly Cartridge Hybrid=new(.07f,.09f); // 6.8×51
        static readonly Cartridge Small545=new(.05f,.08f); // 5.45×39
        static readonly Cartridge Small58=new(.055f,.085f); // 5.8×42
        static readonly Cartridge Short762=new(.052f,.09f); // 7.62×39
        static readonly Cartridge Long762=new(.07f,.095f); // 7.62×51
        static readonly Cartridge Rimmed=new(.07f,.095f); // 7.62×54R
        static readonly Cartridge Mauser=new(.07f,.095f); // 7.92×57

        static readonly InfantryKit US=new(("SEALs","Naval Special Warfare Development Group"),"M157",1,3.5f,8,true,NightIssue.Individual,
            new("M7",Hybrid,20,240,quiet:true),RifleFire.Aimed,new("M250",Hybrid,100,800,(50,50)),
            new("M240B",Long762,100,750),new("M110",Long762,20),LauncherSpec.Javelin,LauncherSpec.AT4,LauncherSpec.Stinger,"HK416");
        static readonly InfantryKit Russia=new(("Spetsnaz","Russian Army special forces"),"Reflex",1,4,1,true,NightIssue.Selected,
            new("AK-12",Small545,30,700),RifleFire.Short,new("RPK-74M",Small545,45,600),
            new("PKP",Rimmed,100,650),new("SVD",Rimmed,10),LauncherSpec.Kornet,LauncherSpec.RPG26,LauncherSpec.Igla,"AS Val",raidMarksman:"VSS");
        static readonly InfantryKit China=new(("Sea Dragons","Jiaolong Commandos"),"3×",3,4,3,true,NightIssue.Individual,
            new("QBZ-191",Small58,30,750),RifleFire.Pairs,new("QJB-201",Small58,100,750,(99,30)),
            new("QJY-201",Long762,100,700),new("QBU-191",Small58,30),LauncherSpec.PF98,LauncherSpec.PF89,LauncherSpec.QW2,"QCW-05");
        static readonly InfantryKit Rebels=new(("Raiders","Free Towns raiders"),"Iron sights",1,4,1,false,NightIssue.Shared,
            new("AKM",Short762,30,600),RifleFire.Irregular,new("RPK",Short762,40,600,(30,30)),
            new("PKM",Rimmed,100,650),new("Zastava M76",Mauser,10),LauncherSpec.RPG7,LauncherSpec.RPG7,LauncherSpec.FN6,"AKMS",
            new("RPD",Short762,100,650),thermalRifle:true);

        // Who carries what in a raid team, a game choice (docs/ROSTER.md). Whoever has a launcher on his back keeps his rifle in hand.
        internal const int RaidSeats=8;
        const int ChargeSeat=1, MarksmanSeat=3, GunSeat=4, AirSeat=6, ThermalSeat=7;
        internal static bool BearsCharge(int slot) => slot==ChargeSeat;
        internal LauncherSpec RaidShoulder(int slot) => slot switch { 2 or 5=>LightLauncher, AirSeat=>AirLauncher, _=>null };
        // One round each. The RPG-7 is loaded again and has its second round on the pack.
        internal int RaidLoad(int slot) => RaidShoulder(slot) is not { } tube ? 0 : tube==LauncherSpec.RPG7 ? 2 : 1;
        bool RaidVariant(int slot) => alternate!=null && slot==(alternateRole==Role.Sniper ? MarksmanSeat : ThermalSeat);
        internal static bool RaidVariant(Faction equipment,int slot) => For(equipment).RaidVariant(slot);
        // The device stays with its slot, even after a replacement or a change of leader.
        internal NightAid Night(Profile team,int slot)
        {
            if (!team.Human || slot<0) return NightAid.None;
            if (night==NightIssue.Individual || team.Raid && (night==NightIssue.Selected || !RaidVariant(slot))) return NightAid.Tube;
            if (night==NightIssue.Selected)
                return team.Recon || slot==0 || team.Member(slot).HandWeapon==Arm.Machinegun
                    ? NightAid.Tube : NightAid.None;
            if (team.Recon && slot==0) return NightAid.Tube;
            var member=team.Member(slot);
            if (team.Raid || team.Family==Role.Line && member.HandWeapon==Arm.Machinegun ||
                member.HandWeapon==Arm.Marksman || team.HandWeapon==Arm.Machinegun && Heavy(team.Family,member.Family,slot))
                return NightAid.Thermal;
            return NightAid.None;
        }
        internal static Role RaidMember(int slot) => slot switch { MarksmanSeat=>Role.Sniper, GunSeat=>Role.Guard, _=>Role.Line };

        internal static (string call,string unit) RaidTeam(Faction faction) => For(faction).teamName;

        internal static InfantryKit For(Faction equipment) => equipment switch
        {
            Faction.Union=>US, Faction.Frontier=>Russia, Faction.China=>China, Faction.FreeTowns=>Rebels
        };

        internal LauncherSpec IssuedLauncher(Role member) => Profile.Find(member)?.AirLauncher==true ? AirLauncher : Launcher;

        internal Laws.Optic Instrument(Role member,bool posted,bool lookout=false,bool squadGun=false)
        {
            var arm=Profile.Find(member)?.HandWeapon;
            if (arm==Arm.Marksman) return posted ? Rested : Scope;
            if (arm==Arm.Launcher && IssuedLauncher(member).Guided) return Guided;
            return posted || lookout ? Watch : arm==Arm.Machinegun && !squadGun ? GunSight : Laws.Eye;
        }

        internal SmallArm Weapon(Role team,Role member,int slot)
        {
            var unit=Profile.Find(team);
            if (unit?.Raid==true && RaidVariant(slot)) return alternate;
            return Profile.Find(member)?.HandWeapon switch
            {
                Arm.Marksman=>Marksman,
                Arm.Machinegun when team==Role.Line || unit?.Raid==true=>SquadGun,
                Arm.Machinegun when unit?.HandWeapon==Arm.Machinegun && slot==0=>firstGun,
                Arm.Machinegun=>MachineGun,
                _=>unit?.Raid==true ? raid : Rifle
            };
        }

        // A gun team's machine gun is a longer, heavier weapon than the squad gun, so the man who
        // carries it has a figure, reload parts and a muzzle of his own.
        internal bool Heavy(Role team,Role member,int slot) => Weapon(team,member,slot)==MachineGun;

        internal int RifleBurst(uint pick,FireMode mode,float distance) => rhythm switch
        {
            RifleFire.Aimed=>mode==FireMode.Rapid || distance<=35 && pick%3==0 ? 2 : 1,
            RifleFire.Short=>1+(int)(pick%4),
            RifleFire.Pairs=>pick%10==0 ? 3 : 1+(int)(pick%2),
            _=>1+(int)(pick%6)
        };
    }
}
