using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal (Vector2 at,int until)? SuppressArea;
    }

    public sealed partial class Skirmish
    {
        internal const float SuppressionRadius=4;
        const int SuppressionTicks=8*Production.TicksPerSecond;
        Battlefield.SurveyMask suppressionSurvey;

        internal string SuppressAreaOrder(Group unit,Vector2 at,bool apply)
        {
            if (!CanSuppress(unit)) return "Select infantry or gunners";
            if (!Map.Size.Inside(at)) return "Choose ground inside the battlefield";
            var team=Team(unit);
            // The cursor must not probe for hidden trucks, works or supply sites.
            suppressionSurvey??=new Battlefield.SurveyMask(Map);
            suppressionSurvey.Refresh(sides,unit.Side);
            bool loaded=false,inRange=false,clear=false;
            float height=Map.BoardLift(at)+.08f;
            foreach (var p in team.People)
            {
                if (!p.WeaponAvailable || p.Ammo<=0 || p.Pinned) continue;
                loaded=true;
                if (DistanceSquared(at,p.Aperture)>p.RangeSquared) continue;
                inRange=true;
                if (!new Look(p,Ticks,true).Sees(Map,at,height,survey:suppressionSurvey)) continue;
                clear=true;
                if (!SafeSuppression(p,p.Aperture,at,at)) continue;
                if (!apply) return null;
                CancelWatch(team);
                team.DirectFire(Ticks);
                foreach (var member in team.People) member.DropContact(Ticks);
                team.SuppressArea=(at,Ticks+SuppressionTicks);
                return null;
            }
            return !loaded ? "No shooter ready with ammunition" : !inRange ? "Out of range" :
                !clear ? "No clear line of fire" : "Friendlies in the line of fire";
        }

        // Keep both the ordered patch and the individual round clear, including wounded allies.
        bool SafeSuppression(Person shooter,Vector2 from,Vector2 at,Vector2 aim)
        {
            const float radius2=SuppressionRadius*SuppressionRadius;
            // A hull can reach beyond the patch. Only foot traffic fits inside this envelope.
            var pad=Vector2.one*(SuppressionRadius+.01f);
            var low=Vector2.Min(from,Vector2.Min(at,aim))-pad;
            var high=Vector2.Max(from,Vector2.Max(at,aim))+pad;
            bool same=aim.Equals(at), spread=aim!=at;
            foreach (var squad in Teams(shooter.Team.Side))
            {
                if (squad.Safe || squad.Isolated || squad.Riding!=null) continue;
                foreach (var mate in squad.People)
                {
                    if (mate.Health==Condition.Dead || mate.Recovered) continue;
                    var point=mate.Position;
                    if (squad.Stats.Human && (point.x<low.x || point.x>high.x || point.y<low.y || point.y>high.y)) continue;
                    if (DistanceSquared(point,at)<=radius2 || !same && DistanceSquared(point,aim)<=radius2) return false;
                    if (mate==shooter) continue;
                    float gap=squad.Stats.Human && mate.Mobile && mate.Stance!=Stance.Prone ? BodyGap : mate.ShotReach;
                    if (Battlefield.DistanceToLine(point,from,at)<gap ||
                        spread && Battlefield.DistanceToLine(point,from,aim)<gap) return false;
                }
            }
            return true;
        }

        bool SuppressPosition(Person p,(Vector2 at,int until) order)
        {
            var team=p.Team;
            if (Ticks>=order.until || team.HoldFire || team.Safe || team.Wiped || team.Isolated || team.Riding!=null)
            {
                team.SuppressArea=null;
                return false;
            }
            if (!p.CanShoot || p.Ducked || Ticks<p.DiveUntil || Ticks<p.ThrowUntil) return true;
            var line=order.at-p.Aperture;
            var forward=line.normalized;
            p.LookFacing=forward;
            p.LookUntil=Ticks+Person.ContactInterval;
            if (Ticks>=p.FireUntil) p.ShotFacing=forward;
            if (!p.Walking) p.TurnOnFoot(forward);
            if (!p.ReadyToFire(Ticks) || Vector2.Dot(p.Facing,forward)<.95f ||
                Ticks<order.until-SuppressionTicks+4+p.Key*7%13) return true;

            // Open on the mark, then walk the burst across it without following a contact.
            var aim=order.at;
            if (p.ActiveBurst>0)
            {
                float across=Mathf.PingPong(p.Key%8+p.BurstRound*.8f,4)-2;
                aim+=Vector2.Perpendicular(forward)*across+forward*(Roll()-.5f)*2;
                if (!Map.Size.Inside(aim) || DistanceSquared(aim,p.Aperture)>p.RangeSquared) aim=order.at;
            }
            var start=DirectPoint(p);
            var muzzle=p.MountedNest!=null ? GunTip(p) : start;
            if (!SafeSuppression(p,start.Ground(),order.at,aim)) return true;
            var look=new Look(p,Ticks);
            if (!look.Sees(Map,aim,Map.BoardLift(aim)+.08f) ||
                muzzle!=start && !ShotPath.Remaining(Map,start,muzzle,false,0,0,this,p).Passed) return true;
            var end=aim.World(Map.CollisionFloor(aim)+.08f);
            var path=ShotPath.Remaining(Map,muzzle,end,false,0,0,this,p);
            if (path.Blocked || path.Outside || path.Contact?.Team.Side==team.Side || FriendlyInLane(look,muzzle,end) || !p.SpendRound()) return true;

            var mode=p.Cycle(Ticks,line.magnitude,Roll(),null,suppressing:true);
            p.SuppressiveBurst=true;
            p.LastSuppression=Ticks;
            p.ShotFacing=(aim-muzzle.Ground()).normalized;
            if (!p.AtPost) muzzle+=Vector3.ClampMagnitude((path.Point-muzzle)*.35f,.68f);
            var weapon=p.Gunner || p.MemberRole==Role.Guard ? Weapon.Machinegun : Weapon.Rifle;
            bool hit=path.Contact!=null && !path.Hull;
            var shot=PublishShot(p,muzzle,end,path,weapon,path.Hull ? Strike.Armor : hit ? Strike.Person : Strike.Ground,hit,path.Contact);
            Impact(shot,path.Contact,path.ImpactWall(shot.Strike,path.Contact),false,mode,shots.Count-1);
            return true;
        }

        internal void HashSuppress(ref LanHash h)
        {
            foreach (var roster in rosters)
            foreach (var team in roster)
                if (team.SuppressArea is { } order)
                {
                    h.Add(team.Side); h.Add(team.Id); h.Exact(order.at); h.Add(order.until);
                }
        }
    }
}
