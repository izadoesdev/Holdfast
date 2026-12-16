using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum AirStrike { Ready, Inbound, Lost, Blocked, Complete }

    internal struct Sortie
    {
        internal const int Price=75, Seconds=90, Duration=Seconds*Production.TicksPerSecond;
        internal const int Delay=3*Production.TicksPerSecond;
        internal int Ticket, End, Contact, Impact;
        internal Vector2 Station;
        internal AirStrike Strike;
        internal bool Active => End!=0;
        internal int Remaining(int tick) => Mathf.Max(0,End-tick);
    }

    public sealed partial class Force
    {
        internal Sortie Air;
    }

    public sealed partial class Skirmish
    {
        // The previous ticket also travels with a call. A delayed duplicate
        // can't buy a second flight, even after recall on the same paused tick.
        internal string CallAir(Force f,int ticket,Vector2 point)
        {
            if (Winner!=0 || f.Air.Ticket!=ticket || f.Air.Active) return "Air support order expired";
            if (!Battlefield.Inside(point)) return "Choose a point inside the district";
            var quote=OrderCheck.Cost(f,Sortie.Price);
            if (!quote.Success) return quote.Error;
            f.Supplies-=Sortie.Price;
            f.Air=new Sortie { Ticket=ticket+1, Station=point, End=Ticks+Sortie.Duration };
            Desk(f.Side).LogAt(Ticks,"Air View / On station",position:point);
            return null;
        }

        internal string RecallAir(Force f,int ticket)
        {
            if (!f.Air.Active || f.Air.Ticket!=ticket) return "Drone already departed";
            EndFlight(f,"Air View / Recalled");
            return null;
        }

        void EndFlight(Force f,string message)
        {
            f.Air=new Sortie { Ticket=f.Air.Ticket };
            Desk(f.Side).LogAt(Ticks,message);
        }

        // A private live observation, never a retained witness or a radio
        // report. Even the local reveal setting can't widen this picture.
        bool AirSees(Force f,Person p) => f.Air.Active && p.Team.Side!=f.Side &&
            InDroneView(f.Air.Station,p) && ClearDroneView(f.Air.Station,p);

        internal bool AirSeesPoint(Vector3 point) =>
            Own.Air.Active && DroneSeesPoint(Own.Air.Station,point.Ground(),point.y);

        internal void AirContacts(float fraction,List<VisibleEnemy> samples)
        {
            samples.Clear();
            var f=Own;
            if (!f.Air.Active) return;
            foreach (var team in Teams(-f.Side))
                foreach (var p in team.People)
                    if (AirSees(f,p)) samples.Add(new VisibleEnemy(p,fraction,Ticks));
        }

        // A replacement can occupy the same slot with a different key.
        internal bool HasAirContact(int key) => AirContact(Own,key)!=null;

        Person AirContact(Force f,int key)
        {
            if ((uint)key<people.Count && people[key].Key==key)
                return AirSees(f,people[key]) ? people[key] : null;
            if (key>=FirstReplacement)
                foreach (var p in people)
                    if (p.Key==key && AirSees(f,p)) return p;
            return null;
        }

        internal string StrikeError(Force f,int key)
        {
            if (!f.Air.Active || Winner!=0) return "Drone departed";
            if (f.Air.Strike!=AirStrike.Ready) return "Strike already used";
            if (f.Air.Remaining(Ticks)<=Sortie.Delay) return "Drone departing too soon";
            var p=AirContact(f,key);
            if (p==null) return "Contact lost";
            if (p.Team.Role is Role.Medic or Role.Ambulance) return "Medical unit";
            return Near(p.Position,f.Side,DangerClose) ? "Friendly units nearby" : null;
        }

        internal string OrderStrike(Force f,int ticket,int key)
        {
            if (f.Air.Ticket!=ticket) return "Air support order expired";
            string error=StrikeError(f,key);
            if (error!=null) return error;
            f.Air.Strike=AirStrike.Inbound;
            f.Air.Contact=key;
            f.Air.Impact=Ticks+Sortie.Delay;
            return null;
        }

        // The order is spent on acceptance. Check every simulated tick,
        // including those between frames at fast-forward or during LAN replay.
        void StepAir(Force f)
        {
            ref var air=ref f.Air;
            if (Ticks>=air.End) { EndFlight(f,"Air View / Time expired"); return; }
            if (air.Strike!=AirStrike.Inbound) return;
            var p=AirContact(f,air.Contact);
            if (p==null || Near(p.Position,f.Side,DangerClose))
            {
                air.Strike=p==null ? AirStrike.Lost : AirStrike.Blocked;
                Desk(f.Side).LogAt(Ticks,p==null ? "Strike stopped / Contact lost" : "Strike stopped / Friendly units nearby");
                return;
            }
            if (Ticks<air.Impact) return;
            air.Strike=AirStrike.Complete;
            var at=p.Position;
            var building=StruckBuilding(at);
            var landing=at.World(Map.Elevation(at)+(building!=null ? building.Floor+3 : 0));
            // Record only the burst. No launch, warning, or trajectory is
            // published to either side during the cancellable delay.
            var round=new Shell(landing,landing,f.Side,Ticks,0,false,true,false,++nextAudioId);
            shells.Add(round);
            thornView?.Shells.Add(round);
            ResolveBurst(shells.Count-1,round,building);
            Desk(f.Side).LogAt(Ticks,"Air View / Strike complete",position:at);
        }
    }
}
