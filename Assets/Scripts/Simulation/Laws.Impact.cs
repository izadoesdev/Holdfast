using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // What a vehicle's gun fires: kg, m/s at the muzzle and kg of propellant.
        internal static (float Kg,float Speed,float Charge) Round(byte bore) => bore switch
        {
            125=>(23,850,5.66f), 120=>(13.1f,1140,5.4f), 115=>(18,905,5.4f), 100=>(15.6f,250,.5f), 73=>(4,435,0),
            30=>(.389f,960,.12f), 25=>(.184f,1100,.09f), 23=>(.182f,970,.07f), _=>default
        };

        // The solid round of a tank, without the shoes it drops at the muzzle.
        static (float Kg,float Speed) Dart(byte bore) => bore switch
        {
            125=>(4.85f,1700), 120=>(4.6f,1575), 115=>(3.86f,1680), _=>default
        };

        // The auxiliary 100 mm has no dart. Neither a missing bore nor an explicit blast load identifies a penetrator.
        internal static bool Kinetic(Weapon weapon,byte bore,bool blast) => !blast && (weapon switch
        {
            Weapon.Cannon=>Dart(bore).Kg>0,
            Weapon.Autocannon=>bore is 23 or 25 or 30,
            Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.MountedGun or Weapon.Launcher=>false
        });

        // A plate stop is a graze only if the reflected ray still goes forward.
        // Unit directions give the fraction of forward travel directly.
        internal static float Glance(Vector3 incoming,Vector3 normal,out Vector3 reflected)
        {
            float closing=-Vector3.Dot(incoming,normal);
            reflected=incoming+normal*(2*closing);
            return closing>0 ? Mathf.Max(0,Vector3.Dot(incoming,reflected)) : 0;
        }

        // kN s a round brings to the plate, with the speed its own drag has left it.
        internal static float Momentum(byte bore,bool blast,float kilometres)
        {
            var (kg,speed,_)=Round(bore);
            if (!blast && Dart(bore) is { Kg:>0 } dart) (kg,speed)=dart;
            return bore==0 ? 0 : kg*speed*BattleMath.Exp(-DragLoss*30/bore*kilometres)*.001f;
        }

        // The same from a missile: mass and top speed of a Stinger (navweaps: 10 kg, Mach 2.0) for every one, no warhead.
        internal const float MissileMomentum=10*2*.34f;

        // A mass on springs of this natural frequency has come to rest this far down.
        internal static float SpringTravel(float hertz) => Shell.Gravity/(4*Mathf.PI*Mathf.PI*hertz*hertz);

        // How long brakes and friction can work on a hull before its springs turn it back: a quarter of a swing.
        internal static float BraceTime(float hertz) => .25f/hertz;

        // Metres a second a hull is pressed down by propellant that leaves it upwards.
        internal static float Press(float propellantKg,float tonnes) => propellantKg*GasSpeed*.001f/tonnes;
    }
}
