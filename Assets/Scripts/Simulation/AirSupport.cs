using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum AirStrike { Ready, Inbound, Lost, Blocked, Complete, Protected }

    internal struct Sortie
    {
        internal const string Name="Reaper Drone";
        internal const int Price=VehicleLibrary.ReaperPrice, Seconds=VehicleLibrary.ReaperStationSeconds, Duration=Seconds*Production.TicksPerSecond;
        internal const int TravelSeconds=VehicleLibrary.ReaperTravelSeconds, Travel=TravelSeconds*Production.TicksPerSecond;
        internal const int RefitSeconds=VehicleLibrary.ReaperRefitSeconds, Refit=RefitSeconds*Production.TicksPerSecond;
        internal const int Delay=VehicleLibrary.ReaperStrikeSeconds*Production.TicksPerSecond;
        internal int Ticket, End, Contact, Impact, ReadyAt;
        internal Vector2 Station;
        internal AirStrike Strike;
        internal bool Active => End!=0;
        internal int Arrival => End-Duration;
        internal bool OnStation(int tick) => Active && tick>=Arrival && tick<End;
        internal int Remaining(int tick) => Mathf.Clamp(End-tick,0,Duration);
        internal int UntilReady(int tick) => Mathf.Max(0,(Active ? Arrival : ReadyAt)-tick);
    }

    public sealed partial class Force
    {
        internal Sortie Air;
    }

    public sealed partial class Skirmish
    {
        internal string FlightError(Force f)
        {
            if (Winner!=0) return "Battle over";
            if (!f.Offers(Tech.Reaper)) return "Flight unavailable for this faction";
            if (!f.Learned(Tech.Reaper)) return "Research Reaper Drone in Recon";
            if (f.Air.Active) return "Reaper Drone already dispatched";
            if (f.Air.UntilReady(Ticks)>0) return "Reaper Drone is refitting";
            return OrderCheck.Cost(f,Sortie.Price).Error;
        }

        // Both starting yards are public. Protect the rival's construction
        // area plus a second ring of the same width, even if the camera pans in.
        internal static float YardProtection(Site home) => 2*BaseReach(home);
        internal bool ProtectedYard(Force f,Vector2 at)
        {
            var home=Of(-f.Side).Sites[0];
            float radius=YardProtection(home);
            return DistanceSquared(home.Position,at)<=radius*radius;
        }

        internal const string YardNotice="Enemy main FOB protected";

        internal string AirStationError(Force f,Vector2 point)
        {
            if (!Map.Size.Inside(point)) return "Choose a point inside the district";
            return ProtectedYard(f,point) ? YardNotice : null;
        }

        // The previous ticket also travels with a call. A delayed duplicate
        // can't buy a second flight, even after recall on the same paused tick.
        internal string CallAir(Force f,int ticket,Vector2 point)
        {
            if (f.Air.Ticket!=ticket) return "Reaper Drone order expired";
            if ((FlightError(f) ?? AirStationError(f,point)) is string error) return error;
            f.Supplies-=Sortie.Price;
            f.Air=new Sortie { Ticket=ticket+1, Station=point, End=Ticks+Sortie.Travel+Sortie.Duration };
            Desk(f.Side).LogAt(Ticks,"Reaper Drone en route",position:point);
            return null;
        }

        internal string RecallAir(Force f,int ticket)
        {
            if (!f.Air.Active || f.Air.Ticket!=ticket) return "Drone already departed";
            EndFlight(f,"Reaper Drone recalled");
            return null;
        }

        void EndFlight(Force f,string message)
        {
            f.Air=new Sortie { Ticket=f.Air.Ticket, ReadyAt=Ticks+Sortie.Refit };
            Desk(f.Side).LogAt(Ticks,message);
        }

        // A private live observation, never a retained witness or a radio
        // report. Even the local reveal setting can't widen this picture.
        bool AirSees(Force f,Person p) => f.Air.OnStation(Ticks) && p.Team.Side!=f.Side &&
            InDroneView(f.Air.Station,p) && ClearDroneView(f.Air.Station,p);

        internal bool AirSeesPoint(Vector3 point) =>
            Own.Air.OnStation(Ticks) && DroneSeesPoint(Own.Air.Station,point.Ground(),point.y);

        internal void AirContacts(float fraction,List<VisibleEnemy> samples)
        {
            samples.Clear();
            var f=Own;
            if (!f.Air.OnStation(Ticks)) return;
            foreach (var team in Teams(-f.Side))
                foreach (var p in team.People)
                    if (AirSees(f,p)) samples.Add(new VisibleEnemy(p,fraction,Ticks));
        }

        // Draw the current hull after live contacts have been counted. A
        // wreck is scenery, never a selectable unit or a persistent sighting.
        internal void AirWrecks(List<VisibleEnemy> samples)
        {
            var air=Own.Air;
            if (!air.OnStation(Ticks)) return;
            foreach (var p in vehicles)
                if (p.Team.Side!=Viewer && p.Health==Condition.Dead && !p.Team.Safe &&
                    !p.Recovered && !p.WreckExpired(Ticks) && InDroneFootprint(air.Station,p) &&
                    ClearDroneView(air.Station,p))
                    samples.Add(new VisibleEnemy(p,1,Ticks));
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
            if (!f.Air.OnStation(Ticks)) return "Reaper Drone en route";
            if (f.Air.Strike!=AirStrike.Ready) return "Strike already used";
            if (f.Air.Remaining(Ticks)<=Sortie.Delay) return "Drone departing too soon";
            var p=AirContact(f,key);
            if (p==null) return "Contact lost";
            if (ProtectedYard(f,p.Position)) return YardNotice;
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
            if (Ticks>=air.End) { EndFlight(f,"Reaper Drone departed"); return; }
            if (Ticks==air.Arrival)
                Desk(f.Side).LogAt(Ticks,"Reaper Drone on station",position:air.Station);
            if (air.Strike!=AirStrike.Inbound) return;
            var p=AirContact(f,air.Contact);
            if (p!=null && ProtectedYard(f,p.Position))
            {
                air.Strike=AirStrike.Protected;
                Desk(f.Side).LogAt(Ticks,"Strike stopped / "+YardNotice);
                return;
            }
            if (p==null || Near(p.Position,f.Side,DangerClose))
            {
                air.Strike=p==null ? AirStrike.Lost : AirStrike.Blocked;
                Desk(f.Side).LogAt(Ticks,p==null ? "Strike stopped / Contact lost" : "Strike stopped / Friendly units nearby");
                return;
            }
            if (Ticks<air.Impact) return;
            air.Strike=AirStrike.Complete;
            var at=p.Position;
            var landing=ShellLanding(at,out var building);
            // Record only the burst. No launch, warning, or trajectory is
            // published to either side during the cancellable delay.
            var round=new Shell(landing,landing,f.Side,Ticks,0,false,true,false,++nextAudioId);
            shells.Add(round);
            thornView?.Shells.Add(round);
            ResolveBurst(shells.Count-1,landing,building);
            Desk(f.Side).LogAt(Ticks,"Reaper Drone / Strike complete",position:at);
        }
    }
}
