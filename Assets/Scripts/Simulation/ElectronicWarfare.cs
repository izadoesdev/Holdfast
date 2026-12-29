using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        internal const int JamPrice=60, JamReach=45, JamRadius=100;
        internal const int JamDeploy=2*Production.TicksPerSecond, JamDuration=30*Production.TicksPerSecond,
            JamCooldown=20*Production.TicksPerSecond;

        internal sealed class Jammer
        {
            [LanLocal("First sight on each player screen")] internal Skirmish.Witnesses Notified;
            internal readonly Section Carrier;
            internal readonly Vector2 Center;
            internal readonly int Online;
            internal int End;
            internal int Ready => End+JamCooldown;
            internal bool Active(int tick) => tick>=Online && tick<End && Parked;
            internal bool Parked => CanSupportWork(Carrier) && DoorStationary(Carrier);

            internal Jammer(Section carrier,Vector2 center,int now)
            {
                (Carrier,Center)=(carrier,center);
                Online=now+JamDeploy;
                End=Online+JamDuration;
            }
        }

        internal readonly Jamming Interference;
        internal List<Jammer> Jammers => Interference.Jammers;
        internal Jammer JammerOf(Section carrier) => Interference.JammerOf(carrier);
        internal sealed class Jamming
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal Jamming(Skirmish game) => this.game=game;

            internal readonly List<Jammer> Jammers=new();

            // Only cooldown is independent of a carrier's live movement and damage.
            internal int coolingCount, coolingUntil;
            bool JammersIdle => Jammers.Count==0 || game.Ticks<coolingUntil && Jammers.Count==coolingCount;

            internal Jammer JammerOf(Section carrier)
            {
                foreach (var jam in Jammers)
                    if (jam.Carrier==carrier) return jam;
                return null;
            }

            internal string Order(Group unit,Vector2 at,bool apply)
            {
                if (!game.FieldUnit(unit) || unit.Role!=game.Of(unit.Side).LightTransport) return "Select a light transport";
                var carrier=game.Team(unit);
                if (!CanSupportWork(carrier)) return "The crew can't do this now";
                if (JammerOf(carrier) is Jammer jam)
                    return game.Ticks<jam.End ? "Jammer already deployed" : Cooling;
                if (game.PickupStop(unit)) return Occupied;
                if (!game.Map.Size.Inside(at)) return "Outside district";
                if (DistanceSquared(carrier.Position,at)>JamReach*JamReach) return Distant;
                if (carrier.Company.Wants(JamPrice) is string error) return error;
                if (apply)
                {
                    carrier.Company.Supplies-=JamPrice;
                    Jammers.Add(new Jammer(carrier,at,game.Ticks));
                }
                return null;
            }

            // Interference is measured at a receiver, never at a possible contact.
            internal bool Jammed(int side,Vector2 at)
            {
                if (JammersIdle || !game.Rules.HasSide(side)) return false;
                foreach (var jam in Jammers)
                    if (game.Hostile(jam.Carrier.Side,side) && DistanceSquared(jam.Center,at)<=JamRadius*JamRadius && jam.Active(game.Ticks)) return true;
                return false;
            }

            internal void Step()
            {
                if (JammersIdle) return;
                int next=int.MaxValue;
                for (int i=Jammers.Count-1;i>=0;i--)
                {
                    var jam=Jammers[i];
                    if (game.Ticks<jam.End && !jam.Parked) jam.End=game.Ticks;
                    if (game.Ticks>=jam.Ready) Jammers.RemoveAt(i);
                    else if (game.Ticks<jam.End) next=0;
                    else next=System.Math.Min(next,jam.Ready);
                }
                (coolingUntil,coolingCount)=(next,Jammers.Count);
            }

            internal void State(ref LanHash h)
            {
                h.Add(Jammers.Count);
                foreach (var jam in Jammers)
                {
                    h.Add(jam.Carrier.Side); h.Add(jam.Carrier.Id); h.Exact(jam.Center);
                    h.Add(jam.Online); h.Add(jam.End);
                }
            }
        }
    }
}
