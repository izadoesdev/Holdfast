using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // What a commander knows of the enemy, from his side's own reports and the public map only: who was seen where, what
        // their heavy weapons cover, and where our people were hit.
        internal sealed class Picture
        {
            readonly Force own;
            readonly IReadOnlyList<Structure> buildings;
            readonly Battlefield map;
            // Set at the start of each review.
            internal CommandPost Desk;
            internal int Now;

            internal Picture(Force own,IReadOnlyList<Structure> buildings,Battlefield map)
            {
                this.own=own;
                this.buildings=buildings;
                this.map=map;
                Heavy=own.Heavy ?? new HeavyWeapons();
            }

            // Whether a work or a squad belongs to somebody we fight.
            internal bool Theirs(int side) => side!=0 && map.Layout.Alliance(side)!=map.Layout.Alliance(own.Side);

            // ---- Who was seen where ----

            // Own snapshot between reviews. Only Latest consults incoming reports immediately.
            internal readonly Dictionary<int,Sighting> Contacts=new();
            internal void ReadContacts() => Desk.ReadContacts(Contacts,Now);

            internal Sighting Latest(Sighting c)
            {
                if (Contacts.TryGetValue(c.Key,out var local) && local.Supersedes(c,Now)) c=local;
                return Desk.Contacts.TryGetValue(c.Key,out var seen) && seen.Supersedes(c,Now) ? seen : c;
            }

            // What stands against us at a place, in men: whoever was reported within reach of it and is likely still there, the
            // tanks the staff remembers, there or with the place in their sights, and four for every town quarter or base in
            // enemy hands. Somebody reported is seldom alone.
            internal float Against(Vector2 at,float reach,float held,Town town=null)
            {
                float men=0, guns=0;
                foreach (var seen in Contacts.Values)
                {
                    if (seen.Stats.DirectArmor || (seen.Position-at).sqrMagnitude>=reach*reach) continue;
                    float there=Laws.ReportChance(seen,Now,reach);
                    if (seen.Stats.Human) { men+=there; held=Mathf.Max(held,there); }
                    else if (Armed(seen)) guns+=there;
                }
                foreach (var t in Threats)
                {
                    if ((t.At-at).sqrMagnitude>=reach*reach && !(t.Armour && (town!=null ? Covers(t,town) : Covers(t,at)))) continue;
                    if (t.Armour) ++guns;
                    else if (t.Site) held=Mathf.Max(held,1);
                }
                return Mathf.Max(men,held*Laws.Quarter)+guns*Laws.GunVehicle;
            }

            // ---- The enemy's heavy weapons, as reported ----

            internal readonly HeavyWeapons Heavy;
            internal List<Threat> Threats => Heavy.All;
            internal int OutpostRevision;

            // Refresh from the desk's contacts and the enemy works our people have seen.
            internal void Remember()
            {
                if (OutpostRevision!=Desk.OutpostRevision)
                {
                    OutpostRevision=Desk.OutpostRevision;
                    for (int i=0;i<buildings.Count;i++)
                    {
                        var b=buildings[i];
                        if (!Theirs(b.BuiltBy) || b.Collapsed || !b.Ring) continue;
                        int observed=Desk.OccupiedAt(b.Center);
                        if (observed>=0) Heavy.Note(-1-i,b.Center,observed,null);
                    }
                }
                // Scouts report a fixed site again only when its ownership changes.
                for (int i=Threats.Count-1;i>=0;i--)
                    if (Threats[i].Site && (buildings[-1-Threats[i].Key].Collapsed || Desk.OccupiedAt(Threats[i].At)<0)) Threats.RemoveAt(i);
                Heavy.Forget(Desk,map,Now,Contacts);
            }

            // Whether a reported weapon covers a point: within its reach and in its sight.
            internal bool Covers(Threat t,Vector2 p)
            {
                float distance=(p-t.At).sqrMagnitude;
                return Look.InReach(distance,map.SightLimit(Now,t.Reach)) && (distance<Look.CloseSquared || t.Sees(map,p));
            }

            // Whether somebody walks out of cover into its sights on the way. Whoever stands in them already may leave them.
            internal bool Crosses(Threat t,Vector2 from,Vector2 to)
            {
                float way=Vector2.Distance(from,to);
                bool hidden=false;
                for (float gone=0;gone<way;gone+=20)
                {
                    bool seen=Covers(t,Vector2.MoveTowards(from,to,gone));
                    if (seen && hidden) return true;
                    hidden|=!seen;
                }
                return false;
            }

            // Whether it shoots into a town, from inside or from anywhere else.
            internal bool Covers(Threat t,Town town)
            {
                if (Covers(t,town.Center)) return true;
                for (int b=0;b<Town.BlockCount;b++) if (Covers(t,town.BlockCenter(b))) return true;
                return false;
            }

            // Use the last reported chassis and bearing. A bow or roof gun can still cover
            // a standing squad below the cannon, even when the coax cannot.
            internal static bool BelowGun(Battlefield map,in Sighting seen,Vector2 at)
            {
                if (seen.ObservedEquipment==null || seen.Facing==default ||
                    seen.Vehicle is not { Plates: { } plates } hull) return false;
                var aim=(at-seen.Position).normalized;
                var bed=plates.Support.Fit(map,seen.Position,seen.Facing,false);
                var delta=at.World(map.PhysicalHeight(at)+Skirmish.BodyHeight(map,at,true,Stance.Stand))-
                    Skirmish.RoofCradle(plates,seen.Position,seen.Facing,aim,bed);
                if (hull.ClearsDeck(seen.Facing,aim,delta.y/Mathf.Max(.1f,delta.Ground().magnitude),bed.Slope)) return false;
                foreach (var station in hull.Secondary)
                    if (!station.Shared && station.CanEngage(false) && (!station.OnHull ||
                        Mathf.Abs(BattleMath.SignedAngle(seen.Facing,aim))<=station.HalfArc)) return false;
                return true;
            }

            // How much reported fire covers a point, in units of the kill zones
            // its sections were hurt in: a tank's field of fire counts three, a
            // machine gun's two, the edge of its reach half.
            float Exposure(Vector2 p,bool againstArmour=false)
            {
                float sum=0;
                foreach (var t in Threats)
                {
                    if (!Hits(t,p,againstArmour)) continue;
                    float weight=t.Armour ? (againstArmour ? 1 : 3) : 2;
                    if (!t.Still) weight*=.5f;
                    // Closer in counts for more, so a side further round is preferred.
                    float d=(p-t.At).magnitude;
                    sum+=weight*Mathf.Clamp01(1.2f-d/map.SightLimit(Now,t.Reach));
                }
                return sum;
            }

            // Whether any of it covers the point at all.
            internal bool Swept(Vector2 p)
            {
                foreach (var t in Threats) if (Hits(t,p,false)) return true;
                return false;
            }

            // Somebody close beside a tank can stand below its guns.
            bool Hits(Threat t,Vector2 p,bool armour) => Covers(t,p) && (armour || !t.Armour || (p-t.At).sqrMagnitude>=Look.CloseSquared ||
                !Contacts.TryGetValue(t.Key,out var seen) || !BelowGun(map,seen,p));

            internal int ArmourReported => Threats.FindAll(static t=>t.Armour).Count;

            internal bool ArmourCovers(Vector2 p) => CoveringArmour(p)!=null;

            internal Threat CoveringArmour(Vector2 p,bool stationary=false)
            {
                Threat nearest=null;
                float best=float.PositiveInfinity;
                foreach (var t in Threats)
                {
                    if (!t.Armour) continue;
                    float d=(p-t.At).sqrMagnitude;
                    // Nobody plans a hunt round one that drives about. It covers all the same what it looks into.
                    if (stationary && !t.Still) continue;
                    if (d>=best || !Covers(t,p)) continue;
                    if (!stationary) return t;
                    nearest=t;
                    best=d;
                }
                return nearest;
            }

            // A machine gun does nothing to armour that shoots into a town, or at a place.
            internal bool Outgunned(Group g,Town town) => g.Stats.MountedGun && Threats.Exists(t=>t.Armour && Covers(t,town));
            internal bool Outgunned(Group g,Vector2 at) => g.Stats.MountedGun && Threats.Exists(t=>t.Armour && Covers(t,at));

            internal bool GunNear(Vector2 p) => Threats.Exists(t=>!t.Armour && (t.At-p).sqrMagnitude<20*20);

            // ---- Where a launcher team can take on one that is parked ----

            // Whether a vehicle there has the door in view, or the first steps out of it.
            internal bool HasDoor(Vector2 vehicle,Structure house)
            {
                var step=(house.Door-house.Center).normalized*5;
                return (house.Door-vehicle).sqrMagnitude<Person.RifleRange*Person.RifleRange &&
                    (map.ClearView(vehicle,2.24f,house.Door,1.4f,Planning) || map.ClearView(vehicle,2.24f,house.Door+step,1.4f,Planning));
            }

            // Which houses have a window on the parked vehicle, by their number. Each is asked again once the vehicle has moved
            // or the house itself has changed. What stands between them comes from the public map, where nothing falls.
            readonly Dictionary<int,((int,int,int,ulong) built,bool open)> overlooking=new();
            (int key,int since) overlooked=(-1,-1);

            // Whether it can be hit from one of this house's windows, whoever stands where now.
            internal bool Overlooks(Structure house,Threat target)
            {
                if (overlooked!=(target.Key,target.Since))
                {
                    overlooked=(target.Key,target.Since);
                    overlooking.Clear();
                }
                var built=(house.FractureRevision,house.Stage,house.Fortification,house.Fire?.Closed ?? 0);
                if (overlooking.TryGetValue(house.Id,out var known) && known.built==built) return known.open;
                bool open=false;
                // Windows keep their number when others are lost, and nobody can stand at a lost one.
                for (int i=0;i<house.Holders.Length && !open;i++) open=house.SafePost(i) && Look.Through(map,house,i,target.At,2.24f,planning:Planning);
                overlooking[house.Id]=(built,open);
                return open;
            }

            // The one rule for where a launcher team takes on a parked vehicle, for a town and for an attack: at a window that
            // looks on it, or on open ground that favours its weapon. Against a tank no open ground does.
            internal bool Takes(Vector2 at,Structure house,Threat target,LauncherSpec launcher) => house!=null ? Overlooks(house,target) :
                Favoured(at,target,launcher) && HasShot(at,target,launcher);

            internal Vector2 ReportedFacing(Threat target) =>
                Contacts.TryGetValue(target.Key,out var seen) ? seen.Facing.normalized : Vector2.zero;

            // Open ground where the launcher wins more often than not: a carrier's flank, a missile from far out
            // or a rocket from close in. A missile also wins head-on from beyond 120 m. A tank wins everywhere.
            internal bool Favoured(Vector2 at,Threat target,LauncherSpec launcher)
            {
                if (target.NeedsWindow) return false;
                var line=at-target.At;
                float distance=line.magnitude, bearing=Vector2.Dot(ReportedFacing(target),line)/Mathf.Max(1,distance);
                if (bearing>.64f) return launcher.Guided && distance>=120;
                return !launcher.Guided ? distance<=60 : launcher!=LauncherSpec.Javelin || bearing<-.64f || distance>=110;
            }

            internal bool HasShot(Vector2 from,Threat target,LauncherSpec launcher) =>
                (from-target.At).sqrMagnitude<=launcher.Effective*launcher.Effective &&
                map.ClearView(from,Laws.StandingEye,target.At,2.24f,Planning);

            // ---- Where it is dangerous ----

            // Where our people were hit. A loss is a report like any other: whoever did it was there.
            internal readonly List<Sighting> Scars=new();

            // Until he has probably moved on, or our own people have stood there in peace fifteen seconds later.
            internal void ForgetScars() => Scars.RemoveAll(scar=>!scar.CloseTo(scar.Position,Now) ||
                HeavyWeapons.StoodQuiet(Desk,map,scar.Position,scar.At+300) || QuietCrew(scar));

            // Once the shooter's fix lapses, a fresh all-clear from the stranded crew clears its own mark.
            bool QuietCrew(Sighting scar)
            {
                if (scar.Key<0) return false;
                var hull=Desk.Units[scar.Key];
                return hull.Disabled && hull.ReportedAt>=scar.At && !scar.Located(hull.ReportedAt) &&
                    Now-hull.ReportedAt<CommandPost.Expiry &&
                    !Skirmish.Contested(Desk,hull,Now) && !UnderGuns(hull.Position);
            }

            // Our people were hit round here, and whoever did it has probably not left.
            internal bool Bled(Vector2 at)
            {
                foreach (var scar in Scars)
                    if (scar.CloseTo(at,Now)) return true;
                return false;
            }

            internal float Danger(Vector2 p,bool againstArmour=false)
            {
                float danger = Exposure(p,againstArmour);
                foreach (var scar in Scars)
                    if ((scar.Position-p).sqrMagnitude < 18*18) danger += 1;
                return danger;
            }

            internal bool InView(Vector2 from,Vector2 at,float reach=Person.RifleRange,float eye=1.6f) => Look.InReach((from-at).sqrMagnitude,map.SightLimit(Now,reach)) &&
                map.ClearView(from,eye,at,1.4f,Planning);

            // Somebody who has probably not left can hit this place from where he was reported.
            internal bool UnderGuns(Vector2 at)
            {
                if (Swept(at)) return true;
                foreach (var seen in Contacts.Values)
                    if (Armed(seen) && InView(seen.Position,at,seen.CoverageIn(map.SightShare(Now)),seen.Stats.Eye)) return true;
                return false;
            }

            // For drivers: none of them can see this place, nor the ground this far round it, and nobody was hit there,
            // whether anybody saw the shooter or not.
            internal bool OutOfSight(Vector2 at,float room=0)
            {
                for (int i=0;room>0 && i<4;i++)
                    if (!OutOfSight(at+Turn(Vector2.up*room,i*90))) return false;
                return !Bled(at) && !UnderGuns(at);
            }
        }
    }
}
