using UnityEngine;

namespace Siltline
{
    // Ticks from the order until the rifle settles. A man can turn as he changes level.
    internal static class Posture
    {
        public static int ChangeTicks(Stance from,Stance to) => (from,to) switch
        {
            (Stance.Stand,Stance.Crouch)=>16,
            (Stance.Crouch,Stance.Stand)=>14,
            (Stance.Crouch,Stance.Prone)=>20,
            (Stance.Stand,Stance.Prone)=>24,
            (Stance.Prone,Stance.Crouch)=>26,
            (Stance.Prone,Stance.Stand)=>36,
            _=>0
        };

        // Fraction of the height change already made. Head and chest settle before the rifle.
        internal static float Sunk(Stance from,Stance to,float ticks)
        {
            float Curve(int start,int a,float atA,int b,float atB=1,int end=0)
            {
                if (ticks<=start) return 0;
                if (ticks<a) return atA*(ticks-start)/(a-start);
                if (ticks<b) return atA+(atB-atA)*(ticks-a)/(b-a);
                return ticks<end ? atB+(1-atB)*(ticks-b)/(end-b) : 1;
            }
            return (from,to) switch
            {
                (Stance.Stand,Stance.Crouch)=>Curve(3,6,.30f,12),
                (Stance.Crouch,Stance.Stand)=>Curve(1,4,.20f,8,.85f,10),
                (Stance.Crouch,Stance.Prone)=>Curve(1,5,.20f,9,.75f,13),
                (Stance.Stand,Stance.Prone)=>Curve(3,6,.15f,13,.85f,16),
                (Stance.Prone,Stance.Crouch)=>Curve(5,10,.20f,13,.50f,19),
                (Stance.Prone,Stance.Stand)=>Curve(6,10,.10f,23,.85f,27),
                _=>1
            };
        }

        // From the order until head and chest are down.
        internal static int FlatTicks(Stance from)
        {
            int ticks=0;
            while (Sunk(from,Stance.Prone,ticks)<1) ++ticks;
            return ticks;
        }

        // Degrees per tick once the feet start moving.
        internal static float Pace(Stance stance) => stance switch
        {
            Stance.Stand=>15,
            Stance.Crouch=>11,
            _=>5
        };

        // Horizontal reach between the two limits of a planted elbow. Metres in prone_drop-0.
        const float Shoulder=.48149f, Elbow=.74910f, Height=.08343f, Arm=.29988f;
        internal static readonly float Sweep=2*Mathf.Rad2Deg*BattleMath.Acos(
            (Shoulder*Shoulder+Elbow*Elbow+Height*Height-Arm*Arm)/(2*Shoulder*Elbow));
        // Median recovery of 24 forward crawl reaches, used as a proxy for a sideways replant.
        const float Replant=12.5f/30*Production.TicksPerSecond;

        internal readonly struct Pivot
        {
            internal readonly int Rise,Turn,Drop;
            internal readonly float Degrees;
            internal int Total => Rise+Turn+Drop;

            float ElbowTicks => Mathf.Abs(Degrees)/Pace(Stance.Prone)+
                (Mathf.CeilToInt(Mathf.Abs(Degrees)/Sweep)-1)*Replant;

            internal Pivot(float degrees,float pace,int reaction)
            {
                Degrees=degrees;
                int up=ChangeTicks(Stance.Prone,Stance.Crouch), down=ChangeTicks(Stance.Crouch,Stance.Prone);
                float knee=(up+TurnTime(Stance.Crouch,Mathf.Abs(degrees))+down)/pace;
                Rise=Drop=Turn=0;
                float flat=ElbowTicks/pace;
                // Compare the saving before rounding the phases. A fraction of a tick cannot buy an earlier shot.
                if (Mathf.FloorToInt(flat-knee)<=reaction) { Turn=Mathf.RoundToInt(flat); return; }
                Rise=Mathf.RoundToInt(up/pace);
                Drop=Mathf.RoundToInt(down/pace);
                Turn=Mathf.RoundToInt(knee)-Rise-Drop;
            }

            // Signed degrees at the same fractional tick for the rules and the figure.
            internal float Swept(float age)
            {
                if (age<=Rise || Turn==0) return 0;
                if (age>=Rise+Turn) return Degrees;
                if (Rise>0) return Degrees*(age-Rise)/Turn;
                float rate=Pace(Stance.Prone), elapsed=age*ElbowTicks/Turn;
                float cycle=Sweep/rate+Replant;
                int done=Mathf.FloorToInt(elapsed/cycle);
                return Mathf.Sign(Degrees)*(done*Sweep+Mathf.Min(Sweep,(elapsed-done*cycle)*rate));
            }

            // From the knee to the ground, for the same height and hit tests as a normal descent.
            internal float Down(int age) => Rise==0 ? 1 : age<Rise ?
                1-Sunk(Stance.Prone,Stance.Crouch,age*(float)ChangeTicks(Stance.Prone,Stance.Crouch)/Rise) :
                Sunk(Stance.Crouch,Stance.Prone,(age-Rise-Turn)*(float)ChangeTicks(Stance.Crouch,Stance.Prone)/Drop);
        }

        internal static Pivot ProneTurn(Person man,float degrees,int reaction)
        {
            if (Mathf.Abs(degrees)<=Sweep) return default;
            return new Pivot(degrees,man.PersonalPace*man.Member.Speed/Profile.Roster[(int)Role.Line].Speed,reaction);
        }

        // Tracking with his shoulders takes no step and does not reset readiness.
        static float TurnTime(Stance stance,float angle) =>
            angle<8 ? 0 : (stance==Stance.Prone ? 0 : 2)+angle/Pace(stance);

        public static int TurnTicks(Stance stance,float degrees) =>
            Mathf.RoundToInt(TurnTime(stance,Mathf.Abs(Mathf.DeltaAngle(0,degrees))));
    }
}
