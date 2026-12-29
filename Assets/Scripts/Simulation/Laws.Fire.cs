using UnityEngine;

namespace Siltline
{
    // One weapon of a team or vehicle as far as a report goes. It names the team and not the man, so what a team's
    // people carry counts as the average of them.
    internal readonly struct Barrel
    {
        internal readonly Profile Team;
        internal readonly Faction Issue;
        internal readonly Weapon Kind;
        internal readonly VehicleGun Gun;
        internal readonly byte Caliber;
        internal readonly bool Blast;
        // On the gun of a nest or bunker.
        internal readonly bool Fixed;
        internal readonly LauncherSpec Launcher;
        internal bool Small => Laws.Small(Kind);
        internal BlastCharge Charge => BlastCharge.Of(Kind,Caliber,Blast,Team.Helicopter);

        internal Barrel(Profile team,Faction issue,int index,bool onGun)
        {
            Team=team; Issue=issue; Fixed=onGun; Gun=null; Caliber=0; Blast=false;
            Launcher=null;
            if (team.Human)
            {
                Kind=index>0 ? Weapon.Launcher : Weapon.Rifle;
                if (Kind==Weapon.Launcher) Launcher=LauncherSpec.For(issue,team.Family);
                return;
            }
            var hull=team.VehicleFor(issue);
            if (index==0)
            {
                Kind=team.MainWeapon;
                Gun=hull.Gun;
                Caliber=hull.MainCaliber;
                return;
            }
            var mount=hull.Secondary[index-1];
            Kind=mount.Weapon;
            // A missile through the main gun and one from the second rail wait for the same loader as the first.
            // Nobody mans a bow gun for certain.
            bool counted=mount.Exit==VehicleMount.Main || mount.Id==VehicleMount.MissileR;
            if (!counted && mount.Seat>=0) Gun=mount.Gun;
            if (Kind==Weapon.Cannon) (Caliber,Blast)=(team.AuxCaliber,true);
        }

        internal static int Count(Profile team,Faction issue) => !team.Human ? 1+team.VehicleFor(issue).Secondary.Length :
            team.AntiTankLauncher ? 2 : 1;
    }

    internal static partial class Laws
    {
        // Variance per axis in mrad². Service class proxies and calibration in FORMULAS.
        const float Ball=1000*6.8f/(600*36), BeltRadius=1000*7.5f/(600*36);
        const float Rifle=Ball*Ball, Belt=BeltRadius*BeltRadius*2/Mathf.PI;
        const float BeltKick=1; // Estimated variance of belt climb per round, in mrad².
        const float Hold=1.977f*1.977f, Bearing=3.328f*3.328f;
        const float GunSystem=.5f*.5f, Automatic=.5f*.5f, Resolution=Mathf.Deg2Rad*1000/60;
        internal const int SettledAim=3*Person.ContactInterval;

        // The squared radius is exponential. Condition on clearing the visible area
        // so a miss samples the very same distribution beyond the edge (Hajek §4.7).
        internal readonly struct Pattern
        {
            readonly float twiceVariance;
            internal readonly float Area;
            float RadiusSquared => Area/Mathf.PI;
            internal Pattern(float variance,float area)
            {
                twiceVariance=2*Mathf.Max(.000001f,variance);
                Area=area;
            }
            internal float MissChance => BattleMath.Exp(-RadiusSquared/twiceVariance);
            internal float Chance => 1-MissChance;
            internal Vector2 Miss(float roll,float turn)
            {
                float radius=Mathf.Sqrt(RadiusSquared-twiceVariance*BattleMath.Log(1-roll));
                float angle=2*Mathf.PI*turn;
                return new Vector2(BattleMath.Cos(angle)*radius,BattleMath.Sin(angle)*radius);
            }
        }

        internal static float StationaryChance(Weapon weapon,float distance,VehicleSpec target,Vector2 facing,Vector2 line) =>
            StationaryChance(weapon,distance,Small(weapon) ? ShotPath.ExposedChest :
                ShotPath.HullArea(target,facing,line));
        internal static float StationaryChance(Weapon weapon,float distance,Stance stance) =>
            StationaryChance(weapon,distance,ShotPath.FrontArea(stance));

        static float StationaryChance(Weapon weapon,float distance,float area) =>
            new Pattern(Variance(weapon,distance,area:area),area).Chance;

        // How far out a settled shot at somebody in the open still hits this often.
        internal static float RangeFor(Weapon weapon,Stance stance,float chance)
        {
            float near=0, far=1000;
            for (int i=0;i<24;i++)
            {
                float middle=(near+far)*.5f;
                if (StationaryChance(weapon,middle,stance)>chance) near=middle;
                else far=middle;
            }
            return near;
        }

        internal static bool Small(Weapon weapon) => weapon is Weapon.Rifle or Weapon.Machinegun or Weapon.Marksman or Weapon.MountedGun;
        static bool VehicleWeapon(Weapon weapon) => weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.MountedGun;
        internal static float Kilometres(Weapon weapon,float distance) =>
            distance*((VehicleWeapon(weapon) ? VehicleLibrary.RangeScale : Person.FootScale)/1000);
        internal static float Square(float x) => x*x;

        // One mrad at one kilometre spans one metre. Add independent variances,
        // including uncertainty in motion since the last observation.
        internal static float Variance(Weapon weapon,float distance,float prior=0,float motion=1,float strain=0,
            float fatigue=0,int aimTicks=SettledAim,int support=1,float optic=1,bool suppressing=false,float experience=0,float area=float.PositiveInfinity)
        {
            float range2=Square(Kilometres(weapon,distance));
            if (VehicleWeapon(weapon))
            {
                if (weapon==Weapon.MountedGun) return range2*(Belt+Hold*motion+BeltKick*prior*prior);
                // The tank figure already covers the whole system.
                float round=weapon==Weapon.Autocannon ? Automatic : 0;
                return range2*(round+GunSystem*(motion+prior*prior));
            }

            float pressure=Square(AimUnderPressure(strain));
            if (weapon==Weapon.Launcher) return range2*(47+330*range2)*pressure*motion;
            bool belt=weapon==Weapon.Machinegun;
            float hold=Hold*(Square(1+fatigue)+1)*.5f*pressure;
            // The six stress points give zero weight to a second position estimate.
            float search=weapon==Weapon.Marksman ? Bearing/(8*8) : Bearing+Square(Resolution/optic)-Resolution*Resolution;
            float settling=(SettledAim+Person.ContactInterval)/(float)(Mathf.Min(aimTicks,SettledAim)+Person.ContactInterval);
            // A uniform point on the visible disk has per-axis variance r²/4.
            // Locating its centre cannot cost more than a whole step.
            const float step=Skirmish.BodyGap*Skirmish.BodyGap/6;
            float sway=Mathf.Min(step,area/(4*Mathf.PI));
            float aim=Mathf.Max(sway,range2*hold*motion*Mathf.Sqrt(settling)/support)+
                range2*search*settling*motion*pressure/(1+experience);
            // Kick accumulates in angle. ShotPattern already follows relative motion.
            float recoil=prior*prior*range2*(belt ? BeltKick : Hold)/support;
            float sweep=suppressing ? Square(PassRadius)/4 : 0;
            return range2*(belt ? Belt : Rifle)+aim+recoil+sweep;
        }

        // WEG kinetic examples, in mm of steel. Apply the measured 30 mm
        // retention slope to comparable shapes (mass / frontal area scales with bore).
        const float DragLoss=.2006707f; // log(55 / 45) per km
        internal static float SteelAt(byte bore,float kilometres)
        {
            bool small=bore<=30;
            float steel=small ? 55*bore/30f : bore==115 ? 237 : 610;
            return steel*BattleMath.Exp(DragLoss*30/bore*((small || bore==115 ? 1 : 2)-kilometres));
        }

        // Effective head-on thickness includes the plate's built-in slope.
        // Only the additional aspect of the ray belongs in the cosine.
        internal static float Plate(VehicleSpec vehicle,Role role,bool front,bool side,bool turret)
        {
            if (vehicle.Armor==VehicleArmor.Light) return front ? role==Role.IFV ? 45 : 25 : side ? 25 : 15;
            if (side) return turret ? 153 : 79;
            if (!front) return 79*.5f;
            return vehicle.Build!="FreeTank" ? 450 : turret ? 242 : 102*2;
        }

        internal static byte ThroughPlate(VehicleSpec vehicle,Role role,byte bore,bool front,bool side,bool turret,float range,float cosine)
        {
            float available=SteelAt(bore,Kilometres(Weapon.Cannon,range))*cosine;
            float plate=Plate(vehicle,role,front,side,turret);
            if (available<=plate) return 0;
            // Constant work per mm gives v_out/v_in. Convert the residual
            // speed to the game's existing hull and crew scale.
            float fraction=Mathf.Sqrt(1-plate/available);
            return (byte)Mathf.Max(1,Mathf.RoundToInt(vehicle.Durability*(2f/3)*bore/120*fraction));
        }

        // How many people a hit takes away for good: the rest are treated in time. Dead for each hit over forty whole games.
        internal const float LostPerHit=.32f;

        // Hits a second on somebody, or on a hull from that side, crossing open ground in the weapon's sight, by the
        // chances and the rhythm the rules themselves fire with. Zero if it isn't for that target or doesn't reach so far.
        internal static float Hits(in Barrel barrel,VehicleSpec hull,bool side,float distance,float exposed=0)
        {
            if (hull==null && barrel.Kind==Weapon.Launcher) return 0;
            float area=hull==null ? ShotPath.StandingArea : barrel.Small ? exposed+(hull.Armored ? 0 : ShotPath.ExposedChest) :
                ShotPath.HullArea(hull,Vector2.right,side ? Vector2.up : Vector2.right);
            if (barrel.Team.Human)
            {
                float sum=0;
                for (int slot=0;slot<barrel.Team.Members;slot++)
                {
                    var member=barrel.Team.Member(slot,barrel.Issue);
                    // With nothing for the launcher about, its gunner fires his rifle.
                    if (barrel.Kind!=Weapon.Launcher) member=member.Sidearm;
                    else if (!member.AntiTankLauncher) continue;
                    if (!Person.DirectWeapon(member,hull,exposed>0)) continue;
                    sum+=Person.Hits(barrel.Team.Family,member.Family,slot,barrel.Issue,barrel.Fixed,area,distance,barrel.Launcher);
                }
                return sum/barrel.Team.Members;
            }
            if (barrel.Gun is not { } gun || distance>gun.Range || area<=0 ||
                !Person.DirectWeapon(barrel.Team,hull,exposed>0)) return 0;
            return gun.Sustained(distance)*(barrel.Kind==Weapon.Launcher ? LauncherSpec.Reliability :
                StringChance(barrel.Kind,distance,gun.Burst,area,gun:gun));
        }

        // The chance of one round, on average over a string by a settled shooter.
        internal static float StringChance(Weapon weapon,float distance,int rounds,float area,float optic=1,VehicleGun gun=null)
        {
            float sum=0;
            for (int i=0;i<rounds;i++)
                sum+=new Pattern(Variance(weapon,distance,gun?.Climb(i) ?? i,support:3,optic:optic,area:area),area).Chance;
            return sum/rounds;
        }
    }

    internal sealed partial class Person
    {
        // Hits a second by one settled man with his own weapon.
        internal static float Hits(Role team,Role member,int slot,Faction issue,bool onGun,float area,float distance,
            LauncherSpec launcher)
        {
            var kit=InfantryKit.For(issue);
            if (launcher!=null)
                return distance>launcher.Range ? 0 : launcher.Sustained*
                    (launcher.Guided ? LauncherSpec.Reliability : Laws.StringChance(Weapon.Launcher,distance,1,area));
            if (onGun) member=Role.Guard;
            if (distance>RangeAgainstInfantry(member,onGun)) return 0;
            bool belt=member==Role.Guard;
            var weapon=belt ? Weapon.Machinegun : member==Role.Sniper ? Weapon.Marksman : Weapon.Rifle;
            return Sustained(team,member,slot,issue,distance,onGun)*
                Laws.StringChance(weapon,distance,AimedString(team,member,distance,onGun).Burst,area,weapon==Weapon.Rifle ? kit.AimPower : 1);
        }
    }
}
