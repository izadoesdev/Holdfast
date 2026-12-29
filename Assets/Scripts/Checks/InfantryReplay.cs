using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;
using static Siltline.FieldView;

namespace Siltline
{
    // Scenes the rules never play by themselves, for the checks and the films.
    internal static partial class Staging
    {
#if UNITY_EDITOR
        // Visibility checks change sight at a frozen tick, including partway through a lift.
        internal static void StagePickup(this Person helper,int tick,float progress)
        {
            helper.Duty=Duty.Carrying;
            helper.patient.Duty=Duty.Evacuated;
            helper.liftSince=tick-Mathf.RoundToInt(Person.LiftTicks*progress);
        }
#else
        // Put a round on a repeatable line. CombatStep still owns the
        // landing check, pressure, injury rolls, displacement and expiry.
        internal static Grenade WatchGrenade(this Skirmish game,Person thrower,Person subject,Vector2 aim,bool spotted)
        {
            var round=game.GrenadeFlight(thrower,subject,aim,out var room);
            Skirmish.Witnesses seen=default;
            if (spotted)
            {
                seen.Add(1);
                game.alderView.Grenades.Add(round);
            }
            game.live.Add((round,room,seen,thrower));
            game.AllGrenades.Add(round);
            game.Picture(-1)?.Grenades.Add(round);
            return round;
        }

        internal static void WatchShell(this Skirmish game,Vector2 at,int remaining,Role source=Role.Mortar,Vector2? from=null)
        {
            var tube=from ?? at+Vector2.right*(at.x>game.Map.Size.Width/2 ? -120 : 120);
            int flight=Skirmish.BatteryFlightTicks(Role.Mortar,120);
            var round=new Shell(tube.World(game.Map.Elevation(tube)+1),game.ShellLanding(at,out _,launch:true),-1,
                game.Ticks+remaining-flight,flight,false,false,false,++game.nextAudioId,source:source);
            game.shells.Add(round);
            game.Picture(-1)?.Shells.Add(round);
            game.inbound.Add((game.shells.Count-1,null,null,null));
        }
#endif
    }

    // What stands on the screen, read back from the finished rigs.
    internal static partial class FieldWatch
    {
        // Read the same finished rig in the editor checks and the player replay.
        internal static Figure Watched(this FieldView view,Person p) => p.Team.Side==view.game.Viewer ? view.groups[p.Team.Id][p.Slot] : view.sightings[p.Key];

        internal static Vector3 TakeHips(this FieldView view,Person p)
        {
            var act=view.Watched(p).Act;
            return act.body.TransformPoint(act.pose.Hips);
        }
        internal static (Takes.Use use,string intent,string take,float time) WatchTake(this FieldView view,Person p)
        {
            var f=view.Watched(p);
            if (!f.Shown || f.CarryHidden || f.Act==null || string.IsNullOrEmpty(f.Act.Playing))
                throw new System.InvalidOperationException($"Missing performer for {p.MemberRole} {p.Key}");
            return (f.Act.Use,f.ClipName,f.Act.Playing,f.Act.PlayTime);
        }

        internal static (float aboveHelmet,float gap) DroppedWeapon(this FieldView view,Person actor)
        {
            var f=view.Watched(actor);
            var stock=f.Act.Butt();
            var muzzle=f.Act.Gun.TransformPoint(f.Muzzle);
            float radius=KitRadius(f.ModelRole)*f.Stature;
            float Gap(Vector3 p) => p.y-f.Fall.Surface.Floor(p)-radius;
            return (Mathf.Max(stock.y,muzzle.y)+radius-f.Act.Crown.y-SkullRadius*f.Stature,
                Mathf.Min(Gap(stock),Gap(muzzle)));
        }

        internal static float? DrawClearance(this FieldView view,Person actor)
        {
            var f=view.Watched(actor);
            if (!f.Tube.Tip(out var tip)) return null;
            var tail=f.Tube.Rear;
            var ground=f.Fall.Surface;
            return Mathf.Min(tip.y-ground.Floor(tip),tail.y-ground.Floor(tail))-KitRadius(Role.AntiArmor)*f.Stature;
        }

        internal static Transform WatchBody(this FieldView view,Person p) => view.Watched(p).Body;
        internal static void WatchRaid(this FieldView view,Section team,bool night)
        {
            var outfits=new HashSet<(int group,int outfit)>();
            foreach (var man in team.People)
            {
                var f=view.Watched(man);
                if (f.Person.Face!=Individual.Head(man.Key,team.Equipment,man.Slot))
                    throw new System.InvalidOperationException($"{team.Call} slot {man.Slot} disagrees with the portrait");
                if (team.Equipment==Faction.FreeTowns && !outfits.Add((man.Slot/Individual.Outfits,f.Person.Face%Individual.Outfits)))
                    throw new System.InvalidOperationException($"{team.Call} repeats a Raider outfit");
                var name=Profile.RaidSkin(team.Equipment,man.Slot);
                var outfit=view.Uniform(name);
                string arm=RaidWeapon(man.Member,team.Equipment,man.Slot);
                var kit=view.Prefab(arm+"Magazine");
                var issued=team.Stats.ShoulderFor(team.Equipment,man.Slot);
                if (issued!=null && man.HasTube)
                {
                    var tube=view.Prefab(LightTube.Model(team.Equipment,true,issued.Air));
                    if (f.Tube?.Muzzle!=tube.transform.Find("Prop/Muzzle") || !f.Tube.Loaded)
                        throw new System.InvalidOperationException($"{team.Call} slot {man.Slot} missing {issued.Name}");
                }
                if (f.ModelRole!=man.MemberRole || f.Muzzle!=kit.transform.Find("Prop/Muzzle").localPosition ||
                    f.EyeCup!=kit.transform.Find("Prop/EyeCup").localPosition)
                    throw new System.InvalidOperationException(name+" lost the issued weapon or sight");
                foreach (var mesh in new[]{outfit.near,outfit.far})
                {
                    var skin=f.Renderers.OfType<SkinnedMeshRenderer>().Single(s=>s.sharedMesh==mesh);
                    bool On(string channel)
                    {
                        int index=Individual.Shape(mesh,channel);
                        return index>=0 && skin.GetBlendShapeWeight(index)==100;
                    }
                    if (On("RifleOff")!=(arm!=name))
                        throw new System.InvalidOperationException($"{name} slot {man.Slot} wrong rifle for {arm}");
                    if (On("Load1")!=(man!=team.ChargeBearer) || On("Load2") || On("Load3"))
                        throw new System.InvalidOperationException($"{name} slot {man.Slot} lost or duplicated the charge");
                    bool lead=team.Equipment==Faction.China && man.Slot==0;
                    bool down=lead ? On("GogglesDownLead") : On("GogglesDown"+f.Person.Face) || On("GogglesDown");
                    if (On("Lead")!=lead || down!=(night && team.Equipment!=Faction.FreeTowns))
                        throw new System.InvalidOperationException($"{name} slot {man.Slot} has the wrong night gear");
                }
            }
        }
        internal static (Transform body,int key) WatchGunner(this FieldView view,Person driver,int seat)
        {
            var man=System.Array.Find(view.Watched(driver).Crew,post=>post.Seat==seat).AtPost;
            return man==null ? default : (man.Body,man.Person.Key);
        }
        internal static Vector3 EyeAtSight(this FieldView view,Person p)
        {
            var f=view.Watched(p);
            var gun=f.Act.Gun;
            return Quaternion.Inverse(gun.rotation)*(f.Act.Pupil-gun.TransformPoint(f.EyeCup));
        }

        internal static bool OnSight(Vector3 eye) => eye.x*eye.x+eye.y*eye.y<=.03f*.03f && eye.z is >=.05f and <=.09f;

        internal static Takes.Use WatchRest(this FieldView view,Person p)
        {
            var f=view.Watched(p);
            return !f.Shown && f.Distant.NextPass==view.wearPass+1 ? f.Distant.Rest : f.Act.AtRest;
        }
        internal static float OverviewScale(this FieldView view,Person p)
        {
            var f=view.Watched(p);
            return !f.Shown && f.Distant.NextPass==view.wearPass+1 ? f.OverviewAxis.y/(.71f*f.Stature) : 0;
        }

        // A request for a vault can still select an ordinary walking take.
        // Check the rig that was actually drawn in the sandbag replay.
        internal static void CheckCrest(this FieldView view,Person p,in Motion motion)
        {
            var figure=view.Watched(p);
            var act=figure.Act;
            var top=view.Crest(motion,out float half);
            float phase=motion.Climb;
            var normal=(p.WallLink.To-p.WallLink.From).normalized;
            void Clear(Vector3 point,string part)
            {
                float depth=Mathf.Min(top.y-point.y,half-Mathf.Abs(Vector2.Dot((point-top).Ground(),normal)));
                if (depth>.05f)
                    throw new System.InvalidOperationException($"{act.Playing} {part} inside wall by {depth:F3} m at {phase:P0}");
            }
            // Follow the forearms through push-off and the reach back to the rifle.
            var chest=act.Bone(Takes.Chest);
            var inverse=Quaternion.Inverse(chest.rotation);
            Vector3 Local(int joint) => inverse*(act.At(joint)-chest.position)/figure.Stature;
            float clear=FieldView.Performer.BareClearance;
            if (FieldView.Performer.Ribs(Local(Takes.ForearmL),Local(Takes.HandL))<clear*clear ||
                FieldView.Performer.Ribs(Local(Takes.ForearmR),Local(Takes.HandR))<clear*clear)
                throw new System.InvalidOperationException($"{act.Playing} forearm crossed chest at {phase:P0}");
            Clear(act.Palm(Takes.HandL),"left palm");
            Clear(act.Palm(Takes.HandR),"right palm");
            Clear(act.Butt(),"stock");
            Clear(act.Gun.TransformPoint(figure.Muzzle),"muzzle");
            Clear(act.Gun.TransformPoint(act.GripBottom),"magazine");
            if (Mathf.Abs(phase-.5f)>=.001f) return;
            bool Planted(Vector3 palm) => Mathf.Abs(palm.y-top.y)<=.05f &&
                Mathf.Abs(Vector2.Dot((palm-top).Ground(),normal))<=half+.03f;
            var left=act.Palm(Takes.HandL);
            var right=act.Palm(Takes.HandR);
            var (fore,trigger)=act.AimGrips();
            bool supported=motion.ClimbTicks==2*Production.TicksPerSecond ? Planted(left) && Planted(right) :
                Planted(left) && Vector3.Distance(right,act.Gun.TransformPoint(trigger))<.03f ||
                Planted(right) && Vector3.Distance(left,act.Gun.TransformPoint(fore))<.03f;
            float hips=act.At(Takes.Hips).y-top.y;
            if (hips<=0 || !supported)
                throw new System.InvalidOperationException($"{act.Playing} crossed with hips {hips:F3} m above the crest, left planted {Planted(left)}, right planted {Planted(right)}, support and grip correct {supported}");
        }

        internal static bool Reloading(this Performer act) => act.feed>0 && !act.interrupted;
        internal static bool CarryingTube(this Performer act) => act.Canister && act.feed is >=.35f and <=.65f;
        internal static Vector3 Butt(this Performer act) => act.Gun.TransformPoint(Performer.Stock);
        // The trigger hand closes around a raked grip (Art/rig.py, hold).
        // Measure both palms against the imported Aim, before the live pose moves either arm.
        internal static (Vector3 support,Vector3 trigger) AimGrips(this Performer act) =>
            (act.hold.Left+act.hold.LeftTurn*(Vector3.up*.072f),act.hold.Right+act.hold.RightTurn*(Vector3.up*.072f));

#if UNITY_EDITOR
        // A short fore-end shares the rifleman's clip, but must not inherit his cached grip.
        internal static void CheckRaidGrips(this FieldView view,Person rifleman)
        {
            var reference=view.AimGrips(rifleman);
            var squad=Profile.Roster[(int)Role.Specialist];
            foreach (Faction army in System.Enum.GetValues(typeof(Faction)))
            for (int slot=0;slot<squad.Members;slot++)
            {
                var member=squad.Member(slot,army);
                string name=RaidWeapon(member,army,slot);
                if (name==null || slot!=0 && name==Profile.RaidSkin(army,0)) continue;
                var f=Register(member,rifleman.Key,default);
                view.BindModel(f,member,Livery-(int)army,squad.Family,slot);
                if (f.Magazine==null || !f.Magazine.far || f.Magazine.near.sharedMesh==f.Magazine.far.sharedMesh)
                    throw new System.InvalidOperationException(name+" missing armed near or distant skin");
                var grip=f.PerformerForRig().AimGrips();
                var marker=view.Prefab(name+"Magazine").transform.Find("Prop/SupportShift");
                var shift=marker ? marker.localPosition : Vector3.zero;
                if (Vector3.Distance(grip.trigger,reference.trigger)>.001f ||
                    Vector3.Distance(grip.support,reference.support+shift)>.001f)
                    throw new System.InvalidOperationException(name+" does not hold its own handguard");
                Object.DestroyImmediate(f.Body.gameObject);
            }
        }
#endif
        internal static (Vector3 support,Vector3 trigger) AimGrips(this FieldView view,Person p) => view.Watched(p).Act.AimGrips();
        internal static float SupportHandGap(this FieldView view,Person p)
        {
            var act=view.Watched(p).Act;
            return Vector3.Distance(act.Palm(Takes.HandL),act.Gun.TransformPoint(act.AimGrips().support));
        }
        internal static void CheckRoll(this FieldView view,Person p)
        {
            var f=view.Watched(p);
            var act=f.Act;
            float support=view.SupportHandGap(p);
            float grip=Vector3.Distance(act.Palm(Takes.HandR),act.Gun.TransformPoint(act.AimGrips().trigger));
            float ahead=Vector3.Dot(-act.Gun.forward,act.Bone(Takes.Chest).up);
            if (!(support<=.01f && grip<=.01f && ahead>0))
                throw new System.InvalidOperationException($"{act.Playing} roll at {act.PlayTime:F2} s, grip {grip:F3} m, support {support:F3} m, barrel along chest {ahead:F2}");
        }

        internal static Vector3 RifleButt(this FieldView view,Person p) => view.Watched(p).Act.Butt();

        internal static (Vector3? point,int pivot) WatchSupport(this FieldView view,Person p,bool right)
        {
            var act=view.Watched(p).Act;
            return (act.Support(right),act.Pivot(right));
        }

        internal static bool PassedPlant(this FieldView view,Person p,bool right)
        {
            var f=view.Watched(p);
            return f.Advanced && f.Act.PassedPlant(right)>=0;
        }

        internal static int Footfalls(this FieldView view,Person p,bool right,bool between=false)
        {
            var f=view.Watched(p);
            if (!f.Advanced || !f.Action.Audible) return 0;
            int count=0;
            foreach (var hit in f.Act.Beats)
            {
                if (hit.What!=Performer.Touch.Boot || hit.Left==right || hit.Force<=0) continue;
                var ankle=f.Act.At(right ? Takes.FootR : Takes.FootL);
                // A complete step between two pictures precedes the current ankle position.
                if (!between && Vector3.Distance(ankle,hit.At)>.24f*f.Stature)
                    throw new System.InvalidOperationException($"Footfall at {hit.At} missed the boot at {ankle}");
                count++;
            }
            return count;
        }

        // How often his tool, or else his bare hand, met the work on this frame.
        internal static int Strokes(this FieldView view,Person p,bool tool=false)
        {
            var f=view.Watched(p);
            if (!f.Advanced || tool && f.Act.Tool==Performer.Kit.None) return 0;
            int count=0;
            foreach (var hit in f.Act.Beats)
                if (hit.Force>0 && hit.What is Performer.Touch.EarthIn or Performer.Touch.EarthOut or
                    Performer.Touch.Hammer or Performer.Touch.Handle) count++;
            return count;
        }

        internal static (bool soil,Vector3 tip) WatchSpade(this FieldView view,Person worker)
        {
            var f=view.Watched(worker);
            var act=f.Act;
            var spade=f.Tool.part;
            if (act.Tool!=Performer.Kit.Spade || !spade || spade.localScale.sqrMagnitude<.5f)
                throw new System.InvalidOperationException("Engineer lost the spade");
            var upper=act.Palm(act.Lefty ? Takes.HandL : Takes.HandR);
            var lower=act.Palm(act.Lefty ? Takes.HandR : Takes.HandL);
            if (Vector3.Distance(upper,spade.TransformPoint(Vector3.up*.10f))>.05f ||
                Vector3.Distance(lower,spade.TransformPoint(Vector3.down*.25f))>.05f)
                throw new System.InvalidOperationException("Engineer lost the shaft with one hand");
            return (f.Action.Soil,act.ToolTip);
        }

        internal static bool BagDown(this FieldView view,Person medic)
        {
            var f=view.Watched(medic);
            var bag=f.Medic?.Bag;
            if (!bag || !bag.enabled || bag.forceRenderingOff) return false;
            // On a slope the low corner and the centre stand over different ground.
            var box=bag.localBounds;
            var lo=box.min;
            var hi=box.max;
            Check(box.center.x,box.center.z);
            Check(lo.x,lo.z);
            Check(lo.x,hi.z);
            Check(hi.x,lo.z);
            Check(hi.x,hi.z);
            return true;

            void Check(float x,float z)
            {
                var point=bag.transform.TransformPoint(new Vector3(x,lo.y,z));
                float floor=f.Fall.Surface.Floor(point);
                if (!(Mathf.Abs(point.y-floor)<=.12f))
                    throw new System.InvalidOperationException($"Treatment bag missed the ground at {point:F3}, floor {floor:F3} m");
            }
        }

        // Read the submitted skin weights after the live action and the late pass.
        internal static (bool loose,bool high,bool low) WatchWeapon(this FieldView view,Person actor)
        {
            var f=view.Watched(actor);
            var kit=f.Magazine;
            bool kornet=f.WeaponRole==Role.AntiArmor && actor.ATWeapon==LauncherSpec.Kornet;
            if (kornet && kit?.TripodHighRest==null)
                throw new System.InvalidOperationException("Kornet missing the two stand settings");
            if (kit==null && actor.Launcher)
                throw new System.InvalidOperationException(actor.MemberRole+" missing the removable load");
            if (kit==null) return default;
            var magazine=kit.loose;
            var loose=magazine.enabled;
            if (loose && f.Act.CarryingTube())
            {
                var travel=f.Act.Gun.InverseTransformPoint(magazine.transform.position)-kit.Seat.localPosition;
                if (Vector3.Dot(travel,kit.Pull)<2*KitRadius(f.WeaponRole))
                    throw new System.InvalidOperationException("Canister sweeps through the launcher sight");
            }
            var close=kit.near;
            float Weight(SkinnedMeshRenderer skin,string channel) =>
                skin.GetBlendShapeWeight(Individual.Shape(skin.sharedMesh,channel));
            bool spent=actor.Team.Side==view.game.Viewer && f.WeaponRole==Role.AirDefense && !actor.HasTube &&
                view.game.Ticks>=actor.FallBackAt && !f.Act.Reloading();
            float load=Weight(close,"MagazineOut");
            bool bare=spent || f.Act.BetweenTubes;
            if (bare && loose || load!=(loose || bare ? 100 : 0))
                throw new System.InvalidOperationException(actor.MemberRole+" lost or duplicated the reload part");
            var far=kit.far;
            int farLoad=Individual.Shape(far.sharedMesh,"MagazineOut");
            if (farLoad>=0 && far.GetBlendShapeWeight(farLoad)!=load)
                throw new System.InvalidOperationException(actor.MemberRole+" changed load between skins");
            if (f.WeaponRole==Role.AntiArmor && f.PassingTube)
            {
                var loader=view.Watched(actor.Loader);
                if (actor.Loading==Person.Tube.Paired ? loose : loader.Shown && loader.Tool.kind==Performer.Kit.Round)
                    throw new System.InvalidOperationException("Round changed hands off the reload clock");
            }
            if (f.WeaponRole==Role.AirDefense)
            {
                if (actor.Team.Side==view.game.Viewer && f.PassingTube)
                {
                    var mate=view.Watched(actor.Loader);
                    if (mate.Shown && mate.Placed && (!mate.SpareTube ||
                        mate.SpareTube.gameObject.activeSelf!=(actor.Sling>0) ||
                        (mate.SpareTube.localPosition-mate.SpareHome).magnitude>Person.Forearm+.0001f))
                        throw new System.InvalidOperationException("Spare tube left the loader's reach or changed hands off the reload clock");
                }
                if (loose && f.Act.CarryingTube())
                {
                    var tube=magazine.transform;
                    var start=tube.TransformPoint(f.Muzzle-kit.Seat.localPosition);
                    var end=tube.TransformPoint(kit.Seat.parent.Find("Tail").localPosition-kit.Seat.localPosition);
                    var span=end-start;
                    float Gap(Vector3 at) => Vector3.Distance(at,start+span*Mathf.Clamp01(Vector3.Dot(at-start,span)/span.sqrMagnitude));
                    float radius=kit.Seat.localPosition.y-kit.Shoulder.localPosition.y;
                    if (Gap(f.Act.Crown)<(SkullRadius+radius)*f.Stature || Gap(f.Act.At(Takes.Neck))<radius*f.Stature)
                        throw new System.InvalidOperationException("Loose tube crossed the gunner's head or neck");
                    if (f.Person.Load!=FieldLoad.NoPack)
                    {
                        f.Fall.EnsurePack(f);
                        var chest=f.Act.Bone(Takes.Chest);
                        Vector3 Local(int joint) => Quaternion.Inverse(chest.rotation)*(f.Act.At(joint)-chest.position)/f.Stature;
                        if (FieldView.Performer.PackDistance(f.Fall,Local(Takes.ForearmL),Local(Takes.HandL))<f.Fall.Rim.x)
                            throw new System.InvalidOperationException("Gunner reached through the pack for the spare tube");
                    }
                }
                float off=Weight(close,"CapsOff");
                if (off!=Weight(far,"CapsOff") || off+load>100 || actor.FireUntil>view.game.Ticks && off!=100)
                    throw new System.InvalidOperationException("Launcher covers disagree with the tube at launch or between skins");
            }
            if (!kornet) return (loose,false,false);
            float high=Weight(close,"TripodHigh"),low=Weight(close,"BipodOut");
            if (high>0 && low>0 || high!=Weight(far,"TripodHigh") || low!=Weight(far,"BipodOut"))
                throw new System.InvalidOperationException("Kornet legs overlapped or changed between skins");
            if (high==100 || low==100)
            {
                var gun=f.Act.Gun;
                var feet=gun.TransformPoint((high==100 ? kit.TripodHighRest : kit.BipodRest).Value);
                float bore=Vector3.Dot(PropTip(f.ModelRole,f.Army,gun)-feet,gun.up);
                if (Mathf.Abs(feet.y-f.Fall.Surface.Floor(feet))>.02f || Mathf.Abs(bore-(high==100 ? 1.02f : .387f))>.002f)
                    throw new System.InvalidOperationException($"Kornet left its stand at {feet}, bore {bore:F3} m");
            }
            return (loose,high==100,low==100);
        }

        internal static (float progress,bool supporting) WatchAid(this FieldView view,Person patient)
        {
            ref var hit=ref view.Watched(patient).Hit;
            return (hit.Aid,hit.Guard>0 || hit.Brace>0);
        }

        internal static bool AidContact(this FieldView view,Person patient,Person helper,bool drag=false)
        {
            var body=view.Watched(patient);
            var other=view.Watched(helper).Act;
            var left=other.Palm(Takes.HandL);
            var right=other.Palm(Takes.HandR);
            if (drag)
            {
                var shoulders=(body.Act.Bone(Takes.ArmL).position+body.Act.Bone(Takes.ArmR).position)*.5f;
                return Vector3.Distance((left+right)*.5f,shoulders)<.17f*body.Stature &&
                    Vector3.Distance(left,right) is >.12f and <.55f;
            }
            var waist=body.Act.Bone(Takes.Hips).position;
            var spine=body.Act.Bone(Takes.Neck).position-waist;
            float Gap(Vector3 hand)
            {
                if (other.DressingLimb is { } site) return Vector3.Distance(hand,site)/body.Stature;
                float along=Mathf.Clamp01(Vector3.Dot(hand-waist,spine)/spine.sqrMagnitude);
                return Vector3.Distance(hand,waist+spine*along)/body.Stature;
            }
            return Mathf.Min(Gap(left),Gap(right))<.31f;
        }

        internal static bool OnShoulder(this FieldView view,Person patient,Person helper)
        {
            var carrier=view.Watched(helper).Act;
            var seat=view.Watched(patient).Act.Bone(Takes.Hips).position;
            var shoulders=(carrier.Bone(Takes.ArmL).position+carrier.Bone(Takes.ArmR).position)*.5f;
            return seat.y>shoulders.y-.05f && Vector3.Distance(seat,shoulders)<.38f;
        }
    }
}

#if !UNITY_EDITOR

namespace Siltline
{
    internal static partial class FieldWatch
    {
        internal static string WatchPose(this FieldView view,Person actor)
        {
            var f=view.Watched(actor);
            if (f.OverviewFrame==Time.frameCount) return "Overview";
            if (!f.Shown || f.CarryHidden) return "Hidden";
            if (f.Vehicle!=null) return f.ClipName ?? "Rig";
            var take=view.WatchTake(actor);
            if (f.Act.OnRadio) return "Radio";
            if (f.Act.Signalling) return "Signal";
            if (f.Act.Reloading()) return actor.Launcher ? "Replace tube" :
                f.Belt ? "Change belt" : "Change magazine";
            if (f.WindowBlend) return $"Window {f.Rise:P0}";
            if (f.Operator!=null) return f.Operator.Armed ? "Rifle" : "Controller";
            return take.take;
        }

        internal static Vector3? WatchHead(this FieldView view,Person actor)
        {
            var f=view.groups[actor.Team.Id][actor.Slot];
            return f.Shown && !f.CarryHidden && f.Act!=null ? f.Act.Bone(Takes.Head).position : null;
        }

        internal static void WatchFloor(this FieldView view,Structure house,int level) => view.buildings[house.Id].FloorLock=level;

        internal static (float pack,float knee) HandoffGaps(this FieldView view,Person patient,Person helper)
        {
            var body=view.groups[patient.Team.Id][patient.Slot];
            var carrier=view.groups[helper.Team.Id][helper.Slot];
            // Narrow knee and palm radii from trousers and glove in Art/people.py.
            float knee=Vector3.Distance(carrier.Act.Palm(Takes.HandR),body.Act.Bone(Takes.ShinR).position)
                -.082f*body.Stature-.032f*carrier.Stature;
            if (body.Person.Load==FieldLoad.NoPack)
                throw new System.InvalidOperationException("Trench handoff needs a loaded pack");
            // The central panel of the Line pack, inside the rounded corners on every cut.
            var panel=new Bounds(new Vector3(0,0,.203f),new Vector3(.24f,.2f,.14f));
            var chest=body.Act.Bone(Takes.Chest);
            var head=SkullCenter(carrier.Act.Bone(Takes.Head),carrier.Stature);
            var local=Quaternion.Inverse(chest.rotation)*(head-chest.position)/body.Stature;
            return (Mathf.Sqrt(panel.SqrDistance(local))*body.Stature-SkullRadius*carrier.Stature,knee);
        }

        // Exercise each member through the same differential fitting path as
        // replacements. The view's cached occupant must agree with both skins.
        internal static void Wardrobe(this FieldView view,Person actor,bool rival)
        {
            var f=view.groups[actor.Team.Id][actor.Slot];
            var body=f.Body;
            int side=rival ? -1 : 1;
            var faction=view.PaintFaction(side);
            var outfit=view.Uniform(actor.Member.UniformFor(faction,actor.Team.Role,actor.Slot).skin);
            Material Paint() => f.Person.Dye>0 ? outfit.dyes[f.Person.Dye] : view.Team(outfit.dyes[0],side);
            if (f.ModelRole!=actor.MemberRole)
                throw new System.InvalidOperationException($"{body.name}: expected {actor.MemberRole} in slot {actor.Slot}");
            var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var primary=f.Pair?.Launcher ?? f.Magazine;
            if (actor.Member.CarriesLauncher)
            {
                var rifle=f.Pair?.Rifle;
                if (rifle==null || f.Tube!=null || !rifle.near.bones.Contains(rifle.prop) ||
                    !rifle.far.bones.Contains(rifle.prop) || rifle.prop==primary.prop)
                    throw new System.InvalidOperationException($"{body.name}: missing independent service rifle");
                skins=skins.Where(s=>s!=rifle.near && s!=rifle.far).ToArray();
            }
            if (actor.MemberRole==Role.Drone)
            {
                var held=skins.SingleOrDefault(PlayerCheck.HandProp);
                var rifle=view.Uniform(Profile.Roster[(int)Role.Line].SkinFor(faction));
                if (!held || held.sharedMesh!=rifle.far || held.sharedMaterials.Length!=1 || held.sharedMaterial!=Paint() ||
                    !held.bones.Any(b=>b && b.name=="Prop") || !held.bones.Any(b=>b && b.name=="Controller"))
                    throw new System.InvalidOperationException($"{body.name}: missing bound operator kit");
                skins=skins.Where(s=>s!=held).ToArray();
            }
            var meshes=skins.Select(s=>s.sharedMesh).ToArray();
            if (!Paint() || skins.Length!=2 || meshes[0]==meshes[1] || skins.Any(s=>s.sharedMaterials.Length!=1))
                throw new System.InvalidOperationException($"{body.name}: expected two LODs sharing one paint");
            foreach (var skin in skins)
                if (skin.sharedMesh!=(skin.gameObject.layer==FarLayer ? outfit.far : outfit.near))
                    throw new System.InvalidOperationException($"{body.name}: {faction} skin was not bound");

            void Verify(int key,PersonalKit kit)
            {
                var person=f.Person;
                if (person.Key!=key || person.Load!=kit.Load || person.Item!=kit.Carried ||
                    kit.Load==FieldLoad.NoPack && person.Pack!=0)
                    throw new System.InvalidOperationException($"{body.name}: wrong kit at key {key}");
                for (int i=0;i<skins.Length;i++)
                {
                    var skin=skins[i];
                    var mesh=meshes[i];
                    if (skin.skinnedMotionVectors)
                        throw new System.InvalidOperationException($"{skin.name}: unnecessary previous pose buffer");
                    if (skin.sharedMesh!=mesh || skin.sharedMaterial!=Paint() || skin.HasPropertyBlock())
                        throw new System.InvalidOperationException($"{skin.name}: unshared {Paint().name} at key {key}");
                    // The basis has no weight. Every other shape, including
                    // anything left behind by the previous kit, must be zero.
                    int Selected(string channel,int value)
                    {
                        if (value==0) return -1;
                        int index=Individual.Shape(mesh,channel+value);
                        if (index<0) throw new System.InvalidOperationException($"{mesh.name}: missing {channel}{value}");
                        return index;
                    }
                    int face=Selected("Face",person.Face), dress=Selected("Dress",person.Dress),
                        pack=Selected("Pack",person.Pack), load=Selected("Load",(int)person.Load),
                        item=Selected("Special",(int)person.Item);
                    int shared=person.Face==0 ? -1 : Individual.Shape(mesh,"FacePart"+Individual.Outfit(person.Face));
                    for (int j=0;j<mesh.blendShapeCount;j++)
                    {
                        bool active=j==face || j==shared || j==dress || j==pack || j==load || j==item;
                        if (skin.GetBlendShapeWeight(j)!=(active ? 100 : 0))
                            throw new System.InvalidOperationException($"{mesh.name}: incorrect {mesh.GetBlendShapeName(j)} at key {key}");
                    }
                }
            }

            Verify(actor.Key,actor.Kit);
            var seen=new bool[12,6,6];
            var bags=new int[seen.GetLength(2)];
            int count=0;
            try
            {
                bool hasBag=actor.MemberRole==Role.Medic && Resources.Load<GameObject>("Field/Models/"+actor.Member.SkinFor(faction)+"Bag");
                if (hasBag && f.Medic==null) throw new System.InvalidOperationException($"{body.name}: medic kit not bound");
                // The bag needs a placed rig to find the floor. Only the active
                // actor is in the shot, the rest of the team waits offscreen.
                if (hasBag && f.Shown && f.Act!=null)
                {
                    f.Medic.Fit(f,1,true);
                    if (!f.Medic.Bag.enabled || f.Medic.Bag.sharedMaterial!=Paint())
                        throw new System.InvalidOperationException($"{body.name}: treatment bag missing or wrong uniform");
                    f.Medic.Fit(f,1,false);
                    if (f.Medic.Bag.enabled) throw new System.InvalidOperationException($"{body.name}: carrying an open bag");
                    foreach (var skin in skins)
                    {
                        int fold=Individual.Shape(skin.sharedMesh,"Load1");
                        int pack=Individual.Shape(skin.sharedMesh,"Pack"+f.Person.Pack);
                        if (fold<0 || skin.GetBlendShapeWeight(fold)!=100 || pack>=0 && skin.GetBlendShapeWeight(pack)!=0)
                            throw new System.InvalidOperationException($"{body.name}: stretcher overlaps casualty on {skin.name}");
                    }
                    FitUniform(f,f.Person);
                    Verify(actor.Key,actor.Kit);
                }
                if (primary?.BipodRest!=null)
                {
                    primary.Deploy(1);
                    foreach (var skin in skins)
                    {
                        int index=Individual.Shape(skin.sharedMesh,"BipodOut");
                        if (index<0 || skin.GetBlendShapeWeight(index)!=100)
                            throw new System.InvalidOperationException($"{body.name}: unsupported bipod on {skin.name}");
                    }
                    if (f.ModelRole==Role.AntiArmor && faction==Faction.Frontier)
                    {
                        if (!primary.TripodHighRest.HasValue)
                            throw new System.InvalidOperationException($"{body.name}: missing tripod or sight socket");
                        primary.Deploy(1,true,f.Stature);
                        foreach (var skin in skins)
                            if (skin.GetBlendShapeWeight(Individual.Shape(skin.sharedMesh,"TripodHigh"))!=100 ||
                                skin.GetBlendShapeWeight(Individual.Shape(skin.sharedMesh,"BipodOut"))!=0)
                                throw new System.InvalidOperationException($"{body.name}: failed to raise tripod on {skin.name}");
                    }
                    FitUniform(f,f.Person);
                    Verify(actor.Key,actor.Kit);
                }
                int shape=Individual.Shape(outfit.near,"MagazineOut");
                if (shape>=0)
                {
                    if (f.ModelRole==Role.AntiArmor && faction is Faction.Frontier or Faction.China &&
                        primary?.BipodRest==null)
                        throw new System.InvalidOperationException($"{body.name}: missing launcher support or leg shapes");
                    var close=skins.Single(s=>s.sharedMesh==outfit.near);
                    var part=body.GetComponentsInChildren<MeshRenderer>(true).Single(s=>s.name=="Magazine");
                    if (primary==null || !primary.Seat || !primary.Grip || !primary.Pouch || !primary.Bolt ||
                        part.enabled || part.sharedMaterial!=Paint() ||
                        part.gameObject.layer!=(f.ModelRole==Role.AirDefense ? 0 : NearLayer) || part.transform.parent.name!="HandL")
                        throw new System.InvalidOperationException($"{body.name}: loose magazine was not fitted");
                    primary.Detach(true);
                    if (!part.enabled || close.GetBlendShapeWeight(shape)!=100)
                        throw new System.InvalidOperationException($"{body.name}: magazine did not leave the weapon");
                    FitUniform(f,f.Person);
                    if (part.enabled || close.GetBlendShapeWeight(shape)!=0)
                        throw new System.InvalidOperationException($"{body.name}: interrupted reload left a loose magazine");
                }
                for (int key=0;key<2048 && count<seen.Length;key++)
                {
                    var next=new Individual(key,default,f.Dyes?.Length ?? 1);
                    if (seen[next.Face,next.Dress,next.Pack]) continue;
                    seen[next.Face,next.Dress,next.Pack]=true;
                    bags[next.Pack]=key;
                    count++;
                    Dress(f,key,default);
                    Verify(key,default);
                }
                if (count!=seen.Length) throw new System.InvalidOperationException($"{body.name}: only {count} outfits exercised");
                foreach (int key in bags)
                for (var load=FieldLoad.Full;load<=FieldLoad.NoVest;load++)
                for (var item=Special.None;item<=Special.Rope;item++)
                {
                    var kit=new PersonalKit(load,item);
                    Dress(f,key,kit);
                    Verify(key,kit);
                }
            }
            finally { Dress(f,actor.Key,actor.Kit); }
            Verify(actor.Key,actor.Kit);
            Debug.Log($"WARDROBE {body.name} key {actor.Key} {actor.Kit.Load}/{actor.Kit.Carried}: {count} combinations, meshes {meshes[0].GetEntityId()}/{meshes[1].GetEntityId()}, uniform {Paint().GetEntityId()}");
        }
    }

    public sealed partial class PlayerCheck
    {
        // A hand prop is bound beneath its wearer's skin. It is not a
        // third level of the uniform, even when both share a material.
        internal static bool HandProp(SkinnedMeshRenderer part) =>
            part.transform.parent && part.transform.parent.GetComponent<SkinnedMeshRenderer>();

        static Transform[] ReplayJoints(Transform[] bones)
        {
            Transform Joint(string name) => bones.Single(t=>t.name==name);
            return new[]{Joint("Head"),Joint("HandL"),Joint("HandR"),Joint("FootL"),Joint("FootR")};
        }

        sealed class JointTravel
        {
            readonly Transform[] tips;
            readonly Transform chest;
            readonly float fold;
            float elbow,knee,waist,back,neck,twist,reverse,forearm;
            int armSamples,beyond;
            // A knee folds all the way only under a man who kneels, squats, lies down or gets up.
            public JointTravel(Transform[] joints,bool upright=false)
            {
                tips=joints;
                fold=upright ? 145 : FieldView.Performer.KneeFlexion;
                chest=tips[0].parent.parent;
            }

            // Preserve the original combined joint limits as an independent
            // check on the final skeleton, including hand and terrain correction.
            static float Usage(Quaternion q,float bend,float extend,float turn,float side)
            {
                float Part(float axis,float limit)
                {
                    float weight=axis/Mathf.Sin(limit*Mathf.Deg2Rad*.5f);
                    return weight*weight;
                }
                return Part(q.x,q.x*q.w<0 ? bend : extend)+Part(q.y,turn)+Part(q.z,side);
            }

            public void Sample()
            {
                for (int i=1;i<5;i++)
                {
                    var end=tips[i];
                    var joint=end.parent;
                    float angle=Vector3.Angle(joint.position-joint.parent.position,end.position-joint.position);
                    if (i<3)
                    {
                        elbow=Mathf.Max(elbow,angle);
                        var upper=joint.position-joint.parent.position;
                        float bend=Vector3.SignedAngle(upper,end.position-joint.position,joint.parent.right);
                        float roll=Vector3.Angle(joint.parent.right,joint.right);
                        reverse=Mathf.Max(reverse,-bend);
                        forearm=Mathf.Max(forearm,roll);
                        armSamples++;
                        if (bend<-.05f || roll>Performer.ForearmTurn+.05f ||
                            Vector3.Dot(upper.normalized,chest.forward)>Mathf.Sin(Performer.ArmBack*Mathf.Deg2Rad)+.001f) beyond++;
                    }
                    else knee=Mathf.Max(knee,angle);
                }
                var lumbar=chest.parent.localRotation;
                waist=Mathf.Max(waist,Usage(lumbar,57,28,10,26));
                back=Mathf.Max(back,Usage(lumbar*chest.localRotation,65,32,50,36));
                neck=Mathf.Max(neck,Usage(tips[0].parent.localRotation*tips[0].localRotation,56,72,75,42));
                twist=Mathf.Max(twist,2*Mathf.Rad2Deg*Mathf.Atan2(Mathf.Abs(lumbar.y),Mathf.Abs(lumbar.w)));
            }

            public void Report(string name)
            {
                string summary=$"{name} waist/back/neck {Mathf.Sqrt(waist):F3}/{Mathf.Sqrt(back):F3}/{Mathf.Sqrt(neck):F3}, "+
                    $"lumbar twist {twist:F1}, elbow {elbow:F1}, knee {knee:F1}, reverse {reverse:F2}, "+
                    $"forearm {forearm:F1}, arms beyond range {beyond}/{armSamples}";
                Debug.Log("ARC "+summary);
                Require(waist<=1.002f && back<=1.002f && neck<=1.002f &&
                    beyond==0 && forearm<=Performer.ForearmTurn+.05f &&
                    reverse<=.05f && elbow<=150.05f && knee<=fold+.05f ?
                    null : "Joint range exceeded in "+summary);
            }
        }

        static IEnumerator UnitCheck(Person[] actors,Transform[] bodies,bool rival,HandClock clock)
        {
            string variant=rival ? "Rival" : "";
            string prefix="Units"+variant;
            var label=prefix+string.Join("",actors.Select(p=>p.Team.Role.ToString()));
            var starts=actors.Select(p=>(p.Position,p.Facing,p.PreviousFacing,p.Injuries,p.ImpactDirection,p.Fatigue,p.Turn)).ToArray();
            using var film=DetailFilm.Open(label);
            var joints=bodies.Select(body=>ReplayJoints(body.GetComponentsInChildren<Transform>())).ToArray();
            var previous=joints.Select(row=>row.Select(t=>t.position).ToArray()).ToArray();
            var arcs=joints.Select(row=>new JointTravel(row)).ToArray();
            var strides=new float[actors.Length];
            var lowering=new int[actors.Length];
            var strokes=new int[actors.Length];
            const int task=120,hurt=300,down=360,end=450;
            void Treat(Person helper,Person patient)
            {
                // Contact starts the Help pose. Assignment alone is still the approach.
                helper.Team.LastOrder=helper.LastOrder=1;
                helper.Assist(game.Map,patient,tick:game.Ticks+1);
                helper.Step(game.Map,game.Ticks+1);
                Require(helper.Helping && patient.Helper==helper ? null : "Medic did not reach the patient");
            }
            float peak=0;
            for (int frame=0;frame<end;frame++)
            {
                if (frame%3==0)
                foreach (var p in actors)
                {
                    if (frame==hurt)
                    {
                        p.Wound(false);
                        // The hit ends any treatment. A step in the match would stand the medic up to walk off.
                        p.Stance=Stance.Stand;
                        p.InjuryTick=game.Ticks+1;
                        p.ImpactDirection=-p.Facing;
                    }
                    if (frame==down) p.Stance=Stance.Prone;
                    bool work=frame>=task && frame<hurt;
                    float speed=frame>=60 && frame<task ? 1.5f : frame>=hurt && frame<down ? .8f : 0;
                    MoveSample(p,speed,work ? (p.Team.Role==Role.Medic ? Duty.Assisting : Duty.Working) :
                        speed>0 ? Duty.Moving : Duty.Waiting);
                    if (frame==task && p.Team.Role==Role.Medic)
                        Treat(p,new Person("Patient",p.Team,p.Position,game.People.Count,0){Health=Condition.Injured});
                }
                clock.Play(frame);
                yield return null;
                film?.Frame((bodies[0].position+bodies[bodies.Length-1].position)*.5f+Vector3.up*.8f,2.52f);
                string shot=frame switch { 59=>"Idle", 113=>"Walk", hurt-1=>"Task", down-4=>"Limp", end-1=>"Prone", _=>null };
                for (int i=0;i<actors.Length;i++)
                {
                    var row=joints[i];
                    arcs[i].Sample();
                    var p=actors[i];
                    for (int j=0;j<row.Length;j++)
                    {
                        var point=row[j].position;
                        var screen=lens.WorldToViewportPoint(point);
                        Require(screen.z>0 && screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1
                            ? null : $"{p.Team.Role}: {row[j].name} outside frame {frame}");
                        peak=Mathf.Max(peak,Vector3.Distance(previous[i][j],point));
                        previous[i][j]=point;
                    }
                    float height=row[0].position.y-game.Map.Natural(row[0].position.Ground());
                    if (frame is >=task and <hurt) strokes[i]+=field.View.Strokes(p);
                    if (frame>=80 && frame<task)
                        strides[i]=Mathf.Max(strides[i],Mathf.Abs(Vector2.Dot((row[3].position-row[4].position).Ground(),p.Facing)));
                    if (frame>=down && height>.65f && height<1.2f) ++lowering[i];
                    if (shot==null) continue;
                    Require(Drawn(bodies[i]) ? null : $"{p.Team.Role}: invisible in {shot}");
                    var pose=field.View.WatchTake(p);
                    bool Playing(Takes.Use use) => (pose.use&use)!=0;
                    bool valid=shot switch
                    {
                        "Idle"=>Playing(Takes.Use.Idle|Takes.Use.Ease) && height>1 ||
                            Playing(Takes.Use.Sit|Takes.Use.EaseKneel) && height is >.45f and <1.45f,
                        // He may still be coming up from the knee into his stride.
                        "Walk"=>(Playing(Takes.Use.Go|Takes.Use.Calm) || pose.intent=="Walk") && strides[i]>.15f,
                        "Task"=>p.Duty==Duty.Assisting ? pose.intent=="Help" && height<1.25f :
                            strokes[i]>0,
                        "Limp"=>Playing(Takes.Use.Limp) && p.Health==Condition.Injured,
                        // The last of a dive is no use of its own yet.
                        _=>(Playing(Takes.Use.Prone) || pose.intent=="Prone") && height>-.1f && height<.65f && lowering[i]>=3
                    };
                    Require(valid ? null : $"{p.Team.Role}: invalid {shot}, {pose}, {p.Health} {p.Stance} {p.Duty}, head {height:F2}, stride {strides[i]:F2}, strokes {strokes[i]}, lowering {lowering[i]}");
                }
                if (shot is "Idle" or "Walk")
                {
                    // Check the submitted pools and landed drops, including their rims.
                    var scars=GameObject.Find("Scars").GetComponent<MeshFilter>().sharedMesh;
                    Require(!scars.vertices.Any(v=>(v.Ground()-rig.Focus).sqrMagnitude<Staging.OpenFieldRadius*Staging.OpenFieldRadius)
                        ? null : $"{label}{shot}: earlier ground marks at {rig.Focus}");
                }
                if (shot!=null) Photo(label+shot,bodies);
                if (frame==hurt+8) Photo(label+"Injury",bodies);
            }
            Debug.Log($"{label}: peak joint step {peak:F3} m");
            for (int i=0;i<actors.Length;i++) arcs[i].Report(actors[i].Team.Role.ToString());
            Require(peak<.38f ? null : $"{label}: abrupt pose change {peak:F3} m");
            int helper=System.Array.FindIndex(actors,p=>p.Team.Role==Role.Medic);
            if (helper>=0)
            {
                int casualty=System.Array.FindIndex(actors,p=>p.Team.Role!=Role.Medic);
                Require(casualty>=0 ? null : "No active patient in the medic's replay group");
                var medic=actors[helper];
                var patient=actors[casualty];
                var helperBody=bodies[helper];
                var patientBody=bodies[casualty];
                var axis=rig.Right;
                foreach (var p in actors)
                    if (p!=medic && p!=patient) p.Previous=p.Position=rig.Focus-axis*20;
                patient.Previous=patient.Position=rig.Focus-axis*1.15f;
                medic.Previous=medic.Position=patient.Position+axis*2.35f;
                patient.Wound(true);
                patient.InjuryTick=game.Ticks+1;
                medic.Health=Condition.Fit;
                medic.Injuries=0;
                medic.InjuryTick=-1;
                medic.ImpactDirection=Vector2.zero;
                medic.Stance=Stance.Stand;
                medic.PreviousFacing=medic.Facing=-axis;
                using var assistance=DetailFilm.Open(prefix+"Assistance");
                for (int frame=0;frame<120;frame++)
                {
                    if (frame%3==0) MoveSample(medic,frame>=36 && frame<84 ? 1.55f : 0,Duty.Assisting);
                    if (frame==84) Treat(medic,patient);
                    clock.Play(frame);
                    yield return null;
                    assistance?.Frame((patientBody.position+helperBody.position)*.5f+Vector3.up*.66f,1.66f);
                }
                Require(field.View.WatchTake(medic).intent=="Help" && field.View.AidContact(patient,medic) &&
                    patient.Health==Condition.Unable && patient.Helper==medic &&
                    Vector2.Distance(patient.Position,medic.Position)<1.3f && Drawn(patientBody) && Drawn(helperBody)
                    ? null : "Missing close assistance pose");
                Photo(prefix+"Assistance",patientBody,helperBody);

                // The replay supplies a destination and a halt. The real aid
                // step owns the lift, the trailing position and the release.
                Require(medic.Accept(game.Map,medic.Position,medic.LastOrder+1) && !patient.InCare
                    ? null : "Treatment did not release before evacuation");
                medic.Assist(game.Map,patient,medic.Position+axis*5,game.Ticks+1);
                var hips=patientBody.GetComponentsInChildren<Transform>().Single(t=>t.name=="Hips");
                var spare=helperBody.GetComponentsInChildren<Transform>(true).SingleOrDefault(t=>t.name=="Passenger");
                var group=game.Groups[patient.Team.Id];
                int raised=0,lowered=0,release=-1;
                for (int frame=0;frame<(release<0 ? 360 : release+42);frame++)
                {
                    if (frame%3==0)
                    {
                        medic.Previous=medic.Position;
                        medic.PreviousFacing=medic.Facing;
                        patient.Previous=patient.Position;
                        patient.PreviousFacing=patient.Facing;
                        if (frame==release)
                            Require(medic.Accept(game.Map,medic.Position,medic.LastOrder+1) &&
                                !medic.InCare && !patient.InCare && patient.Duty==Duty.Recovering
                                ? null : "Halt did not release the carry pair");
                        if (release<0)
                        {
                            medic.Step(game.Map,game.Ticks+1);
                            patient.Step(game.Map,game.Ticks+1);
                        }
                    }
                    clock.Play(frame);
                    var pose=game.FriendlyMotion(group,patient.Slot,(frame%3+1f)/3);
                    if (release<0)
                        Require(pose.Shouldered==(pose.Pickup>=0) && patient.Helper==medic ?
                            null : $"Lost the patient at frame {frame}");
                    yield return null;
                    assistance?.Frame((patientBody.position+helperBody.position)*.5f+Vector3.up,1.83f);
                    float clearance=field.View.DroppedWeapon(patient).gap;
                    Require(clearance>=-.002f ? null : $"Carry buried the rifle by {-clearance:F3} m at frame {frame}");
                    float height=hips.position.y-game.Map.Elevation(hips.position.Ground());
                    if (height>.53f && height<1.05f)
                    {
                        if (release<0) ++raised;
                        else ++lowered;
                    }
                    if (frame%3==2 && release<0 && pose.Pickup==1 && patient.Position!=patient.Previous)
                    {
                        release=frame+1;
                        Require(height>1 && field.View.OnShoulder(patient,medic) &&
                            (!spare || spare.localScale.sqrMagnitude<.001f) && Drawn(patientBody) && Drawn(helperBody)
                            ? null : "Carry lost the actual patient, missed support or showed a duplicate");
                        Photo(prefix+"Carry",patientBody,helperBody);
                        var paused=new StillPose(joints[casualty].Concat(joints[helper]).Append(hips).ToArray());
                        for (int i=0;i<5;i++)
                        {
                            clock.Hold(HandClock.Samples-1);
                            yield return null;
                            paused.Sample();
                        }
                        paused.Check("carry paused",.002f,.18f);
                    }
                }
                Require(release>0 && !patient.InCare && !medic.InCare && raised>=3 && lowered>=3 && Drawn(patientBody) &&
                    hips.position.y-game.Map.Elevation(hips.position.Ground())<.5f
                    ? null : $"Interruption lost the landing or support transition: lift {raised}, set-down {lowered}");
            }

            // The role packs have very different depths. Check all of them,
            // including oblique impacts from a knee, with the live close skin.
            for (int i=0;i<actors.Length;i++)
            {
                var p=actors[i];
                (p.Position,p.Facing,p.PreviousFacing,p.Injuries,p.ImpactDirection,p.Fatigue,p.Turn)=starts[i];
                p.Health=Condition.Fit;
                p.InjuryTick=-1;
                p.Stance=i==1 ? Stance.Crouch : Stance.Stand;
                MoveSample(p,0,Duty.Waiting);
            }
            for (int frame=0;frame<150;frame++)
            {
                if (frame==60)
                    foreach (var p in actors)
                    {
                        p.Health=Condition.Dead;
                        p.InjuryTick=game.Ticks+1;
                        p.ImpactDirection=(-p.Facing+Vector2.Perpendicular(p.Facing)*.6f).normalized;
                    }
                clock.Play(frame);
                yield return null;
            }
            for (int i=0;i<actors.Length;i++)
                CheckContact(game.Map,bodies[i],variant+actors[i].Team.Role);
        }

        // Straight road near the western entry and the east ridge on Red Salt.
        static readonly Vector2 Ascent=new Vector2(1144.5f,836.5f);

        static void TerrainPace(Vale layout)
        {
            foreach (bool road in new[]{true,false})
            {
                string course=road ? "road" : "climb";
                Vector2 start=road ? new Vector2(48.5f,58.5f) : Ascent;
                float Travel(bool run)
                {
                    var game=new Skirmish(layout);
                    // The eastern ridge is in sight of Thorn. Measure pace without combat reactions.
                    foreach (var defender in game.Sections(-1)) defender.Safe=true;
                    var team=game.StageCheck(1,Role.Line,start);
                    var group=game.Groups[team.Id];
                    game.Tick();
                    // Keep the line facing up the course on both surfaces. A free march fans out across the slope.
                    Require(game.Move(group,start+34*Vector2.right,run,Vector2.right) ? null : $"{course}: refused order");
                    for (int i=0;i<100 && team.LastOrder!=group.Issued;i++) game.Tick();
                    Require(team.LastOrder==group.Issued ? null : $"{course}: order never arrived");
                    var from=team.People.Select(p=>p.Position).ToArray();
                    float onRoad=0,path=0;
                    bool running=false;
                    for (int tick=0;tick<120;tick++)
                    {
                        game.Tick();
                        foreach (var p in team.People)
                        {
                            float step=Vector2.Distance(p.Position,p.Previous);
                            path+=step;
                            if (game.Map.OnRoad(p.Position)) onRoad+=step;
                            running|=p.Running;
                        }
                    }
                    // A detour cannot inflate progress. Check the ground each
                    // squad actually crossed, not just the requested endpoints.
                    float distance=0,rise=0;
                    foreach (var p in team.People)
                    {
                        distance+=p.Position.x-from[p.Slot].x;
                        rise+=game.Map.Elevation(p.Position)-game.Map.Elevation(from[p.Slot]);
                    }
                    distance/=from.Length;
                    rise/=from.Length;
                    float coverage=onRoad/Mathf.Max(.01f,path);
                    string result=$"{course} {group.Task}: mean advance {distance:F2} m in 6 s, rise {rise:F2} m, road {coverage:P0}";
                    Debug.Log("TERRAIN "+result);
                    // Along the road most of what they walk is road. A squad is wider than the road, so some of it never is.
                    Require(running==run && distance>10 && (road ? coverage>.5f : coverage<.2f && rise>2)
                        ? null : "Invalid terrain trial: "+result);
                    return distance;
                }
                float walk=Travel(false), fast=Travel(true);
                // They start from rest and in line, so they keep only part of what a run gains on a march by the law.
                var rifles=Profile.Roster[(int)Role.Line];
                float gain=rifles.Speed/Commander.MarchPace(rifles);
                Require(fast>walk*(1+gain)*.5f ? null : $"{course}: run {fast:F2} m vs walk {walk:F2} m, by the law {gain:F2} times as fast");
            }
        }

        // A joint can be a long way above the surface supporting it, especially
        // at a pack or a turned boot. Measure the actual close skin in the player.
        static void CheckContact(Battlefield map,Transform body,string label)
        {
            var skin=body.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Single(r=>r.enabled && !HandProp(r) && (lens.cullingMask & (1<<r.gameObject.layer))!=0);
            Require(skin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.Off && skin.receiveShadows
                ? null : $"{label}: missing skinned shadow caster or receiver");
            var shade=GameObject.Find("Contact shade").GetComponent<MeshFilter>().sharedMesh;
            Require(shade.vertices.Any(p=>(p.Ground()-body.position.Ground()).sqrMagnitude<.36f)
                ? null : $"{label}: missing ground occlusion");
            var bones=body.GetComponentsInChildren<Transform>();
            var names=new[]{"Hips","Chest","Head","FootL","FootR","HandL","HandR","ShinL","ShinR","ForearmL","ForearmR"};
            var joints=names.Select(name=>bones.Single(t=>t.name==name).position.Ground()).ToArray();
            var gaps=names.Select(_=>float.PositiveInfinity).ToArray();
            var world=skin.transform.localToWorldMatrix;
            float depth=float.PositiveInfinity;
            var mesh=new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                foreach (var vertex in mesh.vertices)
                {
                    var p=world.MultiplyPoint3x4(vertex);
                    float gap=p.y-map.Elevation(p.Ground());
                    depth=Mathf.Min(depth,gap);
                    for (int i=0;i<joints.Length;i++)
                        if ((p.Ground()-joints[i]).sqrMagnitude<.19f*.19f) gaps[i]=Mathf.Min(gaps[i],gap);
                }
            }
            finally { Destroy(mesh); }
            string measured=$"{label}: deepest {depth:F3} m, "+string.Join(", ",names.Select((n,i)=>$"{n} {gaps[i]:F3}"));
            Debug.Log("CONTACT "+measured);
            // One low accessory must not make an unsupported body pass.
            // Require separated patches at the torso, lower and upper limbs.
            bool supported=Mathf.Min(gaps[0],gaps[1])<.045f && Mathf.Max(gaps[3],gaps[4])<.04f &&
                Mathf.Min(gaps[5],gaps[6])<.04f;
            Require(supported && depth>-.05f ? null : "Bad skin contact: "+measured);

            // Low side view: gaps that disappear in a plan view are obvious here.
            var view=lens.transform;
            var home=view.position;
            var angle=view.rotation;
            float span=lens.orthographicSize, oldFov=lens.fieldOfView;
            try
            {
                view.rotation=Quaternion.LookRotation(Vector3.Cross(joints[0].World(0)-joints[2].World(0),
                    Vector3.up).normalized-Vector3.up*.46f);
                view.position=body.position+Vector3.up*.31f-view.forward*8;
                PhotoSize(.86f,8);
                Save("Contact"+label);
            }
            finally
            {
                view.SetPositionAndRotation(home,angle);
                (lens.orthographicSize,lens.fieldOfView)=(span,oldFov);
            }
        }

        static IEnumerator Casualties(bool hillside=false)
        {
            var axis=hillside ? Vector2.right : rig.Right.normalized;
            var center=hillside ? Ascent+axis*12 : game.OpenField(axis);
            if (field.enabled) yield return HandClock.CloseUp(field,hud,center);
            Require(rig.Span<8 ? null : "Casualty camera did not reach inspection zoom");

            var team=game.StageCheck(1,Role.Line,center,hillside ? "Hill" : null);
            var clock=new HandClock(field.Phase);

            // Some of a resting squad kneel or sit. The subjects are three who stand.
            foreach (var p in team.People)
            {
                p.Previous=p.Position=center+axis*(p.Slot-2.5f);
                p.Facing=axis;
                p.Duty=Duty.Waiting;
            }
            rig.Center(center);
            for (int i=0;i<3;i++) { clock.Play(i); yield return null; }
            var actors=team.People.OrderBy(p => field.View.WatchRest(p) is Takes.Use.Sit or Takes.Use.EaseKneel).ThenBy(p => p.Slot).ToArray();
            for (int i=0;i<actors.Length;i++) actors[i].Previous=actors[i].Position=center+axis*(i<3 ? (i-1)*9 : 16+i);

            // Keep each subject in place, including after death. Measure in world
            // space so a root jump or a floating body can't hide behind a low pose.
            for (int slot=0;slot<3;slot++)
            {
                var actor=actors[slot];
                rig.Center(actor.Position);
                for (int i=0;i<60;i++) { clock.Play(i); yield return null; }
                var body=GameObject.Find($"{game.Groups[team.Id].Call} {actor.Slot+1}").transform;
                var bones=body.GetComponentsInChildren<Transform>();
                var joints=ReplayJoints(bones);
                var previous=joints.Select(t=>t.position).ToArray();
                var hips=bones.Single(t=>t.name=="Hips");
                float Height(Vector3 point) => point.y-game.Map.Natural(point.Ground());
                float upright=Height(previous[0]);
                Require(upright>1 ? null : $"Casualty {slot}: missing standing pose");

                IEnumerator Stage(string name,Condition health,bool hit=false,bool head=false)
                {
                    using var film=DetailFilm.Open("Casualty"+name);
                    bool wasLow=Height(previous[0])<.65f;
                    bool low=health is Condition.Unable or Condition.Dead || actor.Stance==Stance.Prone;
                    actor.Health=health;
                    actor.InjuryTick=hit || health==Condition.Dead ? game.Ticks+1 : -1;
                    actor.HeadImpact=head;
                    actor.ImpactDirection=!hit ? Vector2.zero : head ? -axis : axis;
                    float peak=0,highest=0,clearance=float.PositiveInfinity;
                    int closest=0,lowest=0;
                    float startHeight=Height(hips.position),first=0,early=0;
                    var before=previous[0];
                    int intermediate=0;
                    StillPose settled=null;
                    for (int frame=0;frame<150;frame++)
                    {
                        clock.Play(frame);
                        yield return null;
                        film?.Frame(actor.Position.World(game.Map.Natural(actor.Position)+.73f),1.45f);
                        for (int j=0;j<joints.Length;j++)
                        {
                            var point=joints[j].position;
                            var screen=lens.WorldToViewportPoint(point);
                            Require(body.gameObject.activeInHierarchy && screen.z>0 && screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1
                                ? null : $"{name} {frame}: {joints[j].name} out of view");
                            if (hillside && Height(point)<clearance)
                            {
                                clearance=Height(point);
                                closest=j;
                                lowest=frame;
                            }
                            float travel=Vector3.Distance(previous[j],point);
                            if (health==Condition.Unable && j is 1 or 2)
                                Require(travel<=.2f ? null : $"{name} frame {frame}: {joints[j].name} jumped {travel:F3} m");
                            peak=Mathf.Max(peak,travel);
                            previous[j]=point;
                        }
                        if (hit && low)
                        {
                            var (above,gap)=field.View.DroppedWeapon(actor);
                            if (frame==0 && wasLow) Require(Vector3.Distance(previous[0],before)<.1f ?
                                null : $"{name}: head snapped away from the sights on impact");
                            Require(above<=.002f ? null : $"{name} frame {frame}: rifle above helmet by {above:F3} m");
                            if (frame>=29) Require(Mathf.Abs(gap)<.008f ? null :
                                $"{name} frame {frame}: dropped rifle {gap:F3} m off ground");
                            if (frame==5 && wasLow) Require(Vector3.Distance(previous[0],before)>.03f ?
                                null : $"{name}: no response to prone hit within 100 ms");
                        }
                        if (frame==120) settled=new StillPose(bones);
                        settled?.Sample();
                        if (frame==17 && hit && low)
                        {
                            var paused=new StillPose(bones);
                            var home=lens.transform.position;
                            for (int n=0;n<12;n++)
                            {
                                if (n==5) lens.transform.position+=lens.transform.right*56;
                                if (n==6) lens.transform.position=home;
                                clock.Hold(HandClock.Samples-1);
                                yield return null;
                                if (n==5)
                                {
                                    Require(!Drawn(body) ? null : "Offscreen casualty remained visible");
                                    continue;
                                }
                                paused.Sample();
                            }
                            paused.Check(name+" paused",.002f,.5f);
                        }
                        float height=Height(previous[0]);
                        if (frame==0) first=startHeight-Height(hips.position);
                        if (frame==5) early=startHeight-Height(hips.position);
                        highest=Mathf.Max(highest,height);
                        if (height>.65f && height<upright-.22f) ++intermediate;
                        if (frame==5 || frame==24 || frame==149)
                            Save("Casualty"+name+(frame==149 ? "" : frame.ToString()));
                    }
                    float end=Height(previous[0]);
                    if (health is Condition.Unable or Condition.Dead)
                        CheckContact(game.Map,body,name);
                    if (hit && low && !wasLow)
                    {
                        Debug.Log($"DROP {name}: hip drop first frame {first:F3} m, after 100 ms {early:F3} m");
                        Require(first>.002f && early>(head ? .11f : .06f) ? null : $"{name}: delayed loss of support");
                    }
                    Debug.Log($"CASUALTY {name}: head {end:F3}, highest {highest:F3}, intermediate {intermediate}, peak step {peak:F3}, settled drift {settled.Drift:F4}");
                    if (hillside)
                    {
                        Debug.Log($"TERRAIN {name}: minimum joint clearance {clearance:F3} m");
                        Require(clearance>=0 ? null : $"{name} frame {lowest}: {joints[closest].name} buried at {clearance:F3} m");
                    }
                    Require(peak<.38f ? null : $"{name}: abrupt joint step {peak:F3} m");
                    Require(!low || previous.All(p=>Height(p)>-.18f && Height(p)<.65f)
                        ? null : $"{name}: joints not near ground");
                    Require(!wasLow || !low || highest<.75f ? null : $"{name}: rose during ground transition");
                    Require(wasLow==low || intermediate>=3 ? null : $"{name}: skipped transition");
                    if (health==Condition.Dead) settled.Check(name+" asleep",.01f,1);
                    if (health==Condition.Unable)
                        Require(settled.Drift>.0005f && settled.Drift<.08f ? null : $"{name}: missing or excessive movement at rest");
                    Require(low || Mathf.Abs(end-upright)<.35f ? null : $"{name}: failed to return upright");
                }

                if (slot==0)
                {
                    yield return Stage("Injured",Condition.Injured,hit:true);
                    yield return Stage("Downed",Condition.Unable,hit:true);
                    // Bleeding out gets a new timestamp but no impact direction.
                    yield return Stage("Expired",Condition.Dead);
                }
                else if (slot==1)
                {
                    yield return Stage("BeforeAid",Condition.Unable,hit:true);
                    yield return Stage("Recovery",Condition.Injured);
                    yield return Stage("HeadImpact",Condition.Dead,hit:true,head:true);
                }
                else
                {
                    actor.Stance=Stance.Prone;
                    yield return Stage("Prone",Condition.Fit);
                    yield return Stage("ProneHit",Condition.Unable,hit:true);
                }
            }
            if (hillside) yield break;
            // Use the other half of the section to check the loose parts on
            // grass, well away from the original contact points.
            var row=center+rig.North*4;
            rig.Center(row);
            for (int i=3;i<actors.Length;i++) actors[i].Previous=actors[i].Position=row+axis*(i-4.5f)*2.7f;
            for (int i=0;i<150;i++)
            {
                if (i==18)
                    for (int j=3;j<actors.Length;j++)
                        actors[j].ResolveInjury(game.Map,true,0,game.Ticks+1,rig.North,blast:true);
                clock.Play(i);
                yield return null;
            }
            field.View.DrawLosses();
            Save("FieldAftermath");
            for (int i=3;i<actors.Length;i++)
            {
                var p=actors[i];
                Require(field.View.DetachedContact(p.Key,out var loose) &&
                    Mathf.Abs(HeightAt(loose))<.15f ? null : $"Missing settled {p.LimbLoss} for {p.Key}");
            }
            float HeightAt(Vector3 p) => p.y-game.Map.Elevation(p.Ground());
        }

        // scenario poses -- -capture-detail -infantry-watch all (or one chapter).
        // Play each distance independently so a camera cut never resets a blend.
        sealed class InfantryWatch
        {
            readonly Canvas canvas;
            readonly List<Vector2> plots=new();
            Battlefield map => game.Map;
            Vector2 axis => rig.Right;
            Vector2 north => rig.North;
            HandClock clock;
            bool wide,checkedZoom;
            DetailFilm film;
            StreamWriter index;

            internal InfantryWatch()
            {
                canvas=hud.canvas;
            }

            internal IEnumerator Run(string selection)
            {
                var chapters=new (string name,Func<IEnumerator> play)[]{("open",Open),("cover",Cover),("rooms",Rooms),("works",WorksWatch),
                    ("care",Care),("roles",Roles),("surrender",Surrender),("evade",Evasions)};
                Require(Flag("-capture-detail") && (selection=="all" || chapters.Any(c => c.name==selection)) ? null :
                    "Use -capture-detail -infantry-watch all or "+string.Join(", ",chapters.Select(c => c.name)));
                field.enabled=false;
                canvas.enabled=false;
                foreach (var (chapter,play) in chapters)
                {
                    // Evasions play only when asked for by name.
                    if (selection!=chapter && (selection!="all" || chapter=="evade")) continue;
                    foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
                    foreach (bool overview in new[]{false,true})
                    {
                        field.Restart(new MatchRules(BattleMode.Conquest,versus:chapter!="surrender",alderFaction:faction));
                        yield return null;
                        plots.Clear();
                        clock=new HandClock(0);
                        wide=overview;
                        checkedZoom=false;
                        string name=$"Watch_{chapter}_{faction}_{(wide ? "Overview" : "Close")}";
                        using var movie=DetailFilm.Open(name);
                        using var log=new StreamWriter(Path.Combine(Application.dataPath,"../../Footage",name+".tsv"));
                        film=movie;
                        index=log;
                        yield return play();
                        index.WriteLine("Complete");
                        Debug.Log("INFANTRY "+name+" complete");
                    }
                }
            }

            Vector2 Plot()
            {
                var at=game.OpenField(axis,q=>plots.All(p=>(q-p).sqrMagnitude>26*26),district:true);
                plots.Add(at);
                return at;
            }

            Person Actor(Vector2 at,Role role=Role.Line,int side=1)
            {
                var s=game.StageCheck(side,role,at);
                s.HoldFire=true;
                foreach (var p in s.People)
                {
                    p.Previous=p.Position=map.Size.Clamp(at+(p.Slot==0 ? Vector2.zero : north*9+axis*(p.Slot-3)*1.5f));
                    p.Facing=p.PreviousFacing=axis*side;
                }
                return s.People[0];
            }

            void PoseTick()
            {
                game.AdvancePoseClock();
                map.Routes.NewTick(game.Ticks);
            }

            // The film queues its readback after feet and rescue fitting, while
            // this frame's overview instances and transient effects still exist.
            IEnumerator Take(string name,Person p,System.Action<int> act,(int tick,string label)[] frames,
                bool live=false,float span=6,Vector2? focus=null,System.Func<int,bool> reached=null,bool firstSample=false,
                System.Action<int> inspect=null,System.Action<int> sampled=null)
            {
                // A close tracer can finish its flight by the last sample of the launch tick.
                int capture=firstSample ? 1 : HandClock.Samples;
                int next=0;
                Vector3? head=null;
                float jump=0;
                int jumpAt=0;
                for (int tick=0;tick<=frames[^1].tick && next<frames.Length;tick++)
                {
                    if (live) game.Tick();
                    else PoseTick();
                    act?.Invoke(tick);
                    if (live)
                    {
                        field.Picture.Clear();
                        foreach (var pair in game.OwnDesk.Contacts) field.Picture.Add(pair.Key,pair.Value);
                    }
                    for (int i=1;i<=HandClock.Samples;i++)
                    {
                        float fraction=(float)i/HandClock.Samples;
                        var pose=game.FriendlyMotion(game.Groups[p.Team.Id],p.Slot,fraction);
                        var at=pose.Position+Vector2.ClampMagnitude((focus ?? pose.Position)-pose.Position,span*.52f);
                        rig.Frame(at,wide ? 94 : span);
                        float height=pose.Indoors ? map.Natural(p.Building.Center)+pose.Lift+pose.Storey : map.Elevation(at);
                        var camera=lens.transform;
                        camera.position+=Vector3.ProjectOnPlane(at.World(height+.85f)-camera.position,camera.forward);
                        clock.Draw(i-1);
                        if (!wide && pose.ClimbTicks>0) field.View.CheckCrest(p,pose);
                        if (i==capture && (reached?.Invoke(next) ?? tick==frames[next].tick))
                        {
                            var shown=field.View.WatchPose(p);
                            if (pose.ClimbTicks>0)
                            {
                                Require(field.View.WatchTake(p).intent=="Vault" && !pose.Primed && !pose.Aiming ?
                                    null : "Wall crossing lost the rig or raised a weapon");
                                if (wide && Mathf.Abs(pose.Climb-.5f)<.001f) field.View.CheckCrest(p,pose);
                            }
                            if (!checkedZoom)
                            {
                                Require((wide ? shown=="Overview" : field.View.WatchHead(p).HasValue)
                                    ? null : "Missed infantry zoom");
                                checkedZoom=true;
                            }
                            string state=$"{shown} / {pose.Stance} / {pose.Health}";
                            if (pose.Diving) state+=" / dive";
                            if (pose.Ducked) state+=" / duck";
                            if (pose.Exposed) state+=" / exposed";
                            if (pose.Aiming && !pose.Firing) state+=" / aim";
                            if (pose.Throwing) state+=" / throw";
                            if (pose.Firing) state+=p.Suppressing(game.Ticks) ? " / suppress" : " / fire";
                            if (p.Pinned) state+=" / pinned";
                            if (pose.Shouldered) state+=" / carried";
                            if (pose.BeingDragged) state+=" / dragged";
                            if (pose.LimbLoss!=LostLimb.None) state+=" / "+pose.LimbLoss;
                            if (canvas.enabled)
                            {
                                hud.SetVerticesDirty();
                                // Batch URP can skip the canvas in a film. Keep the
                                // confirmation with the explicit still overlay too.
                                if (game.Headquarters.WhiteFlags.Count>0)
                                    Save($"Footage/WatchFlag_{game.Rules.AlderFaction}_{(wide ? "Overview" : "Close")}",jpg:true);
                                state+=$" / {game.Rules.FactionFor(-1)} " +
                                    (game.Headquarters.WhiteFlags.Count>0 ? "flag" : "no flag");
                            }
                            index.WriteLine($"{name}\t{tick}\t{frames[next++].label}\t{state}\t{p.MemberRole}\t{pose.Pose}\t"+
                                $"{pose.Position:F2}\t{pose.Storey:F2}\t{pose.Post}\t{p.Ammo}\t{Mathf.Max(0,p.NextRound-game.Ticks)}");
                            film.Record(everyFrame:true);
                        }
                        yield return null;
                        if (!wide) sampled?.Invoke(tick);
                        if (!wide && i==HandClock.Samples) inspect?.Invoke(tick);
                        var now=field.View.WatchHead(p);
                        if (now.HasValue && pose.Throwing && pose.Stance==Stance.Prone && !pose.Indoors)
                            Require(now.Value.y-map.Elevation(pose.Position)<.65f ? null :
                                $"Stood to throw from prone in {name} at {tick}");
                        if (head.HasValue && now.HasValue)
                        {
                            float step=Vector3.Distance(head.Value,now.Value);
                            if (step>jump) { jump=step; jumpAt=tick; }
                        }
                        head=now;
                    }
                }
                if (jump>0) Debug.Log($"INFANTRY {name} largest head step {jump:F3} m at +{jumpAt} ticks");
                Require(next==frames.Length && pendingFilm==null ? null : "Missed keyframe in "+name);
            }

            // Isolate the response to the warning. A real blast can interrupt the
            // move before the last sample, and belongs to Incoming below.
            IEnumerator Evasions()
            {
                foreach (var from in new[]{Stance.Stand,Stance.Crouch,Stance.Prone})
                {
                    var at=Plot();
                    var p=Actor(at);
                    p.Team.OrderedStance=p.Stance=from;
                    p.Change=new(from);
                    int start=-1,end=-1;
                    var side=Vector2.Perpendicular(axis)*(((int)game.Rules.AlderFaction&1)==0 ? 1 : -1);
                    if (from==Stance.Prone)
                    {
                        // A prone man only rolls if the other side puts him in cover.
                        var wall=at+axis*1.4f;
                        map.Fence(Works.Sandbags,wall+side*1.6f,wall+side*4.3f);
                    }
                    Transform hips=null;
                    bool onBack=false;
                    var frames=new (int,string)[]{(0,"Before"),(0,"Warning"),(0,"Start"),(0,"Quarter"),
                        (0,"Half"),(0,"Three quarters"),(0,"Contact"),(5*Production.TicksPerSecond,"Down")};
                    int warning=game.Ticks+Production.TicksPerSecond;
                    yield return Take("Evade "+from,p,t=>
                    {
                        if (game.Ticks==warning)
                        {
                            Require(p.Stance==from ? null : $"Lost initial stance {from}");
                            if (!wide) hips=field.View.WatchBody(p).GetComponentsInChildren<Transform>().Single(b=>b.name=="Hips");
                            p.Team.OrderedStance=null;
                            // From a knee he only goes straight down if there is no time to get up and run.
                            int burst=warning+(from==Stance.Crouch ? 0 : Laws.RollTicks)+Posture.ChangeTicks(Stance.Stand,Stance.Prone);
                            p.Dive(map,p.Position+axis*5,burst,game.Ticks,game);
                            Require(from!=Stance.Stand || p.DropBy>warning ? null : "No run before the drop");
                        }
                        if (start<0 && p.Evade.Total>0 && p.Evade.Since>=warning)
                        {
                            start=p.Evade.Since;
                            end=start+p.Evade.Total;
                            Require(p.Evade.From==from && (from!=Stance.Prone || Vector2.Dot(side,p.Evade.Way)>0)
                                ? null : $"Wrong warning response from {from} toward {p.Evade.Way}");
                        }
                    },frames,live:true,span:7,focus:at,reached:i=>i switch
                    {
                        0=>game.Ticks==warning-1, 1=>game.Ticks==warning,
                        7=>end>0 && game.Ticks>=end,
                        _=>start>=0 && 4*(game.Ticks-start)>=(i-2)*(end-start-1)
                    },sampled:_=>
                    {
                        if (from!=Stance.Prone || !hips || start<0 || hips.forward.y>=0) return;
                        onBack=true;
                        field.View.CheckRoll(p);
                    });
                    if (!wide) Require(p.Mobile && field.View.WatchHead(p) is Vector3 head &&
                        head.y-map.Elevation(p.Position)<.65f && hips.forward.y>0 && onBack==(from==Stance.Prone)
                        ? null : $"Failed to land from {from}, back seen {onBack}");
                }
            }

            IEnumerator Incoming(string name,Person p,Vector2 aim,Vector2 from,bool shell=false,bool expectDive=false,
                bool spotted=true)
            {
                // Keep the thrower's squad out of the scene. A second contact would
                // alert or turn the subject before the round arrives.
                var thrower=shell ? null : Actor(from,Role.Line,-1);
                if (thrower!=null) thrower.Team.Safe=true;
                int launch=12, burst=launch+(shell ? 36 : Grenade.Life);
                int land=shell ? burst-12 : launch+game.GrenadeFlight(thrower,p,aim,out _).Lands-game.Ticks;
                Vector2 start=p.Position;
                bool dived=false;
                yield return Take(name,p,tick=>
                {
                    if (tick==launch)
                    {
                        if (shell) game.WatchShell(aim,burst-launch);
                        else
                        {
                            var round=game.WatchGrenade(thrower,p,aim,spotted);
                            Debug.Log($"INFANTRY {name} aim {aim:F2}, landed {round.Landing:F2}, subject {p.Position:F2}");
                        }
                    }
                    if (tick==land)
                        Debug.Log($"INFANTRY {name} facing {p.Facing:F2}, goal {p.DiveGoal:F2}, flinch {p.FlinchTick==game.Ticks}");
                    if (tick<burst && p.DiveUntil>game.Ticks) dived=true;
                },new[]{(10,"Before"),(land-3,"Incoming"),(land,shell ? "Warning" : "Landing"),(land+3,"Reaction"),
                    (burst-1,"Before blast"),(burst+1,"Blast"),(burst+8,"Fall"),(burst+29,"Settle"),
                    (burst+31,"Ground"),(burst+52,"After")},
                    live:true,span:7,focus:start);
                if (expectDive) Require(dived && p.DiveUntil<=game.Ticks && (start-p.Position).sqrMagnitude>1
                    ? null : name+" did not complete an evasive dive");
            }

            IEnumerator Open()
            {
                var walker=Actor(Plot());
                yield return Take("Stride and stop",walker,t=>
                {
                    float speed=t<10 || t>=76 ? 0 : t<30 ? 1.4f : t<50 ? 2.7f : 4.7f;
                    MoveSample(walker,speed,speed>0 ? Duty.Moving : Duty.Waiting);
                },new[]{(9,"Stand"),(25,"Walk"),(46,"Run"),(72,"Sprint"),(78,"Brake"),(97,"Stop")});
                yield return Take("Posture",walker,t=>
                {
                    walker.Stance=t<16 ? Stance.Crouch : t<65 || t>=96 ? Stance.Prone : Stance.Stand;
                    bool crawl=t>=38 && t<60;
                    MoveSample(walker,crawl ? .72f : 0,crawl ? Duty.Moving : Duty.Waiting);
                    if (t==118)
                    {
                        walker.ThrowUntil=game.Ticks+Grenade.Gesture;
                        walker.ShotFacing=walker.Facing;
                    }
                },new[]{(13,"Crouch"),(22,"Lower"),(37,"Prone"),(54,"Crawl"),(71,"Push off"),(92,"Stand"),
                    (115,"Down"),(122,"Windup"),(126,"Throw low"),(141,"Recover")});
                var tired=Actor(Plot());
                yield return Take("Exhaustion",tired,t=>
                {
                    if (t==10) tired.Fatigue=.94f;
                    if (t==40) tired.Fatigue=.49f;
                    Step(tired);
                },new[]{(8,"Ready"),(12,"Winded"),(36,"Rest"),(44,"Recovered")});

                foreach (var (name,stance,offset) in new[]{
                    ("Standing front",Stance.Stand,1.3f),("Standing rear",Stance.Stand,-1.3f),
                    ("Crouched",Stance.Crouch,1.3f),("Prone",Stance.Prone,1.3f),
                    ("Inside warning radius",Stance.Stand,BlastCharge.Grenade.FragmentRadius-.15f),
                    ("Outside warning radius",Stance.Stand,BlastCharge.Grenade.FragmentRadius+.15f)})
                {
                    var at=Plot();
                    var p=Actor(at);
                    p.Team.OrderedStance=stance;
                    yield return Incoming(name,p,at+axis*offset,at+axis*Mathf.Sign(offset)*11,
                        expectDive:name=="Standing front");
                }
                var unseen=Actor(Plot());
                yield return Incoming("Unseen thrower",unseen,unseen.Position+axis*1.3f,unseen.Position+axis*11,
                    spotted:false);
                var moving=Actor(Plot()-axis*4);
                Require(moving.Accept(map,moving.Position+axis*12,1) ? null : "Cannot start moving grenade take");
                yield return Incoming("On the march",moving,moving.Position+axis*4,moving.Position+axis*14);
                var neighbour=Actor(Plot());
                Actor(neighbour.Position-axis*2.8f,Role.Guard);
                yield return Incoming("Another squad behind",neighbour,neighbour.Position+axis,neighbour.Position+axis*11);

                // Isolate the surviving branch even when every close burst in
                // this seed wounds or kills its subject.
                var survivor=Actor(Plot());
                yield return Take("Knockdown and rise",survivor,t=>
                {
                    if (t==12) survivor.KnockDown(map,-axis,.6f,game.Ticks);
                },new[]{(10,"Standing"),(12,"Impulse"),(16,"Fall"),(24,"Down"),(30,"Rise"),(54,"Recovery")},live:true);
                Require(survivor.Stance==Stance.Stand && survivor.DiveUntil<=game.Ticks
                    ? null : "Survivor never recovered from knockdown");
            }

            void Cut(Vector2 at,float end=6)
            {
                for (int i=-6;i<end;i++) map.Excavate(at+Vector2.right*i,at+Vector2.right*Mathf.Min(i+1,end));
            }

            IEnumerator Cover()
            {
                foreach (bool screened in new[]{true,false})
                {
                    var at=Plot();
                    var wall=at+axis;
                    map.Fence(Works.Sandbags,wall-north*4,wall+north*4);
                    var p=Actor(at);
                    var dir=screened ? axis : -axis;
                    yield return Incoming(screened ? "Beyond bags" : "Against bags",p,at+dir*2,at+dir*11);
                }
                var bags=Plot();
                map.Fence(Works.Sandbags,bags+axis-north*3,bags+axis+north*3);
                var leaving=Actor(bags);
                yield return Take("Leaving sandbags",leaving,t=>
                {
                    if (t==15) Require(leaving.Accept(map,bags-axis*5,1) ? null : "Cannot leave sandbags");
                },new[]{(12,"Cover"),(17,"Turn"),(25,"Break cover"),(41,"Withdraw"),(85,"Stop")},live:true);
                foreach (bool wreck in new[]{false,true})
                {
                    var at=Plot();
                    var hull=Actor(at,game.Company.LightTransport);
                    hull.Facing=hull.PreviousFacing=north;
                    if (wreck) hull.Wound(true,game.Ticks,damage:hull.Team.Durability);
                    var p=Actor(at-axis*2.35f);
                    Actor(at+axis*2.35f,Role.Guard);
                    yield return Incoming(wreck ? "Wreck screen" : "Hull screen",p,at+axis*3,default,shell:true);
                }
                var brush=map.Layout.props.First(b=>b.model.StartsWith("Hawthorn") && map.Size.Inside(b.Point,14) &&
                    map.Routes.OpenSegment(b.Point-axis*3,b.Point+axis*4,Travel.Foot)).Point;
                var scout=Actor(brush-axis);
                yield return Take("Leaving brush",scout,t=>
                {
                    if (t==8) scout.Suppress(brush+axis*6,.3f,game.Ticks);
                    if (t==22) scout.Accept(map,brush+axis*4,1);
                },new[]{(6,"In brush"),(11,"Flinch"),(21,"Low"),(32,"Leave"),(53,"Cross"),(87,"Clear")},live:true);
                foreach (string name in new[]{"In cut","Beyond parapet","Closed end","Shell in cut"})
                {
                    var at=Plot();
                    Cut(at,name=="Closed end" ? 1.7f : 6);
                    var dir=name=="Beyond parapet" ? Vector2.up : Vector2.left;
                    yield return Incoming(name,Actor(at),at+dir*(name=="Beyond parapet" ? 2.65f : 1.1f),
                        at+dir*11,shell:name=="Shell in cut");
                }
                var center=Plot();
                Cut(center);
                var sentry=Actor(center);
                var enemy=Actor(center+Vector2.up*11,Role.Line,-1);
                yield return Take("Parapet",sentry,t=>
                {
                    sentry.InTrench=true;
                    sentry.Stance=t>=38 && t<63 ? Stance.Prone : Stance.Crouch;
                    sentry.Acquire(t>=10 && t<37 ? enemy : null,game.Ticks);
                    if (t==24) Fire(sentry);
                    if (t==38) sentry.Suppress(enemy.Position,3,game.Ticks);
                    if (t==63) sentry.Strain=0;
                    if (t==68) sentry.Facing=sentry.PreviousFacing=Vector2.right;
                    MoveSample(sentry,t>=68 ? 1.2f : 0,t>=68 ? Duty.Moving : Duty.Waiting);
                },new[]{(8,"Floor"),(22,"Peek"),(26,"Fire"),(42,"Pinned"),(60,"Down"),(88,"Traverse")});

                var lip=Plot();
                map.Fence(Works.Sandbags,lip-north*11,lip+north*11);
                var runner=Actor(lip-axis*3);
                yield return Take("Over sandbags",runner,t=>
                {
                    if (t==5) Require(runner.Accept(map,lip+axis*3,1) ? null : "Cannot approach sandbags");
                    Step(runner);
                },new[]{(3,"Approach"),(36,"Takeoff"),(60,"Crest"),(95,"Land")},reached:i=>i switch
                {
                    0=>runner.Walking,
                    1=>runner.Climbing,
                    2=>runner.Climbing && 2*(game.Ticks-runner.ClimbStart)>=runner.ClimbTicks,
                    _=>!runner.Climbing && Vector2.Dot(runner.Position-lip,axis)>0
                });
            }

            void Fire(Person p)
            {
                p.ShotFacing=p.Target==null ? p.Facing : p.LookFacing;
                p.FireUntil=game.Ticks+Person.FireGestureTicks;
            }

            void Step(Person p)
            {
                p.Previous=p.Position;
                p.PreviousFacing=p.Facing;
                p.Step(map,game.Ticks);
                p.Cover(game.Ticks);
            }

            Person Enter(Structure room,int post,bool walk=false)
            {
                var p=Actor(room.Door);
                // Reserve the requested elevation before taking the real door and stairs.
                Require(room.Available(post) && room.Holders[post]==null ? null : "Unavailable watch post");
                room.Holders[post]=p;
                Require(p.Hold(map,room,1) && p.Post==post ? null : "Could not enter "+room.Name);
                field.OpenRoofs.Add(room.Id);
                field.View.WatchFloor(room,room.Level(post));
                if (!walk)
                {
                    for (int i=0;i<500 && !p.AtPost;i++) { PoseTick(); Step(p); }
                    Require(p.AtPost ? null : "Missed post in "+room.Name);
                    p.Previous=p.Position;
                }
                return p;
            }

            IEnumerator WatchPort(Person p,string name,float span=5,bool shoot=false)
            {
                const int fire=23,returnFire=69;
                var room=p.Building;
                p.Previous=p.Position;
                p.Stance=Stance.Crouch;
                var other=Actor(p.Aperture+room.Facing(p.Post)*12,Role.Line,-1);
                other.Team.Safe=true;
                yield return Take(name,p,t=>
                {
                    p.Acquire(t>=12 && t<35 || t>=58 ? other : null,game.Ticks);
                    if (t==35) p.Suppress(other.Position,3,game.Ticks);
                    if (t==58) p.Strain=0;
                    if (!shoot && (t==fire || t==58)) Fire(p);
                    p.Cover(game.Ticks);
                    if (t==0) p.Facing=p.PreviousFacing=room.Facing(p.Post);
                    if (shoot && (t==fire || t==returnFire))
                    {
                        Require(p.ReadyToFire(game.Ticks) && p.Ammo>0 ? null : "Gun not ready in "+name);
                        game.ReplayShot(p,other);
                        var shot=game.Shots[^1];
                        Require(shot.Tick==game.Ticks && shot.Side==p.Team.Side && shot.Shooter==p.Team.Id &&
                            shot.Slot==p.Slot && field.View.ShowsLaunch(shot) ? null : "Missing muzzle cue in "+name);
                    }
                },new[]{(10,"Watch"),(20,"Sight"),(shoot ? fire : 25,"Fire"),(38,"Incoming"),(55,"Duck"),(returnFire,"Return")},
                    span:span,firstSample:shoot);
                p.Acquire(null,game.Ticks);
            }

            IEnumerator Rooms()
            {
                var houses=map.Structures.Where(b=>b.CanAdapt && !b.Collapsed && b.Service==null &&
                    map.Size.Inside(b.Center,25)).ToList();
                Structure House(System.Func<Structure,bool> fits)
                {
                    var room=houses.First(fits);
                    houses.Remove(room);
                    return room;
                }
                int Post(Structure b,int level) => Enumerable.Range(0,b.Capacity)
                    .First(i=>b.Level(i)==level && b.Available(i));

                var farm=House(b=>b.Model=="Farm");
                var ground=Enter(farm,Post(farm,0));
                for (int i=0;i<=Structure.Fortified;i++)
                {
                    farm.Fortification=i;
                    yield return WatchPort(ground,new[]{"Bare window","Sandbagged window","Boarded window"}[i]);
                }
                var barn=House(b=>b.Model=="Barn");
                barn.Fortification=Structure.Fortified;
                int high=Enumerable.Range(0,barn.Capacity).Where(barn.Available).OrderByDescending(barn.PortHeight).First();
                yield return WatchPort(Enter(barn,high),"High sill");

                var wall=House(b=>b.Model=="Farm");
                var outward=wall.Facing(0);
                var outside=Actor(wall.Port(0)+outward*1.25f);
                yield return Incoming("Back to wall",outside,outside.Position+outward*1.2f,outside.Position+outward*11);

                var upper=House(b=>b.Model=="Farm");
                var climber=Enter(upper,Post(upper,1),walk:true);
                yield return Take("Entry and stairs",climber,t=>Step(climber),
                    new[]{(0,"Entry"),(0,"Door"),(0,"Hall"),(0,"Stairs"),(0,"Landing"),(500,"Window")},
                    reached:i=>i switch
                    {
                        0=>true, 1=>climber.CrossingDoor, 2=>climber.Inside && !climber.CrossingDoor,
                        3=>climber.Lift>1, 4=>climber.Lift>2.5f, _=>climber.AtPost
                    });
                yield return WatchPort(climber,"Upstairs");
                var post=climber.Position;
                yield return Take("Indoor fatal hit",climber,t=>
                {
                    if (t==15) climber.ResolveInjury(map,true,0,game.Ticks,axis,head:true);
                },new[]{(13,"Window"),(15,"Eject"),(17,"Impact"),(23,"Fall"),(32,"Ground"),(57,"Rest")},
                    span:11,focus:post);
                Require(!climber.Inside && climber.Health==Condition.Dead ? null : "Fatal hit left occupant inside");

                var terrace=House(b=>b.RoofAccess);
                var roof=Enter(terrace,Post(terrace,2));
                yield return WatchPort(roof,"Terrace");
                yield return Incoming("Rooftop shell",roof,roof.Position,default,shell:true);

                var door=House(b=>b.Model=="Farm");
                var defender=Enter(door,Post(door,0));
                var visitor=Actor(door.Door,Role.Line,-1);
                visitor.Team.Garrison=door;
                visitor.Team.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=door.Id };
                visitor.Team.LastOrder=visitor.Team.LastReceived=1;
                // Nobody throws in this one, so he fires through the opening before he goes in.
                visitor.Grenades=0;
                Require(visitor.Hold(map,door,1) ? null : "Entry refused");
                yield return Take("Room entry",visitor,t=>
                {
                    Step(visitor);
                    Step(defender);
                    if (door.Contested) game.Storm(door);
                },new[]{(0,"Doorstep"),(0,"Doorway"),(0,"Corner"),(500,"Defender turns")},span:8,
                    reached:i=>i switch { 0=>true,1=>visitor.CrossingDoor,
                        2=>visitor.Fighting && !visitor.CrossingDoor && visitor.Velocity==Vector2.zero,
                        _=>defender.Fighting && defender.Velocity==Vector2.zero });
                visitor.ResolveInjury(map,true,0,game.Ticks,axis,head:true);
                yield return Incoming("Room grenade",defender,door.Doorway,
                    door.Doorway+(door.Doorway-door.Center).normalized*12);

                var changing=House(b=>b.Model=="Farm");
                var watch=Enter(changing,Post(changing,0));
                int original=watch.Post;
                var flank=Enumerable.Range(0,changing.Capacity)
                    .Select(i=>changing.Port(i)+changing.Facing(i)*13)
                    .First(at=>changing.Response(watch,map,(at,null))>=0);
                var contact=Actor(flank,Role.Line,-1);
                contact.Team.Safe=true;
                yield return Take("Change window",watch,t=>
                {
                    if (t==6) Fire(watch);
                    if (t>=23) watch.Hear(new Sighting(contact,game.Ticks,"Flank"));
                    Step(watch);
                    if (watch.Relief>=0) field.View.WatchFloor(changing,changing.Level(watch.Relief));
                },new[]{(0,"Fire"),(0,"Report"),(0,"Leave"),(0,"Junction"),(500,"New angle")},span:8,
                    reached:i=>i switch { 0=>watch.FireUntil>game.Ticks,1=>watch.Relief>=0,
                        2=>!watch.AtPost,3=>watch.Post!=original,_=>watch.Post!=original && watch.AtPost });

                foreach (bool through in new[]{false,true})
                {
                    var b=House(h=>h.Model=="Farm");
                    var p=Enter(b,Post(b,0));
                    var dir=b.Facing(p.Post);
                    yield return Incoming(through ? "Window high arc" : "Window low arc",p,
                        p.Aperture-dir*(through ? 2.1f : .9f),p.Aperture+dir*16);
                }
                var damaged=House(b=>b.Model=="Farm");
                damaged.Integrity=.12f;
                var occupant=Enter(damaged,Enumerable.Range(0,damaged.Holders.Length).First(damaged.Available));
                yield return Incoming("Roof collapse",occupant,damaged.Center,default,shell:true);
                Require(damaged.Collapsed && !occupant.Inside ? null : "Occupied building did not collapse");
            }

            IEnumerator WorksWatch()
            {
                foreach (var type in new[]{Works.Bunker,Works.MGNest,Works.Outpost})
                {
                    var at=Plot();
                    game.Complete(new Assignment { Type=type,Start=at,End=at });
                    var room=map.Structures[^1];
                    var crew=Actor(room.Door).Team.People;
                    int count=Mathf.Min(crew.Length,room.Capacity);
                    for (int i=0;i<count;i++)
                    {
                        var p=crew[i];
                        p.Position=p.Previous=room.Door;
                        Require(p.Hold(map,room,1) ? null : "Cannot enter "+room.Name);
                    }
                    void March()
                    {
                        for (int i=0;i<count;i++) if (crew[i].Building==room) Step(crew[i]);
                        room.Census();
                    }
                    for (int t=0;t<400 && crew.Take(count).Any(p=>!p.AtPost);t++)
                    {
                        PoseTick();
                        March();
                    }
                    Require(crew.Take(count).All(p=>p.AtPost) ? null : "Missing crew at "+room.Name);
                    field.OpenRoofs.Add(room.Id);
                    var gun=room.Holders[Blueprint.Of(type).UpgradeOf!=null ? 1 : 0];
                    yield return WatchPort(gun,room.Model,9,shoot:true);
                    if (Blueprint.Of(type).UpgradeOf!=null)
                    {
                        var reserve=room.Holders[3];
                        yield return Take("Bunker relief",reserve,t=>
                        {
                            if (t==10) gun.ResolveInjury(map,true,1,game.Ticks,axis);
                            if (t==28) gun.LeaveRoom(map);
                            March();
                        },new[]{(8,"Three plus two"),(15,"Down"),(27,"Occupied"),(30,"Vacant"),
                            (43,"Relief"),(108,"New gunner")},span:10,focus:at);
                        Require(reserve.AtPost && reserve.Post==1 && room.Holders[4]!=null
                            ? null : "Bunker reserve failed to fill the vacancy");
                        var front=room.Facing(reserve.Post);
                        yield return Incoming("Recessed slit",reserve,reserve.Aperture-front*2.8f,reserve.Aperture+front*16);
                    }
                    var hub=map.TrenchHubs[^1];
                    var port=hub.Port(1);
                    var dir=hub.Normal(1);
                    for (int i=0;i<5;i++) map.Excavate(port+dir*i,port+dir*(i+1));
                    var runner=Actor(port+dir*4);
                    yield return Take(room.Model+" steps",runner,t=>
                    {
                        if (t==6 || t==95)
                            Require(runner.Accept(map,t==6 ? hub.Sill(1)+dir*.4f : port+dir*4,t)
                                ? null : "Hub route refused");
                        Step(runner);
                    },new[]{(4,"Cut"),(31,"Approach"),(51,"Steps"),(92,"Sill"),(116,"Exit"),(169,"Return")});
                }
            }

            IEnumerator Care()
            {
                foreach (string fate in new[]{"Fatal head hit","Blast limb loss","Bleed out","Hit while prone"})
                {
                    var p=Actor(Plot());
                    if (fate=="Hit while prone") p.Stance=Stance.Prone;
                    yield return Take(fate,p,t=>
                    {
                        if (t==14) p.ResolveInjury(map,true,fate is "Bleed out" or "Hit while prone" ? 1 : 0,
                            game.Ticks,-axis,head:fate=="Fatal head hit",blast:fate=="Blast limb loss");
                        if (t==43 && fate=="Bleed out") p.Bleeding=p.AidDeadline-1;
                        if (t>=14) Step(p);
                    },new[]{(12,"Before"),(15,"Hit"),(20,"Fall"),(33,"Contact"),(45,"Settle"),(75,"After")});
                    Require(fate switch
                    {
                        "Fatal head hit"=>p.Health==Condition.Dead && p.HeadImpact,
                        "Blast limb loss"=>p.LimbLoss!=LostLimb.None,
                        "Bleed out"=>p.Health==Condition.Dead,
                        _=>p.Health==Condition.Unable
                    } ? null : "Wrong casualty outcome in "+fate);
                }

                var injured=Actor(Plot());
                yield return Take("Wounded march",injured,t=>
                {
                    if (t==7) injured.ResolveInjury(map,false,1,game.Ticks,-axis);
                    if (t==30) injured.Team.OrderedStance=Stance.Stand;
                    if (t==53) injured.Team.OrderedStance=Stance.Prone;
                    if (t==76) { injured.ReceiveAid(1); injured.Team.OrderedStance=null; }
                    Step(injured);
                    if (t>=10 && t<76) MoveSample(injured,t<53 ? .85f : .55f,Duty.Moving);
                },new[]{(6,"Fit"),(9,"Injured"),(28,"Default"),(50,"Ordered upright"),(73,"Crawl"),(95,"Treated")});

                foreach (var role in new[]{Role.Line,Role.Medic})
                {
                    var p=Actor(Plot());
                    bool medicOnPost=role==Role.Medic;
                    bool contact=false;
                    var helper=Actor(p.Position+axis*(medicOnPost ? 1 : 3),role);
                    helper.Facing=helper.PreviousFacing=-axis;
                    (int tick,string label)[] marks={(6,"Before"),(15,"Casualty"),(32,"Assigned"),(39,"Approach"),(62,"Treat"),
                        (111,"Recovery"),(224,"Released")};
                    yield return Take(role==Role.Line ? "Buddy aid" : "Medic aid",p,t=>
                    {
                        if (t==8)
                        {
                            p.ResolveInjury(map,medicOnPost,1,game.Ticks,axis);
                            if (medicOnPost)
                            {
                                // A severe wound needs bleeding control before the dressing.
                                int Ticks(Condition stage) => Mathf.CeilToInt(Laws.AidSeconds(p.WoundSite,stage,true)/Skirmish.Step);
                                marks[^2].tick=marks[^3].tick+Ticks(Condition.Unable);
                                marks[^1].tick=marks[^2].tick+Ticks(Condition.Injured);
                            }
                        }
                        if (t==26)
                        {
                            // A helper ordered to hold treats in place.
                            if (medicOnPost) helper.Team.LastOrder=helper.LastOrder=1;
                            helper.Assist(map,p,tick:game.Ticks);
                        }
                        // Hold the first approach sample so premature treatment
                        // can be distinguished from actual hand contact.
                        if (medicOnPost || t<26 || t>=35) Step(helper);
                        Step(p);
                    },marks,inspect:t=>
                    {
                        if (helper.Helping && field.View.AidContact(p,helper) && (!medicOnPost || field.View.BagDown(helper)))
                            contact=true;
                        if (medicOnPost && t==marks[^1].tick) Require(!field.View.BagDown(helper) ? null : "Medic left the open bag behind");
                    });
                    Require(p.Health==Condition.Fit && p.Helper==null && (wide || contact)
                        ? null : "Aid stalled or missed the patient for "+role);
                }
                foreach (bool trench in new[]{false,true})
                {
                    var at=Plot();
                    if (trench) Cut(at);
                    var dir=trench ? Vector2.right : axis;
                    var p=Actor(at);
                    var first=Actor(at-dir*.8f,Role.Medic);
                    var relief=trench ? Actor(at+Vector2.up*.95f) : null;
                    var helper=first;
                    int mark=-1,released=-1,raised=-1;
                    yield return Take(trench ? "Trench handoff" : "Shoulder carry",p,t=>
                    {
                        if (t==6) p.ResolveInjury(map,true,1,game.Ticks,dir);
                        Step(p);
                        if (t==21) mark=0;
                        if (t==23 || released>=0 && t==released+12 && helper!=relief && trench)
                        {
                            if (released>=0) helper=relief;
                            released=raised=-1;
                            helper.Assist(map,p,at+dir*5,game.Ticks);
                        }
                        if (t<23) return;
                        if (released>=0)
                        {
                            if (t==released+11) mark=trench && helper==first ? 3 : 6;
                            return;
                        }
                        if (raised>=0 && t==raised+4)
                        {
                            Require(helper.Accept(map,helper.Position,helper.LastOrder+1) && p.Helper==null ?
                                null : "Missing set-down");
                            released=t;
                            if (!trench || helper==relief) mark=5;
                            return;
                        }
                        Step(helper);
                        Require(p.Helper==helper && !helper.Dragging ? null : "Missing shoulder pickup");
                        float amount=p.Pickup(game.Ticks,1);
                        if (amount>=.5f && helper==first && mark==0) mark=1;
                        if (amount<1) return;
                        if (raised<0) raised=t;
                        if (helper==relief) mark=4;
                        else if (trench || t==raised) mark=2;
                        else mark=t==raised+1 ? 3 : 4;
                    },new[]{(0,"Down"),(0,"Lift"),(0,"Support"),(0,trench ? "Set down" : "Depart"),
                        (0,"Carry"),(0,"Lower"),(220,"Rest")},reached:i=>i==mark);
                }
                var house=map.Structures.First(b=>b.Model=="Farm" && b.CanAdapt && !b.Collapsed);
                int upper=Enumerable.Range(0,house.Capacity).First(i=>house.Level(i)==1 && house.Available(i));
                var stair=Enter(house,upper,walk:true);
                var medic=Actor(house.Door,Role.Medic);
                for (int i=0;i<400 && stair.Lift<1;i++) { PoseTick(); Step(stair); }
                Require(stair.Lift>=1 && !stair.AtPost ? null : "Missing stair casualty");
                yield return Take("Stair rescue boundary",stair,t=>
                {
                    if (t==8) stair.ResolveInjury(map,true,1,game.Ticks,-axis);
                    if (t==23)
                        Require(float.IsPositiveInfinity(medic.AidCost(stair,(stair.Position-medic.Position).sqrMagnitude,game.Ticks))
                            ? null : "Indoor rescue rules changed");
                    if (t==37)
                    {
                        stair.LeaveRoom(map);
                        medic.Assist(map,stair,tick:game.Ticks);
                    }
                    Step(medic);
                    Step(stair);
                },new[]{(6,"On stairs"),(14,"Down"),(27,"No pickup"),(38,"Outside"),(54,"Approach"),(80,"Rescue")},span:9);
            }

            IEnumerator Roles()
            {
                var line=Actor(Plot());
                var group=game.Groups[line.Team.Id];
                yield return Take("Signal",line,t=>
                {
                    // Finishing a throw must free his hand for the next call.
                    if (t==5)
                    {
                        line.ThrowUntil=game.Ticks+Grenade.Gesture;
                        line.ShotFacing=line.Facing;
                    }
                    if (t==48) ++group.Issued;
                    if (t==64)
                    {
                        line.Team.LastReceived=line.Team.LastOrder=group.Issued;
                        line.Team.Respond("Copy",OrderReply.Acknowledged);
                    }
                    if (t==72) group.Acknowledged=group.Issued;
                    if (t>=78) MoveSample(line,Mathf.Min(3.5f,.3f*(t-77)),Duty.Moving);
                },new[]{(10,"Throw"),(50,"Order"),(58,"Radio"),(68,"Signal"),(75,"Reply"),(84,"Run"),(110,"March")},
                inspect:t=>
                {
                    var gesture=field.View.WatchPose(line);
                    if (t==58) Require(gesture=="Radio" ? null : "Leader missed the order");
                    if (t==75) Require(gesture=="Signal" ? null : "Leader did not pass on the order");
                    if (t==84) Require(field.View.WatchTake(line).intent=="Run" && field.View.SupportHandGap(line)<.03f ?
                        null : "Leader missed his foregrip on the first running step");
                    if (t>=84) Require(gesture is not ("Radio" or "Signal") ? null : "Leader kept gesturing");
                });

                var patrol=Actor(Plot());
                patrol.Facing=patrol.PreviousFacing=north;
                yield return Take("Patrol",patrol,t=>
                    MoveSample(patrol,t<34 ? 1.5f : 0,t<34 ? Duty.Moving : Duty.Waiting),
                    new[]{(4,"Approach"),(30,"Patrol"),(42,"Stop"),(56,"Finish")});

                var worker=Actor(Plot(),Role.Engineer);
                var trench=new Assignment { Type=Works.Trench,Start=worker.Position,End=worker.Position+axis*3 };
                var wall=new Assignment { Type=Works.Sandbags,Start=worker.Position+axis*.7f };
                wall.End=wall.Start+north*3;
                float lowest=float.PositiveInfinity,highest=float.NegativeInfinity;
                Transform spade=null;
                bool soil=false,cast=false;
                int laid=0;
                yield return Take("Engineer",worker,t=>
                {
                    if (t==8) worker.Team.Work=trench;
                    if (t==120) worker.Team.Work=wall;
                    if (t==260) worker.Team.Work=null;
                    MoveSample(worker,0,worker.Team.Work!=null ? Duty.Working : Duty.Waiting);
                },new[]{(6,"Ready"),(28,"Dig"),(48,"Lift"),(68,"Cast"),(150,"Place"),(230,"Pack"),(276,"Rest")},
                inspect:t=>
                {
                    if (t==0) spade=field.View.WatchBody(worker).GetComponentsInChildren<Transform>(true).Single(j=>j.name=="Spade");
                    // Both hands are on the shaft within a second.
                    if (t is >=28 and <120)
                    {
                        var (loaded,edge)=field.View.WatchSpade(worker);
                        cast|=soil && !loaded;
                        soil=loaded;
                        float height=edge.y-map.Elevation(edge.Ground());
                        lowest=Mathf.Min(lowest,height);
                        highest=Mathf.Max(highest,height);
                    }
                    if (t==259) Require(laid>0 ? null : $"Engineer never touched the wall, {field.View.WatchTake(worker)}");
                    if (t==276) Require(cast && lowest<.05f && highest-lowest>.2f && spade.localScale.sqrMagnitude<.001f ?
                        null : $"Spade missed the soil, never threw it or stayed in hand ({lowest:F3} to {highest:F3})");
                },
                sampled:t=>
                {
                    // Bare hands on the way to the bag don't count.
                    if (t is >=120 and <260) laid+=field.View.Strokes(worker,tool:true);
                });

                var thrower=Actor(Plot());
                var pair=Actor(thrower.Position+axis*10,Role.Line,-1);
                pair.Team.People[1].Previous=pair.Team.People[1].Position=pair.Position+north;
                yield return Take("Throw",thrower,t=>
                {
                    if (t==12) Require(game.TryThrow(thrower,pair) ? null : "Grenade throw rejected");
                },new[]{(10,"Before"),(12,"Launch"),(16,"Windup"),(23,"Release"),(32,"Landing"),(43,"Blast")},
                    live:true);
                pair.Team.Safe=true;

                var weaponFrames=new[]{(9,"Ready"),(21,"Aim"),(33,"Brace"),(36,"Shot"),(46,"Burst"),
                    (55,"Recovery"),(61,"Hold fire")};
                foreach (var role in new[]{Role.Line,Role.Guard,Role.Sniper,Role.AntiArmor,Role.Drone})
                {
                    Require(game.Company.Offers(role) ? null : role+" missing from the roster");
                    var p=Actor(Plot(),role);
                    bool launcher=p.Launcher;
                    var enemy=Actor(p.Position+axis*10,launcher ? game.Rival.LightTransport : Role.Line,-1);
                    int Left() => launcher ? p.BlastAmmo : p.Ammo;
                    int ammo=Left();
                    p.Team.LastOrder=1;
                    foreach (var mate in p.Team.People)
                    {
                        mate.LastOrder=1;
                        if (mate!=p) mate.NextRound=int.MaxValue;
                    }
                    p.Team.OrderedStance=launcher ? Stance.Crouch : Stance.Stand;
                    int start=game.Ticks;
                    p.NextRound=start+36;
                    p.Grenades=0;
                    // Finish a short feed in the first burst. Combat owns the
                    // swap time, including guidance before a canister change.
                    bool reload=role is Role.Line or Role.Guard || launcher;
                    if (reload && !launcher) p.PersonalFeed.Loaded=2;
                    // Suppression takes a hand off the weapon. Complete each
                    // change first, then test that the hands can break away.
                    bool kornet=launcher && p.ATWeapon==LauncherSpec.Kornet;
                    int hit=launcher ? 260 : role==Role.Guard ? 156 : role==Role.Line ? 96 : 69;
                    var moments=weaponFrames.ToList();
                    if (launcher) moments.AddRange(new[]{(113,"Stand"),(139,"Tube"),(210,"Observe"),(240,"Re-aim"),(250,"Follow-up")});
                    else if (role==Role.Guard) moments.AddRange(new[]{(118,"Tray"),(154,"Ready again")});
                    else if (role==Role.Line) moments.AddRange(new[]{(68,"Insert"),(94,"Ready again")});
                    moments.Add((hit+2,"Flinch"));
                    moments.Add((hit+22,"Pinned"));
                    bool lifted=false,seated=false,high=false,low=false;
                    int spent=0;
                    yield return Take(role.ToString(),p,t=>
                    {
                        if (t==12)
                        {
                            // A move by the assistant recalls the aircraft while
                            // the operator remains in place to draw the rifle.
                            if (role==Role.Drone)
                            {
                                var mate=p.Team.People[1];
                                Require(p.Team.Flight>0 && mate.Accept(map,p.Position+north*3,2)
                                    ? null : "Drone was not airborne before recall");
                            }
                            p.Team.DirectFire(game.Ticks);
                            p.Team.SuppressionOrdered=role==Role.Guard;
                            p.Acquire(enemy,game.Ticks);
                        }
                        if (t==58)
                        {
                            p.Team.DirectFire(game.Ticks,hold:true);
                            if (kornet) p.Team.OrderedStance=Stance.Prone;
                        }
                        if (kornet && t==210)
                        {
                            // A fresh vehicle approaches from a different angle
                            // after the canister change, outside the first wreck.
                            enemy.Team.Safe=true;
                            enemy=Actor(p.Position+axis*10+north*7,Role.Warden,-1);
                            p.Team.DirectFire(game.Ticks);
                            p.Acquire(enemy,game.Ticks);
                        }
                        if (t==hit) p.Suppress(enemy.Position,1.5f,game.Ticks);
                    },moments.ToArray(),live:true,inspect:t=>
                    {
                        if (!reload) return;
                        var kit=field.View.WatchWeapon(p);
                        lifted|=kit.loose;
                        if (lifted && !kit.loose && t<hit && game.Ticks>=p.NextRound &&
                            (launcher || p.PersonalFeed.Loaded>0)) seated=true;
                        if (!kornet || ammo-Left()<=spent) return;
                        spent=ammo-Left();
                        high|=t<58 && kit.high;
                        low|=t>210 && seated && kit.low;
                    });
                    if (!wide && reload)
                    {
                        Require(lifted && seated ? null : role+" did not remove and replace the spent feed");
                        if (kornet)
                            Require(high && low ? null : "Kornet did not launch from both the tall and prone stand");
                    }
                    Debug.Log($"INFANTRY {role} spent {ammo-Left()}, next round {p.NextRound-start}, suppression {p.LastSuppression-start}");
                    Require(Left()<ammo && (role!=Role.Guard || p.LastSuppression>=start)
                        ? null : role+" did not fire");
                    enemy.Team.Safe=true;
                }

                const int launch=37;
                var mortarFrames=new[]{(3,"Set up"),(19,"Baseplate"),(25,"Laid"),(launch,"Launch"),(launch+1,"Recoil"),
                    (44,"Settled"),(76,"Pack")};
                Require(game.Company.Offers(Role.Mortar) ? null : "Mortar missing from the roster");
                var s=game.StageCheck(1,Role.Mortar,Plot());
                s.HoldFire=true;
                var crew=s.Leader;
                yield return Take("Mortar",crew,t=>
                {
                    if (t==5)
                    {
                        s.LaidAt=game.Ticks+15;
                        s.HoldFire=false;
                        s.Mission=new FireMission { Target=s.Baseplate+s.Lay*120,Ordered=true };
                        s.NextMortar=game.Ticks+launch-t;
                    }
                    if (t==launch)
                        Require(game.Shells.Any(r=>r.Launch && r.Side==s.Side && r.Tick==game.Ticks)
                            ? null : "Missing mortar launch at the capture tick");
                    if (t==launch+1)
                        Require(game.Emplacements.Any(e=>e.Side==s.Side && e.Position==s.Baseplate && e.Laid &&
                            e.Fired-Person.FireGestureTicks==game.Ticks-1) ? null : "Missing tube recoil");
                    if (t==58) crew.Accept(map,crew.Position+axis*8,1);
                },mortarFrames,live:true,span:8,firstSample:true);
            }

            IEnumerator Surrender()
            {
                // Only the resident side can surrender. The player's side is the
                // witness and the white flag belongs to its delayed radio report.
                var at=Plot();
                var red=game.StageCheck(-1,Role.Line,at);
                var observer=game.StageCheck(1,Role.Line,at-axis*7);
                foreach (var p in red.People.Concat(observer.People)) p.NextRound=int.MaxValue;
                foreach (var p in red.People) { p.Wound(p.Slot>=3,game.Ticks); p.Strain=1; }
                canvas.enabled=true;
                yield return Take("Surrender",observer.Leader,t=>
                {
                    if (!red.Safe) foreach (var p in red.People) p.Strain=1;
                },new[]{(0,"Sighted"),(0,"Hesitate"),(0,"Stand down"),(0,"Flag"),(410,"Cleared")},
                    live:true,span:13,focus:at,reached:i=>i switch
                    {
                        0=>true,1=>red.BreakingSince>=0,2=>red.Surrendered,
                        3=>game.Headquarters.WhiteFlags.Count>0,_=>game.Headquarters.WhiteFlags.Count==0
                    });
                canvas.enabled=false;
            }
        }

        static IEnumerator Poses(bool trench=false) =>
            !trench && Flag("-infantry-watch") ? new InfantryWatch().Run(Value("-infantry-watch")) : new PoseRun().Run(trench);

        // Drive the normal view with controlled 20 Hz movement samples. Leave
        // the live performance, late rescue fitting and gameplay camera rendering intact.
        sealed class PoseRun
        {
            HandClock clock;
            Vector2 axis,center;
            Section team;
            Group group;
            Person actor,other;
            Transform body,hips,armL,armR;
            Transform[] bones,joints;
            readonly Vector2[] anchor=new Vector2[2];
            readonly int[] planted=new int[2],pivots=new int[2];
            Transform Bone(string name) => bones.Single(t=>t.name==name);

            internal IEnumerator Run(bool trench)
            {
                axis=trench ? Vector2.right : rig.Right;
                // Leave the foreground clear in the tight portrait. Smoke from
                // a nearby chimney can otherwise hide the whole upper body.
                center=game.OpenField(axis);
                if (!trench) center-=axis*4;
                if (trench)
                    for (int i=-5;i<5;i++) game.Map.Excavate(center+axis*i,center+axis*(i+1));
                yield return HandClock.CloseUp(field,hud,center);
                rig.Center(center);
                Require(rig.Span<8 ? null : "Pose camera did not reach inspection zoom");
                team=game.StageCheck(1,Role.Line,center);
                group=game.Groups[team.Id];
                actor=team.People[0];
                other=game.StageCheck(-1,Role.Line,center-axis*10).Leader;
                other.Previous=other.Position=center-axis*10;
                for (int i=1;i<team.People.Length;i++)
                    team.People[i].Previous=team.People[i].Position=center+axis*(9+i);
                actor.Previous=actor.Position=center-axis*1.5f;
                actor.Facing=axis;
                actor.Seen=new Sighting(other.Key,game.Ticks,"Replay",other.Position,axis,Role.Line);
                clock=new HandClock(field.Phase);
                for (int i=0;i<36;i++)
                {
                    clock.Play(i);
                    yield return null;
                }

                // Sample the actual animated rig after LateUpdate, not the requested
                // stance. Subtract root translation to isolate animation discontinuities.
                body=GameObject.Find($"{group.Call} 1").transform;
                bones=body.GetComponentsInChildren<Transform>();
                joints=ReplayJoints(bones);
                hips=Bone("Hips");
                armL=Bone("ArmL");
                armR=Bone("ArmR");
                using var film=DetailFilm.Open("Pose");
                yield return Postures(trench,film);
                if (trench) yield return Handoff(film);
                else
                {
                    yield return Bends();
                    yield return UnderFire();
                }
            }

            // Follow the point on the sole taking the load, even when changing takes.
            float Drift(int foot)
            {
                var (point,pivot)=field.View.WatchSupport(actor,foot==1);
                if (point is not Vector3 contact)
                {
                    planted[foot]=0;
                    return 0;
                }
                var at=contact.Ground();
                // A rolling sole changes the fixed point from heel to ball to toe.
                if (++planted[foot]==1 || pivot!=pivots[foot]) anchor[foot]=at;
                pivots[foot]=pivot;
                return Vector2.Distance(at,anchor[foot]);
            }

            // On the move, about to face a contact, down, and up again.
            IEnumerator Postures(bool trench,DetailFilm film)
            {
                var travel=new JointTravel(joints);
                var previous=joints.Select(t=>t.position-body.position).ToArray();
                float upright=previous[0].y, low=0, peak=0, stride=0, alignment=0;
                int lowering=0,rising=0,worst=0;
                string joint=null;
                int steps=0,turnSteps=0,slipFrame=0;
                float slip=0,wall=float.PositiveInfinity;
                bool pushOff=false;
                // He gets as long to go down and to stand up as the rules give him.
                const int lies=180;
                int rises=lies+HandClock.Samples*Posture.ChangeTicks(Stance.Stand,Stance.Prone);
                int ends=rises+HandClock.Samples*Posture.ChangeTicks(Stance.Prone,Stance.Stand);
                for (int frame=0;frame<ends;frame++)
                {
                    // Pick up the contact on the move, then stop before the turn.
                    bool moving=frame>=30 && frame<120;
                    bool action=frame>=90 && frame<lies;
                    if (frame%HandClock.Samples==0)
                    {
                        game.AdvancePoseClock();
                        actor.Previous=actor.Position;
                        actor.Velocity=moving ? axis*1.5f : Vector2.zero;
                        actor.Position+=actor.Velocity*Skirmish.Step;
                        actor.Duty=moving ? Duty.Moving : Duty.Waiting;
                        actor.Facing=moving || frame<90 ? axis : -axis;
                        actor.Acquire(action ? other : null,game.Ticks);
                        if (action && frame>=150 && (frame-150)%(9*HandClock.Samples)==0)
                        {
                            actor.ShotFacing=actor.LookFacing;
                            actor.FireUntil=game.Ticks+12;
                        }
                        actor.Seen=action ? new Sighting(other.Key,game.Ticks,"Replay",other.Position,axis,Role.Line) : (Sighting?)null;
                        actor.Stance=frame>=lies && frame<rises ? Stance.Prone : Stance.Stand;
                    }
                    clock.Draw(frame);
                    yield return null;
                    film?.Frame(body.position+Vector3.up*.74f,1.49f);
                    travel.Sample();
                    for (int i=0;i<joints.Length;i++)
                    {
                        var point=joints[i].position;
                        var screen=lens.WorldToViewportPoint(point);
                        Require(screen.z>0 && screen.x>.02f && screen.x<.98f && screen.y>.02f && screen.y<.98f
                            ? null : $"Pose {frame}: {joints[i].name} out of view at {screen}");
                        var relative=point-body.position;
                        float step=(relative-previous[i]).magnitude;
                        if (step>peak) { peak=step; worst=frame; joint=joints[i].name; }
                        previous[i]=relative;
                        if (trench)
                        {
                            // Inner wall in Trenchworks.Wall: 60 cm from the
                            // centreline at the floor, flaring to 111 cm at the lip.
                            float floor=game.Map.Elevation(new Vector2(point.x,center.y));
                            float halfWidth=Mathf.Lerp(.6f,1.11f,(point.y-floor)/1.2f);
                            wall=Mathf.Min(wall,halfWidth-Mathf.Abs(point.z-center.y));
                            Require(point.y>=floor ? null : $"Pose {frame}: {joints[i].name} below trench floor");
                        }
                    }
                    for (int foot=0;moving && foot<2;foot++)
                    {
                        float drift=Drift(foot);
                        if (planted[foot]==4) { steps++; if (action) turnSteps++; }
                        if (drift>slip) { slip=drift; slipFrame=frame; }
                    }
                    if (frame>=rises && previous[0].y>low+.1f &&
                        (field.View.WatchSupport(actor,false).point.HasValue || field.View.WatchSupport(actor,true).point.HasValue)) pushOff=true;
                    float height=previous[0].y;
                    if (frame>=60 && frame<90)
                        stride=Mathf.Max(stride,Mathf.Abs(Vector2.Dot((previous[3]-previous[4]).Ground(),axis)));
                    if (frame==119)
                    {
                        var pose=game.FriendlyMotion(group,0,1);
                        Require(!pose.Aiming && !pose.Firing && pose.Speed>0 ? null : "Lost the walking pose before stopping");
                    }
                    if (frame==149)
                    {
                        var pose=game.FriendlyMotion(group,0,1);
                        float reach=Vector2.Dot(((previous[1]+previous[2])*.5f-previous[0]).Ground(),-axis);
                        Require(pose.Aiming && !pose.Firing && reach>.03f ? null : $"Hands still facing away before action ({reach:F3} m)");
                    }
                    if (frame==lies-1)
                    {
                        alignment=Vector2.Dot(((previous[1]+previous[2])*.5f-previous[0]).Ground(),-axis);
                        // He already sees the enemy in the opening pose. Check the held aim against the shot line.
                        var shoulders=(armL.position+armR.position)*.5f;
                        float lean=Vector3.Dot(shoulders-hips.position,-axis.World(0))/body.localScale.y;
                        var eye=field.View.EyeAtSight(actor);
                        Debug.Log($"POSE Focus: shoulders ahead of hips {lean:F3} m, eye at sight {eye:F4}");
                        Require(lean>.075f && FieldWatch.OnSight(eye) ? null :
                            $"Held focus lost its lean or sight: shoulders {lean:F3} m ahead, eye {eye:F4}");
                    }
                    if (frame==rises-1) low=height;
                    if (height>.55f && height<upright-.22f)
                    {
                        if (frame>=rises) ++rising;
                        else if (frame>=lies) ++lowering;
                    }
                    string shot=frame switch
                    {
                        29=>"Stand", 77=>"Move", 119=>"BeforeTurn", 120=>"TurnStart", 134=>"Turn", 149=>"Ready", lies-1=>"Action",
                        lies+8=>"Lower1", lies+16=>"Lower2", lies+24=>"Lower3",
                        _ when frame==rises-1=>"Prone", _ when frame==rises+8=>"Rise1", _ when frame==rises+16=>"Rise2",
                        _ when frame==rises+24=>"Rise3", _ when frame==ends-1=>"Upright", _=>null
                    };
                    if (shot!=null)
                    {
                        Debug.Log($"POSE {shot}: head {previous[0]}, feet {previous[3]}, {previous[4]}, root {body.position}");
                        Save("Pose"+shot);
                    }
                }
                travel.Report("poses");
                Debug.Log($"POSES head {upright:F2}/{low:F2}/{previous[0].y:F2}, intermediate frames down/up {lowering}/{rising}, "+
                    $"stride {stride:F2}, held action hand projection {alignment:F2}, largest joint step {peak:F3} m ({joint}, frame {worst})");
                Require(upright>1 && low<.65f && Mathf.Abs(previous[0].y-upright)<.22f ? null : "Pose endpoints incorrect");
                Require(stride>.15f && alignment>.03f ? null : "Missing stride or turn after stopping");
                Require(lowering>=3 && rising>=3 && peak<.38f ? null : $"Abrupt pose transition: {joint} at {worst}");
                Debug.Log($"POSES planted {steps} steps ({turnSteps} before the turn), peak slide {slip:F3} m at frame {slipFrame}, push-off {pushOff}");
                Require(steps>=3 && turnSteps>0 && pushOff ? null : "Missing push-off or foot contacts");
                Require(slip<.08f ? null : $"Planted foot slid {slip:F3} m by frame {slipFrame}");
                if (trench)
                {
                    Debug.Log($"TERRAIN minimum wall clearance {wall:F3} m");
                    Require(game.Map.CutWeight(body.position.Ground())>1.5f && wall>.1f ? null : "Outside trench or too close to wall");
                }
            }

            // The next helper can claim a patient only after the first lets go.
            // Show the set-down on the bank and the second approach in full.
            IEnumerator Handoff(DetailFilm film)
            {
                var first=team.People[1];
                var relief=team.People[2];
                first.Previous=first.Position=actor.Position-axis*.8f;
                relief.Previous=relief.Position=actor.Position+Vector2.up*.95f;
                first.PreviousFacing=first.Facing=axis;
                relief.PreviousFacing=relief.Facing=Vector2.down;
                var floor=body.position;
                var bank=new LandingSurface();
                bank.Sample(game.Map,floor,false,game.Map.CutWeight(actor.Position));
                actor.Wound(true,game.Ticks);
                int release=-1,raised=-1,closest=-1;
                float clearance=float.PositiveInfinity;
                var helper=first;
                var lastMarker=field.View.Member(group,actor.Slot);
                bool landed=false;
                for (int frame=0;frame<220*HandClock.Samples && !landed;frame++)
                {
                    int tick=frame/HandClock.Samples;
                    if (frame%HandClock.Samples==0)
                    {
                        game.AdvancePoseClock();
                        game.Map.Routes.NewTick(game.Ticks);
                        actor.Previous=actor.Position;
                        actor.PreviousFacing=actor.Facing;
                        if (tick==12 || release>=0 && helper==first && tick==release+12)
                        {
                            if (release>=0) helper=relief;
                            release=raised=-1;
                            helper.Assist(game.Map,actor,center+axis*4,game.Ticks);
                        }
                        if (tick>=12 && release<0)
                        {
                            helper.Previous=helper.Position;
                            helper.PreviousFacing=helper.Facing;
                            if (raised>=0 && tick==raised+3)
                            {
                                Require(helper.Accept(game.Map,helper.Position,helper.LastOrder+1) &&
                                    actor.Helper==null ? null : "Trench helper did not release the patient");
                                release=tick;
                            }
                            else
                            {
                                helper.Step(game.Map,game.Ticks);
                                Require(actor.Helper==helper && !helper.Dragging ? null : "Trench pickup lost its helper");
                                if (raised<0 && actor.Pickup(game.Ticks,1)==1) raised=tick;
                            }
                        }
                    }
                    clock.Draw(frame);
                    yield return null;
                    film?.Frame(floor+Vector3.up,1.85f);
                    var marker=field.View.Member(group,actor.Slot);
                    Require(Vector3.Distance(lastMarker,marker)<.25f ? null : $"Trench marker jumped at {frame}");
                    lastMarker=marker;
                    float rifle=field.View.DroppedWeapon(actor).gap;
                    Require(rifle>=-.002f ? null : $"Trench pickup buried the rifle by {-rifle:F3} m at frame {frame}");
                    if (frame%HandClock.Samples!=HandClock.Samples-1) continue;
                    if (raised>=0 && release<0)
                    {
                        Require(field.View.ShowsRescue(actor,helper) && field.View.OnShoulder(actor,helper) ?
                            null : $"Lost shoulder support at frame {frame}");
                        var (gap,knee)=field.View.HandoffGaps(actor,helper);
                        if (gap<clearance) { clearance=gap; closest=frame; }
                        Require(knee<=0 ? null : $"Trench pickup left a {knee:F3} m glove gap at frame {frame}");
                        foreach (var limb in joints)
                            Require(limb.position.y>=bank.Floor(limb.position) ? null :
                                $"Trench pickup buried {limb.name} at frame {frame}");
                        if (tick==raised+2) Save(helper==first ? "TrenchPickup" : "TrenchRelief");
                    }
                    if (release>=0 && tick==release+11)
                    {
                        Require(hips.position.y<bank.Floor(hips.position)+.5f && marker.Ground()==actor.Position ?
                            null : "Trench set-down missed the ground");
                        landed=helper==relief;
                        Save(landed ? "TrenchLanding" : "TrenchHandoff");
                        // Look along the trench past the sandbags without advancing either pose.
                        var camera=lens.transform;
                        camera.GetPositionAndRotation(out var home,out var turn);
                        try
                        {
                            var look=Quaternion.LookRotation(Vector3.left+Vector3.down);
                            camera.SetPositionAndRotation(floor+look*Vector3.back*8,look);
                            Photo(landed ? "TrenchLandingSide" : "TrenchExchangeSide",body);
                        }
                        finally { camera.SetPositionAndRotation(home,turn); }
                    }
                }
                Require(landed
                    ? null : "Trench handoff missed the landing");
                Debug.Log($"TERRAIN receiving helmet to pack {clearance:F3} m at frame {closest}");
                Require(closest>=0 && clearance>=0 ? null : $"Trench handoff hit the pack at frame {closest}");
            }

            // Leave a pivot before the boot lands. Accelerate through the
            // gaits on a bend, brake and turn again from a planted stance.
            // Measure the actual late rig, including both sides of each blend.
            IEnumerator Bends()
            {
                yield return Bend(axis,"Turn");
                // The second bend begins somewhere else, so the picture leaves him first.
                rig.Center(center+rig.North*60);
                clock.Draw(0);
                yield return null;
                actor.Previous=actor.Position=center-axis*2;
                actor.Facing=axis;
                rig.Center(actor.Position);
                yield return Bend(-axis,"Return");
            }

            IEnumerator Bend(Vector2 along,string name)
            {
                using var corner=DetailFilm.Open(name);
                var arcs=new JointTravel(joints,upright:name=="Turn"); // At ease before the second bend he may kneel.
                var north=rig.North;
                Transform spine=Bone("Spine"),chest=Bone("Chest"),prop=Bone("Prop");
                var chain=joints.Concat(new[]{spine,chest,Bone("Neck"),prop}).ToArray();
                float plantedDrift=0;
                int sprintSteps=0;
                planted[0]=planted[1]=0;
                var last=new[]{joints[3].position,joints[4].position};
                float driftMax=0, footJump=0, headJump=0;
                int driftAt=0, jumpAt=0, contacts=0, headAtFrame=0;
                var headAt=joints[0].position-body.position;
                Quaternion waist=default,ribs=default,face=default,held=default,previousHead=default;
                Vector3 start=default,leftGrip=default,rightGrip=default;
                float headLead=0,chestLead=0,armSwing=0,headStep=0,gripDrift=0;
                const int pivot=119*HandClock.Samples;
                float Clearance(Vector3 p) => p.y-game.Map.Natural(p.Ground())-.095f*body.localScale.y;
                for (int frame=0;frame<450;frame++)
                {
                    int tick=frame/HandClock.Samples;
                    if (frame%HandClock.Samples==0)
                    {
                        game.AdvancePoseClock();
                        float angle=tick<14 ? -180 : tick>=119 ? -37 :
                            Mathf.SmoothStep(-37,-170,(tick-43)/43f);
                        angle*=Mathf.Deg2Rad;
                        actor.PreviousFacing=actor.Facing;
                        actor.Facing=along*Mathf.Cos(angle)+north*Mathf.Sin(angle);
                        float speed=1.45f*Mathf.SmoothStep(0,1,(tick-22)/9f)+
                            3.25f*Mathf.SmoothStep(0,1,(tick-42)/18f);
                        speed*=1-Mathf.SmoothStep(0,1,(tick-80)/23f);
                        MoveSample(actor,speed,speed>0 ? Duty.Moving : Duty.Waiting);
                    }
                    clock.Draw(frame);
                    yield return null;
                    corner?.Frame(body.position+Vector3.up*.79f,1.82f);
                    arcs.Sample();
                    var head=joints[0].position-body.position;
                    if (frame>0) headJump=Mathf.Max(headJump,Vector3.Distance(head,headAt));
                    headAt=head;
                    for (int i=0;i<2;i++)
                    {
                        var p=joints[3+i].position;
                        float distance=Vector2.Distance(last[i].Ground(),p.Ground());
                        if (frame>0 && distance>footJump) { footJump=distance; jumpAt=frame; }
                        if (frame>0 && Clearance(p)<.014f && Clearance(last[i])<.014f)
                        {
                            contacts++;
                            if (distance>driftMax) { driftMax=distance; driftAt=frame; }
                        }
                        float drift=Drift(i);
                        if (actor.Velocity.sqrMagnitude>4*4)
                        {
                            plantedDrift=Mathf.Max(plantedDrift,drift);
                            if (planted[i]==3) sprintSteps++;
                        }
                        last[i]=p;
                    }
                    // Compare the turns of the actual bones to the last
                    // quiet frame. Bone axes differ across imported models.
                    if (frame==pivot-1)
                    {
                        waist=spine.rotation;
                        ribs=chest.rotation;
                        face=previousHead=joints[0].rotation;
                        held=prop.localRotation;
                        start=body.rotation*Vector3.back;
                        leftGrip=FieldView.GripPoint(prop,joints[1]);
                        rightGrip=FieldView.GripPoint(prop,joints[2]);
                    }
                    if (frame>=pivot)
                    {
                        if (frame<pivot+24)
                        {
                            float sign=Mathf.Sign(Vector3.SignedAngle(start,actor.Facing.World(0),Vector3.up));
                            float Travel(Transform bone,Quaternion initial) =>
                                sign*Vector3.SignedAngle(start,bone.rotation*Quaternion.Inverse(initial)*start,Vector3.up);
                            float turn=Travel(chest,ribs);
                            headLead=Mathf.Max(headLead,Travel(joints[0],face)-turn);
                            chestLead=Mathf.Max(chestLead,turn-Travel(spine,waist));
                            armSwing=Mathf.Max(armSwing,Quaternion.Angle(held,prop.localRotation));
                        }
                        float step=Quaternion.Angle(previousHead,joints[0].rotation);
                        if (step>headStep) { headStep=step; headAtFrame=frame; }
                        gripDrift=Mathf.Max(gripDrift,Vector3.Distance(leftGrip,FieldView.GripPoint(prop,joints[1])));
                        gripDrift=Mathf.Max(gripDrift,Vector3.Distance(rightGrip,FieldView.GripPoint(prop,joints[2])));
                        previousHead=joints[0].rotation;
                    }
                    if (frame is 210 or 376)
                    {
                        var paused=new StillPose(chain);
                        for (int i=0;i<5;i++)
                        {
                            clock.Hold(frame);
                            yield return null;
                            paused.Sample();
                        }
                        paused.Check(name+(frame==210 ? " sprint paused" : " pivot paused"),.002f,.18f);
                    }
                }
                arcs.Report(name);
                Debug.Log($"{name} {contacts} low boot samples, max ground step {driftMax:F3} at {driftAt}, "+
                    $"swing {footJump:F3} at {jumpAt}, head {headJump:F3}, {sprintSteps} sprint plants, drift {plantedDrift:F3}");
                Debug.Log($"{name} lead head {headLead:F1}, chest {chestLead:F1}, arms {armSwing:F1}, "+
                    $"max head step {headStep:F1} at {headAtFrame}, grip drift {gripDrift:F4} m");
                Require(headLead>5 && chestLead>5 && armSwing>4 ? null : $"{name} upper body turned as one");
                Require(headStep<10 && gripDrift<.012f ? null : $"{name} abrupt look or detached hand");
                Require(contacts>300 && sprintSteps>=3 ? null : $"{name} missing foot contacts");
                Require(plantedDrift<.02f ? null : $"{name} sprint drift {plantedDrift:F3} m");
                Require(driftMax<.055f ? null : $"{name} boot skimmed {driftMax:F3} m at {driftAt}");
                Require(footJump<.22f && headJump<.08f ? null : $"{name} abrupt stride or head movement");
            }

            // Alternate two firing positions at the edge of pinning. Let the
            // soldier choose the posture and sample the fitted rig after each step.
            IEnumerator UnderFire()
            {
                var prop=Bone("Prop");
                using var pressure=DetailFilm.Open("UnderFire");
                var bags=center+axis;
                game.Map.Fence(Works.Sandbags,bags-rig.North*3,bags+rig.North*3);
                actor.Previous=actor.Position=actor.Goal=center;
                actor.PreviousFacing=actor.Facing=axis;
                rig.Center(center);
                var focus=center.World(game.Map.Elevation(center)+.75f);
                float radius=FieldView.KitRadius(actor.MemberRole)*body.localScale.y;
                float crest=game.Map.Natural(bags)+Battlefield.BagHeight+radius;
                float furthest=float.NegativeInfinity;
                var (foregrip,triggerGrip)=field.View.AimGrips(actor);
                float gripError=0;
                StillPose settled=null;
                for (int t=0;t<200;t++)
                {
                    game.AdvancePoseClock();
                    actor.Previous=actor.Position;
                    actor.PreviousFacing=actor.Facing;
                    if (t==20) actor.Strain=.68f;
                    if (t>=20 && t<140 && (t-20)%6==0)
                        actor.Suppress(center+axis*26+rig.North*(t%12==8 ? 3 : -3),.14f,game.Ticks);
                    actor.Step(game.Map,game.Ticks);
                    for (int i=1;i<=HandClock.Samples;i++)
                    {
                        clock.Draw(i-1);
                        yield return null;
                        pressure?.Frame(focus,1.65f);
                        var tip=FieldView.PropTip(actor.MemberRole,game.Rules.FactionFor(actor.Team.Side),prop,actor.HeavyGun());
                        var grip=prop.position;
                        if (Mathf.Min(tip.y,grip.y)<=crest)
                        {
                            var edge=Vector3.Lerp(grip,tip,Mathf.InverseLerp(grip.y,tip.y,crest));
                            if (grip.y>crest) grip=edge;
                            if (tip.y>crest) tip=edge;
                            furthest=Mathf.Max(furthest,Mathf.Max(Vector2.Dot(grip.Ground()-bags,axis),
                                Vector2.Dot(tip.Ground()-bags,axis))+radius);
                        }
                        float reach=Mathf.Min(Vector3.Distance(armL.position,joints[1].position),
                            Vector3.Distance(armR.position,joints[2].position))/body.localScale.y;
                        Require(reach>=.14f ? null : $"Wrist folded against shoulder at sandbags, tick {t}, sample {i}, reach {reach:F3} m");
                        gripError=Mathf.Max(gripError,Vector3.Distance(triggerGrip,FieldView.GripPoint(prop,joints[2])));
                        if (t<60 || t>=140) continue;
                        gripError=Mathf.Max(gripError,Vector3.Distance(foregrip,FieldView.GripPoint(prop,joints[1])));
                        settled??=new StillPose(new[]{body,joints[0]});
                        settled.Sample();
                        Require(actor.Pinned && joints[0].position.y-body.position.y<.65f ? null :
                            $"Raised under sustained fire at {t}: {field.View.WatchTake(actor)}, strain {actor.Strain:F3}");
                    }
                }
                settled.Check("under fire",.012f,.9725f);
                float faceGap=-Battlefield.BagHalfWidth-furthest;
                Debug.Log($"Sandbag near face {faceGap:F4} m, grip drift {gripError:F4} m");
                Require(float.IsFinite(faceGap) && faceGap>=0 && gripError<=.005f
                    ? null : $"Rifle at sandbags: clearance {faceGap:F4} m, grip error {gripError:F4} m");
                Require(!actor.Pinned && actor.Stance==Stance.Crouch && joints[0].position.y-body.position.y>.65f
                    ? null : "Did not rise behind cover after fire stopped");
                float pitch=Mathf.Asin(-prop.forward.y)*Mathf.Rad2Deg;
                var stock=field.View.RifleButt(actor);
                Require((pitch is >=-50 and <=-30 or >=30) &&
                    (stock-armR.position).sqrMagnitude<(stock-armL.position).sqrMagnitude &&
                    Vector3.Distance(foregrip,FieldView.GripPoint(prop,joints[1]))<=.005f
                    ? null : $"Unsecured rifle behind cover, muzzle pitch {pitch:F1} degrees, stock to right shoulder {Vector3.Distance(stock,armR.position):F3} m");
            }
        }

        // Films of people, asked for with -views. The player and the table of scenes are in Film.cs.
        sealed partial class Film
        {
            // Somebody to shoot at. Nothing hurts them and they never answer.
            Section Target(Vector2 post,Vector2 facing)
            {
                var foe=game.StageCheck(-1,Role.Line,post);
                foreach (var p in foe.People) (p.Facing,p.PreviousFacing,p.Injuries)=(facing,facing,int.MinValue/2);
                foe.DirectFire(game.Ticks,hold:true);
                return foe;
            }

            // The enemy in one row behind his cover. He holds his fire until he is told.
            static Section Defenders(Skirmish bout,Role role,Vector2 post,Vector2 along,Vector2 facing)
            {
                var foe=bout.StageCheck(-1,role,post);
                for (int i=0;i<foe.People.Length;i++) foe.People[i].ReplayAt(post+along*((i-(foe.People.Length-1)*.5f)*1.7f),facing);
                foe.Destination=foe.Position;
                foe.DirectFire(bout.Ticks,hold:true);
                return foe;
            }

            // With those who can still move, and smoothly, so that nobody's fall jerks the picture.
            Vector2 Along(Vector2 going,Section team)
            {
                var fit=team.People.Where(p => p.Mobile).Select(Drawn).ToArray();
                return fit.Length>0 ? Vector2.Lerp(going,Mean(fit),.15f) : going;
            }

            static float EyeHeight(Stance stance) => stance==Stance.Stand ? 1.5f : stance==Stance.Crouch ? 1 : .3f;

            IEnumerator UntilFiring(Person man,Stance stance,System.Action look)
            {
                int steady=0;
                for (int i=0;i<60*30 && !(steady>20 && man.FireUntil>game.Ticks);i++)
                {
                    look();
                    yield return null;
                    steady=man.Stance==stance && !man.Walking ? steady+1 : 0;
                }
                Require(man.FireUntil>game.Ticks ? null : $"{name}: he never fired, {man.Stance}");
            }

            // squad=Run       a rifle squad running to the right, three pictures. squad=Prone,Guard lets that squad lie down, Crouch kneel
            IEnumerator Running(string[] wish)
            {
                bool runs=wish[0]=="Run";
                var way=rig.Right;
                if (!ask.ContainsKey("here")) at=Clear(game.Map,at,q => Enumerable.Range(-2,14).All(i => game.Map.ClearPlot(q+way*(i*4),4)) &&
                    // A low camera looks along the ground, and a house on its way would stand before the men.
                    (!ask.ContainsKey("low") || Enumerable.Range(1,3).All(i => game.Map.ClearPlot(q-rig.North*(i*7),5))));
                var team=Squad(wish.Length>1 ? Enum.Parse<Role>(wish[1]) : Role.Line,at,way);
                var group=game.Groups[team.Id];
                if (signs) field.Act(Action.Group,team.Id);
                game.Tick();
                yield return Settle(at,span);
                Require((runs ? game.Move(group,at+way*48,true) : game.SetPosture(group,Enum.Parse<Stance>(wish[0]))) ? null : name+" refused the order");
                field.Act(Action.Pause);
                int settled=0;
                using var pace=new FilmPace();
                for (int i=0;i<30*30 && settled<30;i++)
                {
                    Aim(Middle(team.People));
                    yield return null;
                    settled=team.People.All(p => runs ? p.Running : p.Stance.ToString()==wish[0] && !p.Walking) ? settled+1 : 0;
                }
                Require(settled==30 ? null : $"{name}: {string.Join(" ",team.People.Select(p => $"{p.Stance}{(p.Running ? "+" : "")}"))}");
                for (int k=0;k<(runs ? 3 : 1);k++)
                {
                    for (int i=0;i<4;i++) { Aim(Middle(team.People)); yield return null; }
                    yield return Shoot(name+(runs ? "abc"[k].ToString() : ""),() => Aim(Middle(team.People)));
                }
                at=Middle(team.People);
            }

            // work=Trench,5   engineers extend a trench, lay Sandbags or Wire, or Repair a tank. Follow the first worker. A new trench is the excavator's work.
            //                 work=Repair,8,3 gives them three hits to mend.
            IEnumerator Working(string[] wish)
            {
                var along=rig.Right;
                var across=rig.North;
                if (!game.Map.ClearPlot(at,10)) at=Plot(at,10);
                bool dig=wish[0]=="Trench";
                // A tank from an earlier view can stand there still. The crew comes to where this one found room.
                var tank=wish[0]=="Repair" ? game.StageCheck(1,Role.Tank,at) : null;
                if (tank!=null) at=tank.Position;
                var crew=game.StageCheck(1,Role.Engineer,dig ? at : at-across*6);
                var group=game.Groups[crew.Id];
                if (tank!=null)
                {
                    for (int hits=wish.Length>2 ? int.Parse(wish[2]) : 1;hits>0;hits--) tank.Leader.Wound(false,game.Ticks);
                    Pass(5);
                    Require(game.Engineering.Repair(group,tank.Position,true));
                }
                else if (dig)
                {
                    game.Map.Excavate(at-across*5,at+across*5);
                    for (int i=0;i<crew.People.Length;i++) crew.People[i].ReplayAt(at+across*(i-1),along);
                    Pass(20);
                    Require(game.Commission(Works.Trench,at,new(){at,at+along*9},0,new[]{group}));
                }
                else
                {
                    game.Tick();
                    Require(game.Commission(Enum.Parse<Works>(wish[0]),at-along*4,at+along*4,group));
                }
                Person Worker() => crew.People.FirstOrDefault(p => p.Duty==Duty.Working);
                Pass(30,() => Worker()!=null);
                // Everybody stands in his own cut by then.
                if (dig) Pass(600,() => crew.Work is not { Dug:<3 });
                var man=Worker();
                Require(man==null ? name+" nobody reached the job" : null);
                yield return Ready(man.Position);
                yield return FindFeet(() => Drawn(man));
                Debug.Log($"VIEW {name}: {wish[0]} at {man.Position}, slot {man.Slot}, tick {game.Ticks}");
                yield return Roll(name,Number(wish[1]),() => Drawn(man));
                at=man.Position;
            }

            // trench=12       a selected rifle squad gets that many metres of trench drawn with the mouse and digs them, in four takes:
            //                 a the stroke and everybody at his stretch, b half of it opens and they line it, c the last of it and to their posts,
            //                 d somebody 30 m off has seen them and the first shots fall
            //                 trench=12,plan  three stills of half of it instead: at work, under the pointer, and once shots have stopped a stretch
            IEnumerator Entrenching(string[] wish)
            {
                Vector2 half=rig.North*(Number(wish[0])*.5f), front=rig.Right;
                // The squad looks out on the side the ground gives its trench. The enemy is over there.
                at=Clear(game.Map,at,q => Vector2.Dot(Vector2.Perpendicular(half),rig.Right)*game.Map.Front(q-half,q+half,1)>0 && game.Map.ClearPlot(q,half.magnitude+3) && game.Map.ClearPlot(q+front*30,6) &&
                    game.Map.ClearView(q,1.2f,q+front*30,1) && game.CheckPath(Works.Trench,new(){q-half,q+half})==null);
                var team=Squad(Role.Line,at-front*9,front);
                game.Tick();
                field.Act(Action.Group,team.Id);
                yield return Ready(at);
                mouse.MakeCurrent();
                yield return PressKey(UnityEngine.InputSystem.Key.T);
                int frame=0, before=game.WorksInProgress.Count;
                void Stroke()
                {
                    var tip=Vector2.Lerp(at-half,at+half,(frame-20)/40f);
                    // After the stroke the pointer leaves the window, or it would explain the man under it for the rest of the film.
                    Point(frame>=75 ? new Vector2(-40,lens.pixelHeight*.5f) : lens.WorldToScreenPoint(tip.World(game.Map.Elevation(tip))),left:frame is >=15 and <65);
                    ++frame;
                }
                yield return Roll(name+"a",12,() => at,Stroke);
                var trench=game.WorksInProgress.Skip(before).FirstOrDefault();
                Require(trench!=null && team.Work==trench ? null : $"{name}: the squad does not dig, {field.Message}");
                Require(Pass(240,() => trench.Progress>=.44f) ? null : $"{name}: {trench.Progress:P0} dug");
                yield return FindFeet(() => at);
                if (wish.Length>1)
                {
                    using var pace=new FilmPace();
                    IEnumerator Still(string what)
                    {
                        for (int i=0;i<4;i++) { Aim(at); yield return null; }
                        yield return Shoot(name+what,() => Aim(at));
                        Debug.Log($"VIEW {name}{what}: {trench.Progress:P0} dug, {trench.Faces.Count(f => f.Hand!=null && !f.Contested)} stretches at work, "+
                            $"{trench.Faces.Count(f => f.Contested)} stopped, pointer on {(field.HoveredWork==trench ? "the trench" : "nothing")}");
                    }
                    yield return Still("AtWork");
                    for (float along=-1;along<=1 && field.HoveredWork!=trench;along+=.1f)
                    {
                        var on=at+half*along;
                        Point(lens.WorldToScreenPoint(on.World(game.Map.Elevation(on))));
                        for (int i=0;i<3;i++) { Aim(at); yield return null; }
                    }
                    Require(field.HoveredWork==trench ? null : $"{name}: the pointer never found the trench");
                    yield return Still("Pointer");
                    Point(new Vector2(-40,lens.pixelHeight*.5f));
                    Squad(Role.Line,at+front*30,-front,-1).DirectFire(game.Ticks,hold:true);
                    Require(Pass(60,() => trench.Faces.Any(f => f.Contested)) ? null : $"{name}: the shots stopped nobody's digging");
                    yield return Still("Stopped");
                    yield break;
                }
                yield return Roll(name+"b",12,() => at);
                Require(Pass(240,() => trench.Progress>=.93f) ? null : $"{name}: {trench.Progress:P0} dug");
                yield return FindFeet(() => at);
                yield return Roll(name+"c",12,() => at);
                Require(team.People.All(p => p.AtTrench) ? null : $"{name}: {team.People.Count(p => p.AtTrench)} of {team.People.Length} man the trench");
                Squad(Role.Line,at+front*30,-front,-1).DirectFire(game.Ticks,hold:true);
                int quiet=game.Ticks;
                Require(Pass(60,() => game.AllShots.Any(s => s.Tick>quiet)) ? null : $"{name}: nobody fires");
                Debug.Log($"VIEW {name}: first shot {(game.Ticks-quiet)/(float)Production.TicksPerSecond:F1} s after they came into sight");
                // Both sides stand in the picture, or from close by the trench alone.
                var fight=at+front*(span<16 ? span*.2f : 15);
                yield return FindFeet(() => fight);
                yield return Roll(name+"d",12,() => fight);
                Debug.Log($"VIEW {name}: {trench.Length:F1} m dug and manned, {team.People.Count(p => p.Mobile)} of {team.People.Length} still up");
            }

            // walk=40,5,20    a rifle squad goes 40 m east and 5 m north through whatever grows there, filmed for 20 seconds at ten pictures
            //                 a second. The place named is the middle of its way, and the camera stays on it. walk=30,0,8,IFV sends that unit,
            //                 walk=30,0,8,Line,30 takes thirty pictures a second, walk=road,30,8 the nearest straight 30 m of road
            //                 With signs, alert=2 lets it come under fire two seconds into the film: its call and its alert stand until the end.
            //                 with=Hauler,40 sends that unit along the same way from 40 m behind
            //                 out=90,3,2 draws the camera back to a span of 90 m from second three on, in two seconds
            IEnumerator Walking(string[] wish)
            {
                var role=wish.Length>3 ? Enum.Parse<Role>(wish[3]) : Role.Line;
                int rate=wish.Length>4 ? int.Parse(wish[4]) : 10;
                var leg=wish[0]=="road" ? Street(game.Map,rig.Right,Number(wish[1]),ref at) : new Vector2(Number(wish[0]),Number(wish[1]));
                float room=Profile.Roster[(int)role].Human ? 1.5f : 5;
                var from=Plot(at-leg*.5f,room);
                var to=Plot(at+leg*.5f,room);
                var team=Squad(role,from,(to-from).normalized);
                if (!team.Stats.Human) team.Leader.Previous=team.Leader.Position=from;
                Section second=null;
                if (ask.TryGetValue("with",out var other))
                {
                    var (kind,way)=(other.Split(','),(to-from).normalized);
                    var start=Plot(from-Number(kind[1])*way,5);
                    second=Squad(Enum.Parse<Role>(kind[0]),start,way);
                    if (!second.Stats.Human) second.Leader.Previous=second.Leader.Position=start;
                }
                if (signs) field.Act(Action.Group,team.Id);
                game.Tick();
                yield return Settle(at,span);
                Require(game.Move(game.Groups[team.Id],to) ? null : name+" refused the order");
                if (second!=null) Require(game.Move(game.Groups[second.Id],Plot(2*to-from,5)) ? null : name+" refused the second order");
                field.Act(Action.Pause);
                // The order reaches them by radio, so start on the first movement.
                for (int i=0;i<600 && !team.People.Any(p => p.Walking);i++) yield return null;
                Require(team.People.Any(p => p.Walking) ? null : name+" never set off");
                if (ask.ContainsKey("follow") && !ask.ContainsKey("start")) yield return FindFeet(() => Amid(team));
                int pictures=0;
                float close=span;
                var back=ask.TryGetValue("out",out var retreat) ? retreat.Split(',').Select(Number).ToArray() : null;
                var group=game.Groups[team.Id];
                int alarm=ask.TryGetValue("alert",out var called) ? Mathf.RoundToInt(Number(called)*30) : int.MaxValue;
                using var pace=new FilmPace();
                for (int i=0;i<Number(wish[2])*30;i++)
                {
                    // The same step on screen for every picture, as a wheel zooms.
                    if (back!=null) span=close*Mathf.Pow(back[0]/close,Mathf.Clamp01((i/30f-back[1])/back[2]));
                    Vector2 Subject() => ask.ContainsKey("follow") ? Amid(team) : at;
                    Aim(Subject());
                    yield return null;
                    // Nobody shoots at them, so every report of theirs would call the alarm off again.
                    if (i>=alarm)
                    {
                        field.Voices.Film??=new SquadVoices.Turn { Speaker=team.Call,Heading=team.Call,Caption="Contact, infantry. North east!",Priority=3 };
                        (group.UnderFire,group.FireFrom)=(true,(byte)(1<<Group.Octant(new Vector2(1,1))));
                    }
                    if (i%(30/rate)!=0) continue;
                    yield return Shoot($"{name}{pictures:000}",() => Aim(Subject()));
                    if (pictures++%rate==0)
                    {
                        var under=team.People.Where(p => p.Mobile).Select(p => game.Map.Layout.props.Count(t => Battlefield.Tree(t.model) && (t.Point-p.Position).sqrMagnitude<9)).ToArray();
                        Debug.Log($"VIEW {name}: second {i/30}, the squad is {Vector2.Dot(Middle(team.People)-from,(to-from).normalized):F0} m along, {under.Count(n => n>0)} of {under.Length} within 3 m of a trunk");
                    }
                }
                span=close;
                if (alarm<int.MaxValue) (field.Voices.Film,group.UnderFire,group.FireFrom)=(null,false,(byte)0);
                Debug.Log($"VIEW {name}: {team.Stats.Name} from {from} to {to}, now at {Middle(team.People)}, {pictures} pictures");
            }

            // race=Hauler,8   that vehicle with a squad aboard and a full bed drives from the base in the northeast to the square in the middle, so many
            //                 pictures a second from the first metre until it is there, and the camera goes along. race=Hauler,8,west starts in the southwest.
            //                 The log has its place, its height and its pace every two seconds
            IEnumerator Racing(string[] wish)
            {
                int each=Mathf.RoundToInt(30/Number(wish[1]));
                var middle=game.Map.Size.Center;
                var square=game.Towns.OrderBy(t => (t.Center-middle).sqrMagnitude).First();
                var yards=new[]{-1,1}.Select(side => game.Desk(side).Units.Find(g => g.Role==Role.Hauler).Position).OrderBy(p => p.x+p.y).ToArray();
                var yard=yards[wish.Contains("west") ? 0 : 1];
                // Nobody else is on the road.
                foreach (var team in new[]{-1,1}.SelectMany(side => game.Teams(side)).ToArray()) foreach (var p in team.People) p.ReplayAbsent();
                var truck=Hull(Enum.Parse<Role>(wish[0]),Plot(yard,5),(middle-yard).normalized);
                BoardSquad(truck.Team);
                truck.Team.Reserve=truck.Team.Capacity;
                yield return Settle(truck.Position,span);
                Require(game.Move(game.Groups[truck.Team.Id],square.Center) ? null : name+" refused the order");
                field.Act(Action.Pause);
                var from=truck.Position;
                for (int i=0;i<900 && (truck.Position-from).sqrMagnitude<.25f;i++) yield return null;
                Require((truck.Position-from).sqrMagnitude>=.25f ? null : name+" never set off");
                yield return FindFeet(() => Drawn(truck));
                using var pace=new FilmPace();
                int start=game.Ticks,pictures=0;
                bool there=false;
                for (int i=0;i<200*30 && !there;i++)
                {
                    Aim(Drawn(truck));
                    yield return null;
                    there=square.Contains(truck.Position);
                    if (i%60==0 || there) Debug.Log($"VIEW {name}: {(game.Ticks-start)*Skirmish.Step:F1} s, at {truck.Position}, {game.Map.Elevation(truck.Position):F1} m up, {truck.Velocity.magnitude*3.6f:F0} km/h{(there ? ", there" : "")}");
                    if (i%each==0 || there) yield return Shoot($"{name}{pictures++:000}",() => Aim(Drawn(truck)));
                }
                Require(there ? null : $"{name}: {truck.Position} is as far as it got");
                Debug.Log($"VIEW {name}: {truck.Team.Vehicle.Build} from {from} to {square.Name} in {(game.Ticks-start)*Skirmish.Step:F1} s, {pictures} pictures");
            }

            // file=3,130,15   that many rifle squads side by side run 130 m along the nearest straight street, filmed from the first step to the last at
            //                 fifteen pictures a second. file=1,44,30,corner lets one of them round the house corner nearest to the place named: eight
            //                 seconds from shortly before it, seen from outside the corner. The log names the second and the place whenever two men
            //                 stand on the same spot, and how long and wide each squad is
            IEnumerator Filing(string[] wish)
            {
                int rate=wish.Length>2 ? int.Parse(wish[2]) : 15;
                float far=Number(wish[1]);
                bool corner=wish.Contains("corner");
                Vector2 from,to,bend=at;
                if (corner)
                {
                    // Three metres off both walls, and round the corner between them.
                    (Structure house,Vector2 start,Vector2 end,Vector2 bend,Vector2 look) Round(Structure b,int i,float length)
                    {
                        var c=b.Corner(i);
                        Vector2 one=(b.Corner((i+3)%4)-c).normalized, two=(b.Corner((i+1)%4)-c).normalized;
                        return (b,c+one*length*.5f-two*3,c+two*length*.5f-one*3,c-(one+two)*2.2f,(one+two).normalized);
                    }
                    bool Open(Vector2 a,Vector2 b) => Enumerable.Range(0,9).All(k => game.Map.ClearPlot(Vector2.Lerp(a,b,k/8f),1.6f));
                    // The far side of a thin house can be the shorter way. Then nobody comes to this corner.
                    var trail=new List<Vector2>();
                    bool Leads(Vector2 a,Vector2 b,Vector2 past)
                    {
                        trail.Clear();
                        if (!game.Map.Routes.Plan(a,b,Travel.Foot,trail)) return false;
                        trail.Insert(0,a);
                        return Enumerable.Range(1,trail.Count-1).Any(k =>
                        {
                            var leg=trail[k]-trail[k-1];
                            float along=leg.sqrMagnitude<.01f ? 0 : Mathf.Clamp01(Vector2.Dot(past-trail[k-1],leg)/leg.sqrMagnitude);
                            return (trail[k-1]+leg*along-past).magnitude<4;
                        });
                    }
                    // Fences and yards leave few corners with the whole length free on both sides. Then a shorter way round one will do.
                    var corners=Enumerable.Range(0,5).Select(k => far-6*k).Where(length => length>=16).SelectMany(length => game.Structures
                        .Where(b => !b.Collapsed && b.Service==null && !b.Tower && b.Side==0).SelectMany(b => Enumerable.Range(0,4).Select(i => Round(b,i,length)))
                        .Where(w => Open(w.start,w.bend) && Open(w.bend,w.end)).OrderBy(w => (w.bend-at).sqrMagnitude));
                    var way=corners.FirstOrDefault(w => Leads(w.start,w.end,w.bend));
                    Require(way.house!=null ? null : $"{name}: {corners.Count()} corners stand free, and the way of a squad goes round none of them");
                    (from,to,bend)=(way.start,way.end,way.bend);
                    ask["turn"]=(Mathf.Atan2(way.look.x,way.look.y)*Mathf.Rad2Deg-rig.Bearing).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Debug.Log($"VIEW {name}: round the corner of {way.house.Name} ({way.house.Model}, {way.house.Id}) at {bend}, from {from} to {to}");
                }
                else
                {
                    var leg=Street(game.Map,rig.Right,far,ref at);
                    (from,to)=(at-leg*.5f,at+leg*.5f);
                    Debug.Log($"VIEW {name}: along the street from {from} to {to}");
                }
                var ahead=(to-from).normalized;
                var heading=corner ? (bend-from).normalized : ahead;
                var teams=Enumerable.Range(0,int.Parse(wish[0])).Select(k =>
                {
                    var aside=Vector2.Perpendicular(heading)*(k-(int.Parse(wish[0])-1)*.5f)*8;
                    var team=Squad(Role.Line,Plot(from+aside,1.5f),heading);
                    return (team,goal:Plot(to+aside,1.5f));
                }).ToArray();
                var men=teams.SelectMany(t => t.team.People).ToArray();
                game.Tick();
                yield return Settle(Amid(men),span);
                foreach (var (team,goal) in teams) Require(game.Move(game.Groups[team.Id],goal,true) ? null : name+" refused the order");
                field.Act(Action.Pause);
                int pictures=0, shared=0;
                using var pace=new FilmPace();
                var before=men.Select(Drawn).ToArray();
                for (int i=0;i<900 && !men.Any(p => p.Walking);i++) { Aim(Amid(men)); yield return null; }
                Require(men.Any(p => p.Walking) ? null : name+" never set off");
                // Round a corner the film begins when the squad is about to reach it.
                for (int i=0;corner && i<900 && (Amid(men)-bend).magnitude>13;i++) { Aim(Amid(men)); yield return null; }
                Require(!corner || (Amid(men)-bend).magnitude<=13 ? null : $"{name}: the squad is {(Amid(men)-bend).magnitude:F0} m from the corner and never came to it");
                var close=new HashSet<(int,int)>();
                float nearest=float.PositiveInfinity;
                for (int i=0;i<(corner ? 8*30 : 60*30) && (corner || teams.Any(t => t.team.People.Any(p => p.Walking)));i++)
                {
                    Aim(Amid(men));
                    yield return null;
                    for (int a=0;a<men.Length;a++)
                        for (int b=a+1;b<men.Length;b++)
                        {
                            float gap=(Drawn(men[a])-Drawn(men[b])).magnitude;
                            nearest=Mathf.Min(nearest,gap);
                            if (gap>=.4f) { close.Remove((a,b)); continue; }
                            if (!close.Add((a,b))) continue;
                            ++shared;
                            Debug.Log($"VIEW {name}: second {i/30f:F2}, picture {pictures}: man {men[a].Slot+1} of squad {men[a].Team.Id} and man {men[b].Slot+1} of squad {men[b].Team.Id} are {gap:F2} m apart at {Drawn(men[a])}");
                        }
                    if (i%15==0)
                        foreach (var (team,_) in teams)
                        {
                            var on=team.People.Where(p => p.Mobile).Select(Drawn).ToArray();
                            var step=team.People.Aggregate(Vector2.zero,(sum,p) => sum+p.Position-p.Previous);
                            var course=step.sqrMagnitude>1e-6f ? step.normalized : ahead;
                            var across=Vector2.Perpendicular(course);
                            float Spread(Vector2 d) => on.Max(q => Vector2.Dot(q,d))-on.Min(q => Vector2.Dot(q,d));
                            Debug.Log($"VIEW {name}: second {i/30f:F1}, squad {team.Id} is {Spread(course):F1} m long and {Spread(across):F1} m wide at {Amid(team)}");
                        }
                    if (i%(30/rate)==0) yield return Shoot($"{name}{pictures++:000}",() => Aim(Amid(men)));
                }
                Debug.Log($"VIEW {name}: {teams.Length} squads, {pictures} pictures, on average {Enumerable.Range(0,men.Length).Average(k => (Drawn(men[k])-before[k]).magnitude):F0} m from their start, "+
                    $"{shared} times two men on one spot, at the closest {nearest:F2} m apart");
            }

            // cover=Trench    a squad in a finished trench, or behind a wall with cover=Sandbags, fires at one that stands 45 m to its right
            //                 cover=Sandbags,8 films them for eight seconds instead, as they rise to fire and duck
            IEnumerator FromCover(string[] held)
            {
                var type=Enum.Parse<Works>(held[0]);
                Vector2 front=rig.Right,along=rig.North;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q+front*45,6) && game.Map.ClearView(q,1.2f,q+front*45,1) &&
                    (!free || Enumerable.Range(1,4).All(i => game.Map.ClearPlot(q-along*(i*7),5))));
                var team=game.StageCheck(1,Role.Line,at-front*7);
                var group=game.Groups[team.Id];
                game.Tick();
                if (type==Works.Trench)
                {
                    for (int i=-7;i<7;i++) game.Map.Excavate(at+along*i,at+along*(i+1),1);
                    var chosen=new List<Group>{ group };
                    var posts=new List<Vector2>();
                    Require(game.PlanOccupation(chosen,at,posts)>0 && game.OccupyTrench(chosen,posts,false,front) ? null : name+": nobody took the trench");
                }
                else
                {
                    game.Map.Fence(type,at-along*7,at+along*7);
                    Require(game.Move(group,at-front*1.2f,false,front) ? null : name+": the wall was refused");
                }
                for (int i=0;i<60*Production.TicksPerSecond && (i<60 || !team.People.All(p => p.Sheltered && !p.Walking));i++) game.Tick();
                Debug.Log($"VIEW {name}: {team.People.Count(p => p.Sheltered)} of {team.People.Length} soldiers in cover before the fight");
                var foe=Squad(Role.Line,at+front*45,-front,-1);
                // They stand there to be shot at, so nobody here ducks for them.
                foe.DirectFire(game.Ticks,hold:true);
                yield return Ready(at);
                int shown=0, next=0;
                if (held.Length>1)
                {
                    yield return Roll(name,Number(held[1]),() => at);
                    shown=4;
                }
                using var pace=new FilmPace();
                for (int i=0;i<40*30 && shown<4;i++)
                {
                    Aim(at);
                    yield return null;
                    var up=team.People.Where(p => p.Exposed && p.FireUntil>game.Ticks).ToArray();
                    if (game.Ticks<next || up.Length<(i<20*30 ? 2 : 1)) continue;
                    yield return Shoot($"{name}{"abcd"[shown++]}",() => Aim(at));
                    Debug.Log($"VIEW {name}: picture {shown}, {up.Length} firing, "+string.Join(" ",team.People.Select(p => $"{p.Slot}:{p.Stance}{(p.Exposed ? " up" : p.Ducked ? " down" : "")}")));
                    next=game.Ticks+Production.TicksPerSecond;
                }
                Require(shown>0 ? null : name+": nobody fired over the edge");
            }

            // crowd=Line,34   that many of them set off together. The log tells what a frame costs the processor with them in view, standing and
            //                 moving, with nothing drawn. One picture of them on the move
            //                 crowd=Tank,12,dust also draws 240 frames of them on the move, in turns with the dust behind them and without it, and
            //                 logs both times, how many clouds there are and how many times they would cover the picture
            IEnumerator CrowdCost(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                int count=int.Parse(wish[1]);
                float gap=Profile.Roster[(int)role].Human ? 9 : 11;
                Vector2 way=rig.Right,side=rig.North;
                at=Clear(game.Map,at,q => Enumerable.Range(-3,8).All(i => game.Map.ClearPlot(q+way*(i*10),16)));
                int rows=Mathf.CeilToInt(Mathf.Sqrt(count*.6f));
                var units=new List<Section>();
                for (int i=0;i<count;i++)
                {
                    var post=at+way*((i/rows)*gap-count/rows*gap*.5f)+side*((i%rows-(rows-1)*.5f)*gap);
                    var team=Squad(role,Plot(post,1),way);
                    units.Add(team);
                }
                game.Tick();
                yield return Ready(at);
                var costs=new List<string>();
                foreach (var state in new[]{"standing","moving"})
                {
                    if (state=="moving")
                    {
                        foreach (var team in units) game.Move(game.Groups[team.Id],team.Position+way*(wish.Length>2 ? 160 : 60));
                        for (int i=0;i<900 && units.Count(t => t.People.Any(p => p.Walking))<units.Count*3/4;i++) yield return null;
                    }
                    lens.enabled=false;
                    yield return Frames(30);
                    var frames=new List<double>();
                    double last=Time.realtimeSinceStartupAsDouble;
                    for (int i=0;i<900;i++)
                    {
                        yield return null;
                        double now=Time.realtimeSinceStartupAsDouble;
                        frames.Add((now-last)*1000);
                        last=now;
                    }
                    lens.enabled=true;
                    var sorted=frames.OrderBy(f => f).ToArray();
                    costs.Add($"{units.Count(t => t.People.Any(p => p.Walking))} units {state}: fastest tenth {sorted[90]:F2} ms, typical {sorted[450]:F2}, slowest tenth {sorted[810]:F2}, longest {sorted[^1]:F1}");
                }
                yield return Shoot(name);
                if (wish.Length>2 && wish[2]=="dust")
                {
                    // The same battle, drawn in turns with the clouds behind the vehicles and without them.
                    var with=new List<double>();
                    var without=new List<double>();
                    var clouds=new List<double>();
                    var layers=new List<double>();
                    double last=0;
                    for (int i=0;i<240;i++)
                    {
                        FieldEffects.RoadHidden=i/8%2==1;
                        FieldEffects.RoadClouds=0;
                        FieldEffects.RoadArea=0;
                        pendingStill=() => Capture(picture);
                        yield return posed;
                        double now=Time.realtimeSinceStartupAsDouble;
                        if (i%8>1) (FieldEffects.RoadHidden ? without : with).Add((now-last)*1000);
                        if (i%8>1 && !FieldEffects.RoadHidden)
                        {
                            clouds.Add(FieldEffects.RoadClouds);
                            layers.Add(FieldEffects.RoadArea/(span*span*picture.width/picture.height));
                        }
                        last=now;
                    }
                    FieldEffects.RoadHidden=false;
                    double Middle(List<double> rows) => rows.OrderBy(v => v).ElementAt(rows.Count/2);
                    Debug.Log($"VIEW {name} dust: {Middle(clouds):F0} clouds in the picture, together {Middle(layers):F2} times its area; a frame at {picture.width} by {picture.height} takes "+
                        $"{Middle(with):F1} ms with them and {Middle(without):F1} without, {100*(Middle(with)/Middle(without)-1):+0.0;-0.0} percent; {units.Count(t => t.People.Any(p => p.Walking))} still moving");
                    yield return Shoot(name+"Late");
                }
                field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {units.Count} {role}, {units.Sum(t => t.People.Length)} people; {string.Join("; ",costs)}");
            }

            // care            a man of a rifle squad goes down and its medics come to him: a picture at every change, then one a second
            IEnumerator Treating(string[] _)
            {
                at=Plot(at,12);
                var hurt=game.StageCheck(1,Role.Line,at).People[^1];
                game.StageCheck(1,Role.Medic,at-rig.Right*10);
                game.Tick();
                yield return Settle(hurt.Position,span);
                int shown=0,next=int.MaxValue;
                using var pace=new FilmPace();
                yield return ActFor(Action.Pause);
                hurt.ResolveInjury(game.Map,true,1,game.Ticks,rig.Right);
                string was="";
                for (int i=0;i<60*30 && shown<18;i++)
                {
                    Aim(hurt.Position);
                    yield return null;
                    var aid=hurt.Helper;
                    bool there=aid!=null && (aid.Position-hurt.Position).sqrMagnitude<2.5f;
                    string now=aid==null ? $"alone, {hurt.Health}" : $"{aid.MemberRole} {aid.Duty}{(aid.Passenger==hurt ? " with him" : "")}{(there ? " beside him" : "")}, {hurt.Health}";
                    // A picture shortly after every change, then one a second for as long as somebody is with him.
                    if (now!=was) (was,next)=(now,game.Ticks+8);
                    if (game.Ticks<next) continue;
                    next=there ? game.Ticks+Production.TicksPerSecond : int.MaxValue;
                    yield return Shoot($"{name}{++shown:00}",() => Aim(hurt.Position));
                    Debug.Log($"VIEW {name}{shown:00}: after {game.Ticks*Skirmish.Step:F1} s, {now}");
                }
                Require(shown>2 ? null : name+": nobody came to help");
                at=hurt.Position;
            }

            // attack=Sandbags,8  a squad runs at a wall of that kind with an enemy squad behind it, filmed for eight seconds, 30 frames a second.
            //                 The defenders hold their fire for the first three. With follow the camera stays on the attackers
            // over=Sandbags,8 a squad's way leads across a 28 m wall of that kind, seen from the wall's end. over=SplitRail,8, YardWall or CourtWall
            //                 takes the longest one that stands near the place named. low lets the camera look along it
            IEnumerator Assaulting(string[] wish)
            {
                bool held=ask.ContainsKey("attack"), silent=true, close=false;
                Vector2 front=rig.Right,along=rig.North;
                float half=held ? 6 : 14, round=0;
                if (Enum.TryParse(wish[0],out Works raised))
                {
                    at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q-front*15,6) && (held || game.Map.ClearPlot(q+front*12,6) &&
                        game.Map.ClearPlot(q+along*half,2) && game.Map.ClearPlot(q-along*half,2)));
                    game.Map.Fence(raised,at-along*half,at+along*half);
                }
                else
                {
                    (at,along,half)=Standing(game.Map,wish[0],at);
                    round=Mathf.DeltaAngle(rig.Bearing,Mathf.Atan2(along.x,along.y)*Mathf.Rad2Deg);
                    if (Mathf.Abs(round)>90) (along,round)=(-along,Mathf.DeltaAngle(180,round));
                    front=new Vector2(along.y,-along.x);
                    // Nobody climbs a short wall from afar, he walks round its end.
                    close=half<6;
                    Debug.Log($"VIEW {name}: {wish[0]} of {2*half:F1} m at {at}, the camera {round:F0} degrees round");
                }
                var foe=held ? Defenders(game,Role.Line,at+front*1.4f,along,-front) : null;
                var team=Squad(Role.Line,at-front*(held ? 15 : close ? 1.5f : 9),front);
                if (close) for (int i=0;i<team.People.Length;i++) team.People[i].ReplayAt(at-front*(1.2f+i%2*1.1f)+along*((i-(team.People.Length-1)*.5f)*.9f),front);
                game.Tick();
                bool chase=ask.ContainsKey("follow");
                Vector2 going=Amid(team);
                yield return Settle(chase ? going : at,span);
                Require(game.Move(game.Groups[team.Id],held ? at-front*1.3f : at+front*(close ? 2 : 12),held) ? null : name+": the way was refused");
                field.Act(Action.Pause);
                for (int i=0;i<600 && !team.People.Any(p => p.Walking);i++) yield return null;
                Require(team.People.Any(p => p.Walking) ? null : name+" never set off");
                int answer=game.Ticks+3*Production.TicksPerSecond;
                var climbed=new HashSet<Person>();
                int drawn=0,first=-1,began=0;
                void Keep() => going=Along(going,team);
                if (chase) yield return FindFeet(() => going,Keep,round);
                yield return Roll(name,Number(wish[1]),() => chase ? going : at-front*(held ? 1.5f : 0),() =>
                {
                    Keep();
                    foreach (var p in team.People) if (p.Climbing) climbed.Add(p);
                    if (climbed.Count>0 && first<0) (first,began)=(drawn,game.Ticks);
                    ++drawn;
                    if (!held || !silent || game.Ticks<answer) return;
                    foe.DirectFire(game.Ticks);
                    silent=false;
                },round);
                Require(held || climbed.Count>0 ? null : name+": nobody climbed it");
                Debug.Log($"VIEW {name}: {game.Company.Faction} at {at}, {climbed.Count} climbed{(first<0 ? "" : $" from picture {first:000}, tick {began}")}, {team.People.Count(p => Vector2.Dot(p.Position-at,front)>0)} of {team.People.Length} beyond the wall, "+
                    $"{team.People.Count(p => !p.Mobile)} down{(held ? $", {foe.People.Count(p => !p.Mobile)} of {foe.People.Length} defenders down" : "")}");
            }

            // cross=90,12,3   a rifle squad works its way over open ground towards an enemy squad that many metres off, which fires at it from behind
            //                 sandbags: twelve seconds from a second and a half after they set off, the camera stays on those who can still move.
            //                 The number after that is the match's seed, then where they start (x,y), Guard for an enemy gun team,
            //                 support for a rifle squad beside it, back for the way to the left, run for a run.
            //                 settle=7 follows the men for seven seconds before recording instead of the usual 1.5.
            //                 cross=90,12,odds fights it unseen on the open stretches nearest to the place named, with
            //                 eight seeds each, and logs how each went: how far they got, how many the camera could see all along, how often they
            //                 went down and up again
            IEnumerator OverOpen(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                float gap=Number(wish[0]), length=Number(wish[1]);
                var rules=game.Rules;
                Vector3 look=default;
                // The camera sees a man there: no house stands in between.
                bool Shows(Battlefield map,Vector2 q)
                {
                    var breast=q.World(map.Elevation(q)+.8f);
                    return FieldGame.StructureUnder(map,new Ray(breast-look*140,look),breast,out _)==null;
                }
                bool support=wish.Contains("support");
                (Section squad,Section[] foes) Face(Skirmish bout,Vector2 from,Vector2 front,Role role)
                {
                    var post=from+front*gap;
                    var along=Vector2.Perpendicular(front);
                    bout.Map.Fence(Works.Sandbags,post-front*1.4f-along*6,post-front*1.4f+along*(support ? 18 : 6));
                    var guard=Defenders(bout,role,post,along,-front);
                    var foes=support ? new[]{guard,Defenders(bout,Role.Line,post+along*12,along,-front)} : new[]{guard};
                    var squad=bout.StageCheck(1,Role.Line,from);
                    squad.ReplayFace(front);
                    bout.Tick();
                    return (squad,foes);
                }
                // They have the order and set off. The enemy opens fire half a second later.
                void SetOff(Skirmish bout,Section squad,Vector2 to,bool run)
                {
                    Require(bout.Move(bout.Groups[squad.Id],to,run) ? null : name+": the way was refused");
                    for (int i=0;i<30*beat && !squad.People.Any(p => p.Walking);i++) bout.Tick();
                    Require(squad.People.Any(p => p.Walking) ? null : name+" never set off");
                }
                if (wish[2]=="odds")
                {
                    yield return Settle(at,span);
                    look=lens.transform.forward;
                    Vector2 right=rig.Right,north=rig.North;
                    float wide=span*.5f*lens.aspect-1, deep=(span*.5f-1)/-look.y;
                    bool Open(Vector2 q,Vector2 front)
                    {
                        var map=game.Map;
                        if (!map.Size.Inside(q,20) || !map.Size.Inside(q+front*(gap+6),20) || !map.ClearPlot(q+front*gap,6)) return false;
                        for (int i=-1;i<=8;i++)
                        for (int k=-1;k<=1;k++)
                        {
                            var step=q+front*(i*4)+north*(k*5);
                            if (!map.ClearPlot(step,2.4f) || !Shows(map,step)) return false;
                            if (k==0 && i%2==0 && !map.ClearView(step,1.2f,q+front*gap,1.2f)) return false;
                        }
                        return true;
                    }
                    var spots=new List<(Vector2 from,Vector2 front)>();
                    foreach (var q in from i in Enumerable.Range(0,101*101) let q=new Vector2(Mathf.Round(at.x/6)+i%101-50,Mathf.Round(at.y/6)+i/101-50)*6 orderby (q-at).sqrMagnitude select q)
                    {
                        if (spots.Count>=8) break;
                        if (spots.Any(o => (o.from-q).sqrMagnitude<40*40)) continue;
                        foreach (var front in new[]{right,-right}) if (Open(q,front)) { spots.Add((q,front)); break; }
                    }
                    Debug.Log($"VIEW {name}: {spots.Count} open stretches, {string.Join("; ",spots.Select(o => $"{o.from.x:F0},{o.from.y:F0}{(o.front==right ? "" : ",back")}"))}");
                    foreach (var (from,front) in spots)
                    foreach (var role in new[]{Role.Line,Role.Guard})
                    foreach (bool run in new[]{false,true})
                    for (int seed=1;seed<=8;seed++)
                    {
                        var bout=new Skirmish(game.Map.Layout,rules,seed);
                        var (squad,foes)=Face(bout,from,front,role);
                        SetOff(bout,squad,from+front*(gap-20),run);
                        int began=bout.Ticks, first=began+find*beat/30, last=first+Mathf.RoundToInt(length*beat), shot=began;
                        int inView=int.MaxValue,downs=0,ups=0,ours=0,theirs=0;
                        float begin=0,way=0;
                        var low=squad.People.Select(p => p.Stance==Stance.Prone).ToArray();
                        while (bout.Ticks<last)
                        {
                            if (bout.Ticks==began+beat/2) foreach (var foe in foes) foe.DirectFire(bout.Ticks);
                            bout.Tick();
                            var fit=squad.People.Where(p => p.Mobile).ToArray();
                            if (fit.Length==0) { inView=0; break; }
                            var middle=Middle(fit);
                            if (bout.Ticks==first) begin=Vector2.Dot(middle,front);
                            foreach (var q in bout.Shots) if (q.Tick>shot && q.Tick>first) { if (q.Side>0) ++ours; else ++theirs; }
                            shot=bout.Ticks;
                            for (int i=0;i<low.Length;i++)
                            {
                                bool lies=squad.People[i].Mobile && squad.People[i].Stance==Stance.Prone;
                                if (bout.Ticks>first && squad.People[i].Mobile && lies!=low[i]) { if (lies) ++downs; else ++ups; }
                                low[i]=lies;
                            }
                            if (bout.Ticks<first || bout.Ticks%5!=0) continue;
                            way=Vector2.Dot(middle,front)-begin;
                            inView=Mathf.Min(inView,fit.Count(p => Mathf.Abs(Vector2.Dot(p.Position-middle,right))<wide && Mathf.Abs(Vector2.Dot(p.Position-middle,north))<deep && Shows(bout.Map,p.Position)));
                        }
                        Debug.Log($"VIEW {name}: {from.x:F0},{from.y:F0}{(front==right ? "" : ",back")} {role}{(run ? " run" : "")} seed {seed}: {way:F1} m, {inView} seen all along, {squad.People.Count(p => p.Mobile)} fit, down {downs}, up {ups}, rounds {ours} out {theirs} in");
                        if (seed%4==0) yield return null;
                    }
                }
                else
                {
                    int seed=int.Parse(wish[2]);
                    var from=new Vector2(Number(wish[3]),Number(wish[4]));
                    var front=wish.Contains("back") ? -rig.Right : rig.Right;
                    FieldGame.ReplaySeed=seed;
                    field.Restart(rules);
                    FieldGame.ReplaySeed=null;
                    if (!field.Paused) field.Act(Action.Pause);
                    yield return null;
                    yield return CleanView();
                    if (ask.TryGetValue("light",out var hour)) field.SetPhase(Number(hour));
                    Require(game.Ticks==0 ? null : $"{name}: the match had already run {game.Ticks} ticks");
                    var (squad,foes)=Face(game,from,front,wish.Contains("Guard") ? Role.Guard : Role.Line);
                    SetOff(game,squad,from+front*(gap-20),wish.Contains("run"));
                    int began=game.Ticks;
                    var going=Amid(squad);
                    yield return Ready(going);
                    void Keep()
                    {
                        going=Along(going,squad);
                        if (game.Ticks>=began+beat/2)
                            foreach (var foe in foes) if (foe.HoldFire) foe.DirectFire(game.Ticks);
                    }
                    yield return FindFeet(() => going,Keep);
                    var start=Amid(squad);
                    int opened=game.Ticks;
                    yield return Roll(name,length,() => going,Keep);
                    at=Amid(squad);
                    var defenders=foes.SelectMany(s => s.People).ToArray();
                    Debug.Log($"VIEW {name}: seed {seed}, from tick {opened} to {game.Ticks}, set off at {began}, {Vector2.Dot(at-start,front):F1} m forward, {squad.People.Count(p => p.Mobile)} of {squad.People.Length} fit, {defenders.Count(p => p.Mobile)} of {defenders.Length} of the enemy");
                }
            }

            // creep=18,7,600,400  a rifle squad in Auto on its way from there comes upon an enemy squad at the place named that knows nothing of
            //                 it: eighteen seconds of that match's seed, the first shots twelve seconds in. The lens goes with the squad,
            //                 with foe after the numbers it stays on the enemy. With signs its card tells what it is about
            IEnumerator Creeping(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                float length=Number(wish[0]), before=length*2/3;
                int seed=int.Parse(wish[1]);
                var rules=game.Rules;
                Vector2 post=at, from=new(Number(wish[2]),Number(wish[3]));
                (Section squad,Section foe) Meet(Skirmish bout)
                {
                    var way=(post-from).normalized;
                    var foe=Defenders(bout,Role.Line,post,way,Vector2.Perpendicular(way));
                    var squad=bout.StageCheck(1,Role.Line,from);
                    squad.ReplayFace(way);
                    bout.Tick();
                    Require(bout.Move(bout.Groups[squad.Id],post+way*4) ? null : name+": the way was refused");
                    return (squad,foe);
                }
                bool Fires(Skirmish bout,Section s) => s.People.Any(p => p.RecentlyFired(bout.Ticks));
                // Played once unseen, to know when they fire.
                var trial=new Skirmish(game.Map.Layout,rules,seed);
                var (ours,_)=Meet(trial);
                for (int i=0;i<180*beat && !Fires(trial,ours);i++) trial.Tick();
                Require(Fires(trial,ours) ? null : name+": they never fired");
                FieldGame.ReplaySeed=seed;
                field.Restart(rules);
                FieldGame.ReplaySeed=null;
                if (!field.Paused) field.Act(Action.Pause);
                yield return null;
                yield return CleanView();
                if (ask.TryGetValue("light",out var hour)) field.SetPhase(Number(hour));
                var (squad,foe)=Meet(game);
                if (signs) field.Act(Action.Group,squad.Id);
                while (game.Ticks<trial.Ticks-(before+find/30f)*beat) game.Tick();
                var watched=wish.Contains("foe") ? foe : squad;
                var going=Amid(watched);
                yield return Ready(going);
                int opened=-1;
                void Keep()
                {
                    going=Along(going,watched);
                    if (opened>=0 || !Fires(game,squad)) return;
                    opened=game.Ticks;
                    foe.DirectFire(opened);
                }
                yield return FindFeet(() => going,Keep);
                int began=game.Ticks;
                yield return Roll(name,length,() => going,Keep);
                Require(opened>began ? null : name+": they didn't fire while it was filmed");
                at=going;
                Debug.Log($"VIEW {name}: first shots after {(opened-began)*Skirmish.Step:F1} s, {squad.People.Count(p => p.Mobile)} of ours and {foe.People.Count(p => p.Mobile)} of theirs left");
            }

            // rest=AntiArmor,8  a rifle squad at ease beside that gun's crew, who kneel at it, after twelve seconds to settle. rest=Alone,10,25 is the
            //                 squad by itself, after 25 seconds
            IEnumerator AtEase(string[] wish)
            {
                at=Plot(at,8);
                bool alone=wish[0]=="Alone";
                float after=wish.Length>2 ? Number(wish[2]) : 12;
                var squad=game.StageCheck(1,Role.Line,alone ? at : at-rig.Right*3.2f);
                var crew=alone ? squad : game.StageCheck(1,Enum.Parse<Role>(wish[0]),at+rig.Right*3.2f);
                ask.TryGetValue("talk",out var talked);
                var loud=talked=="shot" ? game.StageCheck(1,Role.Line,at+rig.Right*45) : null;
                int heard=-1;
                foreach (var p in crew.People.Concat(squad.People)) p.Facing=p.PreviousFacing=(rig.Right-rig.North).normalized;
                game.Tick();
                // A gun with a tall and a low stand is set up once its crew kneels.
                if (!alone) game.SetPosture(game.Groups[crew.Id],Stance.Crouch);
                // A mortar takes its crew half a minute.
                bool Laid() => crew.Role!=Role.Mortar || game.Emplacements.Any(e => e.Laid && e.Side==crew.Side && e.Position==crew.Baseplate);
                for (int i=0;i<(Laid() ? after : 60)*Production.TicksPerSecond && (i<after*Production.TicksPerSecond || !Laid());i++) game.Tick();
                Require(Laid() ? null : name+": the mortar was never laid");
                yield return Ready(at);
                yield return Frames(60);
                var amid=alone ? Amid(squad) : at;
                yield return Roll(name,Number(wish[1]),() => amid,() =>
                {
                    // A second and a half into their first conversation the squad beside them fires at bare ground.
                    if (loud==null || heard==int.MaxValue || field.Voices.Nearby.Caption==null) return;
                    if (heard<0) heard=game.Ticks;
                    if (game.Ticks-heard<1.5f*Production.TicksPerSecond) return;
                    heard=int.MaxValue;
                    Require(game.SuppressAreaOrder(game.Groups[loud.Id],at+rig.Right*85,true));
                    Debug.Log($"VIEW {name}: the squad beside them is told to fire");
                });
                Debug.Log($"VIEW {name}: {squad.Stats.Name} {string.Join(" ",squad.People.Select(p => p.Stance))}, {crew.Stats.Name} {string.Join(" ",crew.People.Select(p => p.Stance))}");
            }

            // drag=8          a man is hit with an enemy in sight and a medic drags him behind a wall: three seconds from just before the hit, the rest
            //                 from the moment the medic is beside him. carry=8 leaves the enemy out: the medic brings him to an aid station, filmed
            //                 from his last steps. carry=8,far lets the medic come from the wrong side, carry=8,hit wounds him halfway through the lift
            IEnumerator Dragging(string[] wish)
            {
                bool danger=ask.ContainsKey("drag"), wrong=wish.Contains("far"), struck=wish.Contains("hit");
                var front=rig.Right;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,12) && game.Map.ClearPlot(q+front*42,4) && game.Map.ClearView(q,1.2f,q+front*42,1.2f) &&
                    (danger || game.Map.ClearPlot(q-front*26,8)));
                // Somewhere to bring him, or he would be treated where he lies.
                if (danger) game.Map.Fence(Works.Sandbags,at-front*9-rig.North*4,at-front*9+rig.North*4);
                else game.Complete(new Assignment { Type=Works.Clinic,Start=at-front*26,End=at-front*26 });
                var squad=Squad(Role.Line,at,front);
                // A medic carries him off to a care station, even under fire. Without one a man of his own squad drags him behind the bags.
                var medics=danger ? null : game.StageCheck(1,Role.Medic,at+front*(wrong ? 7 : -7));
                var foe=danger ? Squad(Role.Line,at+front*42,-front,-1) : null;
                // They see each other and nobody shoots. Whoever helps is as shaken as under fire, which decides that he drags him instead of carrying him.
                // He calms a little before he decides, so the scene keeps him well above that mark.
                float shock=Mathf.Min(1,2*Laws.Pressure);
                foreach (var team in new[]{squad,medics,foe}) team?.DirectFire(game.Ticks,hold:true);
                Pass(2);
                var hurt=squad.People.OrderBy(p => (p.Position-at).sqrMagnitude).First();
                yield return Ready(hurt.Position);
                int frame=0;
                if (danger) yield return Roll(name+"Hit",3,() => Drawn(hurt),() => { if (frame++==15) hurt.ResolveInjury(game.Map,true,1,game.Ticks,-front); });
                else hurt.ResolveInjury(game.Map,true,1,game.Ticks,-front);
                using var pace=new FilmPace();
                float near2=danger ? 2.5f : 9;
                for (int i=0;i<60*30 && !(hurt.Helper is { } aid && (aid.Position-hurt.Position).sqrMagnitude<near2);i++)
                {
                    if (danger && hurt.Helper is { } shaken) shaken.Strain=Mathf.Max(shaken.Strain,shock);
                    Aim(hurt.Position);
                    yield return null;
                }
                Require(hurt.Helper!=null ? null : name+": nobody came to help");
                bool dragged=false, lifted=false, told=false;
                float leap=0, reach=0;
                var lay=hurt.Position;
                Vector2? was=null, by=null;
                yield return Roll(danger ? name+"Drag" : name,Number(wish[0])-(danger ? 3 : 0),() => Drawn(hurt),() =>
                {
                    if (frame++%15==0) Debug.Log($"VIEW {name} trace {game.Ticks}: he is {hurt.Health} {hurt.Duty} at {hurt.Position}, aid {hurt.Aid:F2}, injuries {hurt.Injuries}, "+(hurt.Helper is { } h ? $"helper {h.MemberRole} {h.Duty} at {h.Position}, dragging {h.Dragging}, carries {h.Passenger!=null}, holding {h.HoldingStation}, under fire {h.UnderFire(game.Ticks)}, strain {h.Strain:F2}, order {h.LastOrder}, goes to {h.ReturnTo}" : "nobody helps"));
                    // How far the two are drawn from where they were a thirtieth of a second ago.
                    if (was is { } last) leap=Mathf.Max(leap,Vector2.Distance(last,Drawn(hurt)));
                    was=Drawn(hurt);
                    if (hurt.Helper is not { } helper) { by=null; return; }
                    if (danger && !lifted) helper.Strain=Mathf.Max(helper.Strain,shock);
                    if (by is { } stood) reach=Mathf.Max(reach,Vector2.Distance(stood,Drawn(helper)));
                    by=Drawn(helper);
                    dragged|=helper.Dragging && helper.Passenger==hurt;
                    lifted|=helper.Passenger==hurt;
                    if (!struck || told || helper.Passenger!=hurt || helper.Pickup(game.Ticks,1) is < .5f or >= 1) return;
                    told=true;
                    helper.ResolveInjury(game.Map,true,1,game.Ticks,front);
                });
                Require((danger ? dragged : lifted) ? null : name+(danger ? ": nobody dragged him" : ": nobody lifted him"));
                Debug.Log($"VIEW {name}: {(dragged ? "dragged" : lifted ? "carried" : "not moved")}, moved {Vector2.Distance(lay,hurt.Position):F1} m, {hurt.Health}, helper {hurt.Helper?.MemberRole} {hurt.Helper?.Duty}, "+
                    $"longest step between two pictures: the wounded man {leap:F2} m, his helper {reach:F2} m{(told ? ", the medic hit during the lift" : "")}");
            }

            // signal=halt or signal=contact   follow the leader stopping after an 18 m march, or indicating the first contact before opening fire.
            IEnumerator Signalling(string[] signal)
            {
                Require(signal[0] is "halt" or "contact" ? null : "Expected signal=halt or signal=contact");
                bool halt=signal[0]=="halt";
                var team=game.StageCheck(1,Role.Line,at);
                var man=team.Leader;
                var front=halt ? rig.Right : Vector2.right;
                team.ReplayFace(front);
                game.Tick();
                var group=game.Groups[team.Id];
                if (halt) Require(game.Move(group,at+front*18) ? null : name+" refused the march");
                else
                {
                    game.Stop(group);
                    team.DirectFire(game.Ticks,hold:true);
                    Require(game.SetPosture(group,Stance.Crouch) ? null : name+" refused to kneel");
                }
                yield return Ready(at);
                int ready=game.Ticks+(halt ? 180 : 99);
                while (game.Ticks<ready)
                {
                    Aim(Drawn(man));
                    yield return null;
                }
                if (!halt) game.StageCheck(-1,Role.Line,team.Position+front*60).DirectFire(game.Ticks,hold:true);
                int began=game.Ticks,first=-1,last=-1,shot=-1;
                yield return Roll(name,halt ? 4 : 7,() => Drawn(man),() =>
                {
                    if (!halt && team.HoldFire && first>=0 && game.Ticks-first>=12) team.DirectFire(game.Ticks);
                    if (shot<0 && man.FireUntil>game.Ticks) shot=game.Ticks;
                    if (field.View.WatchPose(man)!="Signal") return;
                    Require(!man.Walking && !man.Pinned && man.FireUntil<=game.Ticks ? null : name+" signalled while occupied");
                    if (first<0)
                    {
                        if (halt) Require(team.People.Any(p => p.Walking) ? null : name+" nobody still arriving");
                        else Require(group.Contact && man.Stance==Stance.Crouch ? null : name+" pointed without a kneeling contact");
                        first=game.Ticks;
                    }
                    last=game.Ticks;
                });
                Require(first>=0 && (halt || shot>last) ? null : name+" missed the signal or the return to fire");
                at=man.Position;
                Debug.Log($"VIEW {name}: begins at {began}, signal {first} to {last}, first shot {shot}");
            }

            // reaim=Crouch,6  one man fires in that posture at an enemy to his right. A third into the film that enemy stands eighty degrees round
            //                 from there, towards the camera, and he takes aim at him again
            IEnumerator Reaiming(string[] wish)
            {
                var stance=Enum.Parse<Stance>(wish[0]);
                Vector2 front=rig.Right,other=(rig.Right*.17f-rig.North).normalized;
                float eye=EyeHeight(stance),length=Number(wish[1]);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && new[]{front,other}.All(w => game.Map.ClearPlot(q+w*40,5) && game.Map.ClearView(q,eye,q+w*40,1.2f)));
                var team=Squad(Role.Line,at-front*7+rig.North*4,front);
                var man=team.People[0];
                man.ReplayAt(at,front);
                var foe=Target(at+front*40,-front);
                game.Tick();
                Require(game.SetPosture(game.Groups[team.Id],stance) ? null : name+" refused the posture");
                yield return Ready(at,Mathf.Max(span,10));
                int drawn=0,turned=-1;
                yield return UntilFiring(man,stance,() => Aim(Drawn(man)));
                var bearings=new List<string>();
                yield return Roll(name,length,() => Drawn(man),() =>
                {
                    if (drawn==Mathf.RoundToInt(length*10))
                    {
                        for (int k=0;k<foe.People.Length;k++) foe.People[k].ReplayAt(at+other*40+front*(k*1.5f-3.5f),-other);
                        turned=game.Ticks;
                    }
                    if (drawn++%10==0) bearings.Add($"{Vector2.SignedAngle(front,man.Facing):F0}");
                });
                at=man.Position;
                Debug.Log($"VIEW {name}: {game.Company.Faction} {man.Stance}, the enemy moved round at picture {Mathf.RoundToInt(length*10)}, his bearing off the first target every ten pictures: {string.Join(" ",bearings)}");
            }

            // pose=Prone      one man fires in that posture at an enemy 45 m to his right: a picture as the shot goes, one with the rifle still up.
            //                 pose=Prone,Sniper takes that squad's man, pose=Prone,Guard,3 the fourth of it
            IEnumerator Posing(string[] wish)
            {
                var stance=Enum.Parse<Stance>(wish[0]);
                var front=rig.Right;
                float eye=EyeHeight(stance);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q+front*45,5) && game.Map.ClearView(q,eye,q+front*45,1.2f));
                var team=Squad(wish.Length>1 ? Enum.Parse<Role>(wish[1]) : Role.Line,at-front*7,front);
                var man=team.People[wish.Length>2 ? int.Parse(wish[2]) : 0];
                man.ReplayAt(at,front);
                var foe=Target(at+front*45,-front);
                game.Tick();
                Require(game.SetPosture(game.Groups[team.Id],stance) ? null : name+" refused the posture");
                yield return Ready(at,Mathf.Max(span,10));
                using var pace=new FilmPace();
                // The middle of the picture is the middle of the man.
                void Close() => Aim(Drawn(man),game.Map.Elevation(man.Position)+eye*.6f);
                void Sight()
                {
                    Close();
                    if (team.Role!=Role.Specialist) return;
                    var pupil=field.View.EyeAtSight(man)*1000;
                    float off=Mathf.Sqrt(pupil.x*pupil.x+pupil.y*pupil.y);
                    Debug.Log($"VIEW {name} slot {man.Slot} tick {game.Ticks}, eye off {off:F1} mm, relief {pupil.z:F1} mm, grip gap {field.View.SupportHandGap(man)*1000:F1} mm");
                }
                if (ride) SelectRider(team,man.Slot);
                yield return UntilFiring(man,stance,Close);
                yield return Shoot(name+"Fires",Sight);
                for (int i=0;i<9;i++) { Close(); yield return null; }
                yield return Shoot(name+"Aims",Sight);
                at=man.Position;
                Debug.Log($"VIEW {name}: {game.Company.Faction} {man.Stance}");
            }

            // toss=17,5       two squads 17 m apart: five seconds from the moment the first man reaches for a grenade
            IEnumerator Tossing(string[] wish)
            {
                var front=rig.Right;
                float apart=Number(wish[0]);
                at=Clear(game.Map,at,q => Enumerable.Range(0,3).All(i => game.Map.ClearPlot(q+front*(apart*i*.5f),6)) && game.Map.ClearView(q,1.2f,q+front*apart,1.2f));
                var squad=Squad(Role.Line,at,front);
                var foe=Target(at+front*apart,-front);
                game.Tick();
                Vector2 Between() => at+front*(apart*.5f);
                yield return Ready(Between());
                using var pace=new FilmPace();
                Person thrower=null;
                for (int i=0;i<60*30 && thrower==null;i++)
                {
                    Aim(Between());
                    yield return null;
                    thrower=squad.People.FirstOrDefault(p => p.ThrowUntil>game.Ticks);
                }
                Require(thrower!=null ? null : name+": nobody threw a grenade");
                int began=game.Ticks;
                yield return Roll(name,Number(wish[1]),Between);
                Debug.Log($"VIEW {name}: the throw began at tick {began}, {(thrower.Position-foe.Position).magnitude:F1} m from the enemy at {at}");
            }

            // pivots          two prone riflemen turn 90 and 150 degrees towards the same contact
            IEnumerator Pivoting(string[] _)
            {
                var front=rig.Right;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q-front*20,4) &&
                    game.Map.ClearPlot(q+front*60,5) && game.Map.ClearView(q,.3f,q+front*60,1.2f));
                var team=game.StageCheck(1,Role.Line,at-front*20);
                var pair=new[]{team.People[0],team.People[1]};
                var watch=new[]{Person.Rotate(front,90),Person.Rotate(front,150)};
                for (int i=0;i<2;i++) pair[i].ReplayAt(at+(front*3+rig.North*2)*(2*i-1),watch[i]);
                game.Tick();
                Require(game.SetPosture(game.Groups[team.Id],Stance.Prone) ? null : name+" refused to lie down");
                void Watch() { for (int i=0;i<2;i++) pair[i].FaceWatch(watch[i]); }
                for (int i=0;i<3*Production.TicksPerSecond;i++) { Watch(); game.Tick(); }
                yield return Ready(at);
                yield return FindFeet(() => at,Watch);
                int call=game.Ticks+Production.TicksPerSecond;
                var ends=new int[2];
                var fired=new bool[2];
                Section foe=null;
                yield return Roll(name,7,() => at,() =>
                {
                    if (game.Ticks<call) { Watch(); return; }
                    if (foe==null)
                    {
                        foe=game.StageCheck(-1,Role.Line,at+front*60);
                        foe.DirectFire(game.Ticks,hold:true);
                        foreach (var p in pair) p.FaceWatch(front);
                    }
                    for (int i=0;i<2;i++)
                    {
                        var p=pair[i];
                        var pivot=p.Change.Pivot;
                        if (ends[i]==0 && pivot.Total>0)
                        {
                            float angle=Vector2.Angle(p.Facing,front);
                            Require(Mathf.Abs(angle-(90+60*i))<2 && (pivot.Rise>0)==(i==1) ? null : name+" wrong turn for "+i);
                            ends[i]=p.Change.End;
                            Debug.Log($"VIEW {name}: slot {p.Slot}, {angle:F1} degrees, rise {pivot.Rise}, turn {pivot.Turn}, drop {pivot.Drop}, due {ends[i]}");
                        }
                        if (fired[i] || p.FireUntil<=game.Ticks) continue;
                        var (body,bore)=field.View.ReplayAim(p);
                        Require(ends[i]>0 && game.Ticks>=ends[i] && Vector2.Angle(body,front)<15 &&
                            Vector2.Angle(bore,front)<15 ? null : name+" fired before finishing turn "+i);
                        fired[i]=true;
                    }
                });
                Require(fired[0] && fired[1] ? null : name+" missed a first shot");
            }

            // gun=Guard,5     a gun team lies down on order, fires for five seconds at an enemy who shows himself 60 m ahead and gets up again
            // gun=Guard,5,back   one gun watches the rear until called round to the front while prone
            IEnumerator GunTeam(string[] wish)
            {
                bool back=wish.Length==3 && wish[2]=="back";
                Require(wish.Length==2 || back ? null : name+" expects gun=role,seconds[,back]");
                const int beat=Production.TicksPerSecond;
                var front=rig.Right;
                float length=Number(wish[1]);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q+front*60,5) && game.Map.ClearView(q,.3f,q+front*60,1.2f));
                // It takes its place there on an order that names the front, as in play: staged where it lies, the men stand in a heap.
                var team=game.StageCheck(1,Enum.Parse<Role>(wish[0]),Plot(at-front*12,6));
                var group=game.Groups[team.Id];
                game.Tick();
                Require(game.Move(group,at,false,front) ? null : name+" refused the order");
                for (int i=0;i<3*beat || i<60*beat && team.People.Any(p => p.Walking);i++) game.Tick();
                var rear=back ? team.People.LastOrDefault(p => p.HeavyGun()) : null;
                Require(!back || rear!=null ? null : name+" has no rear gun");
                // The squad's arrival bearing normally renews everyone's watch every 16 ticks.
                for (int i=0;i<3*beat;i++) { rear?.FaceWatch(-front); game.Tick(); }
                yield return Ready(at);
                Section foe=null;
                int phase=0,since=game.Ticks,guns=0,rifles=0;
                float checkedTo=game.Ticks,aligned=-1;
                int rounds=0,crossings=0,firstRear=-1;
                bool early=false;
                void CheckFire()
                {
                    float now=field.View.ReplayTime();
                    var (body,bore)=field.View.ReplayAim(rear);
                    float hips=Vector2.Angle(body,front),gun=Vector2.Angle(bore,front);
                    if (hips>15 || gun>15 || body.sqrMagnitude<.0625f) aligned=-1;
                    else if (aligned<0) aligned=now;
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Side!=team.Side || shot.Shooter!=team.Id || shot.Slot<0 ||
                            shot.LaunchTime<=checkedTo || shot.LaunchTime>now) continue;
                        rounds++;
                        if (shot.Slot==rear.Slot && firstRear<0)
                        {
                            firstRear=shot.Tick;
                            early=aligned<0 || aligned>=shot.LaunchTime;
                            Debug.Log($"VIEW {name}: rear gun fires at {shot.LaunchTime:F2}, aligned since {aligned:F2}, body {hips:F1}°, bore {gun:F1}° from the front");
                        }
                        var from=field.View.LaunchPoint(shot);
                        foreach (var mate in team.People)
                            if (mate.Slot!=shot.Slot && CrossesMan(field.View.WatchBody(mate),from,shot.Impact))
                            {
                                crossings++;
                                Debug.Log($"VIEW {name}: slot {shot.Slot} fires through {mate.Slot} at {shot.LaunchTime:F2}");
                            }
                    }
                    checkedTo=now;
                }
                var told=new List<string>();
                void Next(string what)
                {
                    told.Add($"{(game.Ticks-since)/(float)beat:F1} s {what}");
                    since=game.Ticks;
                    phase++;
                }
                bool All(Stance stance) => team.People.All(p => p.Stance==stance && !p.Walking);
                void Lead()
                {
                    int waited=game.Ticks-since;
                    if (back && phase is 3 or 4) CheckFire();
                    if (phase<=2) rear?.FaceWatch(-front);
                    if (phase==4) foreach (var p in team.People) if (p.FireUntil>game.Ticks) { if (p.HeavyGun()) guns++; else rifles++; }
                    if (phase==0 && waited>=beat) { Require(game.SetPosture(group,Stance.Prone) ? null : name+" refused to lie down"); Next("standing"); }
                    else if (phase==1 && All(Stance.Prone)) Next("to lie down");
                    else if (phase==2 && waited>=2*beat)
                    {
                        if (rear!=null)
                        {
                            Require(Vector2.Dot(rear.Facing,front)<-.95f ? null : name+" never watched the rear");
                            rear.FaceWatch(front);
                            Debug.Log($"VIEW {name}: gun {rear.Slot} turns to the front at tick {game.Ticks}");
                        }
                        foe=Target(at+front*60,-front);
                        Next("lying");
                    }
                    else if (phase==3 && team.People.Any(p => p.FireUntil>game.Ticks)) Next("to the first shot");
                    else if (phase==4 && waited>=length*beat)
                    {
                        Require(rear==null || Vector2.Dot(rear.Facing,front)>.95f ? null : name+" rear gun failed to turn");
                        var away=Plot(at-front*260,6);
                        foreach (var p in foe.People) p.ReplayAt(away,front);
                        Require(game.SetPosture(group,Stance.Stand) ? null : name+" refused to get up");
                        Next("firing");
                    }
                    else if (phase==5 && All(Stance.Stand)) Next("to get up");
                }
                yield return Roll(name,60,() => at,Lead,done:() => phase==6 && game.Ticks>=since+beat);
                Debug.Log($"VIEW {name}: {game.Company.Faction} {team.Stats.Name} at {at}: {string.Join(", ",told)}. "+
                    $"While it fired, its machine guns fired for {guns/(float)beat:F1} s together, its rifles for {rifles/(float)beat:F1} s");
                Require(phase==6 ? null : name+": it stopped at step "+phase);
                if (back)
                {
                    Debug.Log($"VIEW {name}: {rounds} launches, {crossings} crossings, rear first tick {firstRear}");
                    Require(firstRear>=0 && !early && crossings==0 ? null : name+" rear turn or firing lane failed");
                }
            }

            // bearers=25      an enemy mortar crew marches with tube and plate on its backs where nobody sees it. Then a squad of ours stands that far
            //                 from it in the open: the six seconds from then on, in which it has to come up out of nothing with both parts, every
            //                 frame with a newly built interface
            IEnumerator Bearers(string[] packed)
            {
                const int beat=Production.TicksPerSecond;
                float apart=Number(packed[0]);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,9) && game.Map.ClearPlot(q-rig.Right*apart,5) && game.Map.ClearView(q-rig.Right*apart,1.5f,q,1.2f));
                var theirs=game.StageCheck(-1,Role.Mortar,at+rig.North*6);
                game.Tick();
                Require(!field.View.RevealEnemies ? null : name+": every enemy is shown from the start");
                Require(game.Move(game.Desk(-1).Units[theirs.Id],at-rig.North*8) ? null : name+": the crew refused to march");
                Pass(30,() => theirs.People.Any(p => p.Walking));
                for (int i=0;i<beat;i++) game.Tick();
                int laden=theirs.People.Count(p => p.Mobile && p.Walking && p.Kit.CrewPackGroup is 0 or 1 && p.Kit.Load!=FieldLoad.NoPack);
                Require(laden>0 ? null : name+": nobody of the crew walks with tube or plate");
                at=theirs.Position;
                yield return Settle(at,span);
                float Alpha(Person p) => field.View.DisplayedAlpha(p.Key,out _);
                Require(theirs.People.All(p => Alpha(p)==0) ? null : name+": the crew was in sight before anybody looked");
                yield return Shoot(name+"Unseen",() => Aim(at));
                var ours=Squad(Role.Line,at-rig.Right*apart,rig.Right);
                int pictures=0, drawn=0, frames=0, first=-1, full=-1;
                string loads="";
                double built=hud.BuildMs;
                using var pace=new FilmPace();
                field.Act(Action.Pause);
                for (int i=0;i<6*30;i++)
                {
                    Aim(theirs.Position);
                    yield return null;
                    ++frames;
                    if (hud.BuildMs!=built) ++drawn;
                    built=hud.BuildMs;
                    if (first<0 && theirs.People.Any(p => Alpha(p)>0)) first=i;
                    if (full<0 && theirs.People.All(p => Alpha(p)>.99f))
                    {
                        full=i;
                        // What hangs on the chests of everybody drawn: the crew's tube and plate have to be among it.
                        loads=string.Join(", ",FindObjectsByType<Transform>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
                            .Where(t => t.parent && t.parent.name=="Chest" && t.GetComponentInChildren<MeshRenderer>()).GroupBy(t => t.name).Select(g => $"{g.Count()} {g.Key}"));
                    }
                    if (i%2==0) yield return Shoot($"{name}{pictures++:000}",() => Aim(theirs.Position));
                }
                field.Act(Action.Pause);
                at=theirs.Position;
                Debug.Log($"VIEW {name}: an enemy mortar crew of {theirs.People.Length}, {laden} of them with tube or plate, seen from {apart} m by a squad of ours. First in the picture in frame {first}, "+
                    $"all of them there in frame {full} with {(loads.Length>0 ? loads : "nothing")} on their chests. The interface was built anew in {drawn} of {frames} frames; {pictures} pictures");
                Require(first>=0 ? null : name+": the crew never came into sight");
                Require(full>=0 ? null : name+": the crew never came up to its full strength");
                Require(drawn>=frames*.98f ? null : name+": the picture stood still when the crew came into sight");
            }
        }
    }
}
#endif
