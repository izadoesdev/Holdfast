using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // What a fire mission is worth against one man or hull, played through over a fixed set of draws on the public map.
        internal sealed class BarrageEstimate
        {
            readonly Battlefield map;

            internal BarrageEstimate(Battlefield map) { this.map=map; }

            // Fixed integration points, independent of play and of the order in which bids are evaluated.
            const int Samples=128;
            static readonly (Vector2 normal,float roll)[] draws=IntegrationPoints();
            static (Vector2,float)[] IntegrationPoints()
            {
                int rounds=2*Skirmish.FirePlan.RangingLimit+Skirmish.EffectRounds;
                foreach (var battery in Profile.Batteries) rounds=Mathf.Max(rounds,battery.MissionRounds);
                var points=new (Vector2,float)[Samples*(1+rounds)];
                uint state=1;
                for (int i=0;i<points.Length;i++)
                {
                    float radius=Mathf.Sqrt(-2*BattleMath.Log((i%Samples+.5f)/Samples));
                    float angle=2*Mathf.PI*Dice.Roll(ref state);
                    int j=i-(int)(Dice.Roll(ref state)*(i%Samples+1));
                    points[i]=points[j];
                    points[j]=(new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*radius,Dice.Roll(ref state));
                }
                return points;
            }

            // The survey is fixed. Reuse damage only while the exact geometry, weapon and protection match.
            // A change in lookout probability switches just the samples between the old and new thresholds.
            struct HitEstimate
            {
                internal Skirmish.FirePlan Plan;
                internal Vector2 Centre,Along,Point;
                internal float Height,Mean;
                internal Skirmish.BlastPath Path;
                internal bool Vehicle,Armored;
                internal int Durability,Watched;
                internal float[] Hits;
            }
            readonly HitEstimate[] estimates=new HitEstimate[512];
            int nextEstimate,estimateCount;

            // The ground under each impact. The same shells are played against everybody near the mark.
            readonly float[] floors=new float[draws.Length];
            (Skirmish.FirePlan plan,Vector2 centre,Vector2 along,int watched,int ground) floorsOf;

            // Somebody the shells can hit, seen from the mark, and which of the salvos have to be played against him.
            struct Victim
            {
                internal Vector2 Point;
                internal float Height,Footing;
                internal Skirmish.BlastPath Path;
                internal bool Vehicle,Armored;
                internal int Durability,Estimate,First,End;
            }
            readonly List<Victim> victims=new();

            internal void Add(Vector2 point,float height,Skirmish.BlastPath path,bool vehicle=false,bool armored=false,int durability=1) =>
                victims.Add(new Victim { Point=point,Height=height,Path=path,Vehicle=vehicle,Armored=armored,Durability=durability });

            // Integrate the same sequence the crew fires against everybody added. A common error in the lay survives between rounds.
            internal float ExpectedHits(Skirmish.FirePlan plan,float watch,Vector2 centre,Vector2 along)
            {
                int watched=Mathf.CeilToInt(watch*Samples-.5f);
                var across=Vector2.Perpendicular(along);
                Vector2 Ground(Vector2 v) => centre+across*v.x+along*v.y;
                if (!floorsOf.plan.SameShot(plan) || (floorsOf.centre,floorsOf.along,floorsOf.watched,floorsOf.ground)!=(centre,along,watched,map.SightRevision))
                {
                    System.Array.Fill(floors,float.NaN);
                    floorsOf=(plan,centre,along,watched,map.SightRevision);
                }
                var charge=Shell.ChargeFor(plan.Gun);
                var initial=plan.Spread();
                int rounds=plan.Rounds,flight=plan.Flight;
                int lead=Skirmish.WarningTicks(plan.Gun,flight);
                var corrected=plan.Spread(1);
                float total=0;
                // Each batch fits in one half of the memory and reads only the younger half, so it never writes over what it reads.
                int half=estimates.Length/2;
                for (int from=0;from<victims.Count;from+=half)
                {
                    int to=Mathf.Min(victims.Count,from+half);
                    for (int n=from;n<to;n++) victims[n]=Reserve(victims[n]);
#if UNITY_WEBGL && !UNITY_EDITOR
                    for (int n=from*Samples;n<to*Samples;n++) Play(n);
#else
                    // No salvo knows of another, and each writes only its own result.
                    System.Threading.Tasks.Parallel.For(from*Samples,to*Samples,Play);
#endif
                    for (int n=from;n<to;n++)
                    {
                        ref var estimate=ref estimates[victims[n].Estimate];
                        if (victims[n].First<victims[n].End)
                        {
                            estimate.Mean=0;
                            foreach (float hit in estimate.Hits) estimate.Mean+=hit;
                            estimate.Mean/=Samples;
                        }
                        total+=estimate.Mean;
                    }
                }
                victims.Clear();
                return total;

                Victim Reserve(Victim who)
                {
                    who.End=Samples;
                    who.Footing=map.SightBase(Ground(who.Point),null);
                    for (int n=0;n<Mathf.Min(estimateCount,half);n++)
                    {
                        int k=(nextEstimate-1-n)&(estimates.Length-1);
                        ref var known=ref estimates[k];
                        if (!known.Centre.Equals(centre) || !known.Point.Equals(who.Point) || !known.Along.Equals(along) ||
                            !known.Plan.SameShot(plan) || known.Height!=who.Height || known.Path!=who.Path ||
                            known.Vehicle!=who.Vehicle || known.Armored!=who.Armored || known.Durability!=who.Durability) continue;
                        (who.Estimate,who.First,who.End)=(k,Mathf.Min(watched,known.Watched),Mathf.Max(watched,known.Watched));
                        known.Watched=watched;
                        return who;
                    }
                    who.Estimate=nextEstimate;
                    nextEstimate=(nextEstimate+1)&(estimates.Length-1);
                    if (estimateCount<estimates.Length) ++estimateCount;
                    estimates[who.Estimate]=new HitEstimate { Plan=plan, Centre=centre, Along=along, Point=who.Point, Path=who.Path, Height=who.Height,
                        Vehicle=who.Vehicle, Armored=who.Armored, Durability=who.Durability, Watched=watched, Hits=estimates[who.Estimate].Hits ?? new float[Samples] };
                    return who;
                }

                void Play(int n)
                {
                    int i=n%Samples;
                    var who=victims[n/Samples];
                    if (i<who.First || i>=who.End) return;
                    var (point,height,path,vehicle,armored,durability)=(who.Point,who.Height,who.Path,who.Vehicle,who.Armored,who.Durability);
                    bool open=path is Skirmish.BlastPath.SameBay or Skirmish.BlastPath.OpenPost;
                    float radius=vehicle ? Skirmish.VehicleBlastRange(armored) : charge.FragmentRadius;
                    bool pressure=open || charge==BlastCharge.Thermobaric;
                    var lay=draws[i].normal*initial.Offset;
                    var offset=new Vector2(Vector2.Dot(lay,across),Vector2.Dot(lay,along));
                    bool observed=i<watched;
                    bool ranging=plan.Ranging;
                    float intact=1,damage=0;
                    int adjusted=0,spent=0,time=0,lastDive=int.MinValue/2,lastBurst=int.MinValue/2,previous=lastBurst;
                    for (int j=0;spent<rounds;j++)
                    {
                        if (!plan.Ranging && observed && time>=flight)
                        {
                            offset*=Laws.Barrage.ObservedFraction;
                            ++adjusted;
                        }
                        var draw=draws[(1+j)*Samples+i];
                        var spread=adjusted>0 ? corrected : initial;
                        var impact=offset+spread.Scatter(spent,rounds,draw.normal);
                        var delta=point-impact;
                        float d=delta.magnitude;
                        // A man already diving cannot dive again. Close impacts mask the next warning.
                        int warning=time-lead;
                        int noise=lastBurst<warning ? lastBurst : previous;
                        bool dive=!vehicle && open && time-lastDive>=Posture.ChangeTicks(Stance.Stand,Stance.Prone) && warning-noise>=Person.FireGestureTicks &&
                            d<=Skirmish.IncomingRadius;
                        if (dive) lastDive=time;
                        // In a rapid salvo the next warning can precede this impact.
                        bool nextWarning=plan.Interval(spent+1)<=lead && spent+1<rounds &&
                            d<=Skirmish.IncomingRadius;
                        // Estimate posture at impact without predicting where he will run.
                        float down=Laws.RecoverStrain(1,(time-lastBurst)*Skirmish.Step)>=Laws.Pressure ? 1 : dive || nextWarning ?
                            Posture.Sunk(Stance.Stand,Stance.Prone,lead) : 0;
                        float body=vehicle ? height : Mathf.Lerp(Skirmish.FootBody,Skirmish.LowBody,down);
                        float rise=open ? body : height;
                        float distance=Mathf.Sqrt(d*d+rise*rise);
                        if (distance<radius && (path!=Skirmish.BlastPath.SameBay || map.ClearViewAt(Ground(impact),Floor((1+j)*Samples+i,impact)+Skirmish.BurstLift,Ground(point),who.Footing+body,Planning)))
                        {
                            float exposure=Skirmish.BlastExposure(path,
                                Mathf.Lerp(j==0 ? 1 : Skirmish.CrouchedArea,Skirmish.ProneArea,down));
                            float chance=vehicle ? Skirmish.VehicleBlastChance(armored,distance,radius) :
                                charge.FragmentChance(exposure,distance,pressure);
                            damage+=chance;
                            intact*=1-chance;
                            if (durability==1 ? 1-intact==1 : damage>=durability) break;
                        }
                        if (distance<charge.PressureRadius) { previous=lastBurst; lastBurst=time; }
                        time+=ranging ? flight+plan.Interval(0) : plan.Interval(spent+1);
                        if (!ranging) { ++spent; continue; }
                        float? miss=null;
                        if (observed)
                        {
                            miss=impact.magnitude;
                            var error=draws[draws.Length-(j+1)*Samples+i];
                            offset-=Skirmish.FirePlan.Correction(offset,miss.Value,error.roll,error.normal);
                            ++adjusted;
                        }
                        var reply=Skirmish.FirePlan.AfterRound(plan.Known,j+1,adjusted,miss);
                        if (reply==Skirmish.FirePlan.Reply.Cancel) break;
                        ranging=reply==Skirmish.FirePlan.Reply.Repeat;
                    }
                    estimates[who.Estimate].Hits[i]=durability==1 ? 1-intact : Mathf.Min(1,damage/durability);
                }

                float Floor(int shell,Vector2 impact)
                {
                    ref float floor=ref floors[shell];
                    if (float.IsNaN(floor)) floor=map.SightBase(Ground(impact),null);
                    return floor;
                }
            }
        }
    }
}
