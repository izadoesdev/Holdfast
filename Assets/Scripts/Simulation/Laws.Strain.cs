using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Storr (2009), p. 45. Building pressure takes several passes. Sustaining it takes one.
        internal const int OpeningSeconds=4, RefreshSeconds=3;
        const int Capacity=OpeningSeconds+RefreshSeconds;
        // One second of recovery and one second of build-up per pass at the reference cadence.
        internal const float Pressure=2f/Capacity;
        internal const float Refresh=RefreshSeconds/(float)Capacity;
        const float Pin=(OpeningSeconds+1f)/Capacity, Release=1-Refresh;
        internal static float PassStrain(float metres,bool pinned) =>
            PassWeight(metres)*(pinned ? Refresh : Pressure);

        internal static float AddStrain(float strain,float dose,bool pinned)
        {
            float next=strain+dose;
            // The pass that pins also holds him down for its share of the refresh interval.
            if (!pinned && HeldDown(next,false)) next=Mathf.Max(next,Release+dose*(Refresh/Pressure));
            return Mathf.Min(1,next);
        }

        internal static float Composure(Disposition temper,int experience)
        {
            int rank=temper switch
            {
                Disposition.Careful => -2,
                Disposition.Kind => -1,
                Disposition.Impulsive => 1,
                Disposition.Resolute => 2,
                _ => 0
            };
            return (RefreshSeconds+rank*.5f+Mathf.Min(experience,60)/60f)/Capacity;
        }

        internal static float RestThreshold(float composure,float fatigue,bool injured) =>
            Mathf.Clamp(composure-(fatigue+(injured ? 1 : 0))/Capacity,Pressure,Pin);

        // Compare on the nearest tick. Sixty float subtractions can cross an exact boundary a tick late.
        internal static bool HeldDown(float strain,bool pinned) =>
            strain>=(pinned ? Release : Pin)-Skirmish.Step/(2*Capacity);
        internal static float RecoverStrain(float strain,float seconds) => Mathf.Max(0,strain-seconds/Capacity);
        // Until it has eased that far.
        internal static float PressedSeconds(float strain) => Mathf.Max(0,strain-Pressure)*Capacity;

        // Project onto the actual segment. Scalar arithmetic saves temporary vectors for every bystander on Mono.
        internal static float MissSquared(in Vector3 start,in Vector3 travel,float lengthSquared,in Vector3 centre,out Vector3 near)
        {
            float x=centre.x-start.x, y=centre.y-start.y, z=centre.z-start.z;
            float t=Mathf.Clamp01((x*travel.x+y*travel.y+z*travel.z)/lengthSquared);
            near=new Vector3(start.x+t*travel.x,start.y+t*travel.y,start.z+t*travel.z);
            x=near.x-centre.x;
            y=near.y-centre.y;
            z=near.z-centre.z;
            return x*x+y*y+z*z;
        }

        // Daniau (2019), fig. 49. Normalise the excess over a half response at one metre.
        internal const float PassRadius=3;
        internal static float PassWeight(float metres) =>
            metres<=1 ? 1 : metres>=PassRadius ? 0 : 2*(PassRadius-metres)/(PassRadius+metres);

        static readonly float standingHeight=Skirmish.TorsoHeight(true,Stance.Stand)+ShotPath.ChestToCrown;
        static readonly float proneShare=ShotPath.ProneHeight/standingHeight;
        static readonly float crouchedShare=(Skirmish.TorsoHeight(true,Stance.Crouch)+ShotPath.ChestToCrown)/standingHeight;

        internal static readonly float Startle=Pressure*proneShare;

        internal static float ExposedShare(Stance stance,bool screened) =>
            screened || stance==Stance.Prone ? proneShare : stance==Stance.Crouch ? crouchedShare : 1;

        // Equivalent circular spread for the two hit fractions in Nieuwenhuys (2012), table 3.1.
        static readonly float addedSpread=Mathf.Sqrt(BattleMath.Log(1-.7036f)/BattleMath.Log(1-.4763f))-1;
        internal static float AimUnderPressure(float strain) => 1+strain*addedSpread;
    }
}
