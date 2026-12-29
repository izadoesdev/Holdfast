using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Standard deviations in game metres. One shared draw per mission, two new axes per round.
        internal readonly struct Barrage
        {
            internal const float ObservedFraction=.35f;
            const float Contour90=2.145966f; // sqrt(chi-square quantile with two degrees of freedom)
            internal readonly float Offset, Along, Across;
            internal readonly Vector2 Sweep; // full width across, then full length along
            readonly int lanes;

            internal Barrage(Role role,float range,bool known,int adjusted)
            {
                // Preserve the mean squared radius of the former uniform .7 to 1.5 radial draw.
                Offset=(known ? 1+.001f*range : 7+.006f*range)*Mathf.Sqrt((.7f*.7f+.7f*1.5f+1.5f*1.5f)/6);
                Sweep=role switch
                {
                    Role.Katyusha=>new Vector2(64,32), Role.Branik=>new Vector2(32,12),
                    Role.TOS1A=>new Vector2(18,10), _=>Vector2.zero
                };
                int rounds=Profile.Roster[(int)role].MissionRounds;
                lanes=role==Role.Branik ? rounds : rounds/2;
                float factor=.5f+range/640;
                if (role==Role.Mortar)
                {
                    Along=(2+.004f*range)*(known && adjusted==0 ? 1.5f : 1);
                    Across=Along*.5f;
                    if (adjusted>0) Offset=1; // residual of the observed correction in Spot
                }
                else if (role==Role.Himars) Along=Across=1.1f;
                else if (Sweep.x>0) Along=Across=1.5f*factor;
                else
                {
                    Along=(adjusted==0 ? 7 : role==Role.Sokol ? 2.6f : 4)*factor;
                    Across=Along*.65f;
                    for (int i=0;i<adjusted;i++) Offset*=ObservedFraction;
                }
            }

            // Planned lanes are distinct from random error. The second row runs back across the first.
            internal Vector2 Lane(int slot,int rounds)
            {
                if (Sweep.x==0) return default;
                int half=rounds/2;
                int lane=lanes==rounds ? (slot switch { 0=>0,1=>2,2=>1,_=>3 }) :
                    slot<half ? slot : rounds-1-slot;
                return new Vector2(((lane+.5f)/lanes-.5f)*Sweep.x,(slot<half ? -1 : 1)*Sweep.y/4);
            }

            internal Vector2 Scatter(int slot,int rounds,Vector2 noise)
            {
                var lane=Lane(slot,rounds);
                return new Vector2(lane.x+Across*noise.x,lane.y+Along*noise.y);
            }

            // Ellipse about a single intended point, radii along and across. The warning encloses every lane.
            float Axis(float sigma) => Contour90*Mathf.Sqrt(sigma*sigma+Offset*Offset);
            internal Vector2 Axis90 => new Vector2(Axis(Along),Axis(Across));
            internal float SweepRadius => Sweep.magnitude*.5f;
            internal float Radius => SweepRadius+Axis(Along);

            // Equivalent single-axis deviation for a buyer that does not know the orientation of a target.
            internal float Miss
            {
                get
                {
                    float sweep=Sweep.x>0 ? Sweep.x*Sweep.x*(1-1f/(lanes*lanes))/12+Sweep.y*Sweep.y/16 : 0;
                    return Mathf.Sqrt(Offset*Offset+(Along*Along+Across*Across+sweep)*.5f);
                }
            }
        }
    }
}
