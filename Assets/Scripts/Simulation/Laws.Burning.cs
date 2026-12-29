using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        internal static bool Kindling(Weapon? weapon) => weapon is Weapon.Cannon or Weapon.Launcher;

        // A dry hull smoulders out in seconds. A full one burns for most of its smoke.
        internal static float WreckHeat(float age,float fuel) =>
            1-Mathf.SmoothStep(0,1,(age-2-10*fuel)/(10+62*fuel));

        // The ball of fire that so many kilograms of fuel make when they go up at once: how many metres it reaches across
        // and how many seconds it burns.
        internal static (float metres,float seconds) Fireball(float kilograms)
        {
            float much=BattleMath.Log(kilograms);
            return (6.48f*BattleMath.Exp(.325f*much),.852f*BattleMath.Exp(.26f*much));
        }

        // How high flames stand over so many square metres that burn with so many megawatts. The same fire spread
        // wider stands lower.
        internal static float FlameHeight(float megawatts,float bed) => megawatts<=0 ? 0 :
            Mathf.Max(0,.235f*BattleMath.Pow(1000*megawatts,.4f)-1.02f*Mathf.Sqrt(4*bed/Mathf.PI));

        // The luminance of a thick, sooty fuel fire, a black body at 1300 K, in cd/m² (see FORMULAS). A glowing sphere shows a disc to every side.
        const float FlameLuminance=648;
        internal static float FlameCandela(float radius,float strength) => FlameLuminance*Mathf.PI*radius*radius*strength;

        // What the tracer of a rifle or a machine gun gives off to every side: 132.3 cd·s in 3.92 s (see FORMULAS).
        internal const float TraceCandela=34;

        // How bright something of so many cd/m² is drawn over ground that gets so many lux. It stands out from the ground by the
        // cube root of its light, as lamplit ground does (Stevens): a lamp is a coloured point at noon and dazzles at night.
        internal static float BesideGround(float luminance,float lux,float kept) =>
            GivenBack*Lamplit(lux,kept)*(BattleMath.CubeRoot(1+Mathf.PI*luminance/(GivenBack*lux))-1);

        // The veil in cd/m² that an eye sees this many metres beside a lamp: 10 lux⁻¹ of its light at the eye over the square of
        // the angle in degrees (Stiles and Holladay). Both fall with the square of the distance, so that drops out.
        internal static float EyeVeil(float candela,float metres) => 10*Square(Mathf.Deg2Rad)*candela/Square(metres);

        // How bright the films draw that flame, as the mean of what FlameCandela counts of them.
        internal const float FlameDrawn=.736f;

        // The brightest thing in a night picture is the fire, and an eye that looks at it holds on to that. Ground it lights
        // is then darker than the flame by the cube root of their luminances, as everything is beside lamps (Stevens). The lens
        // goes there with the fires' share of the light on the ground that shows, which is `times` that of sky and moon.
        // By day the ground outshines a flame and nothing changes. In stops.
        internal static float FireLens(float lux,float times,float kept)
        {
            float ground=BattleMath.CubeRoot(GivenBack*lux/(Mathf.PI*FlameLuminance))*FlameDrawn/GivenBack;
            return Mathf.Min(0,BattleMath.Log(ground/Lamplit(lux,kept))/BattleMath.Log(2))*(1-1/times);
        }

        // The white core of a round going off on armour, a black body at 2600 K. It dims with its picture, to a third
        // every 33 ms. The eye never opens for it: against darker hours it gives the same share as at a desert noon.
        internal static float CoreCandela(float radius,float seconds,float fieldLux) => seconds<0 ? 0 :
            WhiteCandela(radius,BattleMath.Exp(-seconds/.033f),fieldLux);

        internal static float WhiteCandela(float radius,float strength,float fieldLux) =>
            8.3e6f*Mathf.PI*radius*radius*strength*Mathf.Min(1,fieldLux/102000);

        // How many times a second the flames over a fire so many metres wide surge up and pinch off.
        internal static float Surges(float width) => 1.5f/Mathf.Sqrt(width);

        // How far from the middle of a fire of so many megawatts dry stalks catch from the flames beside them. A fifth
        // of the heat of a sooty fire goes out as radiation, alike on all sides, and they need 12.5 kW on a square metre.
        static float RadiantRangeSquared(float megawatts,float flux) => .2f*1000*megawatts/(4*Mathf.PI*flux);
        internal static float Kindles(float megawatts) => Mathf.Sqrt(RadiantRangeSquared(megawatts,12.5f));
        internal static float SkinRangeSquared(float megawatts) => RadiantRangeSquared(megawatts,2.5f);

        // How many megawatts burn behind an opening so many metres wide and high. The air that gets in sets it.
        internal static float VentedFire(float wide,float high) => 1.4f*wide*high*Mathf.Sqrt(high);

        // A burning house. A minute of its fire passes in a second of battle, for all of it: how it grows, spreads, burns
        // down, is put out and brings the house down. See FORMULAS, A burning house.
        internal const float BlazeClock=60;
        // Every square metre of a home gives at most so many megawatts, and so many megajoules until it has burnt out.
        internal const float FloorHeat=.25f, FireLoad=.8f*780;
        // The height of a window's glass.
        internal const float Glass=1.2f;
        // Air goes in below this share of an opening's height, smoke and flames come out above it. As much goes in as comes
        // out, at 293 K and 1200, so the two parts stand to each other as the cube root of that.
        internal static readonly float Neutral=1/(1+BattleMath.CubeRoot(1200/293f));
        // So many metres a second it creeps along a storey, so many seconds it takes up to the next, and smoke gets behind
        // the walls of one dwelling, so many metres across. It drives everybody out after so many seconds, and whoever is
        // still there after so many goes down.
        internal const float FireCreeps=.65f, FireClimbs=15, Dwelling=7.75f, Stifles=3, Smothers=8.2f;
        // How long a fire at its height takes to bring down timber, brick and concrete. Boards give way like timber.
        internal const float TimberStands=40, BrickStands=104, ConcreteStands=180;

        // A room burns with the square of its time, a megawatt after five minutes.
        internal static float FireGrowth(float seconds)
        {
            float t=seconds*BlazeClock/300;
            return t*t;
        }

        // Once 70 % of what can burn is gone it dies away evenly. From the share that is left.
        internal static float FireDying(float left) => Mathf.Min(1,Mathf.Sqrt(Mathf.Max(0,left)/.3f));

        // How many seconds a crew needs to master so many burning square metres, and how many of them its one jet of
        // 870 litres a minute can master at all.
        internal static float Quenches(float floor) => 1.88f*60/BlazeClock*BattleMath.Pow(floor,.52f);
        internal static readonly float JetMasters=BattleMath.Pow(870/61f,1/.57f);

        // How high the flames stand over a window so many metres wide that so many megawatts come out of.
        internal static float WindowFlame(float megawatts,float wide,float high) =>
            Mathf.Max(0,1.9f*BattleMath.Pow(megawatts/wide,2/3f)-high);

        // From how far off a wall of so many square metres, so large a share of it in flames, sets the next house alight.
        // Flames give 84 kW a square metre, and wood catches in ten minutes at 12.6.
        internal static float LightsNext(float wall,float share) =>
            Mathf.Sqrt(Mathf.Max(0,wall/Mathf.PI*(share*84/12.6f-1)));
        internal const float CatchesAfter=10*60/BlazeClock;

        // Over open land the wind slows towards the ground: its share, so many metres up, of what it is at ten.
        internal static float WindShare(float height) => Mathf.Max(0,BattleMath.Log(Mathf.Max(height,.03f)/.03f)/5.81f);

        const float PlumeRise=2.93f; // Briggs eq. 1-22 with heat in MW, see FORMULAS.
        // How far downwind smoke has come once it has climbed so many metres over a fire of so many megawatts, in a wind
        // of so many metres a second. Seven tenths of the heat lift it. The weaker the fire, the sooner it bends over.
        internal static float SmokeDrift(float megawatts,float height,float wind)
        {
            float bend=height*wind/PlumeRise;
            return bend*Mathf.Sqrt(bend/megawatts);
        }

        // The same way solved for time: how high the smoke over that fire has climbed after so many seconds.
        internal static float SmokeRise(float megawatts,float seconds,float wind)
        {
            wind=Mathf.Max(wind,.3f);
            float way=wind*seconds;
            return PlumeRise/wind*BattleMath.CubeRoot(Mathf.Max(way*way*megawatts,1e-6f));
        }

        // And how many seconds it takes to climb so high.
        internal static float SmokeTakes(float megawatts,float height,float wind) =>
            BattleMath.Pow(height/SmokeRise(megawatts,1,wind),1.5f);

        // How much of its darkness a plume keeps so many times as high up. The same soot goes through a cross-section that
        // widens with the height, and slows with its cube root. Over a fire so many times as hard there is so many times as
        // much soot, faster by the cube root, so it is as dark as the first that many times lower.
        internal static float PlumeThins(float times) => BattleMath.Pow(times,-2/3f);

        // Steel in and after a fire: kilograms in a cubic metre, and joules that warm one of them by a degree.
        const float SteelDensity=7850, SteelHeat=650;

        // Hot steel plate loses heat by its glow alone, from both faces. One over the cube of its temperature in thousands
        // of kelvin grows by this much in a second for a plate a millimetre thick, and more slowly the thicker it is.
        internal const float Radiated=6*.7f*5.67e-8f/(SteelDensity*SteelHeat*.001f)*1e9f;

        // How much of its light a drop of steel still gives that was white hot, 2600 K, so many seconds ago. A drop has three
        // times the surface of a plate of its thickness for the same weight, and light follows Wien's law.
        internal static float MoltenLight(float seconds,float millimetres)
        {
            float cube=1/(2.6f*2.6f*2.6f)+3*Radiated*seconds/millimetres;
            return BattleMath.Exp(-25.9f*(BattleMath.Exp(BattleMath.Log(cube)/3)-1/2.6f));
        }

        // How fast a blast that gives every square metre so many newton seconds throws a plate so many metres thick.
        internal static float PlateSpeed(float impulse,float thickness) => impulse/(SteelDensity*thickness);

        // How fast a cover leaves that lay loose on an opening, so many metres thick. The gas under it pushes with so many
        // pascals for the first so many metres, until it can get out past the edge.
        internal static float CoverSpeed(float pressure,float push,float thickness) =>
            Mathf.Sqrt(2*pressure*push/(SteelDensity*thickness));

        // How fast gas under so many pascals throws what sits on a round opening so many metres across. It pushes over the
        // whole opening until the gap round the edge is as large as the opening itself, a quarter of its width up.
        internal static float ThrowSpeed(float pressure,float across,float kilograms) =>
            Mathf.Sqrt(Mathf.PI*pressure*across*across*across/(8*kilograms));

        // Air slows a small thing with the square of its speed. Over so many metres a grain of steel meets as much air as it
        // weighs, for its width in metres and its drag. From then on its way grows only with the logarithm of the time.
        internal static float GrainReach(float width,float drag) => 4*SteelDensity*width/(3*drag*SeaLevelAirDensity);
        internal static float Coasted(float speed,float seconds,float reach) => reach*BattleMath.Log(1+speed*seconds/reach);
        // How far and how fast it falls from rest by then. It ends at √(gravity × reach).
        internal static float Fallen(float gravity,float seconds,float reach)
        {
            float x=seconds*Mathf.Sqrt(gravity/reach);
            return reach*(x+BattleMath.Log((1+BattleMath.Exp(-2*x))/2));
        }
        internal static float FallSpeed(float gravity,float seconds,float reach)
        {
            float left=BattleMath.Exp(-2*seconds*Mathf.Sqrt(gravity/reach));
            return Mathf.Sqrt(gravity*reach)*(1-left)/(1+left);
        }
    }
}
