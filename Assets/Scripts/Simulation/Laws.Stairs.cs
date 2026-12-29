using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Fujiyama and Tyler 2004, table 3: people in a hurry on four stairs of 25 to 39 degrees. Every degree costs
        // them the same share of their pace on the flat. See docs/FORMULAS.md.
        const float Climbing=.0149f, Descending=.0139f;

        // How many metres on the flat take as long as this stair. Steeper than 45 degrees its height decides.
        internal static float Stairs(float rise,float run)
        {
            float height=Mathf.Abs(rise);
            run=Mathf.Max(run,height);
            return run/(1-(rise>0 ? Climbing : Descending)*Mathf.Rad2Deg*BattleMath.Atan2(height,run));
        }
    }
}
