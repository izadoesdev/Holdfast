using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Van den Tillaar and Ettema 2004: 21.5 m/s for a ball of 0.41 kg thrown standing by handball players, and people
        // without that training throw 3 to 5 m/s slower. Hager: 51.2 of 59.2 mph are left on one knee.
        internal const float GrenadeThrowSpeed=21.5f-4, KneelingThrow=51.2f/59.2f;
        internal const float FuseSeconds=4.5f;

        // What is left of the speed into and along a surface after a bounce, and the friction while rolling on it.
        // Bounce: Hoek's and Wu's rows in the Rocscience table. Rolling: Azzoni, La Barbera and Zaninetti 1995.
        internal readonly struct Footing
        {
            internal readonly float Into, Along, Roll;
            internal Footing(float into,float along,float roll) { Into=into; Along=along; Roll=roll; }
        }

        internal static readonly Footing Road=new(.40f,.90f,.425f), Turf=new(.30f,.80f,.60f), LooseEarth=new(.30f,.80f,.75f),
            Masonry=new(.48f,.53f,.425f), Planks=new(.384f,.687f,.425f);

        internal static Footing FootingAt(Battlefield map,Vector2 at) =>
            map.Surfaced(at) ? Road : map.Soft(at) || map.CutWeight(at)>0 ? LooseEarth : Turf;

        // Free fall between two points. Loft 0 is the slowest throw that gets there. That is also about the most accurate
        // (Venkadesan and Mahadevan 2017) and arrives steeply. -1 and 1 are the flattest and the highest at full speed.
        // Beyond his reach it goes as far as he can throw.
        internal static Vector3 Throw(Vector3 from,Vector3 to,float speed,float loft=0)
        {
            var way=(to-from).Ground();
            float d=Mathf.Max(.01f,way.magnitude), h=to.y-from.y, square=speed*speed;
            float slope=(h+Mathf.Sqrt(h*h+d*d))/d;
            float spare=square*square-Shell.Gravity*(Shell.Gravity*d*d+2*h*square);
            if (spare>0)
            {
                float limit=(square+Mathf.Sign(loft)*Mathf.Sqrt(spare))/(Shell.Gravity*d);
                slope=Mathf.Lerp(slope,limit,Mathf.Abs(loft));
                speed=Mathf.Min(speed,d*Mathf.Sqrt(Shell.Gravity*(1+slope*slope)/(2*(d*slope-h))));
            }
            float across=speed/Mathf.Sqrt(1+slope*slope);
            return (way/d*across).World(across*slope);
        }
    }
}
