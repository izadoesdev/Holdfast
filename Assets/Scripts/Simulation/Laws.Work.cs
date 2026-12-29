using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // An hour of real work takes 7.5 seconds here, whatever the work is. See docs/FORMULAS.md.
        const float WorkClock=480;

        // Cubic metres of firm ground an hour. A bucket makes 160 trips in average soil, 1.15 times as many
        // swinging a quarter turn over a shallow cut, .95 full, for 50 minutes of the hour. A trench costs it
        // .92, and loose earth packs back to .80 of its volume. A man shovels 25 cubic feet, breaks included.
        const float BucketRate=160*1.15f*.95f*50/60*.92f*.80f, SpadeRate=.708f;

        // Sandbags one man fills, carries and lays in an hour, and the square metres of landing mat, 163 square feet.
        internal const float BagRate=20, MatRate=163*.3048f*.3048f;
        // His hours for a square metre of tent or of rigid hut, a tent's stove, a floodlight, a generator, a field
        // mast with its radio earthed, cabled and on the air, a cubic metre of fuel in a bladder with its hoses, and
        // each heavy piece the machine sets down.
        internal const float TentHours=9/60.4f, HutHours=90/138.2f, StoveHours=1, LampHours=.5f, GeneratorHours=1,
            MastHours=2/3f+.5f, FuelHours=12/37.9f, LiftHours=.25f;
        // A dish link: three people take its bearing, fit dishes and feeders, cable the cabin, start the sets and
        // line the dishes up on the far station.
        internal const float LinkHours=3*(9.8f+7.2f+10.2f+29.1f+20+36)/60;
        // Boards, posts and bags for a metre of trench. By eye: no manual at hand counts them apart from the digging.
        const float LiningHours=.8f;
        internal const float LiningSeconds=LiningHours*3600/WorkClock;
        // A squad of eight closes a road in an hour. Full camouflage includes finding cover and setting supports.
        internal const float RoadblockHours=8, NetHours=7.2f;
        // A squad of eight lays a small minefield in an hour.
        internal const float MineLayHours=8;
        // Clearing a lane eight metres wide through a field of that depth. Engineers find the mines with a detector
        // in 30 hours for every hundred metres. Others probe for them, 19 hours for each metre of width. Getting
        // them out takes 233.5 hours either way.
        internal static float MineClearHours(Role role) =>
            ((role==Role.Engineer ? 30 : 8*19)+233.5f)/100*2*Skirmish.Minefields.Radius;
        // A truckload takes an hour and a quarter to load, and as long to unload.
        internal const float LoadSeconds=1.25f*3600/WorkClock;
        // Lifting deck sections or taking a wreck apart with the excavator.
        internal const float MachineHands=6;
        // Trained hands get done in two hours what takes others three.
        internal static float Hands(Role role) => role==Role.Engineer ? 1.5f : 1;

        // The bucket digs while everybody else does the rest. Then the driver joins them, for as many hands as his
        // machine replaces at that work. If they are finished before him, they take up spades. Only the work is
        // shortened, not the seconds it takes to get along it.
        internal static float WorkSeconds(float earth,float manHours,float bucket,float hands,float driver=1,float way=0)
        {
            float machine=BucketRate*bucket, dug=machine>0 ? earth/machine : 0;
            float hours=machine>0 && manHours>=hands*dug ? (dug*driver+manHours)/(driver+hands) :
                (earth+SpadeRate*manHours)/(machine+SpadeRate*hands);
            return Mathf.Max(way,hours*3600/WorkClock);
        }
        // Of people digging side by side one gets along a little faster than the next. By eye.
        internal static float DigPace(int man) => 1+.12f*(man*3%7-3)/3;
        // Cubic metres an hour, for whoever shares one trench.
        internal static float DigRate(float bucket,float hands) => BucketRate*bucket+SpadeRate*hands;

        // A tank worth repairing takes ten hours of work on average. That is half its hull here, so an hour for each
        // of its twenty points, and a point is the same damage on any hull. Four people change eight blocks of a
        // broken track in 45 to 50 minutes.
        internal const int RepairSetup=8*Production.TicksPerSecond;
        const float PointHours=10/(20/2f), TrackHours=4*47.5f/60;
        internal static float RepairSeconds(bool track,float hands) => WorkSeconds(0,track ? TrackHours : PointHours,0,hands);
        // The crew still fit and the fitters beside the hull. If the whole crew is hurt, one hand comes from the stop.
        internal static float RepairHands(int crew,int fitters,Role role,Faction faction) =>
            Mathf.Max(1,crew+fitters*Hands(role)*(faction==Faction.Frontier ? 4/3f : 1));
    }
}
