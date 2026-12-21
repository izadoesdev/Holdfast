using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Distance increases into a doorway or up a flight. The floor under
        // the pelvis is continuous; the two soles stand on separate boards.
        // Use the observed position, so an exit retraces the same footholds.
        internal readonly struct StepRun
        {
            // Art/interior.py: eleven treads, each cap projects 25 mm and
            // stands 24.5 mm proud. The hall beside the stairs is level.
            const float Run=2.8f/11, Rise=Structure.Upstairs/11;
            public readonly Vector2 Along;
            public readonly float Distance, Offset, Width, Weight, Height;
            readonly float bottom, deck, first, stride, phase;
            readonly bool flight, porch;

            // Hinged doors sit on a concrete step, sliding doors on a slab.
            static float DoorDistance(Structure room,float depth) => depth+room.Half.y+(room.HasPorch ? .48f : .06f);
            static bool ReachedFirstStep(float distance) => distance>=0;

            // The room is reserved out in the yard. Beyond the leg solver's
            // range the boot still crosses the same edge, without a stair rig.
            public static bool OnStructure(Battlefield map,Vector2 foot,int building,float storey)
            {
                if (building<0) return false;
                var room=map.Structures[building];
                return !room.CanAdapt || storey>0 || ReachedFirstStep(DoorDistance(room,room.ToLocal(foot).y));
            }

            public StepRun(Battlefield map,Structure room,Vector2 at,float storey)
                : this(room,at,storey,0,0,map) { }

            public StepRun(Structure room,Vector2 at,float storey,float datum,float yard)
                : this(room,at,storey,datum,yard,null) { }

            StepRun(Structure room,Vector2 at,float storey,float datum,float yard,Battlefield map)
            {
                this=default;
                var local=room.ToLocal(at);
                float up=2.275f-local.y;
                float baseRise=room.HasTerrace && storey>Structure.Upstairs ? Structure.Upstairs : 0;
                if (room.TwoStorey && Mathf.Abs(local.x+.26f)<.34f && up>-.36f && up<3.34f &&
                    Mathf.Abs(baseRise+Mathf.Clamp01(up/2.8f)*Structure.Upstairs-storey)<.65f)
                {
                    flight=true;
                    Along=(room.Doorway-room.Center).normalized;
                    Offset=-.26f-local.x;
                    Width=.34f;
                    Distance=up;
                    first=Run*.5f;
                    // At the indoor pace a crouched step spans two boards.
                    stride=2*Run;
                    Weight=Stroke(up,-.36f,.04f,2.82f,3.34f)*
                        Mathf.SmoothStep(0,1,(Width-Mathf.Abs(Offset))/.2f);
                }
                else
                {
                    porch=room.HasPorch;
                    float into=DoorDistance(room,local.y);
                    float end=porch ? 1.18f : .88f;
                    if (storey>0 || into>=end) return;
                    Along=(room.Center-room.Doorway).normalized;
                    Offset=local.x;
                    Width=room.DoorHalfWidth;
                    Distance=into;
                    stride=porch ? .4f : .48f;
                    first=stride*.5f;
                    Weight=Stroke(into,-.77f,-.2f,end-.55f,end)*
                        Mathf.SmoothStep(0,1,(Width+.2f-Mathf.Abs(Offset))/.22f);
                }
                // A level room needs no terrain probes. Only the doorway meets the yard.
                if (map!=null) datum=map.Natural(room.Center);
                bottom=flight ? datum+room.Floor+baseRise : map!=null ? map.Elevation(at) : yard;
                deck=flight ? bottom+Structure.Upstairs : datum+room.Floor;
                phase=(Distance-first)/stride;
                int i=Mathf.FloorToInt(phase);
                float ramp=Mathf.Lerp(Landing(i),Landing(i+1),phase-i);
                Height=flight ? Mathf.Lerp(datum+room.Floor+storey,ramp,Weight) : ramp;
            }

            // Extend the supporting leg as the other boot comes through.
            // At the changeover the downhill leg needs that reach back.
            public float Transfer => flight ? .062f*Mathf.Cos(2*Mathf.PI*phase)+.015f : 0;

            public float Floor(float distance) => Floor(distance,out _);

            public float Floor(float distance,out bool onStructure)
            {
                bool reached=ReachedFirstStep(distance);
                onStructure=flight || reached;
                if (!reached) return bottom;
                if (flight && distance<2.8f)
                    return bottom+.0245f+Rise*(1+Mathf.FloorToInt(distance/Run));
                return porch && distance<.4f ? deck-.23f : deck;
            }

            float Landing(int i) => Floor(first+i*stride);

            // Stairs are distance-driven, so a clip-based heel strike can
            // sound while a shoe is still above the board. The half-stride
            // boundary below is the same one that changes support in Foot.
            public Beat Strike(float previous,bool swapped)
            {
                if (stride<=0 || Mathf.Abs(Distance-previous)>=stride) return Beat.None;
                int landed=Mathf.FloorToInt(phase+.5f);
                if (Mathf.FloorToInt((previous-first)/stride+.5f)==landed) return Beat.None;
                return ((landed&1)!=0)^swapped ? Beat.Right : Beat.Left;
            }

            // During support the world coordinate is constant. Lift the toe
            // before passing a nosing and clear the heel before descending.
            // No time accumulator or last-frame pin survives a camera cut.
            public Vector2 Foot(bool odd)
            {
                int lead=odd ? 1 : 0;
                int i=2*Mathf.FloorToInt((phase+.5f-lead)*.5f)+lead;
                float t=Mathf.Clamp01(phase-i-.5f);
                if (t==0) return new Vector2(first+i*stride,Landing(i));
                float swing=Mathf.SmoothStep(0,1,(t-.17f)/.66f);
                // The first rise is shorter; at the top the landing comes
                // just below the final cap. Follow the intervening tread.
                float a=Landing(i),mid=Landing(i+1),b=Landing(i+2);
                float ramp=swing<.5f ? Mathf.Lerp(a,mid,2*swing) : Mathf.Lerp(mid,b,2*swing-1);
                float lift=Mathf.Min(.24f,.53f*Mathf.Abs(a-b))*Stroke(t,0,.17f,.83f,1);
                float arc=Mathf.Sin(t*Mathf.PI);
                float y=Mathf.Min(Mathf.Max(mid,Mathf.Max(a,b)),ramp+lift)+.05f*arc*arc;
                return new Vector2(first+(i+2*swing)*stride,y);
            }
        }

        partial struct LiveContact
        {
            // Sample clears the live solver beyond the contact zoom band.
            // Only the pin belongs to the paused pose, never the old floor.
            public Vector3? PalmAnchor
            {
                get => pinned ? anchor : null;
                set
                {
                    if (Palm<=0 || !value.HasValue) return;
                    anchor=value.Value;
                    pinned=true;
                }
            }

            void Approach(Figure f,Battlefield map,Structure room)
            {
                bool following=stepWeight>.5f;
                float previous=steps.Distance;
                stepWeight=0;
                if (room==null || !room.CanAdapt || f.LastPost>=0 || Low || f.WindowBlend) return;
                var at=f.DisplayPoint.Ground();
                steps=new StepRun(map,room,at,f.LastFloor);
                if (steps.Along==Vector2.zero) return;
                // Indoor motion starts out in the yard. Don't climb the full
                // deck at the navigation point several metres before the door.
                if (f.DisplayPoint.y!=steps.Height)
                {
                    f.DisplayPoint.y=steps.Height;
                    f.Body.position=f.DisplayPoint;
                }
                if (!Walking(f)) return;
                stepWeight=steps.Weight*Detail;
                if (stepWeight<=0) return;
                if (stepWeight>.5f && f.Action.AudibleStride)
                {
                    f.Action.Pending&=~(Beat.Left|Beat.Right);
                    if (following) f.Action.Pending|=steps.Strike(previous,f.Person.Bias>0);
                }
                Grade=.27f*stepWeight*Vector2.Dot(steps.Along,f.Feet.Course.Ground());
                f.Feet.Shift+=Vector3.up*(steps.Transfer*stepWeight*f.Stature);
            }

            public bool Tread(Figure f,Vector3 point,out Vector3 at) => Tread(f,point,out at,out _);

            public bool Tread(Figure f,Vector3 point,out Vector3 at,out bool onStructure)
            {
                at=point;
                onStructure=false;
                if (stepWeight<=0) return false;
                at.y=steps.Floor(steps.Distance+Vector2.Dot((point-f.DisplayPoint).Ground(),steps.Along),out onStructure);
                return true;
            }

            void Climb(Figure f)
            {
                var axis=steps.Along.World(0);
                var origin=f.Body.position;
                var pelvis=f.Left.pelvis.position;
                Step(f,f.Left,false,axis,origin,pelvis);
                Step(f,f.Right,true,axis,origin,pelvis);
                // Both gloves are occupied on CrouchWalk. Fold just the
                // protruding elbow against the rail or jamb, about the grip.
                var across=Vector3.Cross(axis,Vector3.up);
                Tuck(f,5,across);
                Tuck(f,9,across);
            }

            void Step(Figure f,Leg leg,bool right,Vector3 axis,Vector3 origin,Vector3 pelvis)
            {
                leg.boot.GetPositionAndRotation(out var ankle,out var angle);
                var goal=ankle;
                var hip=leg.hip.position;
                float side=Mathf.Sign(Vector3.Dot(hip-pelvis,f.Bearing*Vector3.right));
                f.Feet.Place(f,right,side,ref goal,ref angle,origin);
                var mark=steps.Foot(right ^ (f.Person.Bias>0));
                // Keep the gait's yaw and lane. Centre the sole, not the
                // ankle, on each narrow board with a small downhill overhang.
                var flat=Quaternion.FromToRotation(angle*new Vector3(0,-.466f,.885f),Vector3.up)*angle;
                var front=flat*new Vector3(0,.885f,.466f);
                float toe=(.054f*Vector3.Dot(front,axis)+.024f)*f.Stature;
                float along=steps.Distance+Vector3.Dot(goal-f.DisplayPoint,axis);
                var target=goal+axis*(mark.x-toe-along);
                target.y=mark.y+.095f*f.Stature;
                // Keep at least 20 cm of reach in a folded leg, even on
                // the shortest rig at the bottom of its crouch cycle.
                float fold=.04f*f.Stature*f.Stature-(target-hip).Ground().sqrMagnitude;
                if (fold>0) target.y=Mathf.Min(target.y,hip.y-Mathf.Sqrt(fold));
                leg.Save();
                if (FitChain(leg.hip,leg.knee,ankle,Vector3.Lerp(goal,target,stepWeight),leg:true))
                    leg.boot.rotation=Quaternion.Slerp(angle,flat,stepWeight);
            }

            void Tuck(Figure f,int index,Vector3 across)
            {
                var bones=f.Upper.Bones;
                var elbow=bones[index+1];
                var p=elbow.position;
                float side=steps.Offset+Vector3.Dot(p-f.DisplayPoint,across);
                float overlap=Mathf.Abs(side)+.085f*f.Stature-steps.Width;
                if (overlap<=0) return;
                var inward=side<0 ? across : -across;
                var grip=Reach.Glove(elbow,bones[index+2]);
                FitChain(bones[index],elbow,grip,grip,inward,Vector3.Dot(p,inward)+Mathf.Min(.054f,overlap),stepWeight);
            }
        }
    }
}
