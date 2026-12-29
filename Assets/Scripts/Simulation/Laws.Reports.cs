using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        internal const float MarkerRadius=Look.Close;

        // Median seconds within radius = dwell + travel time scaled for stops and turns.
        // Fit to fixes, including radio delay. See docs/FORMULAS.md for the holdout.
        static (float median,float shape) ReportSpread(Profile stats,float speed,bool moving,bool held,float radius)
        {
            float travel=radius/speed;
            if (moving) return (3.2f*travel,stats.Human ? 2 : 1);
            if (held) return (149+8.3f*travel,1);
            if (Profile.Indirect(stats.Family)) return (29+5.2f*travel,1);
            return stats.Human ? (17+3.1f*travel,1.5f) : (51+7*travel,1.5f);
        }

        internal static (float median,float shape) ReportSpread(in Sighting report,float radius) =>
            ReportSpread(report.Stats,report.Vehicle?.Speed ?? report.Stats.Speed,report.Action==Sighting.Activity.Moving,
                report.Post>=0 || report.Action==Sighting.Activity.DugIn,radius);

        internal static float WatchChance(Group g,in PersonReport p,int tick,float margin)
        {
            // We know our own orders. A sentry waiting in place has a post until given a march.
            bool posted=p.Post>=0 || p.InTrench || g.Holding ||
                !g.Pending && !g.EnRoute && !g.UnderFire && p.Duty==Duty.Waiting;
            return Retained(tick-p.At,ReportSpread(g.Stats,g.Vehicle?.Speed ?? g.Stats.Speed,p.EnRoute,posted,margin));
        }

        // Round down to wake the desk before the chance can cross one half.
        internal static int MarkerReview(in Sighting report) =>
            report.At+(int)(ReportSpread(report,MarkerRadius).median/Skirmish.Step);

        internal static float ReportChance(in Sighting report,int tick,float radius)
        {
            if (report.At<0 || tick<report.At || radius<=0) return 0;
            if (tick==report.At) return 1;
            return Retained(tick-report.At,ReportSpread(report,radius));
        }

        static float Retained(int ticks,(float median,float shape) spread) => Staying(spread,ticks*Skirmish.Step);

        // The spread is the same for every place that one report is weighed at.
        internal static float Staying((float median,float shape) spread,float seconds)
        {
            var (median,shape)=spread;
            if (median<=0) return 0;
            float x=seconds/median;
            return 1/(1+x*(shape==1 ? 1 : shape==2 ? x : Mathf.Sqrt(x)));
        }
    }
}
