using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using Ring=System.ValueTuple<float,float,float,float>;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The skins have continuous, blended sleeves and trousers. Moving the
        // lower joint by itself would stretch those triangles across the field.
        // Fold them into the joint and draw a closed section of the same kit.
        readonly Dictionary<int,Mesh> casualtyParts=new(8);

        internal void DrawLosses()
        {
            foreach (var f in performing)
                if (f.Hit.Dead && f.Hit.Loss!=LostLimb.None && f.Shown && !f.CarryHidden)
                    f.Fall.DrawLoss(f,this);
        }

        internal bool DetachedContact(int key,out Vector3 point)
        {
            foreach (var f in performing)
                if (f.Hit.Dead && f.Shown && !f.CarryHidden && f.Missing<=0 && f.Person.Key==key)
                    return f.Fall.DetachedContact(out point);
            point=default;
            return false;
        }

        internal sealed partial class FallDynamics
        {
            // Only the detached piece has its own flight. Use the field's existing
            // impact trace, with a separate patch so it cannot replace the body's.
            static readonly LandingSurface impact=new();
            FieldEffects.Debris flight;
            LostLimb lost;
            bool lowerLeg,retrieved,settled;
            int joint;
            Transform folded;
            Vector3 unfold,origin,velocity,axis,partA,partB;

            public void Restore()
            {
                if (folded) folded.localScale=unfold;
                folded=null;
            }

            void Separate(Figure f,Battlefield map)
            {
                if (retrieved) return;
                float scale=f.Stature;
                float age=f.Hit.Age;
                float radius=.073f*scale;
                if (lost!=f.Hit.Loss)
                {
                    lost=f.Hit.Loss;
                    lowerLeg=lost is LostLimb.LeftLeg or LostLimb.RightLeg;
                    bool left=lost is LostLimb.LeftLeg or LostLimb.LeftArm;
                    joint=lowerLeg ? left ? Takes.ShinL : Takes.ShinR : left ? Takes.ForearmL : Takes.ForearmR;
                    var start=f.Act.At(joint);
                    axis=(f.Act.At(joint+1)-start).normalized;
                    origin=start+axis*((lowerLeg ? .225f : .185f)*scale);
                    var outward=Turn.Rot(f.Act.Facing,left ? Vector3.right : Vector3.left);
                    velocity=outward*(2.15f+.46f*f.Person.Bias)+f.Hit.Away*.9f+Vector3.up*1.15f;
                    if (age>=Sleep || f.LastRoom>=0) velocity=outward*.4f;
                    flight=new FieldEffects.Debris(map,impact,origin,velocity,9.81f,radius,2,.48f);
                }
                // Pickup gathers the piece. No later turn or interruption can
                // leave a second copy at the point where he was last carried.
                retrieved=f.Hit.Carried;
                if (retrieved) return;
                settled=age>=flight.Stop || f.LastRoom>=0 || age>=2;
                var centre=Inside(flight.Where(origin,velocity,9.81f,Mathf.Min(age,2)),radius);
                var normal=Surface.Normal(centre,.14f);
                var flat=Vector3.ProjectOnPlane(velocity,normal).normalized;
                float t=settled ? 1 : Mathf.SmoothStep(0,1,age/Mathf.Max(.01f,flight.Hit));
                var half=Vector3.Slerp(axis,flat,t)*((lowerLeg ? .225f : .185f)*scale);
                float floor=Mathf.Max(Surface.Floor(centre+half)-half.y,Surface.Floor(centre-half)+half.y)+radius;
                centre.y=settled ? floor : Mathf.Max(centre.y,floor);
                partA=centre-half;
                partB=centre+half;
            }

            public bool DetachedContact(out Vector3 point)
            {
                point=default;
                if (lost==LostLimb.None || retrieved || !settled) return false;
                point=(partA+partB)*.5f;
                point.y=Surface.Floor(point);
                return true;
            }

            public void DrawLoss(Figure f,FieldView view)
            {
                if (lost==LostLimb.None) return;
                bool left=lost is LostLimb.LeftArm or LostLimb.LeftLeg;
                float scale=f.Stature;
                var hinge=f.Act.Bone(joint);
                if (!folded)
                {
                    folded=hinge;
                    unfold=hinge.localScale;
                    hinge.localScale=unfold*.0001f;
                }

                var material=f.Renderers[0];
                var paint=view.fade;
                material.GetPropertyBlock(paint);
                var draw=new RenderParams(material.sharedMaterial) {
                    matProps=paint, receiveShadows=true, shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On
                };
                Vector3 a=default;
                Quaternion rotation=default;
                if (!retrieved)
                {
                    a=partA;
                    var axis=(partB-a).normalized;
                    var normal=Surface.Normal((a+partB)*.5f,.14f);
                    var right=Vector3.ProjectOnPlane(normal,axis);
                    if (right.sqrMagnitude<.0001f) right=Vector3.ProjectOnPlane(Vector3.right,axis);
                    float air=settled ? 0 : Mathf.InverseLerp(.095f,.22f,
                        Mathf.Min(a.y-Surface.Floor(a),partB.y-Surface.Floor(partB))/scale);
                    rotation=Quaternion.LookRotation(Vector3.Cross(right,axis),axis)*
                        Quaternion.AngleAxis((left ? 1 : -1)*(air*f.Hit.Age*495)+(left ? 0 : 180),Vector3.up);
                    int garment=(int)Garment(f,lowerLeg);
                    var section=view.SectionMesh(lowerLeg ? -garment-1 : garment+1);
                    if (material is SkinnedMeshRenderer skin) draw.rendererShaderUserValue=skin.GetShaderUserValue();
                    Draw(section,Matrix4x4.TRS(a,rotation,Vector3.one*scale));
                    draw.rendererShaderUserValue=0;
                }

                // Both ends close over an uneven, dark wet edge. Reuse the
                // source paint block so a lost contact fades as one figure.
                paint.SetColor(WearColor,new Color(.78f,.4f,.35f,f.Opacity));
                paint.SetFloat(WearGloss,.59f);
                var cap=view.SectionMesh(0);
                var size=Vector3.one*((lowerLeg ? .09f : .074f)*scale);
                var at=hinge.position;
                var end=Quaternion.FromToRotation(Vector3.up,at-hinge.parent.position);
                Draw(cap,Matrix4x4.TRS(at,end,size));
                if (!retrieved) Draw(cap,Matrix4x4.TRS(a,rotation*Quaternion.Euler(180,0,0),size));
                paint.Clear();

                // A fading body wears two materials. Its lost limb has to match.
                void Draw(Mesh mesh,Matrix4x4 place)
                {
                    var solid=draw.material;
                    Graphics.RenderMesh(draw,mesh,0,place);
                    if (!view.SeeThrough(solid)) return;
                    draw.material=view.VeilOf(solid);
                    Graphics.RenderMesh(draw,mesh,0,place);
                    draw.material=solid;
                }
            }
        }

        // Every army's sheet has one flat square of each fabric along its top
        // edge, in this order: FABRICS in Art/uniform.py.
        enum Fabric { Cloth, Sleeve, Cover, Rail, Gear, Pack, Web, Roll, Glove, Sling, Boot, Shaft, Weapon, Sole, Skin, Wound }

        static Fabric Garment(Figure f,bool leg)
        {
            if (f.Army!=Faction.FreeTowns) return leg ? Fabric.Cloth : Fabric.Sleeve;
            // Rebels wear three jackets and two pairs of trousers between them (FTWear in Art/kit.py).
            int dress=f.Person.Dress;
            if (leg) return dress%2==0 ? Fabric.Cloth : Fabric.Web;
            return (dress%3) switch { 0=>Fabric.Sleeve, 1=>Fabric.Roll, _=>Fabric.Pack };
        }

        // One mesh per visible garment, reused across both companies and
        // all LODs. +Y from elbow/knee to hand/boot, +Z toward the toe.
        Mesh SectionMesh(int key)
        {
            if (casualtyParts.TryGetValue(key,out var piece)) return piece;
            using var points=ListPool<Vector3>.Get(out var vertices);
            using var coords=ListPool<Vector2>.Get(out var uv);
            using var indices=ListPool<int>.Get(out var faces);
            // The sleeve has 16 rings and 12 connecting strips.
            const int n=12, maxVertices=16*(n+1);
            vertices.Capacity=Mathf.Max(vertices.Capacity,maxVertices);
            uv.Capacity=Mathf.Max(uv.Capacity,maxVertices);
            faces.Capacity=Mathf.Max(faces.Capacity,12*n*6);
            if (key==0)
            {
                // Radius-relative. A recessed centre and frayed outer rim
                // hide the tapered garment even at a steep inspection angle.
                Wrap(Fabric.Wound,stackalloc Ring[]{(-.78f,.42f,.42f,0),(-.43f,.99f,.98f,0),(.05f,1,.96f,0),(.36f,.8f,.84f,0),(.18f,.23f,.29f,0)});
                Wrap(Fabric.Wound,stackalloc Ring[]{(.18f,.23f,.29f,0),(.29f,.005f,.005f,0)});
            }
            else if (key<0)
            {
                Wrap((Fabric)(-key-1),stackalloc Ring[]{(0,.079f,.085f,0),(.09f,.077f,.08f,0),(.18f,.086f,.095f,0),(.27f,.073f,.078f,0),(.32f,.077f,.08f,0)});
                Wrap(Fabric.Cloth,stackalloc Ring[]{(.286f,.08f,.085f,0),(.317f,.082f,.09f,0),(.337f,.071f,.079f,0)});
                Wrap(Fabric.Boot,stackalloc Ring[]{(.332f,.07f,.078f,0),(.406f,.069f,.089f,.009f),(.439f,.073f,.133f,.052f),(.493f,.07f,.14f,.054f)});
                Wrap(Fabric.Sole,stackalloc Ring[]{(.49f,.07f,.14f,.054f),(.519f,.071f,.14f,.054f),(.52f,.002f,.003f,.054f)});
            }
            else
            {
                Wrap((Fabric)(key-1),stackalloc Ring[]{(0,.068f,.072f,0),(.08f,.076f,.078f,0),(.165f,.062f,.071f,0),(.234f,.057f,.058f,0),(.26f,.046f,.05f,0)});
                Wrap(Fabric.Sleeve,stackalloc Ring[]{(.233f,.061f,.063f,0),(.26f,.058f,.061f,0),(.278f,.04f,.046f,0)});
                Wrap(Fabric.Glove,stackalloc Ring[]{(.27f,.036f,.043f,0),(.325f,.029f,.052f,.006f),(.37f,.03f,.045f,.011f),(.4f,.017f,.04f,.034f),(.404f,.001f,.001f,.04f)});
                Wrap(Fabric.Glove,stackalloc Ring[]{(.29f,.01f,.019f,.036f),(.324f,.019f,.02f,.055f),(.36f,.002f,.005f,.066f)});
            }
            piece=new Mesh { name=key==0 ? "Torn edge" : key<0 ? "Boot and gaiter" : "Sleeve and glove" };
            piece.SetVertices(vertices);
            piece.SetUVs(0,uv);
            piece.SetTriangles(faces,0);
            piece.RecalculateNormals();
            piece.RecalculateTangents();
            piece.UploadMeshData(true);
            casualtyParts.Add(key,piece);
            return piece;

            void Wrap(Fabric fabric,System.ReadOnlySpan<(float y,float x,float z,float offset)> rings)
            {
                for (int j=0;j<rings.Length;++j)
                for (int i=0;i<=n;++i)
                {
                    var ring=rings[j];
                    float u=(float)i/n,v=(float)j/(rings.Length-1);
                    float angle=u*2*Mathf.PI;
                    float fray=key==0 ? .095f*Mathf.Sin(5*angle)+.068f*Mathf.Cos(3*angle) : 0;
                    int a=vertices.Count;
                    vertices.Add(new Vector3(ring.x*Mathf.Cos(angle)*(1+fray),ring.y+fray,ring.z*Mathf.Sin(angle)+ring.offset));
                    uv.Add(new Vector2(((int)fabric+.08f+u*.84f)/16,1-(.08f+v*.84f)/16));
                    if (j==0 || i==n) continue;
                    int b=a-n-1;
                    faces.Add(b); faces.Add(a); faces.Add(a+1);
                    faces.Add(b); faces.Add(a+1); faces.Add(b+1);
                }
            }
        }
    }
}
