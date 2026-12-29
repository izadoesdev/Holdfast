using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // A squad that holds a town by itself, under fire from more than it has people. Read from its own army's reports
        // alone, and only told: nobody fights better for it.
        internal (Town town,int block)? LastStand(Group g)
        {
            if (!g.UnderFire || !g.Stats.CanCapture || !g.Ready) return null;
            foreach (var town in towns)
            {
                int block=town.HeldBlock(g,Ticks,out bool marching);
                if (block<0) continue;
                // The flag can be gone already while its own block still counts for it.
                bool ours=town.Contested || Ours(town.Owner) || Ours(town.Reported(g.Side,Ticks).Block(block)?.Owner ?? 0);
                return ours && !marching && Outnumbered(g) && !Supported(g) ? (town,block) : null;
            }
            return null;

            bool Ours(int side) => side!=0 && !Hostile(side,g.Side);
        }

        // Everybody reported within rifle range, a vehicle with a gun for as many men as everywhere else.
        bool Outnumbered(Group g)
        {
            var desk=Desk(g.Side);
            float left=g.Present;
            foreach (var seen in desk.Contacts.Values)
            {
                if (desk.Surrendered(seen.Key) || !seen.CloseTo(g.Position,Ticks,Person.RifleRange)) continue;
                left-=seen.Stats.Human ? 1 : Commander.Armed(seen) ? Laws.GunVehicle : 0;
                if (left<0) return true;
            }
            return false;
        }

        // Another unit that can fight is near enough to use its rifles beside it.
        bool Supported(Group g)
        {
            var desk=Desk(g.Side);
            return Beside(desk) || desk.Ally!=null && Beside(desk.Ally);

            bool Beside(CommandPost post)
            {
                foreach (var other in post.Units)
                    if (other!=g && other.Ready && other.ReportedAt>=0 && (other.Stats.CanCapture || other.Stats.DirectArmor) &&
                        DistanceSquared(other.Position,g.Position)<=Laws.Square(Person.RifleRange)) return true;
                return false;
            }
        }

        // The nearest squad with nothing to do, halted or not, whose way out leaves no town of ours empty.
        internal Group ReliefFor(Group held)
        {
            Group best=null;
            foreach (var g in Desk(held.Side).Units)
            {
                if (g==held || !g.Stats.AssaultSquad || !Orderable(g) || g.Pending || g.EnRoute || g.UnderFire || g.PinnedDown ||
                    g.Busy || g.Posted || g.OnMission || g.Reserved && !g.Holding ||
                    best!=null && DistanceSquared(g.Position,held.Position)>=DistanceSquared(best.Position,held.Position) || Guards(g)) continue;
                best=g;
            }
            return best;
        }

        internal (Group helper,Vector2 goal,float seconds)? ReliefPlan(Group held,Town town,int block)
        {
            if (ReliefFor(held) is not { } helper) return null;
            var goal=MoveGoal(town.BlockCenter(block));
            return (helper,goal,ReliefSeconds(helper,goal,town,block,true));
        }

        // The next position fix is half a reporting period away on average.
        float ReportTime(Group group,Vector2 at) =>
            (Siltline.Radio.OrderDelay(Of(group.Side),at,group,report:true)+Team(group).ReportInterval*.5f)*Step;

        [LanLocal("Scratch for the relief preview")] readonly System.Collections.Generic.List<Place> reliefPlaces=new();

        // Before dispatch the leader may take cover beside the block centre. Use the same post as Move.
        internal float ReliefSeconds(Group helper,Vector2 goal,Town town,int block,bool dispatch=false)
        {
            var team=Team(helper);
            bool starting=dispatch || helper.Pending;
            var end=starting ? goal : helper.Destination;
            if (starting && PlacesAt(helper,goal,reliefPlaces,contactLine))
                foreach (var place in reliefPlaces)
                    if (place.Slot==helper.LeaderSlot) { end=place.At; break; }
            float way=Map.Routes.ToBlock(helper.Position,end,town,block,
                !starting && helper.EnRoute && helper.Course.Count>0 ? helper.Course : null);
            float delay=ReportTime(helper,end);
            if (dispatch) delay+=Siltline.Radio.OrderDelay(Of(helper.Side),helper.Position,helper)*Step;
            // The file runs at its slowest member's pace. The leader reports in without waiting for the tail.
            float seconds=0;
            for (int i=0;i<helper.Reports.Length;i++)
            {
                ref readonly var man=ref helper.Reports[i];
                if (!man.CanReport) continue;
                var pace=team.People[i].ReliefPace(man.Condition,man.Fatigue);
                seconds=Mathf.Max(seconds,Laws.WalkTime(pace,way,man.Fatigue));
            }
            return delay+(seconds>0 ? seconds : Laws.WalkTime(helper.Stats.Speed,way,helper.Tired));
        }

        bool Guards(Group g)
        {
            foreach (var town in towns)
            {
                if (town.Owner!=g.Side || town.HeldBlock(g,Ticks,out _)<0) continue;
                foreach (var other in Desk(g.Side).Units)
                    if (other!=g && other.Stats.CanCapture && town.HeldBlock(other,Ticks,out bool marching)>=0 && !marching) return false;
                return true;
            }
            return false;
        }
    }
}
