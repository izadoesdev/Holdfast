using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal static void StripWreck(VehicleRig rig,int stage)
        {
            rig.Stripped=stage;
            if (stage>=3) rig.Wreck.localPosition=Vector3.down*rig.BareDrop;
            else if (!rig.Burns) rig.Wreck.localPosition=default;
            // The first child is the chassis. The crew unloads the bed before taking its gate.
            for (int i=1;i<rig.Wreck.childCount;i++)
            {
                var part=rig.Wreck.GetChild(i);
                if (part==rig.LooseGun || part.GetComponent<MeshRenderer>())
                    part.gameObject.SetActive(stage<(part==rig.WreckCargo ? 1 : part==rig.RunningGear ? 3 : 2));
            }
            foreach (var lid in rig.Lids) lid.Strip(stage>=(rig.WreckCargo ? 2 : 1));
        }

        // A remembered wreck or fading worker must never reveal work behind fog.
        Figure SalvageFigure(Person p)
        {
            if (p.Team.Side==game.Viewer) return groups[p.Team.Id][p.Slot];
            if (!sightings.TryGetValue(p.Key,out var f)) return null;
            // Wrecks leave the live contact list. Only use a remembered hull while its ground is in sight.
            return observed.ContainsKey(p.Key) || p.Health==Condition.Dead && f.Vehicle!=null &&
                f.Point==p.Position && game.Observed(game.Viewer,p.Position) ? f : null;
        }

        static Vector3 SalvageFace(Figure worker,VehicleRig wreck,out Vector3 outward)
        {
            var body=wreck.Body;
            var from=worker.DisplayPoint+Vector3.up*.85f;
            var face=body.TransformPoint(HullFace(wreck.Hull,body.InverseTransformPoint(from),out outward));
            outward=body.TransformDirection(outward);
            PlateContact(wreck,from,ref face,ref outward,stopAtHull:true);
            return face+outward*.04f;
        }

        struct SalvageWork
        {
            public Skirmish.SalvageJob Job;
            public Vector3 Grip;
            public Vector2 Walk;
            public bool Strip,Collect;

            public readonly void Pose(ref Performer.Cue cue)
            {
                if (Grip==default)
                {
                    var away=cue.Point-Job.Wreck.Position;
                    cue.Ordered=true;
                    cue.Facing=Turn.Bearing(away);
                    cue.Aim=away.normalized.World(0);
                    return;
                }
                cue.Take="Work";
                cue.Labour=Strip ? Labour.Repair : Labour.Clear;
                cue.Job=Strip ? Performer.Job.Strip : Performer.Job.Sort;
                cue.Progress=(float)Job.Wreck.Salvaged;
                cue.Grip=Grip;
                cue.Collect=Collect;
            }
        }

        // The rule measures reach to the footprint. The wrench needs the actual plate.
        internal static Vector3 WorkFace(Bounds hull,Vector3 from,Vector3[] axles,bool strip,out Vector3 normal,Vector3? other=null)
        {
            var d=from-hull.center;
            bool side=Mathf.Abs(d.x)-hull.extents.x>Mathf.Abs(d.z)-hull.extents.z;
            normal=side ? Vector3.right*Mathf.Sign(d.x) : Vector3.forward*Mathf.Sign(d.z);
            int along=side ? 2 : 0;
            var face=hull.center+Vector3.Scale(normal,hull.extents);
            float span=Mathf.Max(0,hull.extents[along]-Skirmish.BodyGap*.5f);
            float at=Mathf.Clamp(d[along],-span,span);
            if (side && strip && axles.Length>0)
            {
                float nearest=float.PositiveInfinity;
                foreach (var axle in axles)
                {
                    float gap=Mathf.Abs(axle.z-from.z);
                    if (gap>=nearest) continue;
                    nearest=gap;
                    at=Mathf.Clamp(axle.z-hull.center.z,-span,span);
                }
            }
            if (other is { } worker)
            {
                float centre=worker[along]-hull.center[along];
                float gap=Mathf.Min(2*Skirmish.BodyGap,span+Mathf.Abs(centre));
                if (Mathf.Abs(at-centre)<gap) at=centre-Mathf.Sign(centre)*gap;
            }
            face[along]+=at;
            face.y=Mathf.Clamp(from.y,hull.min.y,hull.max.y);
            return face;
        }

        internal static Vector3 WorkGrip(VehicleRig rig,Vector3 face,ref Vector3 normal,bool strip)
        {
            // An armoured cab can overhang its tyres. Keep the tool on the wheel until it comes off.
            bool tyre=strip && normal.x!=0 && rig.RunningGear && rig.Stripped<3;
            if (tyre)
            {
                var wheels=rig.RunningGear.GetComponent<MeshFilter>().sharedMesh.bounds;
                face.x=normal.x<0 ? wheels.min.x : wheels.max.x;
            }
            normal=rig.Body.TransformDirection(normal);
            var grip=rig.Body.TransformPoint(face);
            if (!tyre) PlateContact(rig,grip+normal*Performer.Stretch,ref grip,ref normal,stopAtHull:true);
            return grip+normal*.04f;
        }

        SalvageWork ApproachWreck(Figure f,in Motion pose,bool fallen,float dt)
        {
            if (fallen || pose.Aboard || pose.Indoors || pose.Roping || pose.ClimbTicks>0)
            {
                f.WorkOffset=default;
                return default;
            }
            var work=default(SalvageWork);
            var offset=Vector2.zero;
            if (!pose.Aiming && !pose.Firing && !pose.Throwing && !pose.Diving && !pose.Ducked &&
                pose.Pose is Duty.Working or Duty.Waiting) work=AtWreck(f,pose,out offset);
            if (dt>0 && f.WorkOffset!=offset)
            {
                var next=Vector2.MoveTowards(f.WorkOffset,offset,dt*Profile.AisleSpeed);
                work.Walk=(next-f.WorkOffset)/dt;
                f.WorkOffset=next;
            }
            return work;
        }

        SalvageWork AtWreck(Figure f,in Motion pose,out Vector2 offset)
        {
            offset=default;
            var work=default(SalvageWork);
            foreach (var job in game.Salvage.Jobs)
            {
                if (job.Paid || job.Hand.Duty!=Duty.Working || !job.Hand.Team.Stats.Human) continue;
                bool own=job.Unit.Side==game.Viewer;
                var worker=SalvageFigure(job.Hand);
                bool strip=worker==f;
                // On the far side only the observed worker can give away his job.
                if (worker==null || !strip && (!own || f.ContactSide!=0 || pose.Alert || pose.HoldStance ||
                    game.People[game.RosterSlot(f.Person.Key)].Team!=job.Hand.Team)) continue;
                var wreck=job.Wreck;
                if (SalvageFigure(wreck) is not { Placed:true, Vehicle: { } rig }) continue;
                Person mate=null;
                if (own)
                {
                    var size=Routes.WreckSize(wreck.Team);
                    float nearest=float.PositiveInfinity;
                    foreach (var p in job.Hand.Team.People)
                    {
                        if (p.Duty!=Duty.Waiting || !p.FreeToWatch(game.Ticks) || p.Walking) continue;
                        var edge=Skirmish.NearEdge(size,wreck.Position,wreck.Facing,p.Position);
                        float gap=(p.Position-edge).sqrMagnitude;
                        if (gap<nearest && game.Map.Routes.OpenSegment(p.Position,edge,Travel.Foot)) (mate,nearest)=(p,gap);
                    }
                }
                work.Job=job;
                if (!strip && mate?.Key!=f.Person.Key) break;
                var root=rig.Body;
                var from=root.InverseTransformPoint(pose.Position.World(root.position.y+.85f));
                var face=WorkFace(rig.Hull,from,rig.Axles,strip,out var normal);
                if (!strip)
                {
                    var other=WorkFace(rig.Hull,root.InverseTransformPoint(job.Hand.Position.World(root.position.y)),rig.Axles,true,out var side);
                    if (normal==side) face=WorkFace(rig.Hull,from,rig.Axles,false,out normal,other);
                }
                work.Grip=WorkGrip(rig,face,ref normal,strip);
                offset=work.Grip.Ground()+normal.Ground().normalized*Performer.PlateReach(f.Stature)-pose.Position;
                if (offset!=f.WorkOffset && !game.Map.Routes.OpenSegment(pose.Position,pose.Position+offset,Travel.Foot))
                {
                    offset=default;
                    work.Grip=default;
                }
                work.Strip=strip;
                work.Collect=!strip || mate==null;
                break;
            }
            return work;
        }

        Vector3? SalvagePoint(Figure excavator)
        {
            if (game.Salvage.Jobs.Count==0) return null;
            foreach (var job in game.Salvage.Jobs)
                if (!job.Paid && SalvageFigure(job.Hand)==excavator &&
                    SalvageFigure(job.Wreck) is { Placed:true, Vehicle: { } rig })
                    return SalvageFace(excavator,rig,out _);
            return null;
        }

        int lastSalvageTick=-1;
        internal void DrawSalvage()
        {
            if (AirFeed || game.Salvage.Jobs.Count==0) return;
            bool tick=lastSalvageTick!=game.Ticks;
            lastSalvageTick=game.Ticks;
            foreach (var job in game.Salvage.Jobs)
            {
                if (job.Paid || job.Hand.Duty!=Duty.Working || SalvageFigure(job.Hand) is not { Shown:true } worker ||
                    SalvageFigure(job.Wreck) is not { Shown:true, Vehicle: { } rig }) continue;
                // A hand can strike between two simulation ticks. The bucket only moves on a tick.
                if (worker.Vehicle==null ? !worker.Advanced || !worker.Action.Handle || HeldContact(worker) : !tick) continue;
                var at=SalvageFace(worker,rig,out var normal);
                if (worker.Vehicle is VehicleRig arm && (arm.BucketEdge-at).sqrMagnitude>.55f*.55f) continue;
                effects.SalvageSparks(at,normal,game.Ticks);
                // His wrench has already sounded where it turned.
                if (worker.Act?.Tool==Performer.Kit.Wrench) continue;
                var (tone,force)=Fitting(worker);
                if (tone!=FoleyTone.Cloth) Foley?.Offer(tone,at,force,worker.Phase);
            }
        }

        // What has just come off is set down. A wreck first seen half stripped was stripped unheard.
        void PartsOff(Figure wreck,VehicleRig rig,int stage)
        {
            if (stage!=rig.Stripped+1) return;
            foreach (var job in game.Salvage.Jobs)
                if (SalvageFigure(job.Wreck)==wreck && SalvageFigure(job.Hand) is { Shown:true } worker)
                    Foley?.Offer(FoleyTone.Sheet,Vector3.Lerp(worker.DisplayPoint,wreck.DisplayPoint,.3f),1,wreck.Phase+.21f*stage);
        }
    }

    public sealed partial class FieldEffects
    {
        internal void SalvageSparks(Vector3 at,Vector3 normal,int tick)
        {
            if (smokeView.Height>36 || !smokeView.Contains(at,1)) return;
            float floor=map.Elevation(at.Ground());
            var side=Vector3.Cross(normal,Vector3.up);
            for (int i=0;i<4;i++)
            {
                var launch=normal*(.45f+Noise())+side*(Noise()-.5f)*3+Vector3.up*(Noise()-.36f);
                Ember(at,launch*(1.4f+Noise()*2),tick,.19f+Noise()*.26f,floor,.035f,i==0 ? Spark : Fragment);
            }
            if (tick%4==0) Cloud(at,Vector3.up*.8f+normal*.5f,tick,.76f,.09f,.34f,1.2f,new Color(.33f,.31f,.28f,.34f));
        }
    }

    public sealed partial class FieldHud
    {
        internal void HudSalvage()
        {
            if (ExpandedMap || play.Minimal || play.InAir) return;
            foreach (var job in Game.Salvage.Jobs)
            {
                if (job.Unit.Side!=Game.Viewer || job.Paid && Game.Ticks-job.Finished>=2*Production.TicksPerSecond) continue;
                var at=job.Wreck.Position;
                if (!Project(at.World(Game.Map.Natural(at)+2.6f),out var p)) continue;
                string amount=Phrase("+{0}",job.Earned);
                if (!job.Paid)
                {
                    float done=Mathf.Clamp01((float)job.Wreck.Salvaged), left=Game.Salvage.Seconds(job.Hand.Team,job.Wreck)*(1-done);
                    if (WorkRing(p,"salvage",done,job.Unit))
                        hint=Join("Salvaging the wreck · ",amount," · ",float.IsInfinity(left) ? "Paused" : TimeLabel.Seconds(Mathf.CeilToInt(left)));
                    continue;
                }
                float width=Length(amount,Letters.Body)+32;
                var r=new Rect(p.x-width*.5f,p.y-22,width,22);
                if (!FieldArea.Contains(r.min) || !FieldArea.Contains(r.max) || !Clear(r)) continue;
                reserved.Add(r);
                Plate(r,smoke,rim);
                Sign("box",new Vector2(r.x+12,r.center.y),Signs.Small,friendlyMark);
                Text(amount,r.x+24,r.center.y,Letters.Body,friendlyMark);
                if (r.Contains(mouse)) hint="Supplies recovered";
            }
        }
    }
}
