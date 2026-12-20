using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum AirStrike { Ready, Inbound, Lost, Complete, Protected }

    internal struct Sortie
    {
        internal const string Name="Reaper Drone";
        internal const float Radius=VehicleLibrary.ReaperRadius;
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
        internal bool Covers(int tick,Vector2 at) => OnStation(tick) &&
            Look.InReach((at-Station).sqrMagnitude,Radius);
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
            if (f.Air.Active) return "Reaper Drone already dispatched";
            if (f.Air.UntilReady(Ticks)>0) return "Reaper Drone is refitting";
            return OrderCheck.Cost(f,Sortie.Price).Error;
        }

        // Starting yards are public. Protect each enemy's construction area
        // plus a second ring of the same width, even if the camera pans in.
        internal static float YardProtection(Site home) => 2*BaseReach(home);
        internal bool ProtectedYard(Force f,Vector2 at)
        {
            foreach (var other in sides)
            {
                if (other.Side==f.Side) continue;
                var home=other.Sites[0];
                float radius=YardProtection(home);
                if (DistanceSquared(home.Position,at)<=radius*radius) return true;
            }
            return false;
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

        // The Reaper tracks the whole station circle, independently of the
        // low patrol drone's sight lines. Only the aerial feed gets these tracks.
        bool AirSees(Force f,Person p) => p.Team.Side!=f.Side && p.Mobile && !p.Team.Isolated &&
            f.Air.Covers(Ticks,p.Position) && !UnderNet(p);

        internal bool AirSeesPoint(Vector3 point) => Own.Air.Covers(Ticks,point.Ground());

        internal void AirContacts(float fraction,List<VisibleEnemy> samples)
        {
            samples.Clear();
            var f=Own;
            if (!f.Air.OnStation(Ticks)) return;
            foreach (var other in sides)
            {
                if (other.Side==f.Side) continue;
                foreach (var team in Teams(other.Side))
                    foreach (var p in team.People)
                        if (AirSees(f,p)) samples.Add(new VisibleEnemy(p,fraction,Ticks));
            }
        }

        // Draw the current hull after live contacts have been counted. A
        // wreck is scenery, never a selectable unit or a persistent sighting.
        internal void AirWrecks(List<VisibleEnemy> samples)
        {
            var air=Own.Air;
            if (!air.OnStation(Ticks)) return;
            foreach (var p in vehicles)
                if (p.Team.Side!=Viewer && p.Health==Condition.Dead && !p.Team.Safe &&
                    !p.Team.Isolated && !p.Recovered && !p.WreckExpired(Ticks) && air.Covers(Ticks,p.Position))
                    samples.Add(new VisibleEnemy(p,1,Ticks));
        }

        // Keep the aim in the existing nonnegative order value and hashed sortie contact.
        // Bit 30 distinguishes a fixed point from a personnel key. Each axis has 15 bits.
        const int PointTag=1<<30, AxisMask=(1<<15)-1, PointsPerMetre=16;
        internal static int StrikePointKey(Vector2 at)
        {
            if (!FieldSize.Standard.Inside(at)) return -1;
            return PointTag | Mathf.FloorToInt(at.x*PointsPerMetre) | (Mathf.FloorToInt(at.y*PointsPerMetre)<<15);
        }

        internal static bool TryStrikePoint(int key,out Vector2 at)
        {
            at=default;
            if (key<PointTag) return false;
            at=new Vector2(key&AxisMask,(key>>15)&AxisMask)/PointsPerMetre;
            return FieldSize.Standard.Inside(at);
        }

        // A replacement can occupy the same slot with a different key.
        internal bool HasAirContact(int key) => AirContact(Own,key)!=null;

        internal Vector2? AirTrackPoint(int key,float fraction) => AirContact(Own,key) is Person p ?
            Vector2.Lerp(p.Previous,p.Position,fraction) : null;

        Person AirContact(Force f,int key)
        {
            if (key>=PointTag) return null;
            int index=PersonIndex(key);
            return index>=0 && AirSees(f,people[index]) ? people[index] : null;
        }

        bool TryStrikeAim(Force f,int key,out Vector2 at,out Person contact)
        {
            contact=AirContact(f,key);
            if (contact==null) return TryStrikePoint(key,out at) && f.Air.Covers(Ticks,at);
            at=contact.Position;
            return true;
        }

        internal string StrikeError(Force f,int key,out bool dangerClose)
        {
            dangerClose=false;
            if (!f.Air.Active || Winner!=0) return "Drone departed";
            if (!f.Air.OnStation(Ticks)) return "Reaper Drone en route";
            if (f.Air.Strike!=AirStrike.Ready) return "Strike already used";
            if (f.Air.Remaining(Ticks)<=Sortie.Delay) return "Drone departing too soon";
            if (!TryStrikeAim(f,key,out var at,out var contact))
                return key>=PointTag ? "Outside patrol circle" : "Contact lost";
            if (ProtectedYard(f,at)) return YardNotice;
            if (contact?.Team.Role is Role.Medic or Role.Ambulance) return "Medical unit";
            dangerClose=Near(at,f.Side,DangerClose);
            return null;
        }

        internal string OrderStrike(Force f,int ticket,int key)
        {
            if (f.Air.Ticket!=ticket) return "Air support order expired";
            string error=StrikeError(f,key,out _);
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
            if (!TryStrikeAim(f,air.Contact,out var at,out _))
            {
                air.Strike=AirStrike.Lost;
                Desk(f.Side).LogAt(Ticks,"Strike stopped / Contact lost");
                return;
            }
            if (ProtectedYard(f,at))
            {
                air.Strike=AirStrike.Protected;
                Desk(f.Side).LogAt(Ticks,"Strike stopped / "+YardNotice);
                return;
            }
            if (Ticks<air.Impact) return;
            air.Strike=AirStrike.Complete;
            AirBurst(f,at);
            Desk(f.Side).LogAt(Ticks,"Reaper Drone / Strike complete",position:at);
        }

        // Only publish the impact. The flight path and target stay private.
        void AirBurst(Force f,Vector2 at,Role source=Role.Mortar)
        {
            var landing=at.World(Map.Elevation(at));
            var round=new Shell(landing,landing,f.Side,Ticks,0,false,true,false,++nextAudioId,source:source);
            foreach (var (_,picture) in pictures) picture.Shells.Add(round);
            ResolveBurst(shells.Count-1);
        }
    }
}
