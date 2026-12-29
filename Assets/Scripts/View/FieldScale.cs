using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Auto judges the field at sixty pictures a second, even on a faster screen.
    // Two clocks tell what a picture costs the chip, and neither does so alone. The chip's own also counts the wait for another
    // picture or for the screen, and the time from picture to picture counts the processor and the screen's beat. The work is
    // never more than the shorter of the two.
    internal sealed class FieldScale
    {
        internal const float Budget=1000f/60;
        const float Clear=.8f*Budget, Slack=1.02f, Patience=60;
        // One step up needs so many seconds of play in which it would have fitted, a little less while the view zooms, where
        // nobody sees it. A second in which it would not takes away as much as Against seconds in which it would.
        const float Room=60, Moving=40, Against=4, Fits=.9f*Budget;
        const float Told=2; // seconds that tell whether fewer pixels helped
        const int Late=4; // Completed timings arrive after the picture that produced them.
        readonly bool[] slow=new bool[5];
        readonly List<float> graphics=new(32), intervals=new(32), processor=new(32);
        // Measured milliseconds at 100, 90, 80, 70 and 60 percent in this view.
        readonly float[] cost=new float[5];
        int step, slot, votes, skip, best, previous=-1;
        // How much of a picture's cost at full scale goes by its pixels. All of it until a change of scale has told.
        float share=1;
        float time, room, stable, alike, returned=Patience, height, force, seen, unchanged;
        // The last step up came too early. What a picture cost once it was taken back, and that step waits for another view.
        float closed;
        bool rose, shut;

        internal float Reading { get; private set; }
        internal float Between { get; private set; }
        internal float Value => Percent/100f;
        internal int Percent => 100-10*step;
        internal int Proven { get; private set; }

        internal FieldScale(int percent)
        {
            if (percent is >=60 and <=100 && percent%10==0) step=(100-percent)/10;
            Proven=Percent;
        }

        void ClearSamples()
        {
            graphics.Clear();
            intervals.Clear();
            processor.Clear();
            time=0;
        }

        internal void Pause()
        {
            ClearSamples();
            System.Array.Clear(slow,0,slow.Length);
            votes=0;
            stable=0;
            skip=Late;
        }

        static float Middle(List<float> samples)
        {
            samples.Sort();
            return (samples[(samples.Count-1)/2]+samples[samples.Count/2])*.5f;
        }

        // A different view can make a previously impossible scale cheap again.
        static bool Different(float now,float before) => now>before*1.5f || before>now*1.5f;

        internal bool Changed(float gpu,float seconds,float cpu=0,float span=0,int people=0)
        {
            if (!(gpu>0 && seconds>0)) return false;
            if (skip>0) { --skip; return false; }
            float wall=1000*seconds;
            if (wall>6*Budget || gpu>6*Budget) return false;
            graphics.Add(gpu);
            intervals.Add(wall);
            processor.Add(cpu);
            time+=seconds;
            if (time<1f/slow.Length || graphics.Count<3) return false;
            float elapsed=time;
            Reading=Middle(graphics);
            Between=Middle(intervals);
            float busy=Middle(processor);
            ClearSamples();

            float ms=Mathf.Min(Reading,Between);
            if (Different(span,height) || Different(people,force) || unchanged>0 && Different(ms,unchanged))
            {
                (height,force)=(span,people);
                previous=-1;
                unchanged=0;
                shut=false;
                alike=0;
                System.Array.Clear(cost,0,cost.Length);
            }
            bool zooming=Mathf.Abs(span-seen)>.02f*seen;
            seen=span;

            // A slow processor or a screen holding its own refresh rate is not evidence that fewer pixels would help. Where
            // sixty a second come, whatever the chip's clock counts beyond that is a wait. Two pictures at most are on the chip
            // together: while it is busy without a break its clock counts up to twice the time between two, and what is
            // longer still was a wait for something else.
            bool sixty=Mathf.Abs(Between-Budget)<=.005f*Budget && Reading>Between;
            bool late=ms>Budget && busy<Budget && !sixty && Reading*Slack>=Between && Reading<=2*Slack*Between;
            // Three slow intervals out of five. A second reduction still needs fresh evidence at the new scale.
            if (slow[slot]) --votes;
            slow[slot]=late;
            if (late) ++votes;
            slot=(slot+1)%slow.Length;
            if (cost[step]==0 && previous>=0 && cost[previous]>0) Learn(ms/cost[previous]);
            stable+=elapsed;
            alike+=elapsed;
            returned+=elapsed;
            // The mean of the last seconds at this scale and in this view.
            cost[step]+=(ms-cost[step])*elapsed/Mathf.Min(alike,Told);
            if (shut && closed==0) closed=ms;
            if (closed>0 && ms*1.5f<closed) shut=false;
            if (step>0)
            {
                bool fits=!late && (sixty && Reading>Between*Slack || Estimate(step-1,ms)<=Fits);
                room=shut ? 0 : Mathf.Clamp(room+(fits ? elapsed : -Against*elapsed),0,Room);
            }
            if (late)
            {
                if (votes<=slow.Length/2 || unchanged>0) return false;
                // If fewer pixels bought no time, restore the sharper picture and stop probing.
                if (returned>=Patience && previous>=0 && previous<step && cost[step]*Slack>=cost[previous] && ms*Slack>=cost[previous])
                {
                    if (alike<Told) return false;
                    unchanged=ms;
                    returned=0;
                    return Set(previous,ms);
                }
                if (step==cost.Length-1) return false;
                int next=step+1;
                if (rose && stable<Patience)
                {
                    (height,force)=(span,people);
                    shut=true;
                    closed=0;
                }
                // A second notch only if one cannot leave the required reserve.
                else if (next+1<cost.Length && Estimate(next,ms)>Clear) ++next;
                return Set(next,ms);
            }

            if (stable>=Patience && Percent>best) Proven=best=Percent;
            return step>0 && room>=(zooming ? Moving : Room) && Set(step-1,ms,up:true);
        }

        static float Area(int step) => (1-.1f*step)*(1-.1f*step);

        // What a picture would cost at another scale: the part that goes by its pixels grows with their number, the rest stays.
        float Estimate(int next,float ms) => ms*(1-share+share*Area(next))/(1-share+share*Area(step));

        // The same picture just before and just after a change of scale tells that part.
        void Learn(float ratio)
        {
            float told=(1-ratio)/(1-Area(step)-ratio*(1-Area(previous)));
            if (float.IsFinite(told)) share=.5f*(share+Mathf.Clamp(told,.3f,1));
        }

        bool Set(int next,float ms,bool up=false)
        {
            cost[step]=ms;
            previous=step;
            rose=up;
            step=next;
            cost[step]=0;
            room=stable=alike=0;
            skip=Late;
            return true;
        }
    }
}
