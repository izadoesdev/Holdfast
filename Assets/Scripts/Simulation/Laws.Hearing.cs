using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // ISO 9921 A.1, A.3 and A.5. Effective level at one real metre.
        internal const float QuietDb=30, DetectionDb=3, SpeechDb=10;
        internal const float VoiceDb=78-.4f*(78-75);
        const float Decibels=4.34294482f; // 10/ln(10), also needed during Skirmish initialisation.
        internal static float FreeFieldLoss(float metresSquared) =>
            BattleMath.Log(Mathf.Max(1,metresSquared))*Decibels;

        internal static float HearingRange(float sourceDb,float noiseDb,float marginDb=DetectionDb) =>
            sourceDb<noiseDb+marginDb ? 0 :
            Mathf.Sqrt(Power(sourceDb-noiseDb-marginDb))/Person.FootScale;

        // A direct exchange masks a word while the listener fires or takes a close impact.
        // Seeing an enemy or remembering pressure is not itself a sound.
        static float LocalNoise(Person listener,int tick)
        {
            float background=tick<listener.FireUntil || tick-listener.LastImpact<Person.FireGestureTicks ? 110 : QuietDb;
            return listener.Team.Stats.Human ? background : Mathf.Max(background,EngineDb(listener));
        }

        internal static bool Hears(Person listener,int tick,float distanceSquared,float sourceDb,float marginDb=DetectionDb,
            Spectrum engine=null) => engine!=null ?
            EnginePower(engine,sourceDb,distanceSquared)>=Power(LocalNoise(listener,tick)+marginDb) :
            sourceDb-FreeFieldLoss(distanceSquared*Person.FootScale*Person.FootScale)>=LocalNoise(listener,tick)+marginDb;

        // In power units, free-field loss is division by r². A positive margin over
        // all other engines and the background can hold for at most one source.
        static float Power(float db) => BattleMath.Exp(db/Decibels);
        static readonly float DetectionPower=Power(DetectionDb), ScreenPower=Power(-5); // NZTA §2, fig. 2.7

        internal static float EnginePower(Spectrum sound,float db,float distanceSquared) =>
            Power(db)*sound.Transmission(Mathf.Sqrt(distanceSquared))/
            Mathf.Max(1,distanceSquared*Person.FootScale*Person.FootScale);

        // Use the median two-axis error as the limit for a position fix (FORMULAS.md).
        const float EngineFixRange=MarkerRadius/.3695092f;
        internal static bool LocatesEngine(Vector2 delta) => delta.sqrMagnitude<EngineFixRange*EngineFixRange;

        internal static Person HeardEngine(Battlefield map,Person listener,int tick,System.Collections.Generic.List<Person> vehicles)
        {
            var at=listener.Position;
            if (!listener.AtPost)
            {
                bool close=false;
                foreach (var v in vehicles)
                    if (v.Team.Hostile(listener.Team) && v.Mobile && !v.Team.Isolated &&
                        (v.Airborne || LocatesEngine(v.Position-at))) { close=true; break; }
                if (!close) return null;
            }
            var air=Air.For(map.Layout.Land);
            var ear=at.World(map.SightBase(at,listener.Inside ? listener.Building : null)+listener.FloorHeight+listener.EyeHeight(map,tick));
            float noise=Power(LocalNoise(listener,tick)), loudest=0;
            Person source=null;
            // As it reaches the ear with no wall in the way. Nothing for an engine that makes no sound.
            float Open(Person v,out Vector3 point)
            {
                point=default;
                if (v.Team.Isolated) return 0;
                float db=EngineDb(v);
                if (float.IsNegativeInfinity(db)) return 0;
                point=v.Position.World(map.Elevation(v.Position)+EngineHeight);
                if (v.Flight!=null)
                {
                    var mast=v.Team.Vehicle.Plates.Rotor;
                    point=(v.Position+v.Facing*mast.x+Vector2.Perpendicular(v.Facing)*mast.z).World(v.Flight.Level+mast.y);
                }
                return EnginePower(air.Engine(v.Team.Vehicle),db,(point-ear).sqrMagnitude);
            }
            // A wall only takes away. Unless the loudest hostile engine would be heard with every other one behind a wall, no ray can tell.
            float total=0, hostile=0;
            foreach (var v in vehicles)
            {
                float level=Open(v,out _);
                total+=level;
                if (level>hostile && v.Team.Hostile(listener.Team)) hostile=level;
            }
            // The margin is for rounding in the two sums.
            if (hostile*1.001f<DetectionPower*(noise+ScreenPower*(total-hostile))) return null;
            foreach (var v in vehicles)
            {
                float level=Open(v,out var point);
                if (level<=0) continue;
                if (!map.ClearWalls(point,ear)) level*=ScreenPower;
                if (level<=loudest) { noise+=level; continue; }
                noise+=loudest;
                loudest=level;
                source=v;
            }
            if (source==null || !source.Team.Hostile(listener.Team) || loudest<noise*DetectionPower) return null;
            return source;
        }

        // Loiselle et al. fig. 3, Anderson and Zahorik figs. 6–9. Independent errors in bearing and log10 range.
        internal static Vector2 PlaceEngine(Vector2 delta,float bearing,float range)
        {
            float angle=bearing*(8.13f*Mathf.Deg2Rad);
            float scale=BattleMath.Exp(range*.226f*2.302585093f);
            return (delta*BattleMath.Cos(angle)+Vector2.Perpendicular(delta)*BattleMath.Sin(angle))*scale;
        }

        // FAA AM-10/18 p. 14, NASA HIDH p. 180. Round once after the whole phrase.
        const float WordSeconds=60f/150;
        internal static int MessageTicks(int words,float response=.16f) =>
            Mathf.CeilToInt((words*WordSeconds+response)*Production.TicksPerSecond);

        // Dhrruvakumar & Yathiraj, table 3. A personal set already carried
        // the word, but the squad cannot act before the order arrives.
        internal static int OrderReaction(bool personalRadio,float quantile)
        {
            float spread=.19934f*Mathf.Sqrt(12)*(quantile-.5f);
            return Mathf.Max(1,MessageTicks(personalRadio ? 0 : 1,.62723f-WordSeconds+spread));
        }
    }

    public sealed partial class Skirmish
    {
        void Listen(Section squad)
        {
            foreach (var p in squad.People)
            {
                if (!p.Mobile || p.Descent!=null || p.Target!=null || p.HasNews(Ticks) || Ticks<p.NextBroadcast) continue;
                var engine=Laws.HeardEngine(Map,p,Ticks,vehicles);
                if (engine==null) continue;
                var delta=engine.Position-p.Position;
                bool located=Laws.LocatesEngine(delta);
                if (!located && !p.AtPost && !engine.Airborne) continue;
                var estimate=Map.Size.Clamp(p.Position+Laws.PlaceEngine(delta,Gauss(p),Gauss(p)));
                if (estimate==engine.Position) continue;
                if (!located)
                {
                    // A bearing can turn a sentry, but does not locate the engine on the map.
                    p.Warn(estimate,Ticks);
                    if (!squad.Isolated && RadioOverride(squad.Side,p.Position)!=false)
                        Desk(squad.Side).HearEngine(new Sighting(engine,Ticks,p.ReportName,estimate),p.Position,squad.Id,engine.Airborne);
                    if (engine.Airborne) return;
                    continue;
                }
                var report=new Sighting(engine,Ticks,p.ReportName,estimate);
                p.Hear(report);
                RadioFor(squad.Side).Share(p,p.SharedReport,Supported(squad));
                return;
            }
        }
    }
}
