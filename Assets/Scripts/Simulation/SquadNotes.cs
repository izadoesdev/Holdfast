using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // What the staff keep in mind about one of their squads from one review to the next.
        sealed class SquadNotes
        {
            // The last order it got from here.
            internal Errand? Last;
            // How many losses it had reported before, and whether it is too worn to attack.
            internal int Losses;
            internal bool LightDuty;
            // One more than the order it had when it was last told to lie in wait.
            internal int Lain;
            // Sent to be made up: where, and until when while nothing gets better.
            internal (Vector2 at,int until)? Recovering;
            // Since when another place has looked better than the one it is on its way to.
            internal int? Elsewhere;
            // Until when it counts as just turned round.
            internal int TurnedUntil;
            // A vehicle's visit to the fitters. Until the retry it is not sent again.
            internal (int hull,float gap,int progress,int retry,int serial)? Repair;
            // Where a supporting weapon covers from.
            internal (Vector2 point,int until)? Post;
            // Who brings it stores.
            internal Group Supplier;
            // The same road clearance as a supply line, while sheltering on a dispatch.
            internal int ClearAt;
            // Where its last trip for others came to nothing, for whom or -1, and until when it doesn't try that again.
            internal (Vector2 at,int team,int until) Failed;
            // Since when it has been at the stop or the line it is to wait on, low on a quarter nobody else holds,
            // or in an enemy base.
            internal int? Halted, Unrelieved, Overrunning;
            // Where a vehicle last got on, and for how long it has tried to drive on from there.
            internal (Vector2 at,int tried,int heard) Headway;
            // Walks until then instead of asking for a ride.
            internal int AfootUntil;
        }

        // Town and block are -1 unless it was sent to hold a quarter.
        internal struct Errand
        {
            internal int tick, serial, building;
            internal Vector2 point;
            internal bool response;
            internal int town, block;
            // Closest reported approach to this leg's destination, and when it was made.
            internal float remaining;
            internal int progressAt;
            // Only stepped aside, and may go on as soon as it can.
            internal bool waiting;
        }

        const int Patience=30*Production.TicksPerSecond;
        // How long another stop has to be the better one before a squad turns round for it.
        const int Settling=20*Production.TicksPerSecond;
        // Who has not come closer after so long won't come.
        const int StuckAfter=45*Production.TicksPerSecond;
        readonly List<SquadNotes> allNotes=new();

        SquadNotes Notes(Group g) => Notes(g.Id);

        void NoteHeadway(Group g)
        {
            var notes=Notes(g);
            var (at,tried,heard)=notes.Headway;
            if (heard==0 || (g.Position-at).sqrMagnitude>9) (at,tried)=(g.Position,0);
            else if ((g.EnRoute || g.Reply==OrderReply.HeldUp) && g.Details.Pause==OrderPause.None) tried+=g.ReportedAt-heard;
            notes.Headway=(at,tried,g.ReportedAt);
        }

        // Wedged between walls or wrecks. It goes on trying, but nobody waits for it or counts on its gun.
        internal bool Stranded(Group g) => !g.Stats.Human && Notes(g).Headway.tried>=StuckAfter;

        SquadNotes Notes(int squad)
        {
            while (allNotes.Count<=squad) allNotes.Add(new SquadNotes());
            return allNotes[squad];
        }
    }
}
