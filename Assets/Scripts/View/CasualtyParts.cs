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

        internal bool DetachedContact(int key,out Vector3 point)
        {
            foreach (var f in grounded)
                if (f.Hit.Dead && f.Shown && !f.CarryHidden && f.Missing<=0 && f.Person.Key==key)
                    return f.Fall.DetachedContact(out point);
            point=default;
            return false;
        }

        sealed partial class FallDynamics
        {
            int looseRoot=-1,looseTip=-1;
            bool lowerLeg,retrieved;
            float PieceLength => lowerLeg ? .45f : .37f;
            Transform folded;
            Vector3 unfold;

            public bool DetachedContact(out Vector3 point)
            {
                point=default;
                if (looseRoot<0 || retrieved || step<Last) return false;
                point=(Position(looseRoot)+Position(looseTip))*.5f;
                point.y=ground.Floor(point);
                return true;
            }

            public void DrawLoss(Figure f,FieldView view)
            {
                if (looseRoot<0) return;
                bool left=looseRoot<Right;
                var joint=lowerLeg ? (left ? f.Left : f.Right).knee : f.Upper.Bones[left ? 6 : 10];
                if (!folded)
                {
                    folded=joint;
                    unfold=joint.localScale;
                    joint.localScale=unfold*.0001f;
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
                    a=Position(looseRoot);
                    var b=Position(looseTip);
                    var axis=(b-a).normalized;
                    if (axis.sqrMagnitude<.5f) axis=along;
                    // The two end masses supply pitch and yaw. The fabric rolls
                    // free in flight and the boot comes to rest on its side.
                    var normal=ground.Normal((a+b)*.5f,.14f);
                    var right=Vector3.ProjectOnPlane(normal,axis);
                    if (right.sqrMagnitude<.0001f) right=Vector3.ProjectOnPlane(across,axis);
                    float air=step==Last ? 0 : Mathf.InverseLerp(.095f,.22f,
                        Mathf.Min(a.y-ground.Floor(a),b.y-ground.Floor(b))/scale);
                    rotation=Quaternion.LookRotation(Vector3.Cross(right,axis),axis)*
                        Quaternion.AngleAxis((left ? 1 : -1)*(air*f.Hit.Age*495)+(left ? 0 : 180),Vector3.up);
                    int tile=Garment(f,lowerLeg);
                    var section=view.SectionMesh(lowerLeg ? -tile-1 : tile+1);
                    if (material is SkinnedMeshRenderer skin) draw.rendererShaderUserValue=skin.GetShaderUserValue();
                    Graphics.RenderMesh(draw,section,0,Matrix4x4.TRS(a,rotation,Vector3.one*scale));
                    draw.rendererShaderUserValue=0;
                }

                // Both ends close over an uneven, dark wet edge. Reuse the
                // source paint block so a lost contact fades as one figure.
                paint.SetColor(WearColor,new Color(.78f,.4f,.35f,f.Opacity));
                paint.SetFloat(WearGloss,.59f);
                var cap=view.SectionMesh(0);
                var size=Vector3.one*((lowerLeg ? .09f : .074f)*scale);
                var at=joint.position;
                var end=Quaternion.FromToRotation(Vector3.up,at-joint.parent.position);
                Graphics.RenderMesh(draw,cap,0,Matrix4x4.TRS(at,end,size));
                if (!retrieved) Graphics.RenderMesh(draw,cap,0,Matrix4x4.TRS(a,rotation*Quaternion.Euler(180,0,0),size));
                paint.Clear();
            }
        }

        // Art/uniform.py swatch indices. The opposing side uses the same UVs.
        static int Garment(Figure f,bool leg)
        {
            int dress=f.Person.Dress;
            if (leg) return dress is 1 or 3 or 4 ? 24 : 0;
            if (dress is 2 or 4) return 5;
            if (dress is 1 or 5) return f.ModelRole==Role.Drone ? 32 : 24;
            return f.ModelRole switch {
                Role.Medic=>37, Role.Drone or Role.AntiArmor=>33,
                Role.Sniper=>24, _=>32
            };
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
                Wrap(8,stackalloc Ring[]{(-.78f,.42f,.42f,0),(-.43f,.99f,.98f,0),(.05f,1,.96f,0),(.36f,.8f,.84f,0),(.18f,.23f,.29f,0)});
                Wrap(43,stackalloc Ring[]{(.18f,.23f,.29f,0),(.29f,.005f,.005f,0)});
            }
            else if (key<0)
            {
                Wrap(-key-1,stackalloc Ring[]{(0,.079f,.085f,0),(.09f,.077f,.08f,0),(.18f,.086f,.095f,0),(.27f,.073f,.078f,0),(.32f,.077f,.08f,0)});
                Wrap(5,stackalloc Ring[]{(.286f,.08f,.085f,0),(.317f,.082f,.09f,0),(.337f,.071f,.079f,0)});
                Wrap(34,stackalloc Ring[]{(.332f,.07f,.078f,0),(.406f,.069f,.089f,.009f),(.439f,.073f,.133f,.052f),(.493f,.07f,.14f,.054f)});
                Wrap(6,stackalloc Ring[]{(.49f,.07f,.14f,.054f),(.519f,.071f,.14f,.054f),(.52f,.002f,.003f,.054f)});
            }
            else
            {
                Wrap(key-1,stackalloc Ring[]{(0,.068f,.072f,0),(.08f,.076f,.078f,0),(.165f,.062f,.071f,0),(.234f,.057f,.058f,0),(.26f,.046f,.05f,0)});
                Wrap(36,stackalloc Ring[]{(.233f,.061f,.063f,0),(.26f,.058f,.061f,0),(.278f,.04f,.046f,0)});
                Wrap(14,stackalloc Ring[]{(.27f,.036f,.043f,0),(.325f,.029f,.052f,.006f),(.37f,.03f,.045f,.011f),(.4f,.017f,.04f,.034f),(.404f,.001f,.001f,.04f)});
                Wrap(14,stackalloc Ring[]{(.29f,.01f,.019f,.036f),(.324f,.019f,.02f,.055f),(.36f,.002f,.005f,.066f)});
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

            void Wrap(int tile,System.ReadOnlySpan<(float y,float x,float z,float offset)> rings)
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
                    // The patch swatch has white embroidery in its centre.
                    float span=tile==8 ? .21f : .84f;
                    uv.Add(new Vector2((tile%8+.08f+u*span)/8,1-(tile/8+.08f+v*span)/8));
                    if (j==0 || i==n) continue;
                    int b=a-n-1;
                    faces.Add(b); faces.Add(a); faces.Add(a+1);
                    faces.Add(b); faces.Add(a+1); faces.Add(b+1);
                }
            }
        }
    }
}
