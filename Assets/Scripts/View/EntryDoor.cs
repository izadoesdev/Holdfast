using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Only observed crossings drive the entrance. Neither a reservation,
        // a change of window nor someone out of sight can move it.
        // Forced by attackers, it flies open and hangs there until the occupants prop it shut.
        internal sealed class EntryDoor
        {
            readonly Building house;
            readonly List<EntryDoor> moving;
            readonly Transform leaf, mate;
            readonly Vector3 closed, slide;
            readonly Quaternion heading;
            DoorMotion motion;
            public float Open => motion.Open;
            bool hidden;

            public EntryDoor(FieldView view,Building b,Mesh mesh)
            {
                house=b;
                moving=view.movingDoors;
                var s=b.Data;
                heading=b.Body.rotation;
                // A house door swings out over the step, clear of the cross hall.
                // The larger paired doors run inside the existing outer shutters.
                closed=b.Body.TransformPoint(s.HasPorch ? -s.DoorHalfWidth : 0,s.Floor,
                    -s.Half.y+(s.HasPorch ? -.075f : .27f));
                leaf=Panel();
                if (!s.HasPorch)
                {
                    mate=Panel();
                    mate.localScale=new Vector3(-1,1,1);
                    slide=heading*Vector3.right*(s.DoorHalfWidth*.64f);
                }

                Transform Panel()
                {
                    var panel=new GameObject(mesh.name);
                    var part=panel.transform;
                    // Keep the moving mesh outside the static shell deformation.
                    part.SetParent(b.Body.parent,false);
                    part.SetPositionAndRotation(closed,heading);
                    panel.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=panel.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=b.Paint;
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    // The cutaway keeps the moving bottom rail at wall height.
                    view.PrepareCut(b,renderer,false);
                    return part;
                }
            }

            public void Pass(in Motion pose)
            {
                motion.Pass(house.Data,pose);
                if (motion.Active) Wake();
            }

            void Wake()
            {
                if (!moving.Contains(this)) moving.Add(this);
            }

            public void Damage()
            {
                if (house.Data.DoorForced) Wake();
                bool hide=!house.Data.DoorHangs;
                if (hidden!=hide)
                {
                    hidden=hide;
                    leaf.gameObject.SetActive(!hide);
                    if (mate) mate.gameObject.SetActive(!hide);
                }
            }

            public bool Move(float now,float elapsed)
            {
                bool forced=house.Data.DoorForced;
                if (!motion.Step(now,elapsed,forced)) return motion.Active || forced;
                float t=motion.Open;
                // As it was built: a fallen house no longer counts its porch.
                if (!mate) leaf.rotation=heading*Quaternion.Euler(0,103*t,0);
                else
                {
                    leaf.position=closed+slide*t;
                    mate.position=closed-slide*t;
                }
                return motion.Active;
            }
        }

        internal struct DoorMotion
        {
            internal const float ForceTime=1f/9;
            float request,amount,closeAt;
            internal bool Active => request>0 || amount>0;
            internal float Open => Mathf.SmoothStep(0,1,amount);

            public void Pass(Structure s,in Motion pose)
            {
                if (!pose.CrossingDoor || pose.Health is Condition.Unable or Condition.Dead) return;
                var point=s.ToLocal(pose.Position);
                point.y+=s.Half.y;
                // Leave enough clearance even if a person first becomes visible
                // halfway through the opening or several ticks ran in one frame.
                // Sliding leaves need no swing clearance. Their sentries
                // start the outward walk immediately beside the opening.
                float distance=point.magnitude;
                if (distance>=1.95f) return;
                float clearance=s.HasPorch ? Mathf.InverseLerp(1.95f,.85f,distance)
                    : Mathf.InverseLerp(.85f,.4f,distance);
                request=Mathf.Max(request,Mathf.Max(.01f,clearance));
            }

            public bool Step(float now,float elapsed,bool forced=false)
            {
                // Keep the door off the next person's shoulder. Use simulation
                // time for the latch and both strokes, including pause and 4x.
                if (request>0 || forced) closeAt=now+.34f;
                bool opening=now<closeAt;
                if (!opening && amount==0) return false;
                float next=Mathf.Max(request,Mathf.MoveTowards(amount,opening ? 1 : 0,forced ? elapsed/ForceTime : elapsed*(opening ? 3.4f : 1.6f)));
                request=0;
                if (next==amount) return false;
                amount=next;
                return true;
            }
        }

        internal float DoorOpening(Structure b) =>
            (uint)b.Id<(uint)buildings.Count && buildings[b.Id].Data==b ? buildings[b.Id].Entry?.Open ?? 0 : 0;

        internal float doorTime;
        int doorRevision=-1;
        readonly List<EntryDoor> movingDoors=new();
        readonly Dictionary<(string style,float halfWidth,float height,float sash,bool bazaar),Mesh> doorPanels=new();

        void MoveDoors(float tick)
        {
            float now=tick*Skirmish.Step;
            float elapsed=Mathf.Max(0,now-doorTime);
            doorTime=now;
            // Stage and breach changes invalidate the shell even on a closed door.
            if (doorRevision!=game.Map.SightRevision)
            {
                doorRevision=game.Map.SightRevision;
                foreach (var b in buildings.Live) b.Entry?.Damage();
            }
            for (int i=movingDoors.Count-1;i>=0;i--)
                if (!movingDoors[i].Move(now,elapsed)) movingDoors.RemoveAt(i);
        }

        void ClearDoors()
        {
            foreach (var panel in doorPanels.Values) Object.Destroy(panel);
            doorPanels.Clear();
            movingDoors.Clear();
        }

        EntryDoor FitDoor(Building b)
        {
            doorRevision=-1;
            if (movingDoors.Capacity==0) movingDoors.Capacity=game.Structures.Count;
            var s=b.Data;
            string style=s.Plan==null ? s.Model : s.HasPorch ? "Shop" : s.Plan.wall=="timber" ? "Barn" : "Industrial";
            float w=s.DoorHalfWidth, h=s.DoorHeight, sash=s.DoorSashX;
            var key=(style,w,h,sash,UsesBazaar(s));
            if (!doorPanels.TryGetValue(key,out var mesh))
            {
                kit.Start(DistrictGrid(s));
                if (s.HasPorch)
                {
                    // Recessed timber panels, rails, iron straps and latch.
                    float mid=h*.5f, height=h-.02f;
                    kit.Box(s.Model=="Mill" ? Finish.Timber : Finish.Plank,w,mid,0,2*w-.018f,height,.056f);
                    for (int side=-1;side<=1;side+=2)
                    {
                        kit.Box(Finish.Wood,w+side*(w-.067f),mid,0,.11f,height,.083f);
                        kit.Box(Finish.Log,w,mid+side*.722f,0,2*w-.025f,.156f,.085f);
                        kit.Box(Finish.Steel,w*.43f,mid+side*.722f,-.051f,w*.86f,.056f,.019f);
                    }
                    kit.Box(Finish.Wood,w,.92f,0,2*w-.031f,.1f,.074f);
                    kit.Box(Finish.Steel,2*w-.14f,.99f,0,.052f,.19f,.102f);
                    kit.Box(Finish.Alloy,2*w-.19f,1,-.077f,.14f,.028f,.037f);
                }
                else
                {
                    // Cut a real opening over each front post. The two halves
                    // share one mesh and part just far enough for a person.
                    bool barn=style=="Barn";
                    var panel=barn ? Finish.Plank : Finish.Cargo;
                    var rim=barn ? Finish.Wood : Finish.Steel;
                    float top=h-.01f, left=sash-.35f, right=sash+.35f;
                    kit.Box(panel,w*.5f,.445f,0,w-.01f,.87f,.057f);
                    kit.Box(panel,w*.5f,(top+1.78f)*.5f,0,w-.01f,top-1.78f,.057f);
                    kit.Box(rim,left*.5f,1.33f,0,left-.01f,.9f,.073f);
                    kit.Box(rim,(w+right)*.5f,1.33f,0,w-right-.01f,.9f,.073f);
                    kit.Box(rim,w*.5f,.85f,0,w-.012f,.076f,.09f);
                    kit.Box(rim,w*.5f,1.81f,0,w-.012f,.076f,.09f);
                    kit.Box(Finish.Steel,.061f,top*.5f,0,.072f,top-.02f,.081f);
                    kit.Box(Finish.Alloy,.11f,1.13f,-.072f,.038f,.32f,.067f);
                }
                mesh=Bake(kit,style+" door");
                doorPanels.Add(key,mesh);
            }
            return new EntryDoor(this,b,mesh);
        }
    }
}
