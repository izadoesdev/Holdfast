using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Warm damp air that mixes into cold air. Heat and water both thin out along with it, but the water that air can hold
        // falls much faster than its heat, so for a while the mixture holds too much, and that is the white one sees (Schmidt
        // 1941 and Appleman 1953, for the trails of aircraft). Mixed is how many times its own volume it has come to.
        internal readonly struct Mist
        {
            // The share of the water it can hold that cold air has: snow falls in air that is at least full by ice, 86% at -15 degrees
            // (by eye how much more). And the grains in a cm³ of it that water settles on
            const float Damp=.92f, Grains=1e4f;
            readonly float cold,heat,damp,water,soot;
            // Where it first shows and where the last of it is gone. Both are 0 when it never shows.
            internal readonly float Shows,Gone;

            // Both temperatures in Celsius, the water of the source as its share of the pressure, in hPa, and its own grains in a cm³.
            internal Mist(float air,float source,float hPa,float grains=0)
            {
                (cold,heat,damp,water,soot)=(air,source-air,Damp*Holds(air),hPa,grains);
                Shows=Gone=0;
                for (float mixed=1;mixed<1000;mixed*=1.05f)
                    if (Water(mixed)>0) { if (Shows==0) Shows=mixed; Gone=mixed; }
            }

            // Magnus: hPa of water over which air of this temperature gives it off again.
            internal static float Holds(float celsius) => 6.112f*BattleMath.Exp(17.62f*celsius/(243.12f+celsius));

            // Grams in every cubic metre that hang in it as fog.
            internal float Water(float mixed)
            {
                float t=cold+heat/mixed;
                return t>99 ? 0 : Mathf.Max(0,damp+(water-damp)/mixed-Holds(t))*216.7f/(273.15f+t);
            }

            // The heat that so many litres of the source a second carry.
            internal float Megawatts(float litres) => 1e-9f*litres*SeaLevelAirDensity*288.15f/(273.15f+cold+heat)*1005*heat;

            // How much it hides of what is behind so many metres of it. Each grain takes its share of the water, so the many
            // that soot gives make a far whiter fog of the same water.
            internal float Veil(float mixed,float metres)
            {
                float fog=Water(mixed), grains=Grains*(1-1/mixed)+soot/mixed;
                if (fog<=0) return 0;
                float micrometres=1e4f*BattleMath.Pow(3e-6f*fog/(4*Mathf.PI*grains),1f/3);
                return 1-BattleMath.Exp(-1.5f*fog/micrometres*metres);
            }
        }

        // Air as it comes out of the lungs, at 34 degrees and full of water.
        internal static Mist Breath(float air) => new(air,34,Mist.Holds(34));
        // Litres in one breath, sitting still and at heavy work (ICRP 66).
        internal static float BreathLitres(float effort) => Mathf.Lerp(.75f,1.92f,effort);

        // An engine that idles: how many kilograms of air it takes to one of fuel, and how warm it leaves the pipe. A turbine
        // blows it out far too hot to show. A kilogram of fuel burns to 1.24 of water, an idling lorry of 300 kW takes 1.45 an
        // hour, and it leaves 3.3e15 grains in a lorry's exhaust and 3.9e14 in a car's (Ban-Weiss 2008).
        internal static (Mist Fumes,float LitresASecond) Idling(string engine,float kilowatts,float air)
        {
            bool petrol=engine=="EnginePetrol";
            float parts=petrol ? 14.7f : 60, cubic=(1+parts)/(SeaLevelAirDensity*288.15f/(273.15f+air));
            return (new(air,engine=="EngineTurbine" ? 480 : 80,1013*68.8f/(34.5f*parts+34),(petrol ? 3.9e8f : 3.3e9f)/cubic),
                1.45f*kilowatts/300*cubic/3.6f);
        }

        // How hard the ground drags at a wind that blows so fast at this height, as the speed its eddies turn at.
        internal static float Friction(float wind,float height) => .4f*wind/BattleMath.Log(Mathf.Max(height,.3f)/.03f);
        // How far that wind swings to the side and up and down about its mean, in the same speeds (Panofsky and Dutton 1984).
        internal const float Sideways=1.92f, Upward=1.25f;

        // Seconds until a puff has widened from one radius to another. Only eddies smaller than itself pull it apart, and the
        // wind stirs them the harder the nearer the ground (Richardson 1926, Batchelor 1950).
        internal static float Widens(float from,float to,float wind,float height)
        {
            float drag=Friction(wind,height), stirs=drag*drag*drag/(.4f*Mathf.Max(height,.3f));
            return 1.5f*(BattleMath.Pow(to,2f/3)-BattleMath.Pow(from,2f/3))/BattleMath.Pow(stirs,1f/3);
        }

        // Friction velocity from which loose dry snow drifts, and its roughness (Pomeroy 1989). The wind is given .3 m up, as for dust.
        const float SnowMoves=.2f, SnowDrag=.0547f; // .4 / ln(.3 / .0002)
        // Square metres that a gram of drifting snow hides, grains of 46 µm radius a metre up, and settled dry snow in kg/m³.
        const float SnowCovers=.0356f, SnowDensity=150;

        // Kilograms a second over every metre across the wind. Pomeroy (1989): what the wind pushes with beyond the least that
        // moves snow carries it, at 2.3 times that least friction velocity, and 1 / 3.25 u of the push reaches the grains.
        internal static float SnowDrift(float speed)
        {
            float u=speed*SnowDrag;
            return u<=SnowMoves ? 0 : SeaLevelAirDensity*2.3f*SnowMoves*(u*u-SnowMoves*SnowMoves)/(3.25f*u*Shell.Gravity);
        }

        // The same as so much fine dust off every square metre (Soil.DustFlux), a gram of which hides three times as much.
        internal static float SnowLift(float speed) => SnowDrift(speed)/3;

        // Square metres that hide behind what a wheel or track so wide throws up on every metre. It presses down a print of this
        // depth, and the air it drags along keeps three hundredths of that aloft (by eye), less the nearer it is to the speed at which nothing moves.
        internal static float SnowThrown(float width,float speed)
        {
            float u=speed*SnowDrag;
            return u<=SnowMoves ? 0 : .03f*(1-SnowMoves*SnowMoves/(u*u))*10*Ground.PrintCm*width*SnowDensity*SnowCovers;
        }
    }
}
