using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal enum Effect { None, Limited, Full }

        // A purchase shows the issue. After deployment only the last report can say
        // which of those weapons still has a bearer and ammunition.
        internal struct Targets
        {
            internal Effect Foot,Armor,Air,Building;
            internal int Count => (Foot!=0?1:0)+(Armor!=0?1:0)+(Air!=0?1:0)+(Building!=0?1:0);

            // One weapon's remaining load against one fresh target, assuming direct hits.
            // A flank-only hit is useful, but cannot defeat the front plate.
            static void Include(ref Effect effect,int rounds,float damage=1,float strength=1)
            {
                if (rounds<=0 || damage<=0) return;
                if (rounds*damage>=strength) effect=Effect.Full;
                else if (effect==0) effect=Effect.Limited;
            }

            static VehicleSpec Tank => Profile.Find(Role.Tank).VehicleFor(Faction.Union);

            void ArmorHit(Weapon gun,byte caliber,bool blast,int rounds,LauncherSpec tube=null,BlastCharge charge=null)
            {
                if (rounds<=0 || Armor==Effect.Full) return;
                var tank=Tank;
                int hit=Shot.HullDamage(gun,caliber,blast,Role.Tank,tank,true,false,launcher:tube,charge:charge);
                Include(ref Armor,rounds,hit,tank.Durability);
                if (hit==0 && Shot.HullDamage(gun,caliber,blast,Role.Tank,tank,false,false,launcher:tube,charge:charge)>0)
                    Armor=Effect.Limited;
            }

            void Launcher(LauncherSpec weapon,int rounds)
            {
                if (weapon.Range<=0) return;
                if (weapon.Air) Include(ref Air,rounds,Shot.BaseDamage(Weapon.Launcher,false),Profile.Durability(Role.Apache));
                else ArmorHit(Weapon.Launcher,0,false,rounds,weapon);
            }

            void Blast(BlastCharge charge,int rounds)
            {
                if (charge!=null) Include(ref Building,rounds,charge.Breach);
            }

            internal static Targets Of(Profile unit,Faction army,Group group=null,int rounds=-1)
            {
                Targets result=default;
                if (unit.Unarmed || group!=null && (!group.HasReports || group.ReportedAt<0 || group.LostAt>=0)) return result;
                bool indirect=Profile.Indirect(unit.Family) && rounds!=0 && unit.RangeFor(army).max>0;
                if (indirect || unit.PilotsDrone && group?.FlightState!=DroneState.Refitting)
                {
                    int shells=indirect ? (rounds<0 ? unit.RoundCapacityFor(army) : rounds) : 1;
                    Include(ref result.Foot,shells);
                    Include(ref result.Armor,shells,indirect ?
                        Skirmish.VehicleBlastChance(true,0,Skirmish.VehicleBlastRange(true)) : Skirmish.DroneHullDamage,Tank.Durability);
                    result.Blast(Shell.ChargeFor(unit.Family),shells);
                }
                if (unit.Human)
                {
                    for (int i=0;i<unit.Members;i++)
                    {
                        var member=unit.Member(i,army);
                        if (group!=null && (group.Reports[i].At<0 || !group.Reports[i].CarriesStores)) continue;
                        if (unit.BearsCharge(i) && group?.ChargeSpent!=true) Include(ref result.Building,1);
                        if (unit.ShoulderFor(army,i) is { } tube)
                            result.Launcher(tube,group==null ? unit.ShoulderLoad(army,i) : group.Reports[i].BlastAmmo);
                        member=member.Sidearm;
                        int load=group==null ? member.StoresFor(army) : group.Reports[i].Ammo;
                        if (member.DirectRange>0 && Person.DirectWeapon(member,null)) Include(ref result.Foot,load);
                    }
                    return result;
                }

                var spec=unit.VehicleFor(army);
                if (spec==null || spec.ArmedRange<=0) return result;
                var hull=group==null ? default : group.Reports[0];
                if (group!=null && (hull.At<0 || !hull.CarriesStores)) return result;
                int ammo=group==null ? spec.Gun?.Capacity ?? 0 : hull.Ammo;
                int blast=group==null ? unit.BlastFor(army) : hull.BlastAmmo;
                if (ammo>0 && spec.Gun?.Range>0 && !spec.MissilesOnly)
                {
                    var gun=unit.MainWeapon;
                    if (Person.DirectWeapon(unit,null)) Include(ref result.Foot,ammo);
                    if (Person.DirectWeapon(unit,Tank))
                    {
                        result.ArmorHit(gun,spec.MainCaliber,false,ammo-blast);
                        result.ArmorHit(gun,spec.MainCaliber,true,blast);
                    }
                    // A rifle or a coaxial gun may fire opportunistically. Only a weapon
                    // the commander can post to guard airspace earns an aircraft sign.
                    if (unit.GuardsAirspace) Include(ref result.Air,ammo,1,Profile.Durability(Role.Apache));
                    result.Blast(BlastCharge.Of(gun,spec.MainCaliber,blast>0,unit.Helicopter),
                        gun==Weapon.Cannon ? blast : ammo);
                }
                foreach (var gun in spec.Secondary)
                {
                    if (gun.Seat<0 || gun.Gun.Range<=0 || gun.Gun.Capacity<=0) continue;
                    if (group!=null && hull.Crew.Occupant(gun.Seat)<0) continue;
                    int stock=group==null ? -1 : StationStock(hull,gun.Weapon);
                    if (stock<0) stock=gun.Weapon==Weapon.Launcher ? spec.MissileCapacity : gun.Gun.Capacity;
                    if (gun.CanEngage(false)) Include(ref result.Foot,stock);
                    var charge=BlastCharge.Of(gun.Weapon,unit.AuxCaliber,true,unit.Helicopter);
                    if (gun.CanEngage(true)) result.ArmorHit(gun.Weapon,unit.AuxCaliber,false,stock,charge:charge);
                    result.Blast(charge,stock);
                }
                return result;
            }
        }

        // What it can still hurt, in words. What it only scratches says so.
        string TargetWords(Targets targets)
        {
            string line=null;
            void Add(Effect effect,string what)
            {
                if (effect==Effect.None) return;
                if (effect==Effect.Limited) what=Join(what," a little");
                line=line==null ? Join("Can hurt ",what) : Join(line,", ",what);
            }
            Add(targets.Foot,"infantry");
            Add(targets.Armor,"armour");
            Add(targets.Air,"aircraft");
            Add(targets.Building,"buildings");
            return line;
        }
    }
}
