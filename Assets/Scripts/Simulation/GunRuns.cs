using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // How a gunship attacks: in fast with its nose on them, off to the side before it is over them, out, and in again from
        // another side, until nobody he knows of is left there, the rounds are gone or an order comes. At armour he launches
        // from far out, turns off at once and guides the missile in on the way.
        internal sealed partial class Aviation
        {
            // How near he would come to nose-on if he turned towards it now, and nothing if it lies inside his turning circle.
            static float LinedUp(Person pilot,Vector2 delta)
            {
                float speed=pilot.Velocity.magnitude, radius=speed/Laws.CombatTurn;
                if (speed==0) return delta.magnitude;
                var way=pilot.Velocity/speed;
                var side=Vector2.Perpendicular(way)*Mathf.Sign(BattleMath.SignedAngle(way,delta));
                return Mathf.Sqrt(Mathf.Max(0,(delta-side*radius).sqrMagnitude-radius*radius));
            }

            // How far he has to come round towards there, in degrees, positive to the left. The short way, unless only the long one
            // stays over the field.
            float RoundTo(Person pilot,Vector2 to)
            {
                float left=BattleMath.SignedAngle(pilot.Velocity,to), other=left-360*Mathf.Sign(left);
                // Turns are planned a hull's length from the edge, and half of that is left before it would stop him. So one that has
                // begun goes on.
                float spare=.5f*pilot.Team.Vehicle.Airframe.Length;
                if (Beyond(pilot,left)<spare) return left;
                if (Beyond(pilot,other)<spare) return other;
                // Neither gets him there. He comes right round first, to the side with more room.
                return Beyond(pilot,180)<Beyond(pilot,-180) ? 180 : -180;
            }

            // How far a turn by this angle, begun after flying on for a while, would take him out of the field.
            float Beyond(Person pilot,float angle,float seconds=0)
            {
                float speed=pilot.Velocity.magnitude, radius=speed/Laws.CombatTurn, side=Mathf.Sign(angle), beyond=0;
                if (speed==0) return 0;
                var way=pilot.Velocity/speed;
                var across=Vector2.Perpendicular(way)*side;
                // What he still flies straight on until he has rolled into it: nothing when he is banked that way already, twice as far
                // out of a turn the other way.
                float banked=Mathf.Clamp(Vector2.Dot(Pull(pilot),across)/(speed*Laws.CombatTurn),-1,1);
                var centre=pilot.Position+way*(speed*seconds+(1-banked)*Laws.RollIn(speed))+across*radius;
                for (float turned=0;turned<Mathf.Abs(angle)+30;turned+=30)
                {
                    var at=centre-Person.Rotate(across,side*Mathf.Min(turned,Mathf.Abs(angle)))*radius;
                    beyond=Mathf.Max(beyond,(at-Map.Size.Clamp(at,pilot.Team.Vehicle.Airframe.Length)).magnitude);
                }
                return beyond;
            }

            // On his way there, the last moment to turn off before the edge of the field.
            bool AtEdge(Person pilot,Vector2 to) => BattleMath.Angle(pilot.Velocity,to-pilot.Position)<15 && Beyond(pilot,180,.5f)>0 && Beyond(pilot,-180,.5f)>0;

            // Where he steers in a run, or null if there is nothing to attack like this.
            Vector2? AttackRun(Person pilot)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                bool ordered=team.ForcedTarget.HasValue;
                if (!team.Stats.Gunship || team.HoldFire || pilot.Crew.GunnerHurt || flight.Land || flight.Home || flight.Waits ||
                    team.PausedFor!=OrderPause.None || !pilot.Airborne && !ordered ||
                    !ordered && !Circles(team) && Landing.PadAt(team.Company,pilot.Goal)!=null) { flight.Running=false; return null; }
                // A new order, and he judges anew whether this is on his way.
                if (flight.RunOrder!=team.LastOrder) (flight.RunOrder,flight.Running)=(team.LastOrder,false);
                float wide=team.Vehicle.Speed/Laws.CombatTurn;
                if ((Ticks+pilot.ScanTurn)%(Production.TicksPerSecond/2)==0)
                {
                    var found=Prey(pilot,wide,out float range);
                    if (found is Sighting prey)
                    {
                        (flight.RunOn,flight.RunAt,flight.RunReach)=(prey.Key,prey.Position,range);
                        if (!flight.Running) (flight.Running,flight.RunOut)=(true,default);
                    }
                    flight.RunLost=!found.HasValue;
                }
                if (!flight.Running) return null;
                float reach=flight.RunReach, lined=LinedUp(pilot,flight.RunAt-pilot.Position);
                if (flight.RunOut!=default)
                {
                    if (lined<reach && !AtEdge(pilot,flight.RunOut) && LinedUp(pilot,flight.RunOut-pilot.Position)>0) return flight.RunOut;
                    flight.RunOut=default;
                }
                else if (pilot.Target?.Key==flight.RunOn && battle.SteeringMissile(pilot) || AtEdge(pilot,flight.RunAt) ||
                    TooNear(pilot,Laws.RunBreak(pilot.Velocity.magnitude,team.Vehicle.Airframe.Length)))
                {
                    // A target met en route gets one pass. Fly on to the destination instead of circling back.
                    if (flight.RunLost || !ordered && !Circles(team) && (flight.RunAt-pilot.Goal).sqrMagnitude>reach*reach) { flight.Running=false; return null; }
                    return flight.RunOut=RunExit(pilot,reach+wide);
                }
                // The nose goes where the gunner aims, so that the rockets do as well.
                return pilot.Target is { Airborne:false } aimed && (!aimed.Team.Armored || aimed.Key==flight.RunOn) &&
                    (aimed.Position-flight.RunAt).sqrMagnitude<=reach*reach &&
                    Vector2.Dot(aimed.Position-pilot.Position,pilot.Velocity)>0 ? aimed.Position : flight.RunAt;
            }

            // He turns off for the first of them that he would reach.
            bool TooNear(Person pilot,float near)
            {
                bool Reached(Vector2 at) => LinedUp(pilot,at-pilot.Position)<=near;
                if (Reached(pilot.Flight.RunAt)) return true;
                foreach (var seen in battle.Desk(pilot.Team.Side).Contacts.Values)
                    if (!seen.Airborne && seen.Located(Ticks) && (seen.Position-pilot.Position).sqrMagnitude<=near*near &&
                        Vector2.Dot(seen.Position-pilot.Position,pilot.Velocity)>0 && Reached(seen.Position)) return true;
                return false;
            }

            // Where he turns round for the next run: to the side on which he need not turn as far, inside the field and out of
            // reach of what is known against aircraft if he can.
            Vector2 RunExit(Person pilot,float far)
            {
                var flight=pilot.Flight;
                var from=(pilot.Position-flight.RunAt).normalized;
                if (from==default) from=-pilot.Facing;
                var way=pilot.Velocity.normalized;
                var best=(rank:(float.PositiveInfinity,true,true,true,float.PositiveInfinity),at:pilot.Position);
                foreach (float angle in exits)
                {
                    var wish=flight.RunAt+Person.Rotate(from,angle)*far;
                    var at=Map.Size.Clamp(wish,pilot.Team.Vehicle.Speed/Laws.CombatTurn);
                    var rank=(Beyond(pilot,RoundTo(pilot,at-pilot.Position)),LinedUp(pilot,at-pilot.Position)==0,at!=wish,UnderAirDefence(pilot,at),DangerClose/Mathf.Max(1,Passing(pilot,at))-Vector2.Dot(way,(at-pilot.Position).normalized)+Mathf.Abs(Mathf.Abs(angle)-120)/120);
                    if (rank.CompareTo(best.rank)<0) best=(rank,at);
                }
                return best.at;
            }

            // How near he comes to anybody reported if he turns off for that place now.
            float Passing(Person pilot,Vector2 to)
            {
                float speed=pilot.Velocity.magnitude, near=float.PositiveInfinity;
                const float step=.25f, turn=Laws.CombatTurn*Mathf.Rad2Deg*step;
                if (speed==0) return near;
                var way=pilot.Velocity/speed;
                // Half the time he takes to roll into the turn he still flies straight on.
                var at=pilot.Position+way*Laws.RollIn(speed);
                for (float t=0;t<Mathf.PI/Laws.CombatTurn;t+=step)
                {
                    foreach (var seen in battle.Desk(pilot.Team.Side).Contacts.Values)
                        if (!seen.Airborne && seen.Located(Ticks)) near=Mathf.Min(near,(seen.Position-at).sqrMagnitude);
                    way=Person.Rotate(way,Mathf.Clamp(BattleMath.SignedAngle(way,to-at),-turn,turn));
                    at+=way*(speed*step);
                }
                return Mathf.Sqrt(near);
            }

            [LanLocal("Constant")] static readonly float[] exits={120,-120,90,-90,150,-150,60,-60};

            static bool HasMissile(Person pilot) => HasStore(pilot,Weapon.Launcher);

            static bool HasStore(Person pilot,Weapon weapon)
            {
                for (int i=0;i<(pilot.Stations?.Length ?? 0);i++)
                    if (pilot.Stations[i].Ammo>0 && pilot.Team.Vehicle.Secondary[i].Weapon==weapon) return true;
                return false;
            }

            // Whom he attacks like this: the one he was told to, or somebody reported near where he was sent or ahead on the way
            // there. By himself he leaves those under air defence alone, and from a quiet hover behind cover he rises for a missile at armour first.
            Sighting? Prey(Person pilot,float wide,out float range)
            {
                var team=pilot.Team;
                var desk=battle.Desk(team.Side);
                var flight=pilot.Flight;
                bool rockets=HasStore(pilot,Weapon.Cannon), missiles=HasMissile(pilot);
                float gun=team.Vehicle.Gun.Range;
                // How far what he has against this one reaches, and nothing if he has nothing.
                float Reach(in Sighting seen) => seen.Airborne ? 0 : seen.Armored && missiles ? team.Vehicle.ArmedRange :
                    pilot.Ammo>0 && (!seen.Armored || pilot.DirectWeapon(seen.Vehicle)) || rockets && !seen.Armored ? gun : 0;
                range=0;
                if (team.ForcedTarget is Sighting order)
                {
                    range=Reach(order);
                    // Out of sight he flies one more run at where it was last seen.
                    return range==0 ? null : desk.Contacts.TryGetValue(order.Key,out var now) ? now : flight.Running ? null : order;
                }
                var way=pilot.Goal-pilot.Position;
                Sighting? best=null;
                var rank=(true,float.PositiveInfinity,int.MaxValue);
                bool armour=false, rifles=false;
                foreach (var seen in desk.Contacts.Values)
                {
                    if (seen.Airborne || desk.Surrendered(seen.Key) || !seen.Located(Ticks) || seen.Stats.Unarmed) continue;
                    var delta=seen.Position-pilot.Position;
                    float squared=delta.sqrMagnitude;
                    if (seen.Armored) armour|=missiles && squared<=team.Vehicle.ArmedRange*team.Vehicle.ArmedRange;
                    else rifles|=Look.InReach(squared,seen.SkyReach);
                    float reach=Reach(seen);
                    if (reach==0) continue;
                    bool same=flight.Running && (seen.Position-flight.RunAt).sqrMagnitude<=reach*reach;
                    var near=flight.RunOut==default ? flight.RunAt : pilot.Position;
                    // One he only meets on the way he leaves alone once he is past, and flies on to where he was sent.
                    if ((seen.Position-pilot.Goal).sqrMagnitude>reach*reach &&
                        (!same && squared>Laws.Square(reach+wide) || Vector2.Dot(way,delta)<=0)) continue;
                    var order2=(!same,same ? (seen.Position-near).sqrMagnitude : squared,seen.Key);
                    if (order2.CompareTo(rank)>=0 || UnderAirDefence(pilot,seen.Position)) continue;
                    (best,rank,range)=(seen,order2,reach);
                }
                return Low(pilot) && armour && !rifles && !flight.Running && pilot.Velocity.magnitude<Laws.LowSpeed ? null : best;
            }
        }
    }
}
