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
            internal readonly Section Carrier;
            internal readonly Vector2 Center;
            internal readonly int Online;
            internal int End;
            internal int Ready => End+JamCooldown;
            internal bool Parked => CanSupportWork(Carrier) && DoorStationary(Carrier);

            internal Jammer(Section carrier,Vector2 center,int now)
            {
                Carrier=carrier;
                Center=center;
                Online=now+JamDeploy;
                End=Online+JamDuration;
            }
        }

        internal readonly List<Jammer> Jammers=new();

        // Only cooldown is independent of a carrier's live movement and damage.
        int coolingCount, coolingUntil;
        bool AllCooling => Ticks<coolingUntil && Jammers.Count==coolingCount;

        internal Jammer JammerOf(Section carrier)
        {
            foreach (var jam in Jammers)
                if (jam.Carrier==carrier) return jam;
            return null;
        }

        internal string JamOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || unit.Role!=Of(unit.Side).LightTransport) return "Select a light transport";
            var carrier=Team(unit);
            if (!CanSupportWork(carrier)) return "Transport unavailable";
            if (JammerOf(carrier) is Jammer jam)
                return Ticks<jam.End ? "Jammer already deployed" : "Jammer cooling down";
            if (PickupStop(unit)) return "Park before deploying the jammer";
            if (!Map.Size.Inside(at)) return "Outside district";
            if (DistanceSquared(carrier.Position,at)>JamReach*JamReach) return "Beyond jammer reach";
            if (OrderCheck.Cost(carrier.Company,JamPrice).Error is string error) return error;
            if (apply)
            {
                carrier.Company.Supplies-=JamPrice;
                Jammers.Add(new Jammer(carrier,at,Ticks));
            }
            return null;
        }

        // Interference is measured at a receiver, never at a possible contact.
        internal bool Jammed(int side,Vector2 at)
        {
            if (Jammers.Count==0 || AllCooling || !Rules.HasSide(side)) return false;
            foreach (var jam in Jammers)
                if (jam.Carrier.Side!=side && Ticks>=jam.Online && Ticks<jam.End &&
                    DistanceSquared(jam.Center,at)<=JamRadius*JamRadius && jam.Parked) return true;
            return false;
        }

        internal void StepEw()
        {
            if (Jammers.Count==0 || AllCooling) return;
            int next=int.MaxValue;
            for (int i=Jammers.Count-1;i>=0;i--)
            {
                var jam=Jammers[i];
                if (Ticks<jam.End && !jam.Parked) jam.End=Ticks;
                if (Ticks>=jam.Ready) Jammers.RemoveAt(i);
                else if (Ticks<jam.End) next=0;
                else next=System.Math.Min(next,jam.Ready);
            }
            coolingUntil=next;
            coolingCount=Jammers.Count;
        }

        internal void HashEw(ref LanHash h)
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
