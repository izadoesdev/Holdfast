using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // How whoever serves a gun in the open holds it, in the axes of its joints. Every bar is where Art/ draws it.
        internal readonly struct Grip
        {
            internal readonly (Bar Left,Bar Right) Hands;
            // Metres above the marker of his seat, and of the cushion above the pedals.
            internal readonly float Lift, Bench, Turned;
            internal readonly Vector3 Eyepiece;
            internal readonly bool Laden;
            internal readonly PostKind Kind;

            internal Grip((Bar,Bar) hands,float lift=0,float bench=0,PostKind kind=PostKind.Hatch,float turned=0,
                Vector3 eyepiece=default,bool laden=false) =>
                (Hands,Lift,Bench,Kind,Turned,Eyepiece,Laden)=(hands,lift,bench,bench>0 ? PostKind.Seat : kind,turned,eyepiece,laden);
        }

        // A driver holds the wheel, given by its middle in the hull's axes, by its radius and by how far it leans back. In an
        // excavator he holds two upright sticks, given from the cushion: how far out, how high and how far ahead. The others
        // have their hands on their thighs.
        internal struct CabSeat
        {
            internal string Joint;
            internal Vector3 Wheel, Sticks;
            internal float Rim, Lean;
            internal bool Backward;
        }

        // What one vehicle has that the others don't, as far as the picture needs it. The rules keep theirs in its row of
        // VehicleLibrary, with its guns in MountSpec.Fit and its open seats in OpenSeat.Places. All other joints are found by
        // their names in the model. A new vehicle needs a row here only for what differs from the values below.
        internal sealed class VehicleModel
        {
            // One for each open seat of OpenSeat.Places that serves a gun, in the same order.
            internal readonly Grip[] Grips;
            // Whoever is not at an open gun and can be seen.
            internal CabSeat[] Cab=System.Array.Empty<CabSeat>();
            internal bool SmokeOnHull, SightOnCradle;
            // Its rounds leave at the emitter, not at the end of the barrel.
            internal bool AtEmitter;
            // Launch cells that fire one by one.
            internal int Cells;
            // Degrees: the barrel or the rack on the road, and the tail ramp when it is down.
            internal float TravelPitch, Ramp=88;
            // On the road the post of a backhoe slides this far to one side, in metres, and the arm lies across the tail, in degrees.
            internal Vector2 Fold;
            // Both portals fold at the kerb, the front pair in and the middle pair out.
            internal bool BusDoors;
            // An ammunition fire throws its turret, and one that burnt out without that has a model of its own.
            internal bool LooseTurret;
            // For worn sand paint. X: 2,048 over the texels per metre of the paint sheet, so the steel scan keeps its true
            // size. Y: how bright clean paint is on that sheet, linear, its upper quartile over the sand parts by area.
            // Both are measured on the models, see docs/DEVELOPMENT.md.
            internal Vector4 Paint;
            // The foot of the radio jammer's mast.
            internal Pose Jammer=new(new(0,1.99f,-.075f),Quaternion.identity);

            VehicleModel(params Grip[] grips) => Grips=grips;

            static readonly CabSeat[] levers={new() { Joint="SeatDriver", Sticks=new(.33f,.34f,.307f) }}; // Art/diggercab.py
            static readonly VehicleModel plain=new(), digger=new() { Cab=levers };
            static readonly CabSeat pickup=new() { Joint="SeatDriver", Wheel=new(.43f,1.228f,-.438f), Rim=.18f, Lean=.506f };
            static readonly Dictionary<string,VehicleModel> models=new()
            {
                ["Tank"]=new(new Grip(Bar.Spades(.075f,-.006f,.318f,.018f))) { Paint=new(2048/56.962f,.24f) },
                ["RivalTank"]=new() { LooseTurret=true },
                ["ChinaTank"]=new(new Grip(Bar.Spades(.091f,-.002f,.416f,.019f))) { LooseTurret=true },
                ["FreeTank"]=new(new Grip(Bar.Spades(.092f,.01f,.514f,.021f))) { LooseTurret=true },
                ["IFV"]=new() { Ramp=107.5f, Paint=new(2048/74.68f,.242f) },
                ["RivalIFV"]=new() { LooseTurret=true },
                // Each man of the ZU-23 has a wheel of his own.
                ["FreeIFV"]=new(new(Bar.Rim(new(.544f,.4f,.286f),.119f,0,.012f),lift:.1f,bench:.129f),
                    new(Bar.Rim(new(-.544f,.4f,.286f),.119f,0,.012f),lift:.1f,bench:.129f)),
                ["AFV"]=new(new Grip(Bar.Spades(.105f,-.008f,.446f,.025f),lift:.26f)) { Ramp=146, Paint=new(2048/68.22f,.334f),
                    Jammer=new(new(-.438f,3.098f,2.663f),Quaternion.identity) },
                // The mast stands across the roof to keep the hatches clear.
                ["RivalAFV"]=new() { Ramp=140, SightOnCradle=true,
                    Jammer=new(new(-.759f,2.852f,2.145f),Quaternion.Euler(0,90,0)) },
                ["ChinaAFV"]=new(new Grip(Bar.Spades(.082f,0,.394f,.015f),lift:.12f)) { SightOnCradle=true,
                    Jammer=new(new(0,2.1685f,1.8665f),Quaternion.identity) },
                ["FreeWarden"]=new(new Grip(Bar.Spades(.096f,-.0015f,.533f,.019f,Ride.Cradle),kind:PostKind.Bed)) { Cab=new[]{pickup}, Paint=new(2048/86.23f,.212f) },
                ["FreeSPG9"]=new(
                    // Left hand on the elevation crank, right hand round the trigger, eye at the sight.
                    new((new(new(.155f,.155f,-.11f),Vector3.right,.01f),new(new(.108f,-.011f,.118f),new(0,.975f,-.223f),.016f)),
                        kind:PostKind.Bed,turned:.7f,eyepiece:new(.12f,.068f,-.2f),laden:true),
                    // The loader opens the breech: one hand at its hinge, the other on the wooden knob.
                    new((new(new(-.08f,.0f,.441f),Vector3.up,.016f,Ride.Cradle),new(new(-.063f,.107f,.349f),Vector3.up,.02f,Ride.Cradle)),
                        kind:PostKind.Bed,turned:-1.3f,laden:true)) { AtEmitter=true, Cab=new[]{pickup}, Paint=new(2048/83.85f,.221f) },
                ["FreeBranik"]=new() { Cab=new[]{pickup,new CabSeat { Joint="SeatCabR" }}, Paint=new(2048/83.68f,.209f) },
                ["ChinaAFT10"]=new() { AtEmitter=true, Cells=8, TravelPitch=8 },
                ["Badger"]=new(new Grip(Bar.Spades(.105f,-.008f,.446f,.025f))) { Paint=new(2048/78.09f,.238f) },
                ["ChinaBadger"]=new(new Grip(Bar.Spades(.091f,-.002f,.416f,.019f))),
                ["RivalTOS1A"]=new() { SmokeOnHull=true },
                ["RivalKatyusha"]=new() { TravelPitch=11.5f },
                ["ChinaSokol"]=new() { TravelPitch=8 },
                ["Ambulance"]=new() { Paint=new(2048/76.28f,.299f) },
                ["Mole"]=digger, ["RivalMole"]=digger, ["ChinaMole"]=digger,
                ["FreeMole"]=new() { Cab=levers, Fold=new(.655f,-90) },
                // The second man of the command bus works its radios, with his back to the road.
                ["FreeFieldBus"]=new() { BusDoors=true, Cab=new[]{
                    new CabSeat { Joint="SeatDriver", Wheel=new(.664f,1.22f,-3.888f), Rim=.215f, Lean=1.065f },
                    new CabSeat { Joint="SeatCabR", Backward=true }} }
            };

            internal static VehicleModel For(string build) => models.TryGetValue(build,out var own) ? own : plain;
        }
    }
}
