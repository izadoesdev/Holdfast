using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // UK MOD, Ground Close Combat Roles, marching. Typical walk to run, 7.2 km/h.
        internal const float RunTransition=2f;
        // Furusawa, Hill & Parkinson (1927), integrated for one tick.
        // The time constant is a fit to loaded rushes, not a posture delay.
        const float StartTime=.94f;
        static readonly float StartFraction=1-BattleMath.Exp(-Skirmish.Step/StartTime);
        // Chen et al. (2025), table 2. Braking after a 5 m approach, in m/s².
        const float FootBrake=4.75f;
        internal const float BrakeStep=FootBrake*Skirmish.Step;

        // Solomonson & Kerr, linear fit across the two vest conditions. The skins carry no measured weights.
        internal static float CriticalSpeed(float kg) => 3.85f-.04f*kg;
        static readonly float SustainedPace=CriticalSpeed(25);
        const float ReserveMetres=200, FastSeconds=15, SlowSeconds=600;
        internal const float FastShare=.3f, TiredLoss=.3f, BreakAt=.87f, BreakOver=.62f;
        static readonly float FastReturn=1-BattleMath.Exp(-Skirmish.Step/FastSeconds);
        static readonly float SlowReturn=1-BattleMath.Exp(-Skirmish.Step/SlowSeconds);

        internal static void FootEffort(float speed,ref float fatigue,ref float fast)
        {
            float excess=speed-SustainedPace;
            if (excess>0)
            {
                float used=Mathf.Min(1-fatigue,excess*Skirmish.Step/ReserveMetres);
                fatigue+=used;
                fast+=FastShare*used;
            }
            else if (fatigue>0)
            {
                // A short pause restores only the fast part of each previous effort.
                float rest=-excess/SustainedPace, back=fast*FastReturn*rest;
                fatigue-=back+(fatigue-fast)*SlowReturn*rest;
                fast-=back;
            }
        }

        // Starts, bends, slopes and closing up, fitted to 1193 marches.
        const float MarchShare=.895f;

        // Integral of pace as it settles towards critical speed. Reports give total fatigue only,
        // so below critical speed estimate recovery from the starting pace and a fresh split.
        static (float way,float pace) March(float speed,float time,float tired)
        {
            float top=MarchShare*speed, start=top*(1-TiredLoss*tired);
            float limit=Mathf.Min(top,SustainedPace), gap=start-limit;
            if (gap==0 || time==0) return (start*time,start);
            if (gap>0)
            {
                float tau=ReserveMetres/(top*TiredLoss), left=BattleMath.Exp(-time/tau);
                return (limit*time+gap*tau*(1-left),limit+gap*left);
            }
            float rest=1-start/SustainedPace;
            float fast=BattleMath.Exp(-time*rest/FastSeconds), slow=BattleMath.Exp(-time*rest/SlowSeconds);
            float lost=FastShare*FastSeconds*(1-fast)+(1-FastShare)*SlowSeconds*(1-slow);
            return (limit*time+gap*lost/rest,limit+gap*(FastShare*fast+(1-FastShare)*slow));
        }

        internal static float MarchReach(float speed,float time,float tired=0) => March(speed,time,tired).way;

        internal static float MarchTime(float speed,float way,float tired=0)
        {
            float time=way/(MarchShare*speed*(1-TiredLoss*tired));
            // Newton's correction uses the speed at arrival, the derivative of distance.
            for (int i=0;i<3;i++)
            {
                var end=March(speed,time,tired);
                if (Mathf.Abs(end.way-way)<.001f) break;
                time+=(way-end.way)/end.pace;
            }
            return time;
        }

        // Time lost to an extra halt on the way. The mean braking speed is half pace.
        internal static float RestartTime(float speed) => StartTime+speed/(2*FootBrake);

        // The first man of a file. He starts once and closes up to nobody.
        internal static float WalkTime(float speed,float way,float tired=0) =>
            way>0 ? StartTime+MarchTime(speed/MarchShare,way,tired) : 0;

        // SFPE Handbook of Fire Protection Engineering, hydraulic model: at most 1.32 people a second for each metre of a door,
        // less 15 cm on each side. How long after the first the last one is in. A squad comes in file, so a gate for two helps nobody.
        internal static float DoorTime(int people,float width) => (people-1)/(1.32f*(Mathf.Min(width,1.2f)-.3f));

        // Distance during a start, expressed in seconds at full speed.
        internal static float MovingTime(float time,float speed,float peak) =>
            time<=0 || speed>=peak ? time : time-StartTime*(1-speed/peak)*(1-BattleMath.Exp(-time/StartTime));

        // Sum the strides after braking starts. Each tick sheds BrakeStep before the foot moves.
        internal static float FootStopDistance(float speed)
        {
            int ticks=(int)(speed/BrakeStep);
            return ticks*Skirmish.Step*(speed-(ticks+1)*BrakeStep*.5f);
        }

        // How far somebody gets in that many seconds at a run, with the strides in which he brakes and goes down.
        internal static float Escape(float seconds,float speed,float peak)
        {
            if (seconds<=0) return 0;
            float reached=speed>=peak ? peak : peak-(peak-speed)*BattleMath.Exp(-seconds/StartTime);
            return peak*MovingTime(seconds,speed,peak)+FootStopDistance(reached);
        }

        // One turn on the ground moves him by his own girth with kit. No study we found timed it, so distance and time
        // are those of the recorded rolls.
        internal const float RollReach=1.71f;
        internal const int RollTicks=24;

        internal static Vector2 FootVelocity(Vector2 current,Vector2 desired,float peak,float room=float.PositiveInfinity)
        {
            float prior=current.magnitude;
            // A slower order limits acceleration. The incoming stride still has to brake.
            float limit=prior+Mathf.Max(0,peak-prior)*StartFraction;
            if (room<float.PositiveInfinity && room<limit*Skirmish.Step+FootStopDistance(limit))
            {
                // Invert the sum, including the next stride, for the room left.
                const float half=BrakeStep*.5f;
                int ticks=(int)((Mathf.Sqrt(2*FootBrake*room+half*half)-half)/BrakeStep);
                limit=room/((ticks+1)*Skirmish.Step)+ticks*half;
            }
            float change=desired.sqrMagnitude<current.sqrMagnitude ? BrakeStep : 9*Skirmish.Step;
            return Vector2.ClampMagnitude(Vector2.MoveTowards(current,desired,change),limit);
        }
    }
}
