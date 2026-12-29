using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // The player's picture belongs to one machine and is drawn between ticks, so the rules ask without it.
        // Height includes lift above the surveyed ground. Refresh the side's survey once for the whole route.
        internal int ReportedFire(Group target,Vector2 at,float height,bool airborne,Battlefield.SurveyMask survey,
            List<Sighting> threats=null,Structure into=null,int post=-1,bool pictured=true)
        {
            threats?.Clear();
            if (survey==null) throw new System.ArgumentNullException(nameof(survey));
            if (!Map.Size.Inside(at) || post>=0 && into?.HasPort(post)!=true) return 0;
            if (post<0) into=null;
            var desk=Desk(target.Side);
            var picture=pictured ? Picture(target.Side) : null;
            int count=0;
            foreach (var seen in desk.Contacts.Values)
            {
                // A chart marker can outlast a firing lock. Only an existing observation can disprove it.
                if (desk.Surrendered(seen.Key) || !seen.Located(Ticks) ||
                    !ReportedShot(seen,target,at,height,airborne,survey,into,post)) continue;
                if (!seen.Stats.Human && picture?.WreckIndex(seen.Key)>=0) continue;
                if (picture?.SampledAt==Ticks &&
                    ContactByKey(picture.Contacts,seen.Key) is { Health:Condition.Dead or Condition.Unable }) continue;
                threats?.Add(seen);
                ++count;
            }
            return count;
        }

        // A report identifies a weapon class and sometimes its exact fit, never live stores or orders.
        bool ReportedShot(in Sighting seen,Group target,Vector2 at,float height,bool airborne,
            Battlefield.SurveyMask survey,Structure into,int post)
        {
            var shooter=seen.Stats;
            if (!Person.FiringPlatform(shooter,seen.Airborne)) return false;
            var room=seen.Post<0 ? null : Map.StructureAt(seen.Position,0);
            if (seen.Post>=0 && (room==null || Commander.ReportedWindow(room,seen)<0)) return false;
            var from=room?.Window(seen.Post) ?? seen.Position;
            var point=into?.Window(post) ?? at;
            var delta=point-from;
            float squared=delta.sqrMagnitude;
            bool launcher=Profile.IsLauncher(seen.Shape);
            bool fixedGun=room?.GunPost(seen.Post)==true && !launcher;
            var hull=seen.Vehicle;
            var enemy=target.Vehicle;
            var equipment=seen.ObservedEquipment ?? Faction.Union;
            bool exposed=target.Armored && target.HasReports && target.Reports[0].OpenArea(enemy,point,from)>0;
            float range=seen.MainReach(fixedGun);
            // Pilots plan round what is there against aircraft. Rifles are everywhere, and he sees them when they fire.
            bool main=(!airborne || shooter.GuardsAirspace) && Person.DirectWeapon(shooter,enemy,exposed,airborne) &&
                Person.WithinWeaponRange(shooter,hull,enemy,squared,range*range);
            if (!main && (hull==null || !ReportedMount(seen,hull,point,target.Armored,airborne,height,into,survey))) return false;

            var glass=Person.Instrument(shooter,equipment,seen.Shape,room!=null,fixedGun);
            float reach=Look.ReportReach(seen.EstimatedReach(glass,Map.SightShare(Ticks)),enemy==null,into,post,airborne);
            reach=Map.SightLimit(Ticks,reach);
            if (!Look.InReach(squared,reach)) return false;
            if (room!=null)
            {
                var facing=target.Reports.IsEmpty ? default : target.Reports[target.LeaderSlot].Facing;
                return Look.Through(Map,room,seen.Post,point,height,into,post,
                    launcher && enemy!=null ? (target.Role,facing) : null,
                    fixedGun:fixedGun,reach:reach,survey:survey);
            }
            float eye=into!=null ? BodyHeight(Map,from,shooter.Human,Stance.Stand) :
                shooter.Human ? Person.WatchHeight(Map,survey,from,seen.Facing,shooter.Eye) : shooter.Eye;
            return Look.GroundView(Map,from,eye+seen.FlightHeight,point,height,into,post,survey,true,reach);
        }

        bool ReportedMount(in Sighting seen,VehicleSpec hull,Vector2 point,bool armored,bool airborne,float height,
            Structure into,Battlefield.SurveyMask survey)
        {
            var delta=point-seen.Position;
            foreach (var gun in hull.Secondary)
            {
                if (airborne && !gun.CoversAir || !gun.CanEngage(armored,airborne) || !InSector(gun,gun.OnHull ? seen.Facing : delta.normalized,delta)) continue;
                float rise=Map.SightBase(point,into,survey)+height-
                    (Map.SightBase(seen.Position,null,survey)+seen.Stats.Eye+seen.FlightHeight);
                if (gun.CanElevate(rise/Mathf.Max(.1f,delta.magnitude))) return true;
            }
            return false;
        }
    }
}
