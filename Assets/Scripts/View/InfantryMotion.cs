using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Read the same event edge as Spawn and Wreck so regaining sight never repeats an impact.
        internal void StartleInfantry(FieldView view,Skirmish game,float fraction)
        {
            if (!started || game.Ticks<firedThrough) return;
            float tick=game.Ticks+fraction;
            if (game.Ticks>firedThrough)
            {
                var events=new FrameEvents(firedThrough,lastTick,game.Ticks,tick);
                var shots=view.ShotPoses;
                for (int i=0;i<shots.Count;i++)
                {
                    var shot=shots[i];
                    if (!shot.DepartureOnly && HeavyRound(shot) && events.Impact(shot))
                        view.Startle(shot.Impact,ShellSize(shot),(tick-shot.LandingTick)*Skirmish.Step);
                }
                var grenades=view.GrenadePoses;
                for (int i=0;i<grenades.Count;i++)
                {
                    var grenade=grenades[i];
                    if (events.Published(grenade.Explosion))
                        view.Startle(grenade.Landing,GroundBurst(grenade).Scale,(tick-grenade.Explosion)*Skirmish.Step);
                }
                var shells=view.RevealEnemies ? game.AllShells : game.Shells;
                for (int i=0;i<shells.Count;i++)
                {
                    var shell=shells[i];
                    if (!shell.Smoke && events.Burst(shell,view.RevealEnemies))
                        view.Startle(shell.Landing,shell.Charge.Scale,(tick-shell.Explosion)*Skirmish.Step);
                }
            }
            foreach (var v in fleet)
            {
                if (!v.Lost || !v.Burns || v.Rig.DiscoveredWreck) continue;
                // Once as it is hit, and again when its turret goes.
                float fuse=Fuse(v.Rig,v.Seed), scale=Breakup(v.Role);
                if (v.PreviousAge<0) view.Startle(v.Rig.Breach.position,scale,v.Age);
                else if (v.PreviousAge<fuse && v.Age>=fuse) view.Startle(Opening(v.Rig),.9f*scale,v.Age-fuse);
            }
        }
    }

    public sealed partial class FieldView
    {
        // The helmet and the back of the pack can clear the same lintel at different times.
        internal readonly struct Lintel
        {
            readonly Vector3 edge;
            public readonly Vector3 Up;
            readonly Vector3 outward;

            public Lintel(Vector3 edge,Vector3 up,Vector3 outward) => (this.edge,Up,this.outward)=(edge,up,outward);

            public float Excess(Vector3 point,float radius)
            {
                var delta=point-edge;
                float over=Vector3.Dot(delta,Up)+radius;
                float clear=Vector3.Dot(delta,outward)-radius;
                // Ease upright only after the whole contact clears the edge.
                return Mathf.Max(0,over-Mathf.Max(0,clear));
            }

            public Quaternion Bend(Vector3 pivot,Vector3 crown,float radius)
            {
                float excess=Excess(crown,radius);
                if (excess<=0) return Turn.None;
                var neck=crown-pivot;
                float high=Vector3.Dot(neck,Up),ahead=Vector3.Dot(neck,outward);
                if (high<=0) return Turn.None;
                float length=Mathf.Sqrt(high*high+ahead*ahead);
                float angle=Mathf.Acos(Mathf.Clamp01((high-excess)/length))-Mathf.Atan2(ahead,high);
                return Turn.About(Vector3.Cross(Up,outward),angle);
            }
        }

        internal readonly struct ExitStep
        {
            public readonly Vector3 Place,Anchor,Up,Inward;
            public readonly Vector2 Forward,Velocity;
            public readonly float Sit,Air,Bend,Gather,Footwell;
            public readonly Lintel Roof;
            // Progress through the chosen climb or jump and the height of the sill.
            public readonly string Take;
            public readonly float Climb,Rise;
            public bool Active => Up!=default;
            public bool OnDeck => Active && !Landed;
            readonly bool Landed;

            public ExitStep(Vector3 place,Vector3 anchor,Vector3 up,Vector2 forward,Vector2 velocity,
                float sit,float air,float bend,bool landed,float gather=0,float footwell=.5f,Vector3 inward=default,
                string take=null,float climb=0,Lintel roof=default)
            {
                Roof=roof;
                Place=place; Anchor=anchor; Up=up; Inward=inward; Forward=forward; Velocity=velocity;
                Sit=sit; Air=air; Bend=bend; Landed=landed; Gather=gather; Footwell=footwell;
                (Take,Climb,Rise)=(take,climb,0);
            }

            public ExitStep(Vector3 place,Vector3 up,Vector2 forward,string take,float climb,float rise,Vector2 velocity=default) :
                this(place,place,up,forward,velocity,0,0,0,false) => (Take,Climb,Rise)=(take,climb,rise);
        }

        // Where a boot leaves the hull or comes on to it: the lip of a deployed gate or ramp, or the sill of the door on that side.
        static bool Threshold(VehicleRig rig,Vector3 outside,out Vector3 edge,out float opening)
        {
            edge=default;
            opening=float.PositiveInfinity;
            if (rig.Gate)
            {
                edge=rig.Gate.position;
                // The deployed bed panel and Bradley ramp carry weight to the outer lip.
                if (!rig.LeftDoor && rig.Gate.TryGetComponent<MeshFilter>(out var panel))
                    edge=rig.Gate.TransformPoint(Vector3.up*panel.sharedMesh.bounds.max.y);
            }
            else if (rig.LeftDoor)
            {
                var door=rig.LeftDoor;
                bool bus=rig.Spec.Build=="FreeFieldBus";
                if (bus && (rig.SideDoorL.position-outside).sqrMagnitude<(door.position-outside).sqrMagnitude)
                    door=rig.SideDoorL;
                var local=rig.Body.InverseTransformPoint(outside);
                var sill=door.localPosition;
                if (bus) sill.z=local.z;
                else sill.x=local.x;
                if (door.TryGetComponent<MeshFilter>(out var leaf))
                {
                    var bounds=leaf.sharedMesh.bounds;
                    sill.y+=bounds.min.y;
                    opening=bounds.size.y*door.lossyScale.y;
                }
                edge=rig.Body.TransformPoint(sill);
            }
            else return false;
            return true;
        }

        // Metres from the boarding takes in Art/motion/work.py (GATE, SILL).
        const float GateHeight=1.25f, StepHeight=.80f;

        ExitStep VehicleStep(Group squad,int slot,in Motion pose,Figure rider,float phase,float dt)
        {
            ref readonly var last=ref rider.Exit;
            if (pose.Transit==0 && !pose.Aboard && squad.Riding==null ||
                pose.Seat<0 || Fallen(pose) || pose.Firing || pose.Throwing || pose.Helping || pose.Diving) return default;
            var carrier=squad.Riding ?? squad.Boarding;
            if (carrier==null || carrier.Stats.Helicopter || !carrier.HasReports || carrier.Reports[0].Key!=pose.CarrierKey) return default;
            var hull=groups[carrier.Id][0];
            if (!hull.Placed || hull.Vehicle is not { } rig || !rig.Body) return default;
            var up=rig.Body.up;
            bool bench=rig.TryPassengerSeat(pose.Seat,out var hips,out var orientation);
            // The crew rig already supplies men sitting on a gun truck's rails.
            bool rail=rig.Berths.Length!=0;
            if (pose.Aboard && pose.Transit==0 && (rail || !bench)) return default;
            var facing=(orientation*Vector3.forward).Ground().normalized;
            var floor=hips-up*(rig.BenchHeight+.10f);
            bool bed=bench && rig.Gate && rig.BenchL && !rig.LeftDoor && !rail;
            float footwell=.5f;
            if (bed && rig.Cargo && rig.Cargo.gameObject.activeSelf && rig.Cargo.TryGetComponent<MeshFilter>(out var freight))
            {
                // One row of cases stands between the benches. Keep even the seated toes outside it.
                var cargo=rig.Cargo;
                var side=cargo.InverseTransformPoint(hips);
                var bounds=freight.sharedMesh.bounds;
                float gap=Mathf.Abs(side.x-bounds.ClosestPoint(side).x)*cargo.lossyScale.x;
                footwell=Mathf.Clamp(gap-(Takes.Front+Takes.Tip)*rider.Stature,0,footwell);
            }
            var inward=footwell<.5f ? orientation*Vector3.forward : default;
            float stride=StepLength(pose,false,1);
            Vector3 Deck(Vector3 point,Vector2 along,float sit)
            {
                if (!bed || footwell>=.5f) return point;
                // He walks along the bench where freight fills the aisle.
                float inside=Vector3.Dot(point-rig.Gate.position,along.World(0));
                return point+up*(rig.BenchHeight*(1-sit)*Mathf.SmoothStep(0,1,inside/stride));
            }

            var across=-facing;
            var lane=Vector2.zero;
            Vector3 Row(Vector3 lip)
            {
                float width=Vector2.Dot((floor-lip).Ground(),across);
                lane=across*Mathf.Min(width,RoadUser.Shoulder);
                return lip+across.World(0)*(footwell<.5f ? width : lane.magnitude);
            }

            if (pose.Aboard && pose.Transit==0)
            {
                // An open gate alone can mean freight or a second squad getting in.
                var team=game.Sections(game.Viewer)[squad.Id];
                if (bed && team.Dismounting)
                {
                    int before=0;
                    foreach (var man in team.People)
                        if (man.Aboard && man.Seat>=0 && Skirmish.LeavesBefore(carrier.Vehicle,man.Seat,man.Slot,pose.Seat,slot) &&
                            rig.TryPassengerSeat(man.Seat,out var other,out _) &&
                            Vector2.Dot((other-hips).Ground(),across)>=-RoadUser.Shoulder) before++;
                    var path=Row(rig.Gate.position)-floor;
                    var ahead=path.normalized;
                    var stop=floor+ahead*Mathf.Max(0,path.magnitude-before*Skirmish.BodyGap);
                    float ticks=game.Ticks-team.UnloadStart+tickFraction;
                    float sitting=1-Mathf.SmoothStep(0,1,ticks/Profile.RiseTicks);
                    float walking=Mathf.Max(0,ticks-Profile.RiseTicks)*Skirmish.Step;
                    var here=rider.Rises is Vector3 prior ? rig.Body.TransformPoint(prior) :
                        Vector3.MoveTowards(floor,stop,Profile.AisleSpeed*Mathf.Max(0,walking-dt));
                    var next=Vector3.MoveTowards(here,stop,Profile.AisleSpeed*Mathf.Min(walking,dt));
                    if (sitting==0) rider.Rises=rig.Body.InverseTransformPoint(next);
                    rider.Entry=null;
                    var way=ahead.Ground().normalized;
                    var deck=Deck(next,-way,sitting);
                    var move=dt>0 ? (next-here).Ground()/dt : last.Velocity;
                    return new(deck,deck+(hips-floor),up,Vector2.Lerp(way,facing,sitting).normalized,
                        move,sitting,0,0,false,footwell:footwell,inward:inward,take:move==default ? "Stand" : "Walk");
                }
                if (rider.Rises is Vector3 cancelled)
                {
                    rider.Entry=(pose.CarrierKey,phase,cancelled);
                    rider.Rises=null;
                }
                if (rider.Entry is { } entry)
                {
                    var from=rig.Body.TransformPoint(entry.From);
                    var way=(floor-from).Ground();
                    float age=phase-entry.Since;
                    float arrival=way.magnitude/Profile.AisleSpeed;
                    float seated=Posture.Sunk(Stance.Stand,Stance.Crouch,(age-arrival)/Skirmish.Step);
                    if (seated<1)
                    {
                        var dir=way.normalized;
                        var on=Deck(Vector3.Lerp(from,floor,arrival>0 ? age/arrival : 1),dir,seated);
                        var look=arrival>0 ? Vector2.Lerp(dir,facing,seated).normalized : facing;
                        return new(on,on+(hips-floor),up,look,age<arrival ? dir*Profile.AisleSpeed : default,
                            seated,0,0,false,footwell:footwell,inward:inward);
                    }
                    rider.Entry=null;
                }
                // A load between the benches leaves no room for the butt on the deck.
                return new(floor,hips,up,facing,default,1,0,0,false,footwell:footwell,inward:inward,
                    take:inward==default ? "Ride" : null);
            }

            var outside=pose.Doorway.World(game.Map.GroundHeight(pose.Doorway));
            if (!Threshold(rig,outside,out var edge,out var opening)) return default;
            float span=carrier.Stats.PassageTicks*Skirmish.Step;
            if (bed) edge=Row(edge);
            if (pose.Transit>0)
            {
                // Passage continues after the simulation marks him aboard. The sill is shared on its clock.
                if (rail) edge-=pose.SeatFacing.World(0)*RoadUser.Shoulder;
                var into=(edge-outside).Ground().normalized;
                if (rig.Gate && !rig.LeftDoor) into=(rig.Body.position-rig.Gate.position).Ground().normalized;
                float rise=edge.y-outside.y;
                bool duck=opening<(Takes.Thigh+Takes.Shin+Takes.Ankle)*rider.Stature;
                bool high=!duck && rise/rider.Stature>(GateHeight+StepHeight)/2;
                bool walkIn=rise<StepHeight*rider.Stature/2;
                var inside=walkIn && rig.Gate ? rig.Gate.position :
                    edge+into.World(0)*((high ? .71f : .60f)*rider.Stature);
                if (bench && !rail) rider.Entry=(pose.CarrierKey,phase+(1-pose.Transit)*span,rig.Body.InverseTransformPoint(inside));
                if (walkIn)
                {
                    // The road meets the ramp at its lip. Follow the panel up to its hinge.
                    float approach=Vector3.Distance(outside,edge),ramp=Vector3.Distance(edge,inside);
                    float alongRamp=pose.Transit*(approach+ramp);
                    var boot=alongRamp<approach ? Vector3.MoveTowards(outside,edge,alongRamp) :
                        Vector3.MoveTowards(edge,inside,alongRamp-approach);
                    return new(boot,up,into,"CrouchWalk",0,0,(inside-outside).Ground()/span);
                }
                string board=high ? "Board" : duck ? "BoardDuck" : "BoardStep";
                var stand=(edge.Ground()-into*((high ? .45f : .42f)*rider.Stature)).World(outside.y);
                return new(stand,Vector3.up,into,board,pose.Transit,rise);
            }

            // A ramp or an open roof hatch gives the passenger room to stand.
            var roof=carrier.Role==Role.IFV && !rig.LeftLid && opening<float.PositiveInfinity ?
                new Lintel(edge+up*opening,up,rig.Body.forward*Mathf.Sign(Vector3.Dot(edge-rig.Body.position,rig.Body.forward))) : default;
            float time=-pose.Transit*span,land=carrier.Stats.LandingTicks*Skirmish.Step;
            float height=Mathf.Max(0,edge.y-outside.y);
            float fall=Mathf.Min(land-Skirmish.Step,Mathf.Sqrt(2*height/Shell.Gravity));
            float push=land-fall,down=time-land;
            float absorb=Mathf.Min((span-land)/2,Mathf.Sqrt(2*Takes.Ankle/Shell.Gravity));
            string take=null;
            float climb=0;
            // Beyond a boot and shin he has to jump. Match both contact marks to the descent.
            bool leaps=height>(Takes.Shin+Takes.Ankle)*rider.Stature;
            if (leaps)
            {
                bool low=!bed && !rail;
                var takes=Takes.Shared;
                ref readonly var jump=ref takes.Acts[takes.Named(low ? "leap-low" : "leap")[0]];
                float crouch=Mathf.Min(push,(jump.Enter-jump.From)/(float)Takes.Fps);
                float frame=down>=0 ? jump.Mark+down*Takes.Fps :
                    time>=push ? Mathf.Lerp(jump.Enter,jump.Mark,(time-push)/fall) :
                    Mathf.Lerp(jump.From,jump.Enter,1-(push-time)/crouch);
                if (time>=push-crouch && frame<jump.To)
                {
                    take=low ? "LeapLow" : "Leap";
                    climb=Mathf.InverseLerp(jump.From,jump.To,frame);
                }
            }
            var along=bench ? (edge-floor).Ground() : (outside-edge).Ground().normalized*stride;
            var start=bench ? floor : edge-along.World(0);
            if (bed && rider.Rises is Vector3 line) start=rig.Body.TransformPoint(line);
            float sit=bench && rider.Rises==null ? 1-Mathf.SmoothStep(0,1,time/Mathf.Min(push,2*absorb)) : 0;
            var forward=Vector2.Lerp(along.normalized,facing,sit).normalized;
            if (time<push)
            {
                var deck=Deck(Vector3.Lerp(start,edge,time/push),-along.normalized,sit);
                float gather=take==null ? Mathf.SmoothStep(0,1,1-(push-time)/absorb) : 0;
                return new(deck,deck+(hips-floor),up,forward,(edge-start).Ground()/push,sit,0,0,false,gather,footwell,inward,take,climb,roof);
            }

            float flight=fall>0 ? Mathf.InverseLerp(push,land,time) : 1;
            // Leave room to take the weight on the inside leg without swaying into the other row.
            if (bed && leaps) lane+=across*(Takes.Offsets[Takes.LegL].x*rider.Stature);
            var target=pose.Doorway+lane;
            var landing=target.World(game.Map.GroundHeight(target));
            var place=DropFrom(edge,landing,flight);
            // Keep the two rows apart on touchdown. Follow the walker at his own speed as they merge.
            float step=Mathf.SmoothStep(0,1,(down-absorb)/(span-land-absorb));
            if (down>0)
            {
                var point=pose.Position+lane*(1-step);
                place=point.World(game.Map.GroundHeight(point));
            }
            var outwards=(landing-edge).Ground();
            if (outwards.sqrMagnitude<1e-6f) outwards=forward;
            var faces=Vector2.Lerp(forward,outwards.normalized,flight).normalized;
            var speed=outwards/Mathf.Max(fall,Skirmish.Step);
            if (leaps) return new(place,landing,Vector3.up,faces,speed,0,0,0,down>=0,take:take,climb:climb,roof:roof);
            float bend=Mathf.SmoothStep(0,1,down/absorb)*(1-step);
            return new(place,landing,Vector3.up,faces,speed,0,Mathf.Sin(Mathf.PI*flight),bend,down>=0,1-step,roof:roof);
        }

        static Vector3 DropFrom(Vector3 edge,Vector3 landing,float flight)
        {
            var place=Vector3.Lerp(edge,landing,flight);
            place.y=Mathf.Lerp(edge.y,landing.y,flight*flight);
            return place;
        }

        // A wreck can come back into sight halfway through a jump. Sample on its clock alone.
        bool BailOut(in Leaver leaver,float age)
        {
            var man=leaver.Man;
            bool moving=man.Act.LeaveWreck(leaver,age);
            man.DisplayPoint=man.Act.Root;
            man.PosedPhase=age;
            man.Placed=true;
            return moving;
        }

        internal sealed partial class Performer
        {
            public bool LeaveWreck(in Leaver leaver,float age)
            {
                ref readonly var exit=ref leaver.Exit;
                Debug.Assert(exit.Lands>exit.Leaves && exit.Leaves>=exit.Open);
                bool roof=exit.Out.y>0;
                var sill=exit.Hull.TransformPoint(exit.Sill);
                float deck=roof ? exit.Hull.TransformPoint(new(exit.Sill.x,exit.Deck,exit.Sill.z)).y : sill.y;
                var to=(exit.Foot-sill).Ground();
                yaw=Turn.Bearing(to);
                float choice=exit.Seed;
                int Pick(string name)
                {
                    var list=takes.Named(name);
                    return list[Mathf.Min(list.Length-1,(int)(choice*list.Length))];
                }
                ref readonly var jump=ref takes.Acts[Pick(roof ? "leap" : "leap-low")];
                // The high jump's mark rounds down one frame before the first sole touches.
                int contact=jump.Mark;
                while (contact<jump.To && (takes.Flags(takes.Clips[jump.Clip].Start+contact)&15)==0) contact++;
                Debug.Assert(contact<jump.To);
                float down=age-exit.Lands, span=exit.Lands-exit.Leaves;
                float fall=Mathf.Min(span-Skirmish.Step,Mathf.Sqrt(2*Mathf.Max(0,deck-exit.Foot.y)/Shell.Gravity));
                float flight=down>=0 ? 1 : Mathf.InverseLerp(-fall,0,down);
                // Leave along the line from the sill, then land facing away from the hull as in JumpDown.
                if (leaver.Real!=null && flight>0)
                {
                    var run=leaver.Real.LeftHull.ExitFacing(exit.Foot.Ground());
                    yaw+=Turn.Wrap(Turn.Bearing(run)-yaw)*Mathf.SmoothStep(0,1,flight);
                    Debug.Assert(flight<1 || Turn.Ahead(yaw).Ground()==run);
                }
                float push=Mathf.InverseLerp(-span,-fall,down);
                float frame=down>=0 ? Mathf.Min(jump.To,contact+down*Takes.Fps) :
                    down>=-fall ? Mathf.Lerp(jump.Enter,contact,flight) : Mathf.Lerp(jump.From,jump.Enter,push);
                takes.Sample(jump.Clip,frame/Takes.Fps,pose);
                float stride=-takes.Root(jump.Clip,contact/(float)Takes.Fps).z;
                var edge=roof ? (sill.Ground()+to.normalized*Mathf.Max(0,to.magnitude-stride*stature)).World(deck) : sill;
                root=DropFrom(edge,exit.Foot,flight);
                float mix=0;
                bool moving=down<0;
                if (roof && push<1)
                {
                    // Two palms on the rim, knee through, then push off from the side of the hull.
                    ref readonly var climb=ref takes.Acts[Pick("board")];
                    float up=Mathf.Lerp(climb.From,climb.To,push);
                    takes.Sample(climb.Clip,up/Takes.Fps,fresh);
                    fresh.Hips.y-=GateHeight;
                    mix=Mathf.SmoothStep(1,0,Mathf.InverseLerp(climb.Mark,climb.To,up));
                    // The board take includes a walk onto a truck bed. Here it ends at the hull edge.
                    fresh.Hips.z=Mathf.Max(fresh.Hips.z,-(edge-sill).Ground().magnitude/stature);
                    // Down the side of the turret onto the deck. His own stride over the rim already carries him out, so his height
                    // goes by how far from the hatch he is: a turret falls away soon after it.
                    const float rim=.35f; // metres from the sill to where the roof begins to slope
                    root=Vector3.Lerp(sill,edge,1-mix);
                    float reach=Mathf.Max(2*rim,(edge-sill).Ground().magnitude);
                    float outwards=(1-mix)*reach-mix*fresh.Hips.z*stature;
                    root.y=Mathf.Lerp(edge.y,sill.y,Mathf.InverseLerp(reach,rim,outwards));
                }
                else if (down>=0 && exit.Wounded)
                {
                    var away=(exit.Rest-exit.Foot).Ground();
                    var land=takes.Root(jump.Clip,contact/(float)Takes.Fps);
                    var step=takes.Root(jump.Clip,jump.To/(float)Takes.Fps);
                    float first=(land.z-step.z)*stature;
                    float reach=away.magnitude;
                    ref readonly var hit=ref takes.Acts[Stumble(reach-first)];
                    float after=down*Takes.Fps-(jump.To-contact);
                    float impact=Mathf.Clamp(hit.From+after,hit.From,hit.To);
                    takes.Sample(hit.Clip,impact/Takes.Fps,fresh);
                    mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(contact,jump.To,frame));
                    if (reach>0)
                    {
                        float start=takes.Root(hit.Clip,hit.From/(float)Takes.Fps).z;
                        float end=takes.Root(hit.Clip,hit.To/(float)Takes.Fps).z;
                        float travel=Mathf.Min(first,reach)*Mathf.InverseLerp(land.z,step.z,pose.Z);
                        travel+=Mathf.Max(0,reach-first)*Mathf.InverseLerp(start,end,fresh.Z);
                        root=Vector3.Lerp(exit.Foot,exit.Rest,travel/reach);
                        yaw+=Turn.Wrap(Turn.Bearing(away)-yaw)*mix;
                    }
                    yaw+=fresh.Yaw*mix;
                    moving=impact<hit.To;
                }
                shownHips=Vector3.Lerp(pose.Hips,fresh.Hips,mix);
                for (int i=0;i<Takes.Bones;i++)
                    shown[i]=mix==0 ? pose.Local[i] : Turn.Blend(pose.Local[i],fresh.Local[i],mix);
                Skeleton(Turn.Yaw(yaw));
                // Crew have no rifle. Shield the helmet with the free hand as the legs swing clear.
                if (mix<1)
                {
                    var cover=Covering(Takes.HandL,-1);
                    Reach(Takes.ClavicleL,Vector3.Lerp(cover.Wrist,at[Takes.HandL],mix),
                        Turn.Blend(cover.Glove,turn[Takes.HandL],mix),mix,cover.Elbow,0);
                }
                gunPlace=at[Chest];
                gun=turn[Chest];
                openL=openR=1;
                Write();
                return moving;
            }

            int Stumble(float metres)
            {
                // A wall can leave no room for another stride. Sink on the knees there.
                bool pinned=metres<=0;
                int best=-1;
                float least=float.MaxValue;
                foreach (int a in takes.Named("fall"))
                {
                    ref readonly var hit=ref takes.Acts[a];
                    string name=takes.Clips[hit.Clip].Name;
                    const System.StringComparison exact=System.StringComparison.Ordinal;
                    if (pinned ? !name.StartsWith("shot_sink-",exact) :
                        !name.StartsWith("shot_run-",exact) && !name.StartsWith("shot_leg-",exact) && !name.StartsWith("shot_kneel-",exact)) continue;
                    float distance=takes.Root(hit.Clip,hit.From/(float)Takes.Fps).z-takes.Root(hit.Clip,hit.To/(float)Takes.Fps).z;
                    float cost=Mathf.Abs(distance*stature-metres);
                    if (cost<least) (best,least)=(a,cost);
                }
                Debug.Assert(best>=0);
                return best;
            }

            public void StepOff(in ExitStep exit)
            {
                if (exit.Sit>0 || exit.Gather>0 || exit.Inward!=default) SeatOrLand(exit);
                if (exit.Roof.Up!=default) Stoop(exit.Roof);
            }

            void Stoop(Lintel roof)
            {
                // Bend at the waist first, carrying the hands and rifle with the chest.
                var pivot=at[Spine];
                float radius=SkullRadius*stature;
                var bend=roof.Bend(pivot,Crown,radius);
                if (bend!=Turn.None)
                {
                    Lean(Spine,bend);
                    gunPlace=pivot+Turn.Rot(bend,gunPlace-pivot);
                    gun=Turn.Mul(bend,gun);
                }
                // A low hatch can still catch the pack. Lower the hips, leaving both boots on the take.
                var load=Owner.Fall;
                load.FitPack(Owner);
                var rim=load.Rim;
                float drop=roof.Excess(Crown,radius);
                for (int side=-1;side<=1;side+=2)
                {
                    rim.x=load.Offset+side*load.Rim.x;
                    drop=Mathf.Max(drop,roof.Excess(at[Chest]+Turn.Rot(turn[Chest],rim)*stature,0));
                }
                if (drop<=0) return;
                var shift=-roof.Up*drop;
                Shift(shift);
                gunPlace+=shift;
                Bend(Takes.LegL);
                Bend(Takes.LegR);

                void Bend(int hip)
                {
                    var sole=Turn.Mul(turn[hip+2],SoleBind);
                    Leg(hip,new Foot { Planted=true,Ankle=at[hip+2]-shift,Sole=sole });
                }
            }

            void SeatOrLand(in ExitStep exit)
            {
                float sit=exit.Sit,air=exit.Air,bend=exit.Bend,gather=exit.Gather;
                var inward=exit.Inward;
                var centre=at[Hips];
                var forward=exit.Forward.World(0);
                var square=Turn.Mul(Turn.Between(Vector3.up,exit.Up),Turn.Yaw(Turn.Bearing(exit.Forward)));
                float weight=Mathf.Max(sit,gather);
                var rotate=Turn.Blend(Turn.None,Turn.Mul(square,Turn.Inv(turn[Hips])),weight);
                Lean(Hips,rotate);
                var deck=exit.Place;
                var normal=exit.Up;
                var lifted=deck+normal*((Takes.Thigh+Takes.Shin-Takes.Ankle*bend)*stature);
                var shift=Vector3.Lerp(Vector3.Lerp(centre,lifted,gather),exit.Anchor,sit)-centre;
                shift+=inward*Vector3.Dot(deck-centre-shift,inward);
                Shift(shift);
                gunPlace=centre+shift+Turn.Rot(rotate,gunPlace-centre);
                gun=Turn.Mul(rotate,gun);
                // Neither foot can keep a world-space walking contact on the truck during the drop.
                bool planted=gather>=1 && !exit.OnDeck;
                if (gather>=1) left=right=default;
                var side=Vector3.Cross(normal,forward).normalized;
                // On the bench his rifle stands between his knees.
                float footwell=exit.Footwell,apart=inward==default ? Mathf.Lerp(.13f,.20f,sit) : .13f;
                Step(Takes.LegL,-1);
                Step(Takes.LegR,1);

                void Step(int hip,int sign)
                {
                    var sole=Turn.Mul(turn[hip+2],SoleBind);
                    var ankle=deck+normal*(Takes.Ankle*stature*(1+air))+side*(apart*sign*stature);
                    var to=Vector3.Lerp(at[hip+2]-shift,ankle,gather);
                    to=Vector3.Lerp(to,ankle+forward*footwell,sit);
                    to-=inward*Mathf.Max(0,Vector3.Dot(to-deck,inward)-footwell);
                    turn[hip]=Turn.Blend(turn[hip],square,weight);
                    var foot=new Foot { Planted=true,Ankle=to,Sole=Turn.Blend(sole,square,weight) };
                    Leg(hip,foot);
                    if (planted)
                    {
                        foot.Known=true;
                        foot.At=foot.Was=foot.Wants=to.Ground();
                        foot.Floor=foot.Under=deck.y;
                        foot.Yaw=Turn.YawOf(square);
                        if (sign<0) left=foot;
                        else right=foot;
                    }
                    if (inward!=default) KeepKnee(hip,deck+inward*(footwell+Takes.Front*stature),inward);
                }
            }

            // Swing the knee around the hip-ankle axis without moving either end.
            void KeepKnee(int hip,Vector3 boundary,Vector3 outward)
            {
                var knee=at[hip+1];
                if (Vector3.Dot(knee-boundary,outward)<=0) return;
                var axis=(at[hip+2]-at[hip]).normalized;
                float radius=JointCircle(at[hip],knee,axis,out var pivot);
                var across=Vector3.Cross(axis,outward);
                if (across.sqrMagnitude*radius*radius<1e-8f) return;
                float cosine=Mathf.Clamp(Vector3.Dot(boundary-pivot,outward)/(radius*across.magnitude),-1,1);
                var hinge=across.normalized;
                float sine=Mathf.Sqrt(1-cosine*cosine)*Mathf.Sign(Vector3.Dot(knee-pivot,hinge));
                var pole=Vector3.Cross(hinge,axis)*cosine+hinge*sine;
                var fold=Vector3.Cross(axis,pole);
                at[hip+1]=pivot+pole*radius;
                turn[hip]=Turn.Limb(fold,(at[hip+1]-at[hip]).normalized);
                turn[hip+1]=Turn.Limb(fold,(at[hip+2]-at[hip+1]).normalized);
            }

            public Transform Bone(int i) => bones[i];
            public Transform Gun => magazine?.prop ?? prop;
            public void EndRecoil() => kick=kickSpeed=0;
            public Takes.Use Use => takes.Uses(Frame);
            public int Pivot(bool rightFoot) => rightFoot ? right.Touch : left.Touch;
            public Takes.Use AtRest => easy ? ease : 0;
            public float Depth => AtRest is Takes.Use.Sit or Takes.Use.EaseKneel ? KneeDepth :
                Mathf.InverseLerp(.94f,.08f,(at[Hips].y-root.y)/stature);

            // The instanced mesh needs the order and heading, without sampling bones.
            public static float Overview(Figure f,in Cue cue,float speed)
            {
                ref var last=ref f.Distant;
                var (level,use)=Wants(cue,speed>.25f);
                if (AtEase(cue,use))
                {
                    if (cue.Fresh) last.Rest=FirstRest(PlaceOf(f.Person.Key));
                    else if (last.Rest==0) last.Rest=Takes.Use.Ease;
                    level=last.Rest==Takes.Use.Ease ? Level.Up : Level.Knee;
                }
                else last.Rest=0;
                if (level==Level.Down) return 1;
                if (cue.Fresh)
                {
                    f.Bearing=Turn.Yaw(cue.Facing);
                    last.Turning=0;
                }
                else if (cue.Dt>0)
                {
                    float yaw=Turn.Bearing((f.Bearing*Vector3.back).Ground());
                    float step=FreeTurn(cue,Turn.Wrap(cue.Facing-yaw),level,speed,.94f-.86f*last.Level,false,cue.Dt,ref last.Turning);
                    if (step!=0) f.Bearing=Turn.Yaw(yaw+step);
                }
                return f.WindowBlend ? KneeDepth*(1-f.Standing) : level==Level.Flat ? 1 :
                    level==Level.Knee || use==Takes.Use.Low ? KneeDepth : 0;
            }
            public float BreathPhase { get; private set; }

            // Put the body behind the sight while the soles still own the floor.
            void AtPort()
            {
                float lift=Owner.PortLift;
                if (lift<=0) return;
                Shift(Vector3.up*lift);
                float lower=Mathf.Min(PortReach(),lift);
                if (lower<=0) return;
                Shift(Vector3.down*lower);
                if (Owner.SashHalf>0) Rise(at[Neck],lower);
            }

            float PortReach() => Mathf.Max(Short(Takes.LegL,AtSill(Takes.LegL,left,out _)),
                Short(Takes.LegR,AtSill(Takes.LegR,right,out _)));

            public void Rail(Vector3 centre,Vector3 side,float grip=1)
            {
                ReachPalm(Takes.HandL,centre+side,grip);
                ReachPalm(Takes.HandR,centre-side,grip);
            }

            // The pelvis marker includes 10 cm above the seat. Keep the pedals fixed across statures.
            void Sit(float bench,bool rightHand=false)
            {
                var square=Turn.Yaw(yaw);
                Lean(Hips,Turn.Mul(square,Turn.Inv(turn[Hips])));
                var lean=Turn.Mul(square,Turn.About(Vector3.right,-.1f));
                Lean(Spine,Turn.Mul(lean,Turn.Inv(turn[Chest])));
                SeatedFeet(bench,.5f,rightHand);
            }

            void SeatedFeet(float bench,float reach,bool rightHand=false,float shuffle=0)
            {
                var square=Turn.Yaw(yaw);
                float ankle=Takes.Ankle*stature-(bench+.10f);
                // On the raised treads both knees pass outside the handwheel and its shaft.
                bool raised=bench<.2f;
                float side=rightHand ? -1 : 1;
                var hinge=raised ? Turn.Mul(Turn.About(Vector3.forward,.76f*side),square) : square;
                PlaceBoot(rightHand ? Takes.LegR : Takes.LegL,raised ? -.095f*side : -.13f*side,reach);
                PlaceBoot(rightHand ? Takes.LegL : Takes.LegR,raised ? .03f*side : .13f*side,raised ? .57f : reach);

                void PlaceBoot(int hip,float x,float z)
                {
                    turn[hip]=hinge;
                    var boot=at[Hips]+new Vector3(x,ankle,z);
                    if (shuffle!=0 && Mathf.Abs(shuffle)<1)
                    {
                        float phase=Mathf.Clamp01(2*Mathf.Abs(shuffle)-(x*shuffle<0 ? 0 : 1));
                        boot.y+=4*phase*(1-phase)*Takes.Ankle*stature;
                    }
                    Leg(hip,new Foot { Planted=true, Ankle=boot, Sole=square });
                    Debug.Assert(at[hip+1].z>at[hip].z && (at[hip+2]-boot).sqrMagnitude<1e-6f);
                }
            }
        }

        // Solve in deck space so vehicle movement cannot trigger a step.
        static void StandSoldier(Figure f,Vector3 floor,Quaternion orientation,Vector3 aim,float clock,
            Vector3 controls,float halfSpan=.096f)
        {
            var man=f.PerformerForRig();
            float dt=clock-f.PosedPhase;
            bool fresh=!f.Placed || dt<0 || dt>.25f;
            var local=Turn.Inv(orientation);
            f.ClipName="Aim";
            man.Controls=(Turn.Rot(local,controls-floor),halfSpan);
            man.Advance(new Performer.Cue {
                Take=f.ClipName,Facing=Mathf.PI,Aim=Turn.Rot(local,aim),Aiming=true,
                Dt=fresh ? 0 : dt,Clock=clock,Fresh=fresh,Tight=true,Alert=true,Throw=-1,Fuse=9,Swap=-1
            });
            man.Write(floor,orientation);
            f.DisplayPoint=f.Body.position;
            f.PosedPhase=clock;
            f.Placed=true;
        }

        internal void Startle(Vector3 at,float scale,float age)
        {
            if (age<0 || age>=.25f) return;
            float reach=6+9*scale;
            bool witnessed=false;
            foreach (var f in performing)
            {
                if (!f.Shown || HeldContact(f) || f.Hit.Fallen || f.Opacity<=0) continue;
                var away=f.DisplayPoint+Vector3.up-at;
                if (away.sqrMagnitude>=reach*reach) continue;
                // A visible launch alone never discloses a hidden landing.
                if (!witnessed && !ShowsBlast(at)) return;
                witnessed=true;
                float force=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.3f*reach,reach,away.magnitude));
                var direction=away.Ground().normalized;
                if (direction==Vector2.zero) direction=(f.Bearing*Vector3.forward).Ground();
                f.Act.Jolt(direction,force);
            }
            // Beyond its reach the burst is still heard, and those with nothing else to do look round at it.
            if (witnessed || performing.Count>0 && ShowsBlast(at)) HearReport(at,-age);
        }

        // Fixed-point keys preserve variety past a million replacements without consuming simulation randomness.
        static float SampleKey(int key,uint step,uint origin) =>
            (unchecked((uint)key*step+origin)>>8)*(1f/16777216);
        static float MotionPhase(int key) => SampleKey(key,0x6a09e667u,0x3e353f7du);

        // Whoever is within earshot of a shot and has nothing else to do looks round at it.
        internal void HearReport(Vector3 source,float delay)
        {
            foreach (var f in performing)
            {
                float far=(f.DisplayPoint-source).magnitude;
                if (!HeldContact(f) && far is >3 and <300) f.Act.Hear(source,delay+far/343);
            }
        }

        // Same clearance around a held or dropped item (Art/people.py).
        internal static float KitRadius(Role role) => Profile.Rig(role) switch
        {
            Role.Drone=>.05f, Role.Medic=>.044f, Role.Guard=>.068f,
            Role.AntiArmor=>.087f, Role.Sniper=>.048f, _=>.047f
        };

        // The middle of the muzzle's face on the Prop bone, shared by both skin levels. The
        // weapon's own row in Art says where it is, and the file of its magazine carries it here.
        // A drone operator fights with the rifle. InfantryChecks compares it against posed vertices.
        static Vector3 Muzzle(Role model,Faction faction,bool heavy=false)
        {
            var rig=Profile.Rig(model);
            string skin=Profile.Find(rig==Role.Drone ? Role.Line : rig).SkinFor(faction,heavy);
            return Resources.Load<GameObject>("Field/Models/"+skin+"Magazine").transform.Find("Prop/Muzzle").localPosition;
        }
        internal static Vector3 PropTip(Role model,Faction faction,Transform prop,bool heavy=false) =>
            prop.TransformPoint(Muzzle(model,faction,heavy));

        // The overview mesh includes a diagonal weapon and scales with stance.
        internal static string Overview(Faction faction) => Profile.National("DistantPerson",faction);
        internal static Vector3 DistantTip(Faction faction) => Resources.Load<GameObject>("Field/Models/"+Overview(faction))
            .transform.Find(Overview(faction)+"_Muzzle").localPosition;

        // The far man is one still mesh. At load it is bent at hips, knees and ankles into a few moments of the recorded
        // takes, so that men on the move step, kneel and crawl from high up too. The standing one stays as it was made.
        internal readonly struct FarBend
        {
            // His kinds by their places in the list. A gait takes as many as its moments.
            internal const int Standing=0,Walking=1,Kneeling=7,Creeping=8,Lying=12,Crawling=13,Kinds=17;
            internal static readonly (string take,int first,int moments)[] Takings={
                ("walk_a-0",Walking,6),("kneel_watch-2",Kneeling,1),("crouch_walk-0",Creeping,4),("prone_look-0",Lying,1),("crawl-0",Crawling,4) };
            // Of the standing figure in the mesh (Art/rig.py, "Stand"): where his hips are, and from there to his neck.
            static readonly Vector3 Pelvis=new(0,.914f,0),Trunk=new(0,.509f,-.045f);

            readonly struct Leg
            {
                readonly Vector3 hip,knee,ankle,hipTo,kneeTo,ankleTo;
                readonly Quaternion thigh,shin,boot;

                // Bone is the take's thigh, and sole where the mesh has this ankle.
                public Leg(Takes.Pose pose,int bone,Vector3 sole)
                {
                    hip=Pelvis+Takes.Offsets[bone];
                    ankle=sole;
                    var down=ankle-hip;
                    float length=Mathf.Min(down.magnitude,Takes.Thigh+Takes.Shin-.001f);
                    float along=(Takes.Thigh*Takes.Thigh-Takes.Shin*Takes.Shin+length*length)/(2*length);
                    down=down.normalized;
                    // The knee gives to the front, which is -z.
                    var front=(Vector3.back-down*Vector3.Dot(Vector3.back,down)).normalized;
                    knee=hip+down*along+front*Mathf.Sqrt(Mathf.Max(0,Takes.Thigh*Takes.Thigh-along*along));

                    var root=pose.Local[Takes.Hips];
                    var upper=Turn.Mul(root,pose.Local[bone]);
                    var lower=Turn.Mul(upper,pose.Local[bone+1]);
                    hipTo=pose.Hips+Turn.Rot(root,Takes.Offsets[bone]);
                    kneeTo=hipTo+Turn.Rot(upper,Takes.Offsets[bone+1]);
                    ankleTo=kneeTo+Turn.Rot(lower,Takes.Offsets[bone+2]);
                    thigh=Turn.Between((knee-hip).normalized,(kneeTo-hipTo).normalized);
                    shin=Turn.Between((ankle-knee).normalized,(ankleTo-kneeTo).normalized);
                    boot=Turn.Mul(Turn.Mul(lower,pose.Local[bone+2]),Turn.Inv(Performer.FootBind));
                }

                public Vector3 Point(Vector3 p,out Quaternion turn)
                {
                    float below=Mathf.InverseLerp(knee.y+.06f,knee.y-.06f,p.y),foot=Mathf.InverseLerp(.17f,.1f,p.y);
                    turn=Turn.Blend(Turn.Blend(thigh,shin,below),boot,foot);
                    var at=Vector3.Lerp(hipTo+Turn.Rot(thigh,p-hip),kneeTo+Turn.Rot(shin,p-knee),below);
                    return Vector3.Lerp(at,ankleTo+Turn.Rot(boot,p-ankle),foot);
                }
            }

            readonly Leg left,right;
            readonly Quaternion lean,look;
            readonly Vector3 chest,chestTo,neckTo;
            public readonly Vector3 Hips;

            public FarBend(Takes.Pose pose,Vector3 soleL,Vector3 soleR)
            {
                left=new(pose,Takes.LegL,soleL);
                right=new(pose,Takes.LegR,soleR);
                Hips=pose.Hips;
                var spine=Turn.Mul(pose.Local[Takes.Hips],pose.Local[Takes.Spine]);
                var neck=Turn.Rot(pose.Local[Takes.Hips],Takes.Offsets[Takes.Spine])+Turn.Rot(spine,Takes.Offsets[Takes.Chest])+
                    Turn.Rot(Turn.Mul(spine,pose.Local[Takes.Chest]),Takes.Offsets[Takes.Neck]);
                lean=Turn.Between(Trunk.normalized,neck.normalized);
                neckTo=Hips+neck;
                look=Turn.Mul(Turn.Mul(spine,pose.Local[Takes.Chest]),Turn.Mul(pose.Local[Takes.Neck],pose.Local[Takes.Head]));
                chest=Pelvis+Trunk*.62f;
                chestTo=Hips+Turn.Rot(lean,chest-Pelvis);
            }

            public Vector3 Up => Turn.Rot(lean,Vector3.up);

            public Vector3 Point(Vector3 p,out Quaternion turn)
            {
                // His hands and rifle stay level ahead of the chest, so that a man lying holds them out before him.
                float ahead=p.y>.86f ? Mathf.InverseLerp(-.16f,-.28f,p.z) : 0;
                turn=Turn.Blend(lean,Turn.None,ahead);
                var at=Vector3.Lerp(Hips+Turn.Rot(lean,p-Pelvis),chestTo+(p-chest),ahead);
                // His head looks where the take's does, not down with the trunk. Nothing else is this high.
                float head=Mathf.InverseLerp(1.49f,1.56f,p.y);
                if (head>0)
                {
                    at=Vector3.Lerp(at,neckTo+Turn.Rot(look,p-Pelvis-Trunk),head);
                    turn=Turn.Blend(turn,look,head);
                }
                float leg=Mathf.InverseLerp(.98f,.84f,p.y)*(1-ahead);
                if (leg>0)
                {
                    var bent=(p.x>0 ? left : right).Point(p,out var way);
                    at=Vector3.Lerp(at,bent,leg);
                    turn=Turn.Blend(turn,way,leg);
                }
                at.y=Mathf.Max(0,at.y);
                return at;
            }

            // Where the mesh has its ankles: the middle of each boot's upper.
            public static void Soles(Vector3[] points,out Vector3 left,out Vector3 right)
            {
                Vector3 l=default,r=default;
                int lefts=0,rights=0;
                foreach (var p in points)
                {
                    if (p.y<.06f || p.y>.14f) continue;
                    if (p.x>0) { l+=p; lefts++; }
                    else { r+=p; rights++; }
                }
                left=l/lefts;
                right=r/rights;
                left.y=right.y=Takes.Ankle;
            }

            // One stride of a take, from one forward swing of the left foot to the next.
            public static (int from,int to) Stride(Takes takes,int clip,Takes.Pose pose)
            {
                int from=-1;
                bool behind=false;
                for (int f=0;f<takes.Clips[clip].Count-1;f++)
                {
                    takes.Sample(clip,f/(float)Takes.Fps,pose);
                    float lead=Ankle(Takes.LegR).z-Ankle(Takes.LegL).z;
                    if (lead<-.06f) behind=true;
                    if (!behind || lead<=.06f) continue;
                    behind=false;
                    if (from>=0) return (from,f);
                    from=f;
                }
                throw new System.InvalidOperationException("No stride in the take "+takes.Clips[clip].Name);

                Vector3 Ankle(int bone)
                {
                    var turn=pose.Local[Takes.Hips];
                    var at=pose.Hips;
                    for (int i=bone;i<bone+3;i++)
                    {
                        at+=Turn.Rot(turn,Takes.Offsets[i]);
                        turn=Turn.Mul(turn,pose.Local[i]);
                    }
                    return at;
                }
            }
        }

        internal sealed class DistantSoldiers
        {
            readonly struct Shape
            {
                public readonly Mesh Person,Pack;
                // Of the man it shows, in the mesh: the middle of his hips, half his length from there, the muzzle.
                public readonly Vector3 Hip,Axis,Tip;
                public Shape(Mesh person,Mesh pack,Vector3 hip,Vector3 axis,Vector3 tip) =>
                    (Person,Pack,Hip,Axis,Tip)=(person,pack,hip,axis,tip);
            }

            // Each army's man is bent once. CrawlStride is the ground one stride of the crawl covers, at a height of 1.
            static readonly System.Collections.Generic.Dictionary<Mesh,Shape[]> bent=new();
            internal static float CrawlStride { get; private set; }

            readonly Shape[] shapes;
            readonly Material paint;
            readonly Matrix4x4[][] poses=new Matrix4x4[FarBend.Kinds][];
            readonly int[] count=new int[FarBend.Kinds],packed=new int[FarBend.Kinds];
            int room=256;

            public bool Posed => shapes.Length>1;

            public DistantSoldiers(FieldView view)
            {
                var faction=view.PaintFaction(1);
                var far=Resources.Load<GameObject>("Field/Models/"+Overview(faction));
                Mesh person=null,pack=null;
                foreach (var part in far.GetComponentsInChildren<MeshFilter>())
                    if (part.name.EndsWith("_Pack")) pack=part.sharedMesh;
                    else person=part.sharedMesh;
                paint=view.DressForWeather(view.Team(far.GetComponentInChildren<MeshRenderer>().sharedMaterial,1));
                if (!bent.TryGetValue(person,out shapes) || !shapes[^1].Person)
                    bent[person]=shapes=Bend(person,pack,DistantTip(faction));
            }

            static Shape[] Bend(Mesh person,Mesh pack,Vector3 tip)
            {
                var standing=new Shape(person,pack,Vector3.up*.94f,Vector3.up*.71f,tip);
                // FieldArt.Prepare makes these meshes readable.
                if (!person.isReadable || !pack.isReadable) return new[]{ standing };
                var made=new Shape[FarBend.Kinds];
                made[FarBend.Standing]=standing;
                var takes=Takes.Shared;
                var pose=new Takes.Pose();
                var points=person.vertices;
                FarBend.Soles(points,out var soleL,out var soleR);
                foreach (var (name,first,moments) in FarBend.Takings)
                {
                    int clip=System.Array.FindIndex(takes.Clips,c => c.Name==name);
                    if (clip<0) throw new System.InvalidOperationException("Missing soldier take "+name);
                    var (from,to)=moments>1 ? FarBend.Stride(takes,clip,pose) : (takes.Clips[clip].Count/2,takes.Clips[clip].Count/2);
                    if (first==FarBend.Crawling)
                    {
                        var a=takes.Root(clip,from/(float)Takes.Fps);
                        var b=takes.Root(clip,to/(float)Takes.Fps);
                        CrawlStride=Vector2.Distance(new(a.x,a.z),new(b.x,b.z));
                    }
                    for (int i=0;i<moments;i++)
                    {
                        takes.Sample(clip,(from+(to-from)*i/(float)moments)/Takes.Fps,pose);
                        var bend=new FarBend(pose,soleL,soleR);
                        var man=Copy(person,bend);
                        bool down=first>=FarBend.Lying;
                        // Upright his half length goes by his height. Down it lies along him.
                        float height=down ? 1 : Mathf.Min(1,man.bounds.max.y/person.bounds.max.y);
                        made[first+i]=new Shape(man,Copy(pack,bend),bend.Hips+Vector3.up*.03f,bend.Up*(.71f*height),bend.Point(tip,out _));
                    }
                }
                return made;
            }

            static Mesh Copy(Mesh from,in FarBend bend)
            {
                var mesh=Object.Instantiate(from);
                var points=from.vertices;
                var normals=from.normals;
                var tangents=from.tangents;
                for (int i=0;i<points.Length;i++)
                {
                    points[i]=bend.Point(points[i],out var turn);
                    if (normals.Length>0) normals[i]=Turn.Rot(turn,normals[i]);
                    if (tangents.Length==0) continue;
                    var way=Turn.Rot(turn,tangents[i]);
                    tangents[i]=new Vector4(way.x,way.y,way.z,tangents[i].w);
                }
                mesh.vertices=points;
                mesh.normals=normals;
                mesh.tangents=tangents;
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }

            public void Reserve(int people)
            {
                if (people>room) room=Mathf.NextPowerOfTwo(people);
            }

            public void Begin()
            {
                System.Array.Clear(count,0,count.Length);
                System.Array.Clear(packed,0,packed.Length);
            }

            public void Add(Figure f,FieldLoad load,in Matrix4x4 pose)
            {
                int kind=f.Distant.Shape;
                ref var list=ref poses[kind];
                if (list==null || list.Length<room) System.Array.Resize(ref list,room);
                // Pack wearers occupy the prefix so both meshes use the same transforms.
                int slot=count[kind]++;
                if (load!=FieldLoad.NoPack)
                {
                    if (slot!=packed[kind]) list[slot]=list[packed[kind]];
                    slot=packed[kind]++;
                }
                list[slot]=pose;
                var shape=shapes[kind];
                f.OverviewHip=pose.MultiplyPoint3x4(shape.Hip);
                f.OverviewAxis=pose.MultiplyVector(shape.Axis);
                f.OverviewMuzzle=pose.MultiplyPoint3x4(shape.Tip);
                f.OverviewFrame=Time.frameCount;
            }

            public void Draw(Camera camera)
            {
                // Unity leaves instanced things without a shadow unless asked. Far men stand on the ground like the near ones.
                var batch=new RenderParams(paint) { camera=camera, shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows=true };
                for (int kind=0;kind<shapes.Length;kind++)
                {
                    if (count[kind]==0) continue;
                    Landscape.DrawInstances(batch,shapes[kind].Person,poses[kind],count[kind]);
                    Landscape.DrawInstances(batch,shapes[kind].Pack,poses[kind],packed[kind]);
                }
            }
        }

        internal bool InfantryMuzzle(Figure f,out Vector3 muzzle)
        {
            muzzle=default;
            if (f==null || f.CarryHidden || f.BareHands) return false;
            if (!f.Shown)
            {
                if (f.OverviewFrame!=Time.frameCount) return false;
                muzzle=f.OverviewMuzzle;
                return true;
            }
            if (!f.Animation || !f.Placed) return false;
            if (f.Tube!=null && f.Tube.Tip(out muzzle)) return true;
            var prop=f.Act?.Gun;
            if (!prop || prop.localScale.sqrMagnitude<1e-6f) return false;
            if (Profile.Find(f.ModelRole)?.PilotsDrone==true && !f.Operator.Armed) return false;
            muzzle=prop.TransformPoint(f.Muzzle);
            return true;
        }

        void EquipOperator(Figure f,Faction faction,int side)
        {
            string rifle=Profile.Roster[(int)Role.Line].SkinFor(faction);
            var cup=Prefab(rifle+"Magazine").transform.Find("Prop/EyeCup");
            f.EyeCup=cup ? cup.localPosition : default;
            f.Muzzle=Muzzle(Role.Drone,faction);
            f.Operator=new OperatorKit(ref f.Renderers,Prefab(rifle),Team(Uniform(rifle).dyes[0],side));
        }

        // Reuse the two rigid groups on Prop and show only the line rifle during defence.
        internal sealed class OperatorKit
        {
            readonly Transform screen;
            internal readonly SkinnedMeshRenderer Held;
            internal bool Armed => Held.enabled;

            internal OperatorKit(ref Renderer[] parts,GameObject line,Material paint)
            {
                var source=System.Array.Find(line.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    skin=>skin.name.EndsWith("_LOD1"));
                var original=(SkinnedMeshRenderer)parts[0];
                var originalBones=original.bones;
                var prop=System.Array.Find(originalBones,joint=>joint.name=="Prop");
                screen=new GameObject("Controller").transform;
                screen.SetParent(prop,false);
                foreach (var part in parts)
                {
                    var skin=(SkinnedMeshRenderer)part;
                    var joints=skin==original ? originalBones : skin.bones;
                    joints[System.Array.IndexOf(joints,prop)]=screen;
                    skin.bones=joints;
                }
                Held=new GameObject("Operator kit").AddComponent<SkinnedMeshRenderer>();
                Held.transform.SetParent(original.transform,false);
                Held.enabled=false;
                Held.sharedMesh=source.sharedMesh;
                Held.sharedMaterial=paint;
                Held.rootBone=original.rootBone;
                Held.localBounds=original.localBounds;
                // Collapse non-weapon vertices onto the hidden controller without another animation graph.
                var bones=source.bones;
                for (int i=0;i<bones.Length;i++) bones[i]=bones[i].name=="Prop" ? prop : screen;
                Held.bones=bones;
                System.Array.Resize(ref parts,parts.Length+1);
                parts[^1]=Held;
            }

            internal void Present(bool armed)
            {
                if (armed==Armed) return;
                screen.localScale=Vector3.one*(armed ? .0001f : 1);
                Held.enabled=armed;
            }
        }

        internal readonly struct Individual
        {
            internal const int Faces=12, Outfits=4;
            const int Cuts=6, Packs=2*PersonalKit.CrewPackGroups;
            // Look is where face and build come from: the key, or a veteran's lasting number.
            public readonly int Key, Look, Face, Dress, Pack, Dye;
            readonly PersonalKit kit;
            public FieldLoad Load => kit.Load;
            public byte? CrewPackGroup => kit.CrewPackGroup;
            public Special Item => kit.Carried;
            public readonly float Height, Drive, Bias, Curiosity;

            // A first report can keep the provisional key but supply the crew slot.
            public bool Wearing(PersonalKit next) => Load==next.Load && Item==next.Carried &&
                kit.CrewPackGroup==next.CrewPackGroup;

            // With .549 turns per key, six neighbours get distinct faces. Steps of six or seven bins vary Rebel hats.
            public static int Head(int key,Faction army=default,int raidSlot=-1)
            {
                int face=(int)(Faces*SampleKey(key,0x8c813aafu,0x3ac9565fu));
                // Each group of four Raider faces wears the four different outfits.
                return army==Faction.FreeTowns && raidSlot>=0 ? face-face%Outfits+raidSlot%Outfits : face;
            }

            public Individual(int key,PersonalKit kit=default,int dyes=1,Faction army=default,int raidSlot=-1,int? look=null)
            {
                Key=key;
                Look=look ?? key;
                Face=Head(Look,army,raidSlot);
                Dress=(int)(Cuts*SampleKey(key,0x2e39dc85u,0x10d39199u));
                Dye=0;
                if (dyes>1)
                {
                    // Across consecutive recruits, trousers repeat after six or more and jackets after nine or more.
                    uint turn=unchecked((uint)key)%18, jacket=(turn+turn/3)%3;
                    Dress=(int)((4*jacket+3*turn)%Cuts);
                    Dye=(int)(turn%dyes);
                }
                this.kit=kit;
                // The key still chooses between the two cuts of a crew pack.
                int bag=(int)(Packs*SampleKey(key,0xbb67ae85u,0x82d98319u));
                if (kit.CrewPackGroup is byte group)
                    bag=bag<PersonalKit.CrewPackGroups ? group : group+PersonalKit.CrewPackGroups;
                // Pack3 and Pack5 need a vest. Load1 folds all stowage.
                if (kit.Load==FieldLoad.NoVest && bag is 3 or 5) bag=kit.CrewPackGroup ?? 0;
                Pack=kit.Load==FieldLoad.NoPack ? 0 : bag;
                Height=Mathf.Lerp(Person.MinHeight,Person.MaxHeight,SampleKey(Look,0x5e63152fu,0x76a5de43u));
                // Choose mannerisms independently of the uniform.
                uint bits=PersonalKit.MixKey(unchecked((uint)key));
                Drive=(bits&255)*(2f/255)-1;
                // A separate rotation gives two to four of each lead foot in any six recruits.
                Bias=2*SampleKey(key,0x47b5481du,0x10000000u)-1;
                Curiosity=((bits>>16)&255)*(2f/255)-1;
            }

            // What he wears is settled once his army is known.
            public Individual Dyed(int dyes,Faction army,int raidSlot) => new(Key,kit,dyes,army,raidSlot,Look);

            // Mean dressed width / overview width in the shared standing pose (FORMULAS).
            public float Width => Dress switch
            {
                1 => 1.008f, 2 => 1.043f, 3 => 1.014f, 4 => 1.027f, 5 => 1.011f, _ => 1.018f
            };

            // Face zero is the basis. The other faces may share one layer per outfit.
            internal static int Outfit(int face) => face==0 ? 0 : (face-1)%Outfits+1;

            // Each mesh shares channel indices. Each renderer owns its weights.
            sealed class Channels
            {
                public readonly int[] Face,Shared,Dress,Pack,Load,Item;

                public Channels(Mesh mesh)
                {
                    int[] Indices(string kind,int count)
                    {
                        var indices=new int[count];
                        indices[0]=-1; // The role's default is the basis shape.
                        for (int i=1;i<count;i++) indices[i]=Shape(mesh,kind+i);
                        return indices;
                    }
                    Face=Indices("Face",Faces);
                    Shared=Indices("FacePart",Outfits+1);
                    Dress=Indices("Dress",Cuts);
                    Pack=Indices("Pack",Packs);
                    Load=Indices("Load",(int)FieldLoad.NoVest+1);
                    Item=Indices("Special",(int)Special.Rope+1);
                }
            }

            static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh,Channels> channels=new();
            static Channels For(Mesh mesh) => channels.GetValue(mesh,m=>new Channels(m));
            internal static void Prepare(Mesh mesh) => For(mesh);

            public void Wear(SkinnedMeshRenderer skin,Individual previous)
            {
                var c=For(skin.sharedMesh);
                ChangeFace(skin,previous.Face,Face);
                Change(skin,c.Dress,previous.Dress,Dress);
                Change(skin,c.Pack,previous.Pack,Pack);
                Change(skin,c.Load,(int)previous.Load,(int)Load);
                Change(skin,c.Item,(int)previous.Item,(int)Item);
            }

            internal static void ChangeFace(SkinnedMeshRenderer skin,int old,int next)
            {
                if (old==next) return;
                var c=For(skin.sharedMesh);
                Change(skin,c.Face,old,next);
                Change(skin,c.Shared,Outfit(old),Outfit(next));
            }

            public void SetPackDown(SkinnedMeshRenderer skin,bool down)
            {
                var c=For(skin.sharedMesh);
                Change(skin,c.Pack,down ? Pack : 0,down ? 0 : Pack);
                int fold=c.Load[(int)FieldLoad.NoPack];
                if (fold>=0) skin.SetBlendShapeWeight(fold,down ? 100 : 0);
            }

            static void Change(SkinnedMeshRenderer skin,int[] indices,int old,int next)
            {
                if (old==next) return;
                if (indices[old]>=0) skin.SetBlendShapeWeight(indices[old],0);
                if (indices[next]>=0) skin.SetBlendShapeWeight(indices[next],100);
            }

            internal static int Shape(Mesh mesh,string name)
            {
                int index=mesh.GetBlendShapeIndex(name);
                if (index>=0) return index;
                // An importer may retain the FBX deformer prefix.
                string suffix="."+name;
                for (int i=0;i<mesh.blendShapeCount;i++)
                    if (mesh.GetBlendShapeName(i).EndsWith(suffix,System.StringComparison.Ordinal)) return i;
                return -1;
            }
        }

        internal static void FitUniform(Figure f,Individual previous)
        {
            f.Pair?.Fit(f.Person);
            f.Medic?.Reset(f,previous);
            var primary=f.Pair?.Launcher ?? f.Magazine;
            primary?.Detach(false);
            primary?.Deploy(0);
            f.Pair?.Rifle.Detach(false);
            foreach (var renderer in f.Renderers)
                if (renderer is SkinnedMeshRenderer skin) f.Person.Wear(skin,previous);
            if (f.RaidSlot>=0) FitGoggles(f,previous.Face);
            f.Colour();
            if (previous.Height!=f.Stature) f.Body.localScale=Vector3.one*f.Stature;
        }

        static void FitGoggles(Figure f,int previousFace)
        {
            bool down=Landscape.DaylightFactor==0;
            foreach (var part in f.Renderers)
            {
                if (part is not SkinnedMeshRenderer skin) continue;
                var mesh=skin.sharedMesh;
                int lead=f.RaidSlot==0 ? Individual.Shape(mesh,"Lead") : -1;
                if (lead>=0) skin.SetBlendShapeWeight(lead,100);
                // A replacement can wear a different mount on the same mesh.
                if (f.GogglesDown) Set(previousFace,0);
                if (down) Set(f.Person.Face,100);

                void Set(int face,float weight)
                {
                    int index=Individual.Shape(mesh,lead>=0 ? "GogglesDownLead" : "GogglesDown"+face);
                    if (index<0) index=Individual.Shape(mesh,"GogglesDown");
                    if (index>=0) skin.SetBlendShapeWeight(index,weight);
                }
            }
            f.GogglesDown=down;
        }

        // A figure dressed again as the same man keeps the look he has.
        internal static void Dress(Figure f,int key,PersonalKit kit,int? look=null)
        {
            var previous=f.Person;
            f.Person=new Individual(key,kit,f.Dyes?.Length ?? 1,f.Army,f.RaidSlot,
                look ?? (f.Renderers!=null && previous.Key==key ? previous.Look : key));
            f.Stature=f.Person.Height;
            if (f.Renderers!=null) FitUniform(f,previous);
        }

        static void Outfit(Figure f,int key,PersonalKit kit,int? look=null)
        {
            Dress(f,key,kit,look);
            f.Phase=MotionPhase(key);
            f.Listening=0;
            f.Retake=f.Signal=0;
            f.Distant=default;
            f.OverviewFrame=-1;
            // Reset on replacement only. Culling preserves falls, tasks and gestures.
            f.Placed=f.WindowBlend=f.Called=f.Leads=f.Fired=false;
            f.ClipName=null;
            f.Act=null;
            f.Hit=default;
            f.Wound=default;
            f.Fall?.Reset();
            f.Action=default;
            f.Operator?.Present(false);
            f.Load=default;
            f.Helping=f.Shouldered=f.CarryHidden=false;
            f.Velocity=f.Trend=default;
            f.TuckWeight=f.Rise=f.RiseVelocity=f.SmokeWeight=0;
            f.ActionUntil=0;
            f.ActionFacing=f.RifleFacing=Vector2.zero;
            f.Transfer=f.Peek=0;
        }

        // Who takes the spade, who the mallet and who works with his hands. The same man keeps to it.
        static string WorkTake(in Motion pose,float seed) => pose.Labour switch
        {
            Labour.Dig=>"Dig",
            // Somebody has to fill the bags and drive in the pickets.
            Labour.Bags when !pose.Indoors && seed>.7f=>"Dig",
            Labour.Wire or Labour.Build when seed>.63f=>"Build",
            _=>"Work"
        };

        const float KneeDepth=1f/3;
        // A tired crawl can fall below the idle threshold. Only moving duties count that travel.
        static bool SlowCrawl(in Motion pose,float speed) =>
            speed>0 && !pose.Aiming && pose.Pose is Duty.Moving or Duty.Returning or Duty.SeekingShelter;

        const float MaxStepSquared=1.44f;

        static bool Fallen(in Motion pose) => pose.Dead || pose.Health==Condition.Unable && !pose.Crawling ||
            pose.Pose==Duty.Evacuated || pose.Diving && pose.Blast.Push>0;
        // Whoever was treated where he fell stays lying that way until his helper is done.
        static bool Fallen(Figure f,in Motion pose) => Fallen(pose) || pose.Tended && f.Hit.Fallen && pose.Speed==0;
        static bool GuardWound(in Motion pose) => pose.Health==Condition.Injured && !pose.Ducked &&
            !pose.Helping && !pose.Throwing && !pose.Aiming && !pose.Diving &&
            pose.Pose is not (Duty.Working or Duty.Carrying or Duty.Assisting or Duty.Evacuated);
        // A shell can change the floor under a motionless man, even on a paused camera cut.
        static float VerticalTravel(bool continuous,float dt,in Motion pose) =>
            continuous && !(pose.Stance==Stance.Prone && pose.Speed==0 && !pose.Indoors) ?
                dt*(2.1f+pose.Speed*.68f) : float.PositiveInfinity;

        // Preserve the last rig sample on a paused zoom. Continue a stride only on consecutive samples.
        internal struct DistantMotion
        {
            public int NextPass;
            public Vector2 Position;
            public float Clock, Cycle, Level, Sway, Turning, Seated;
            // Which of the far man's meshes he is drawn with (FarBend).
            public int Shape;
            public Takes.Use Rest;
            public bool Follows(int pass,float phase,float dt,Vector2 point) =>
                NextPass==pass && phase>=Clock && phase-Clock<=dt+Skirmish.Step &&
                (point-Position).sqrMagnitude<MaxStepSquared;
        }

        Matrix4x4 DistantPose(Figure f,in Motion pose,float floor,float phase,float dt)
        {
            const float crouch=.72f, prone=.17f;
            ref var last=ref f.Distant;
            if (f.Placed)
            {
                last.NextPass=wearPass;
                last.Clock=f.PosedPhase;
                last.Position=f.Point;
                last.Cycle=f.Phase;
                last.Turning=0;
                last.Rest=f.Act?.AtRest ?? 0;
                last.Seated=last.Rest==Takes.Use.Sit ? 1 : 0;
                last.Level=f.Act?.Depth ?? 0;
                last.Sway=f.Speed>.22f && last.Level<=KneeDepth ? 1 : 0;
            }
            bool continuous=last.Follows(wearPass,phase,dt,pose.Position);
            bool fallen=Fallen(f,pose);
            if (fallen || f.Hit.Fallen) ObserveFall(f,pose,fallen,dt,continuous);
            var point=pose.Position;
            var room=pose.Building>=0 ? game.Structures[pose.Building] : null;
            bool window=PlaceAtPost(f,pose,room,fallen,continuous,dt,ref point);
            StepsAt(room,point,pose,fallen,ref floor);
            float travel=VerticalTravel(continuous,dt,pose);
            // A close-up landing owns its saved contact patch through a zoom change.
            var surface=fallen ? contactPlane : (f.Fall?.Surface ?? contactPlane);
            if (room==null && f.SampleWeight>0)
                floor=surface.WalkHeight(game.Map,point.World(floor),f.SampleWeight,f.DisplayPoint.y,travel,land.Trenches);
            else floor=Mathf.MoveTowards(f.DisplayPoint.y,floor,travel);
            f.DisplayPoint=point.World(floor);

            f.WindowBlend=window;
            f.Helping=!fallen && pose.Helping;
            var cue=new Performer.Cue { Take=Orders(f,pose,point,dt,false), Fresh=!continuous, Dt=dt };
            var aim=pose.ActionFacing.sqrMagnitude>.5f && (!window || pose.Aiming) ? pose.ActionFacing : pose.DisplayFacing;
            DirectBody(ref cue,f,pose,aim);
            cue.Ordered|=f.GuardAid;
            float level=Performer.Overview(f,cue,pose.Speed);
            float seated=last.Rest==Takes.Use.Sit ? 1 : 0;
            bool low=level>KneeDepth;
            if (window) last.Level=level;
            float sway=low ? 0 : Mathf.InverseLerp(.12f,1.36f,pose.Speed);
            if (!continuous)
            {
                last.Cycle=f.Phase;
                last.Level=level;
                last.Seated=seated;
                last.Sway=sway;
            }
            else if (dt>0)
            {
                last.Seated=Mathf.MoveTowards(last.Seated,seated,dt*3);
                last.Level=Mathf.MoveTowards(last.Level,level,dt*(fallen ? 1.9f : 1.14f)/(1-prone));
                last.Sway=Mathf.MoveTowards(last.Sway,sway,dt*6);
                if (last.Sway>0 || low)
                    last.Cycle=Mathf.Repeat(last.Cycle+Vector2.Distance(pose.Position,last.Position)/
                        (low && DistantSoldiers.CrawlStride>0 ? DistantSoldiers.CrawlStride*f.Stature : 2*StepLength(pose,low,f.Stature)),1);
            }
            last.Clock=phase;
            last.NextPass=wearPass+1;
            last.Position=pose.Position;
            var bearing=f.Bearing;
            var draw=f.DisplayPoint;
            ref var hit=ref f.Hit;
            if (fallen && hit.Lift>0)
            {
                // Use the rig's flight clock and cleared lane without sampling bones.
                float age=(game.Ticks-hit.FallTick+tickFraction)*Skirmish.Step;
                hit.Asleep|=!continuous || age>=hit.Duration;
                if (hit.Asleep)
                {
                    last.Level=1;
                    draw+=hit.Away*hit.Overrun;
                }
                else
                {
                    float t=Mathf.Clamp01(age/hit.Duration);
                    float from=hit.FromProne ? 1 : hit.Low ? KneeDepth : 0;
                    last.Level=Mathf.Lerp(from,1,Mathf.SmoothStep(0,1,t));
                    draw=hit.Start+hit.Drift(t);
                    draw.y=Mathf.Lerp(hit.Start.y,floor,t)+hit.Lift*hit.Duration*t*(1-t);
                    bearing*=Quaternion.AngleAxis(hit.Roll(t),Vector3.forward);
                }
            }
            float down=Mathf.InverseLerp(KneeDepth,1,last.Level);
            // The bent meshes are for a man at rest in his height, standing, on a knee or lying. On the way from one
            // to another, seated or felled, the standing one is squashed and tipped.
            last.Shape=FarBend.Standing;
            if (groups.Overview.Posed && !fallen && last.Seated==0)
            {
                bool steps=last.Sway>.08f;
                if (last.Level==0) { if (steps) last.Shape=Moment(FarBend.Walking,6,last.Cycle); }
                else if (last.Level==KneeDepth) last.Shape=steps ? Moment(FarBend.Creeping,4,last.Cycle) : FarBend.Kneeling;
                else if (last.Level==1) last.Shape=pose.Speed>0 && (pose.Crawling || SlowCrawl(pose,pose.Speed)) ?
                    Moment(FarBend.Crawling,4,last.Cycle) : FarBend.Lying;
            }
            bool posed=last.Shape!=FarBend.Standing;
            float stature=posed ? 1 : Mathf.Lerp(Mathf.Lerp(1,crouch-.2f*last.Seated,last.Level/KneeDepth),prone,down);
            if (down>0 && room==null)
            {
                if (f.SampleTilt.w==0)
                    surface.Sample(game.Map,f.DisplayPoint,false,f.SampleWeight,true);
                bearing=Quaternion.Slerp(Quaternion.identity,f.ProneTilt(surface),down)*bearing;
            }
            if (last.Sway>0 && !posed)
            {
                // One weight transfer per stride, one compression per footfall.
                float side=Mathf.Cos(last.Cycle*(2*Mathf.PI));
                bearing*=Quaternion.AngleAxis(1.35f*side*last.Sway,Vector3.forward);
                stature+=.021f*(1-2*side*side)*last.Sway;
            }
            Debug.Assert(stature>0 && float.IsFinite(stature) && float.IsFinite(f.DisplayPoint.y));
            if (GuardWound(pose))
            {
                float load=.5f-.5f*Mathf.Cos(last.Cycle*2*Mathf.PI)*last.Sway;
                bearing*=Quaternion.Euler(-13*(1-down),0,Mathf.Sign(f.Person.Bias)*(7+7*load));
            }
            if (fallen && pose.Health==Condition.Unable && !pose.Unconscious && !pose.BeingDragged)
                stature+=down*(.085f+.041f*Mathf.Sin(phase*2.4f+f.Phase*6));
            var matrix=Matrix4x4.TRS(draw,bearing,new Vector3(f.Person.Width,stature,1)*f.Stature);
            if (down>0 && !posed)
            {
                // Pivot at the mesh's .94 m hip. The two landing clips in Art/rig.py face opposite ways.
                bool onBack=fallen && !f.Hit.FaceDown;
                Vector4 back=bearing*Vector3.forward*(f.Stature*down);
                float reach=onBack ? 1-prone : prone-1;
                matrix.SetColumn(1,matrix.GetColumn(1)+back*reach);
                matrix.SetColumn(3,matrix.GetColumn(3)+back*((onBack ? -.15f : .23f)-.94f*reach));
            }
            // At full contact the spine must extend farther along the ground than it rises.
            Debug.Assert(posed || down<1 || matrix.MultiplyVector(Vector3.up).Ground().sqrMagnitude>matrix.m11*matrix.m11);
            return matrix;

            static int Moment(int first,int moments,float cycle) => first+(int)(cycle*moments)%moments;
        }
    }
}
