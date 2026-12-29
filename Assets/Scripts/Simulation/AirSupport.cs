using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum AirStrike { Ready, Inbound, Lost, Complete, Protected }

    internal struct Sortie
    {
        // What it looks into between the houses goes by SightHeight, a game choice. Where it flies is the picture's alone:
        // far above every camera. An aircraft that is the weapon itself waits lower and dives in at 45 degrees.
        internal const float Radius=VehicleLibrary.ReaperRadius, SightHeight=21, Height=20000*.3048f, LoiterHeight=Radius;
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

        // Check each tick, including fast-forward and replay.
        internal void Step(Skirmish game,Force f)
        {
            if (game.Map.WeatherAt(game.Ticks).Grounded) { game.EndFlight(f,f.Aircraft.Name+" returning / Poor visibility"); return; }
            if (game.Ticks>=End) { game.EndFlight(f,f.Aircraft.Name+" departed"); return; }
            if (game.Ticks==Arrival)
                game.Desk(f.Side).LogAt(game.Ticks,DeskUpdate.Info,f.Aircraft.Name+" on station",position:Station);
            if (Strike==AirStrike.Ready && OnStation(game.Ticks) && Remaining(game.Ticks)>Sortie.Delay &&
                game.AirTarget(f) is Person target)
                game.OrderStrike(f,Ticket,target.Key);
            if (Strike!=AirStrike.Inbound) return;
            if (!game.TryStrikeAim(f,Contact,out var at,out _))
                game.FinishStrike(f,AirStrike.Lost,"Strike stopped / Target lost from sight");
            else if (game.ProtectedYard(f,at))
                game.FinishStrike(f,AirStrike.Protected,"Strike stopped / "+Skirmish.YardNotice);
            else if (game.Ticks>=Impact)
            {
                game.AirBurst(f,at,new HitSource(f));
                game.FinishStrike(f,AirStrike.Complete,f.Aircraft.Name+" / Strike complete",at);
            }
        }

        internal void State(ref Skirmish.LanHash h)
        {
            h.Add(Ticket); h.Add(End); h.Until(ReadyAt); h.Add(Station);
            h.Add((int)Strike); h.Add(Contact); h.Add(Impact);
        }
    }

    public sealed partial class Force
    {
        internal Sortie Air;
        internal (string Name,string Code,string Payload,int Price,bool OneWay) Aircraft => Faction switch
        {
            Faction.Union => (VehicleLibrary.Reference("Reaper").Call,"REAPER","One Hellfire",Sortie.Price,false),
            Faction.Frontier => (VehicleLibrary.Reference("RivalReaper").Call,"ORION","One guided missile",Sortie.Price,false),
            Faction.China => (VehicleLibrary.Reference("ChinaReaper").Call,"GJ-2","One guided bomb",Sortie.Price,false),
            Faction.FreeTowns => (VehicleLibrary.Reference("FreeReaper").Call,"SHAHEEN","The drone is gone after its strike",600,true)
        };
    }

    public readonly partial struct FieldSize
    {
        // Bit 30 tags a point in the signed contact key. Fit each axis into its 15 bits
        // separately, using binary fractions so a decoded cursor always re-encodes exactly.
        internal const int PointTag=1<<30;
        const int Axis=1<<15;
        static float Scale(int metres) => Mathf.Min(16f,Axis/(float)Mathf.NextPowerOfTwo(metres));

        internal int StrikePointKey(Vector2 at)
        {
            if (!Inside(at)) return -1;
            return PointTag | Mathf.FloorToInt(at.x*Scale(Width)) | (Mathf.FloorToInt(at.y*Scale(Height))<<15);
        }

        internal bool TryStrikePoint(int key,out Vector2 at)
        {
            at=default;
            if (key<PointTag) return false;
            at=new Vector2((key&(Axis-1))/Scale(Width),((key>>15)&(Axis-1))/Scale(Height));
            return Inside(at);
        }
    }

    public sealed partial class Skirmish
    {
        internal OrderCheck FlightQuote(Force f)
        {
            if (Winner!=0) return new OrderCheck("Battle over");
            if (Map.WeatherAt(Ticks).Grounded) return new OrderCheck(Weather.FlightHold);
            if (f.Air.Active) return new OrderCheck(f.Aircraft.Name+" already dispatched");
            if (f.Air.UntilReady(Ticks)>0) return new OrderCheck(f.Aircraft.Name+" is refitting");
            return OrderCheck.Cost(f,f.Aircraft.Price);
        }

        // The protected yard extends one construction radius beyond the base.
        internal static float YardProtection(Site home) => 2*BaseReach(home);
        internal bool ProtectedYard(Force f,Vector2 at) => ProtectedYard(Map.Layout,f,at);

        internal static bool ProtectedYard(Vale layout,Force f,Vector2 at)
        {
            float radius=YardProtection(f.Sites[0]);
            for (int i=0;i<layout.Armies;i++)
                if (layout.Alliance(MatchRules.SideAt(i))!=layout.Alliance(f.Side) && DistanceSquared(layout.homes[i],at)<=radius*radius) return true;
            return false;
        }

        internal const string YardNotice="Enemy HQ protected";

        internal string AirStationError(Force f,Vector2 point)
        {
            if (!Map.Size.Inside(point)) return "Choose a point on the map";
            return ProtectedYard(f,point) ? YardNotice : null;
        }

        // The ticket rejects delayed duplicates even after a paused recall.
        internal string CallAir(Force f,int ticket,Vector2 point) => FlightOrder(f,ticket,point).Error;

        internal OrderCheck FlightOrder(Force f,int ticket,Vector2 point)
        {
            if (f.Air.Ticket!=ticket) return new OrderCheck(f.Aircraft.Name+" order expired");
            var check=FlightQuote(f);
            if (!check.Success) return check;
            if (AirStationError(f,point) is string error) return new OrderCheck(error);
            f.Supplies-=f.Aircraft.Price;
            f.Air=new Sortie { Ticket=ticket+1, Station=point, End=Ticks+Sortie.Travel+Sortie.Duration };
            Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,f.Aircraft.Name+" en route",position:point);
            return default;
        }

        internal string RecallAir(Force f,int ticket)
        {
            if (!f.Air.Active || f.Air.Ticket!=ticket) return "Drone already departed";
            EndFlight(f,f.Aircraft.Name+" recalled");
            return null;
        }

        internal void EndFlight(Force f,string message,Vector2? position=null)
        {
            f.Air=new Sortie { Ticket=f.Air.Ticket, ReadyAt=Ticks+Sortie.Refit };
            Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,message,position:position);
        }

        // The feed looks from the station. The orbit in the picture does not rotate the feed.
        bool AirSees(Force f,Person p) => Hostile(p.Team.Side,f.Side) && p.Mobile && !p.Team.Isolated &&
            f.Air.Covers(Ticks,p.Position) && AerialSight(f.Air.Station,p,Sortie.SightHeight,Sortie.Radius);

        internal bool AirSeesPoint(Vector3 point) => Own.Air.Covers(Ticks,point.Ground());

        internal void AirContacts(float fraction,List<VisibleEnemy> samples)
        {
            samples.Clear();
            var f=Own;
            if (!f.Air.OnStation(Ticks)) return;
            foreach (var other in sides)
            {
                if (!Hostile(other.Side,f.Side)) continue;
                foreach (var team in Teams(other.Side))
                    foreach (var p in team.People)
                        if (AirSees(f,p)) samples.Add(new VisibleEnemy(p,fraction,Ticks));
            }
        }

        // Draw wrecks after live contacts so they stay unselectable.
        internal void AirWrecks(List<VisibleEnemy> samples)
        {
            var air=Own.Air;
            if (!air.OnStation(Ticks)) return;
            foreach (var p in vehicles)
                if (p.Team.Side!=Viewer && p.Health==Condition.Dead && !p.Team.Safe &&
                    !p.Team.Isolated && !p.Recovered && !p.Cleared && air.Covers(Ticks,p.Position))
                    samples.Add(new VisibleEnemy(p,1,Ticks));
        }

        // A replacement can occupy the same slot with a different key.
        internal bool HasAirContact(int key) => AirContact(Own,key)!=null;

        internal Vector2? AirTrackPoint(int key,float fraction) => AirContact(Own,key) is Person p ?
            Vector2.Lerp(p.Previous,p.Position,fraction) : null;

        Person AirContact(Force f,int key)
        {
            if (key>=FieldSize.PointTag) return null;
            int index=PersonIndex(key);
            return index>=0 && AirSees(f,people[index]) ? people[index] : null;
        }

        internal bool TryStrikeAim(Force f,int key,out Vector2 at,out Person contact)
        {
            contact=AirContact(f,key);
            if (contact==null) return Map.Size.TryStrikePoint(key,out at) && f.Air.Covers(Ticks,at);
            at=contact.Position;
            return true;
        }

        internal string StrikeError(Force f,int key,out bool dangerClose)
        {
            dangerClose=false;
            if (!f.Air.Active || Winner!=0) return "Drone departed";
            if (!f.Air.OnStation(Ticks)) return f.Aircraft.Name+" en route";
            if (f.Air.Strike!=AirStrike.Ready) return "Strike already used";
            if (f.Air.Remaining(Ticks)<=Sortie.Delay) return "Too late, the drone is about to leave";
            if (!TryStrikeAim(f,key,out var at,out var contact))
                return key>=FieldSize.PointTag ? "Too far from where the drone circles" : "Target lost from sight";
            if (ProtectedYard(f,at)) return YardNotice;
            if (contact?.Team.Stats.Medical==true) return "Medical unit";
            dangerClose=Endangers(at,f.Side);
            return null;
        }

        internal string OrderStrike(Force f,int ticket,int key)
        {
            if (f.Air.Ticket!=ticket) return "Air support order expired";
            if (StrikeError(f,key,out _) is string error) return error;
            (f.Air.Strike,f.Air.Contact,f.Air.Impact)=(AirStrike.Inbound,key,Ticks+Sortie.Delay);
            return null;
        }

        void StepAir(Force f) => f.Air.Step(this,f);
        internal Person AirTarget(Force f) => Planner(f)!=null ? StrikeTarget(f) : null;

        internal void FinishStrike(Force f,AirStrike result,string message,Vector2? position=null)
        {
            if (f.Aircraft.OneWay) EndFlight(f,message,position);
            else
            {
                f.Air.Strike=result;
                Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,message,position:position);
            }
        }

        // Only publish the impact. The flight path and target stay private.
        internal void AirBurst(Force f,Vector2 at,HitSource hit,Role source=Role.Mortar)
        {
            var landing=at.World(Map.Elevation(at));
            var round=new Shell(landing,landing,f.Side,Ticks,0,false,true,false,++nextAudioId,source:source);
            foreach (var (_,picture) in pictures) picture.Shells.Add(round);
            ResolveBurst(shells.Count-1,hit);
        }
    }
}
