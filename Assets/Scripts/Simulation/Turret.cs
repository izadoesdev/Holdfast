using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Degrees a second at which a gun turns next, on its way to a mark `turn` degrees off that moves at `drift` itself. It
        // gains speed at `gain` a second, holds its rate, and brakes so that it stops on the mark: n ticks of braking cover
        // gain × dt² × n(n+1)/2. Never faster than the mark is far.
        internal static float Slew(float speed,float turn,float drift,float rate,float gain,float dt)
        {
            if (dt<=0) return speed;
            float left=turn-drift*dt, notch=gain*dt, far=Mathf.Abs(left);
            float close=Mathf.Min(far/dt,notch*(Mathf.Sqrt(.25f+2*far/(notch*dt))-.5f));
            return Mathf.MoveTowards(speed,Mathf.Clamp(drift+Mathf.Sign(left)*close,-rate,rate),notch);
        }

        // Seconds from rest to rest over that many degrees.
        internal static float SlewTime(float turn,float rate,float gain) =>
            turn<rate*rate/gain ? 2*Mathf.Sqrt(turn/gain) : turn/rate+rate/gain;
    }

    // One axis of a gun, and where its mark was the tick before.
    [LanState]
    internal struct GunDrive
    {
        const float Tolerance=.1f; // degrees off the mark at which it is laid
        internal float Speed;
        internal Vector2 Mark;
        // Pointing along the hull it is locked to it and goes round with it. Everywhere else it stays steady over the ground.
        internal bool Locked;

        // carried: the degrees the hull turned this tick. Speed counts from the hull while the turret is locked to it.
        internal void Lock(ref Vector2 facing,Vector2 hull,float carried,float rate,float gain)
        {
            if (!Locked) Speed-=carried/Skirmish.Step;
            Locked=true;
            Mark=default;
            Speed=Laws.Slew(Speed,BattleMath.SignedAngle(Person.Rotate(facing,carried),hull),0,rate,gain,Skirmish.Step);
            facing=Person.Rotate(facing,carried+Speed*Skirmish.Step);
        }

        internal void Unlock(float carried)
        {
            if (Locked) Speed+=carried/Skirmish.Step;
            Locked=false;
        }

        internal bool Turn(ref Vector2 facing,Vector2 mark,float rate,float gain)
        {
            float drift=Mark==default ? 0 : BattleMath.SignedAngle(Mark,mark)/Skirmish.Step;
            // Further than the gun could follow, it is another mark.
            if (Mathf.Abs(drift)>rate) drift=0;
            Mark=mark;
            float turn=BattleMath.SignedAngle(facing,mark);
            Speed=Laws.Slew(Speed,turn,drift,rate,gain,Skirmish.Step);
            facing=Person.Rotate(facing,Speed*Skirmish.Step);
            return Mathf.Abs(turn-Speed*Skirmish.Step)<=Tolerance;
        }
    }

    // What the crew of a turret looks at while there is nobody to aim at.
    internal enum Gaze : byte { Ahead, Sector, Street, Contact }

    internal sealed partial class Person
    {
        internal Vector2 TurretFacing, PreviousTurret;
        internal float GunSlope;
        internal GunDrive Turret;
        // Whatever it looks at it finishes looking at, unless something more urgent turns up.
        internal Gaze Gaze;
        internal Vector2 WatchBearing;
        internal int WatchUntil;
        // The gun stays where an enemy was for as long as somebody ducking behind a wall takes to show himself again.
        const int WatchContact=5*Production.TicksPerSecond;
        // How far down his road the gunner looks, and how far to either side he sees from there without turning the gun.
        const float RoadSector=40, SectorHalf=15;

        internal void Watch(Gaze gaze,Vector2 toward,int until) => (Gaze,WatchBearing,WatchUntil)=(gaze,toward,until);

        // The BMP-3 aft roof leaves swing into the turret's rear arc.
        internal bool ClearsHatches(int tick) => Team.Vehicle.Build!="RivalIFV" || Team.Gate<=0 && Team.GateRequest!=tick;
        // The commander can work the drive from his seat when the gunner is missing.
        internal float TraverseRate => Team.Vehicle.Gun.Traverse*(Crew.Occupant(1)<0 ? .5f : 1);

        // World-space bearing: steering never consumes traverse or restarts aiming.
        // Lay on the target, or failing that on the bearing given.
        internal bool Traverse(int tick,Vector2 bearing=default)
        {
            if (TurretFacing==Vector2.zero) TurretFacing=Facing;
            PreviousTurret=TurretFacing;
            if (!Mobile || CrewLost) { Turret=default; return false; }
            var urgent=Target!=null && tick<LookUntil ? LookFacing : bearing;
            bool aims=urgent!=default;
            // Stepping out for a look at somebody reported, the crew keeps the gun on his place.
            if (!aims) urgent=DirectedTarget is Sighting order ? order.Position-Position :
                OnLocalStep && Heard is Sighting told && tick-told.At<CommandPost.Expiry ? told.Position-Position : SuspectedSide(tick);
            if (urgent!=default) Watch(Gaze.Contact,urgent,tick+WatchContact);
            var gun=Team.Vehicle.Gun;
            float rate=TraverseRate, gain=rate/gun.SpinUp, carried=BattleMath.SignedAngle(PreviousFacing,Facing);
            var toward=!ClearsHatches(tick) ? default : urgent!=default ? urgent : Attention(tick);
            if (toward==default)
            {
                Turret.Lock(ref TurretFacing,Facing,carried,rate,gain);
                return false;
            }
            Turret.Unlock(carried);
            return Turret.Turn(ref TurretFacing,toward,rate,gain) && aims;
        }

        // With nothing left to fire at, the gun stays where it was last laid over there. The bare side is for before that.
        Vector2 SuspectedSide(int tick)
        {
            var side=Suspected(tick);
            return side!=default && Gaze==Gaze.Contact && tick<WatchUntil && Vector2.Dot(WatchBearing.normalized,side)>.7f ? WatchBearing : side;
        }

        // Zero is straight ahead.
        Vector2 Attention(int tick)
        {
            if (Gaze==Gaze.Contact && tick<WatchUntil) return WatchBearing;
            // At a corner he looks into the side street, and on the road ahead.
            if (Driver!=null && Driver.SideLook!=Vector2.zero && (Gaze!=Gaze.Street || tick>=WatchUntil))
                Watch(Gaze.Street,Driver.SideLook,tick+Production.TicksPerSecond);
            if (Gaze==Gaze.Street && tick<WatchUntil) return WatchBearing;
            if (!Walking || Crew.Occupant(1)<0)
            {
                if (TravelPending) Gaze=Gaze.Ahead;
                return Gaze==Gaze.Ahead ? default : WatchBearing;
            }
            // Under way it covers the street ahead, and the hull turns under it. Backing or coming round changes nothing about that.
            if (Gaze!=Gaze.Ahead || WatchBearing==default) Watch(Gaze.Ahead,TurretFacing,tick);
            if (!Backing && !Turning)
            {
                var road=TurnSearch.Ahead(Position,steps,cursor,RoadSector)-Position;
                if (road.magnitude>2*Driver.HalfLength && BattleMath.Angle(WatchBearing,road)>SectorHalf) WatchBearing=road.normalized;
            }
            return WatchBearing;
        }

        // While the gunner's seat is empty nobody looks around with the gun.
        internal bool PicksSector(int tick) => !TravelPending && Crew.Occupant(1)>=0 && (Gaze==Gaze.Ahead || tick>=WatchUntil);

        internal bool Watches(Vector2 delta,Vector2 sight) => BattleMath.Angle(sight==default ? Facing : sight,delta)<=Laws.WatchedSector/2;

        // The part of the sector its sight shows at once. Whoever stands there beside the last one was found with him.
        bool InPicture(Vector2 last,Vector2 next) =>
            BattleMath.Angle(last,next)<=Laws.WatchedSector/2*Laws.Eye.Clear/Team.Vehicle.Optics.Clear;

        // A crew sees all round, but its eyes are on the sector of its gun. Somebody elsewhere is found when the sweep gets to
        // him, or at once if he shoots at this hull, is overhead with his engine, or stands where the fire comes from.
        internal bool Finds(Person p,Vector2 sight,int tick,int look)
        {
            var delta=p.Aperture-Aperture;
            // Who sneaks isn't noticed at a glance even there: he takes the time the eye needs to make him out.
            bool watched=Watches(delta,sight), sneaks=p.Sneaking(tick) && delta.sqrMagnitude>Look.CloseSquared &&
                !(Seen is Sighting last && last.Key==p.Key && tick-last.At<ContactMemory);
            if (p==Target || watched && !sneaks || p.Airborne || p.Threatens(this,tick) || Team.ForcedTarget?.Key==p.Key ||
                Vector2.Dot(Suspected(tick),delta.normalized)>.7f || delta==default) return true;
            // A squad stands in one field of the sight: the sweep comes past all of them at once or past none.
            uint draw=PersonalKit.MixKey(unchecked(PersonalKit.MixKey(unchecked(Team.Luck+(uint)(Slot*7919+tick)))+p.Team.Luck));
            return ((draw&0xffff)+.5f)/65536<Laws.SweepChance(this,p,delta,tick,look,watched);
        }

        // Ticks until the turret points that way.
        internal int SwingTicks(Vector2 toward)
        {
            var gun=Team.Vehicle.Gun;
            return Mathf.CeilToInt(Laws.SlewTime(BattleMath.Angle(TurretFacing,toward),gun.Traverse,gun.Traverse/gun.SpinUp)*Production.TicksPerSecond);
        }
    }

    public sealed partial class Skirmish
    {
        // A standing crew watches one direction for a while and then perhaps another: where the nearest enemy was reported,
        // else ahead. Hulls that stand together share the sides.
        void WatchSector(Person hull)
        {
            const float company=45; // metres within which crews speak for each other
            float near=hull.Team.Vehicle.ArmedRange*hull.Team.Vehicle.ArmedRange;
            Vector2 enemy=default;
            foreach (var seen in Desk(hull.Team.Side).Contacts.Values)
            {
                var way=seen.Position-hull.Position;
                float far=way.sqrMagnitude;
                // Of two enemies it stays with the one it has, unless the other is clearly nearer.
                if (hull.Gaze==Gaze.Sector && BattleMath.Angle(hull.WatchBearing,way)<20) far*=.5f;
                if (far>=near || way==default || !seen.Located(Ticks)) continue;
                (near,enemy)=(far,way.normalized);
            }
            int rank=0;
            foreach (var team in Teams(hull.Team.Side))
                if (team.Vehicle?.Gun!=null && team.Id<hull.Team.Id && team.Leader is { Mobile:true, TravelPending:false } other &&
                    DistanceSquared(other.Position,hull.Position)<company*company) ++rank;
            uint draw=PersonalKit.MixKey(unchecked((uint)(hull.Key*7919+Ticks)));
            float Chance(int byteOf) => (draw>>8*byteOf&255)/255f;
            // The first two look at the enemy, the others past him and behind.
            bool alert=enemy!=default;
            int side=(rank&1)==0 ? -1 : 1;
            float off=rank==0 || alert && rank==1 ? 0 : (rank&3)==3 ? 150 : side*(alert ? 40 : 65);
            // Mostly the gun rests. Now and then the crew looks a little to one side.
            if (Chance(0)<.35f) off+=(Chance(1)<.5f ? -1 : 1)*Mathf.Lerp(12,30,Chance(2));
            var toward=Person.Rotate(alert ? enemy : hull.Facing,off);
            // It isn't worth moving the turret for less than the sight shows anyway.
            if (hull.Gaze!=Gaze.Ahead && BattleMath.Angle(hull.WatchBearing,toward)<8) toward=hull.WatchBearing;
            hull.Watch(Gaze.Sector,toward,Ticks+Mathf.RoundToInt(Mathf.Lerp(alert ? 5 : 12,alert ? 10 : 30,Chance(3))*Production.TicksPerSecond));
        }
    }
}
