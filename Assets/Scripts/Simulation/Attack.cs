using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // One leg of an attack, from the choice of where to go until they are there, beaten or called back. What it
        // knows ends with it.
        internal sealed class Attack
        {
            // In the order of the roll.
            internal readonly List<Group> Squads=new();
            // Who it began with. A group gone back to top up its rounds leaves the tally, one gone with its wounded does not.
            internal readonly HashSet<int> Committed=new();
            // Where each squad forms up, where it was sent, and its station on the current turn.
            internal readonly Dictionary<int,Vector2> Axis=new(), Sent=new(), Goals=new();
            internal readonly List<Vector2> Approaches=new(2);
            internal Approach Kind;
            // Only the next stop on the road is what they are after.
            internal bool Stop;
            internal int Launched=-1, Released=-1, Attacking=-1, AssaultFrom, Arrived=-1;
            // The gun vehicle that goes with them.
            internal int Escort=-1;
            // The tank they are after.
            internal int Quarry=-1;
            // When they last came closer, how far the average squad still had to go, and how many were counted for that.
            internal int ProgressAt, Measured;
            internal float BestDistance;
            // Where each gun was sent for that tank, and the shortest drive it has had left there.
            internal readonly Dictionary<int,(Vector2 to,float left)> Drives=new();
            // Against an enemy objective they first come together out of his reach. Null once they are released.
            internal Vector2? Rally;
            // A direct advance halts on a line just inside the enemy's sight and outside rifle range before going in.
            internal Vector2? PhaseLine;
            // A fight met on the way, until when, and the house it is about.
            internal Vector2? Diversion;
            internal int ResumeAt, Visiting=-1;
            // One group covers the mark. The others take the wide turn and close together. A pair formed against an
            // enemy met on the way ends with that fight.
            internal int Holding=-1, Turning=-1, Phase, PhaseAt, Swung;
            internal bool Diverted;
            internal Vector2 FirePost, Mark, FlankWay, FlankPost;
            // Points on the outside of the mark that a flank group starting near it walks through on its way round, so
            // the route can't cut across.
            internal readonly List<Vector2> Swing=new(4);

            internal bool Flanking => Turning>=0;

            // The last bound, straight in or from the flank. Nobody is stopped on it any more.
            internal bool GoneIn => !Diversion.HasValue && (Attacking>=0 || Flanking && Phase==2);

            // Somebody in it has this place within rifle range.
            internal bool InRange(Vector2 at) => Squads.Exists(g=>(g.Position-at).sqrMagnitude<Person.RifleRange*Person.RifleRange);

            // From here the way still to go is measured afresh.
            internal void NewBound(int now) => (ProgressAt,BestDistance)=(now,float.PositiveInfinity);

            internal void State(ref Skirmish.LanHash h)
            {
                h.Add((int)Kind); h.Add(Stop); h.Add(Launched); h.Add(Released); h.Add(Attacking); h.Add(AssaultFrom); h.Add(Arrived);
                h.Add(Escort); h.Add(Quarry); h.Add(ProgressAt); h.Add(Measured); h.Add(float.IsPositiveInfinity(BestDistance) ? -1f : BestDistance);
                h.Point(Rally); h.Point(PhaseLine); h.Point(Diversion); h.Until(ResumeAt); h.Add(Visiting);
                h.Add(Holding); h.Add(Turning); h.Add(Phase); h.Add(PhaseAt); h.Add(Swung); h.Add(Diverted);
                h.Add(Mark); h.Add(FirePost); h.Add(FlankWay); h.Add(FlankPost);
                h.Add(Approaches.Count); foreach (var point in Approaches) h.Add(point);
                h.Add(Swing.Count); foreach (var point in Swing) h.Add(point);
            }
        }
    }
}
