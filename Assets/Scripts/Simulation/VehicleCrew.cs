using UnityEngine;

namespace Siltline
{
    // One bit per paid crew member. Passengers keep their own section and wounds.
    internal struct VehicleCrew
    {
        internal byte Wounds { get; private set; }
        internal bool Hurt(int seat) => (Wounds & (1<<seat))!=0;
        internal bool DriverHurt => Hurt(0);
        internal bool GunnerHurt => Hurt(1);
        internal int Wounded
        {
            get
            {
                int count=0;
                for (int left=Wounds;left!=0;left&=left-1) ++count;
                return count;
            }
        }

        internal static string Station(Role role,int seat) => seat switch
        {
            0=>"Driver",
            _ when role==Role.Ambulance=>"Medic",
            _ when !Profile.Armored(role) && !Profile.Battery(role)=>"Assistant",
            1=>"Gunner", 2=>"Chief", _=>"Loader"
        };

        internal string Report(Profile stats)
        {
            if (Wounds==0) return "Crew fit";
            string names=null;
            for (int i=0;i<stats.Personnel;i++)
                if (Hurt(i)) names+=(names==null ? "" : ", ")+Station(stats.Family,i);
            return names+" hurt";
        }

        internal void Hit(int seats,int damage,int seat,uint roll)
        {
            // Small hits can stop at the plate. A penetration exposes one station.
            const uint penetration=5;
            if (roll%penetration>=damage) return;
            if ((uint)seat>=seats || Hurt(seat)) seat=(int)(roll/penetration%(uint)seats);
            Wounds|=(byte)(1<<seat);
        }

        // The repair detail treats one casualty per paid point, driver first.
        internal void Treat() => Wounds=(byte)(Wounds & (Wounds-1));

        internal int Reload(int ticks)
        {
            if (Wounds==0) return ticks;
            int missing=Wounded-(DriverHurt ? 1 : 0);
            return ticks+ticks*missing/2;
        }
    }

    internal sealed partial class Person
    {
        internal VehicleCrew Crew;
        internal bool CrewLost => Crew.Wounds!=0 && Crew.Wounds==(1<<Team.Stats.Personnel)-1;

        internal int StruckSeat(Battlefield map,Vector3 point)
        {
            if (Team.Vehicle?.Plates is not { } plates) return -1;
            if (Team.Vehicle.Gun!=null && point.y>=map.Natural(Position)+plates.Turret.min.y) return 1;
            return Vector2.Dot(point.Ground()-Position,Facing)>plates.Hull.center.x ? 0 : -1;
        }
    }

    public sealed partial class Skirmish
    {
        void StepCrew()
        {
            foreach (var hull in vehicles)
                if (hull.CrewLost && hull.Mobile && !hull.Team.Wiped) AbandonVehicle(hull);
        }

        void HashCrew(ref LanHash h)
        {
            foreach (var hull in vehicles)
                if (hull.Crew.Wounds!=0) { h.Add(hull.Key); h.Add((int)hull.Crew.Wounds); }
        }
    }
}
