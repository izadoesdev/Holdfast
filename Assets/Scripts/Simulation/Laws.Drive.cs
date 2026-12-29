using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // One scale for every vehicle that fights or carries: its published speeds on the road and on dirt, times this.
        // Fixed by the pace off the road that was accepted, see docs/FORMULAS.md.
        internal const float DriveScale=.52f;
        // What drivers keep up of the speed the ground allows, from start to halt: the mean of every vehicle on every way from a yard to a town.
        internal const float Underway=.65f;
        // The lightest rated truck can take its full stock and every seated passenger at once.
        internal const float FullLoadTonnes=3.5f;
        internal static float LoadTonnes(int stores,int riders=0)
        {
            var truck=Profile.Roster[(int)Role.Hauler];
            float rider=UH60M.PassengerKg/1000;
            float store=(FullLoadTonnes-truck.Seats*rider)/truck.Cargo;
            return stores*store+riders*rider;
        }

        static float SpecificPower(float kilowatts,float tonnes,bool tracked) => (tracked ? .549f : .538f)*kilowatts/tonnes;
        static float Rolling(bool tracked) => tracked ? .0312f : .011f;

        // Hard level ground. With constant starting force the power at the tyres rises
        // linearly to the available power. Two seconds to reach it lose one second's
        // work, the same start allowance as in the timed runs (docs/FORMULAS.md).
        internal static float Pull(float kilowatts,float tonnes,bool tracked,float speed)
        {
            float spin=tracked ? 1.2f : 1.05f;
            float power=SpecificPower(kilowatts,tonnes,tracked), drag=Rolling(tracked)*Shell.Gravity;
            const float rise=2;
            // At the changeover v = a * rise and (spin * a + drag) * v = power.
            float start=(Mathf.Sqrt(drag*drag+4*spin*power/rise)-drag)/(2*spin);
            return speed<=start*rise ? start : (power/speed-drag)/spin;
        }

        // How fast a tracked vehicle shoves wrecks along: the power at its tracks over what they drag on dead running gear, as
        // tonnes of force, and what rolling itself takes. Zero where they hold the ground better than the tracks do.
        internal static float ShoveSpeed(float kilowatts,float tonnes,float grip,float drag)
        {
            float held=drag+Rolling(true)*tonnes;
            return grip*tonnes<=held ? 0 : DriveScale*SpecificPower(kilowatts,tonnes,true)*tonnes/(held*Shell.Gravity);
        }
    }
}
