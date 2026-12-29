using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Metres a second. A proxy for the gas of burning propellant, not a bore measurement.
        const float GasSpeed=1430;

        // kN s at the mount.
        internal static float MountImpulse(float shotKg,float speed,float chargeKg,float transmitted=1) =>
            (shotKg*speed+chargeKg*GasSpeed)*transmitted*.001f;
        internal static float MountImpulse(byte bore,float transmitted=1)
        {
            var (kg,speed,charge)=Round(bore);
            return MountImpulse(kg,speed,charge,transmitted);
        }

        internal static float OutwardTime(float cycle) => cycle>0 ? .09f*cycle : .06f;

        // First bending mode of a round cantilever. I/A = d²/16.
        internal static float WhipRate(float length,float diameter)
        {
            const float flexure=27.58e9f,density=1900;
            return 1.875104f*1.875104f*Mathf.Sqrt(flexure/density)*diameter/(4*length*length);
        }

        // Hull space, +Y up, -Z forward. The suspension stores pitch and roll
        // in degrees per second and vertical speed in metres per second.
        internal static Vector3 RecoilVelocity(Vector3 change,Vector3 cradle,float height,float pitchRadius,
            float rollRadius,float grip,float seconds,out Vector3 slip)
        {
            // Only the horizontal impulse can be carried at the braked contact.
            // The unheld part and the vertical load act about the mass centre.
            var level=new Vector3(change.x,0,change.z);
            float deceleration=grip*Shell.Gravity;
            var held=Vector3.ClampMagnitude(level,deceleration*seconds);
            var free=Vector3.Cross(cradle-Vector3.up*height,change-held);
            float pitch=pitchRadius*pitchRadius,roll=rollRadius*rollRadius;
            float h2=height*height;
            slip=grip>0 ? level-held : default;
            return new Vector3((free.x/pitch+cradle.y*held.z/(pitch+h2))*Mathf.Rad2Deg,
                (free.z/roll-cradle.y*held.x/(roll+h2))*Mathf.Rad2Deg,change.y);
        }
    }
}
