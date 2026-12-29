using System.Collections.Generic;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // A section decides together. A separated member or someone still on the
        // stairs prevents a group surrender.
        Section SurrenderWitness(Section s)
        {
            int mobile=0, shaken=0;
            var leader=s.Leader;
            if (!leader.Mobile) return null;
            // First he has his mate out of the cab.
            if (leader.Rescues && leader.Passenger!=null) return null;
            if (s.Stats==Profile.Crewman)
                return NearbyInfantry(s) is Section enemy && NearbyInfantry(s,friendly:true)==null ? enemy : null;
            foreach (var p in s.People)
            {
                if (p.Health==Condition.Dead) continue;
                if (p.Inside && !p.Fighting || DistanceSquared(p.Position,leader.Position)>12*12) return null;
                if (!p.Mobile) continue;
                ++mobile;
                if (p.Shaken) ++shaken;
            }
            bool depleted=mobile*2<=s.People.Length;
            if (Ticks<s.EntryLostUntil)
            {
                if (!depleted && shaken*2<mobile) return null;
            }
            else if (!depleted || shaken<mobile || !leader.UnderFire(Ticks)) return null;

            return NearbyInfantry(s);
        }

        internal const int WitnessReach=16;

        // A radio contact or the player's camera cannot accept a surrender.
        Section NearbyInfantry(Section s,bool friendly=false)
        {
            var leader=s.Leader;
            foreach (var p in PeopleNear(leader.Position,WitnessReach,friendly ? Friends(s.Side) : Opponents(s.Side)))
            {
                if (p.Team.Hostile(s)==friendly || !p.Team.Stats.Human || !p.Mobile || s.Stats==Profile.Crewman && p.Team.Stats.Unarmed ||
                    p.Inside && (!p.WatchingPost && !p.Meets(leader) || p.Ducked) || DistanceSquared(p.Position,leader.Position)>WitnessReach*WitnessReach) continue;
                if (new Look(p,Ticks,true).Sees(Map,leader,retainWitness:false)) return p.Team;
            }
            return null;
        }

        bool CheckSurrender(Section s)
        {
            var witness=SurrenderWitness(s);
            if (witness==null) { s.BreakingSince=-1; return false; }
            if (s.BreakingSince<0) s.BreakingSince=Ticks;
            if (Ticks-s.BreakingSince<(Ticks<s.EntryLostUntil ? 1 : 2)*Production.TicksPerSecond) return false;
            var mate=s.Stats==Profile.Crewman ? s.Leader.patient : null;
            Surrender(s,witness);
            // Whoever he was seeing to goes with him.
            if (mate is { Mobile:false } && mate.LeftHull==s.Leader.LeftHull) Surrender(mate.Team,witness);
            return true;
        }

        // The section takes no further part. Its claims, its orders and every aim at it end here.
        void LeaveField(Section s)
        {
            foreach (var p in s.People)
            {
                if (p.Inside) p.Eject(Map,Ticks);
                p.ClearSeat();
                p.StandDown(Ticks);
            }
            s.Riding=s.Pickup=null;
            s.Landings=null;
            s.Safe=true;
            s.BreakingSince=-1;
            s.Garrison=null;
            s.Mission=null;
            s.ExitPost=null;
            s.ExitRally=null;
            s.Accepted=default;
            s.Destination=s.Position;
            s.LastReceived=Desk(s.Side).Units[s.Id].Issued;
            Retire(s,RadioFor(s.Side));
            foreach (var p in people)
                if (p.Target?.Team==s) p.DropContact(Ticks);
        }

        // Only allocate the final radio message once the decision is final.
        void Surrender(Section s,Section witness)
        {
            var point=s.Position;
            var keys=new List<int>(s.People.Length);
            foreach (var p in s.People)
                if (p.Health!=Condition.Dead) keys.Add(p.Key);
            s.Surrendered=true;
            LeaveField(s);
            int observedAt=Ticks;
            var payload=new LanHash(RadioEvent.Surrender);
            payload.Add(observedAt); payload.Add(point); payload.Add(keys.Count);
            foreach (int key in keys) payload.Add(key);
            RadioFor(witness.Side).Report(witness,Supported(witness),payload,()=>
            {
                foreach (var force in sides)
                {
                    if (Hostile(force.Side,witness.Side)) continue;
                    Desk(force.Side).ConfirmSurrender(keys,point,Ticks,observedAt,s.Stats==Profile.Crewman);
                    CeaseFire(force.Side);
                }
            });
        }

        // Fire orders on people who take no further part end, and so does what a drone last saw of them.
        void CeaseFire(int side)
        {
            var desk=Desk(side);
            foreach (var team in Teams(side))
                if (team.ForcedTarget is Sighting order && desk.Surrendered(order.Key))
                    EndTarget(team);
            if (Picture(side) is not BattlePicture picture) return;
            foreach (var drone in picture.Drones)
                if (drone.LastDroneReport is Sighting seen && desk.Surrendered(seen.Key))
                    drone.LastDroneReport=null;
        }
    }
}
