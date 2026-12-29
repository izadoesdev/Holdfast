using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // How far a voice's carrier stands above the noise at the other end, in dB. Between two low antennas open ground
        // takes 40 dB for every tenfold distance (Bullington 1957, eq. 5). At the range a soldier plans with, 10 dB are
        // left, where FM begins to break up: 5 km for 5 W on a man's back, 10 with a vehicle's amplifier (the low ends
        // for SINCGARS), at the scale of sight and hearing.
        internal static float Carrier(float metresSquared,bool vehicle,bool indoors)
        {
            float range=(vehicle ? 10000 : 5000)/Person.FootScale;
            return 10+2*(FreeFieldLoss(range*range)-FreeFieldLoss(metresSquared))-(indoors ? Walls : 0);
        }

        // The median ordinary house at 80 MHz, the lowest frequency it covers (ITU-R P.2109-2, eqs. 1 to 9).
        const float Walls=14.3f;

        // What a hill takes beyond open ground, standing so high above the straight way, so far from either end on
        // the map, at 60 MHz: an edge (ITU-R P.526-16, eqs. 26 and 31) less the 6 dB of one that only just touches the
        // way. Distance along the ground goes through the scale of sight and hearing, heights are drawn true. The ground
        // makes a lower antenna work like one at three metres (Bullington, fig. 3).
        internal const float Aerial=3;
        internal static float Hill(float height,float near,float far)
        {
            if (height<=0) return 0;
            const float wavelength=5;
            float edge=height*Mathf.Sqrt(2/(wavelength*Person.FootScale)*(1/near+1/far))-.1f;
            return .87f+2*Decibels*BattleMath.Log(Mathf.Sqrt(edge*edge+1)+edge);
        }
    }
}
