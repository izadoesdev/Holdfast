using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The sight of the one man whose eyes the player borrows. While his eye is behind it, the
        // housing makes way (the shape SightOpen, see Art/sights.py) and one pane carries the glass and
        // its aiming mark. For everybody else, and for him from any other place, it stays as it is painted.
        sealed class SightGlass
        {
            // How far off a telescope's axis the ring still hides that the housing is gone, before and
            // behind the relief too. The glass is black before that. A collimator is good from anywhere behind.
            const float Beside=.0115f, Free=.03f, Before=.032f, Behind=.048f, Relief=.077f, Pupil=.0015f;
            // Seconds the glass takes to follow the eye off its axis. The cheek rides on the stock, so a shot
            // carries the eye along: only this share of the kick counts, and slower. Otherwise every shot would
            // show the closed housing for one picture and a burst would be fired into the dark.
            const float Settles=.05f, KickSettles=.15f, KickShare=.4f;
            static readonly int Size=Shader.PropertyToID("_Size"), Light=Shader.PropertyToID("_Light"), Kind=Shader.PropertyToID("_Mark"), From=Shader.PropertyToID("_From");
            static Mesh pane;

            readonly SkinnedMeshRenderer skin;
            readonly int shape;
            readonly GameObject glass;
            readonly Material material;

            Vector3 from;
            readonly float relief,beside;
            // A sight that is a part of the tube goes with it (TUBE in Art/sights.py).
            readonly int tube=-1;

            // `rim` comes from the file of the weapon's loose parts, see `spot` in Art/sights.py: the top of a
            // round glass or the corner of a window, named "Sight", its mark and its exit pupil in tenths of
            // a millimetre.
            internal static SightGlass For(SkinnedMeshRenderer skin,Transform gun,Vector3 cup,Transform rim)
            {
                int shape=rim ? Individual.Shape(skin.sharedMesh,"SightOpen") : -1;
                return shape<0 ? null : new SightGlass(skin,shape,gun,cup,rim);
            }

            SightGlass(SkinnedMeshRenderer skin,int shape,Transform gun,Vector3 cup,Transform rim)
            {
                this.skin=skin;
                this.shape=shape;
                var name=rim.name.Substring(5).Split('_');
                var edge=rim.localPosition-cup;
                float exit=int.Parse(name[1])*1e-4f;
                relief=Relief-edge.z;
                beside=exit>0 ? Beside : Free;
                material=new Material(Resources.Load<Shader>("Field/SightGlass"));
                bool window=Mathf.Abs(edge.x)>1e-4f;
                material.SetVector(Size,new Vector4(window ? Mathf.Abs(edge.x) : edge.y,edge.y,window ? 1 : 0));
                material.SetVector(Light,new Vector4(exit>0 ? exit : 1,relief,Pupil));
                int mark=int.Parse(name[0]);
                material.SetFloat(Kind,mark);
                if (mark==8) tube=Individual.Shape(skin.sharedMesh,"MagazineOut");
                glass=new GameObject("Sight glass") { layer=skin.gameObject.layer };
                glass.transform.SetParent(gun,false);
                // Just inside the rim, which covers its edge.
                glass.transform.localPosition=new Vector3(cup.x,cup.y,rim.localPosition.z-.0005f);
                glass.AddComponent<MeshFilter>().sharedMesh=Pane();
                var renderer=glass.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                glass.SetActive(false);
            }

            internal bool Open => glass.activeSelf;

            internal void Look(Vector3 eye,bool kicks,float dt)
            {
                var at=glass.transform.InverseTransformPoint(eye);
                bool ahead=at.z>.01f;
                if (Open)
                {
                    if (kicks) at=Vector3.Lerp(new Vector3(0,0,relief),at,KickShare);
                    at=Vector3.Lerp(from,at,1-Mathf.Exp(-dt/(kicks ? KickSettles : Settles)));
                }
                from=at;
                bool open=ahead && (tube<0 || skin.GetBlendShapeWeight(tube)<50) && at.z>relief-Before && at.z<relief+Behind && at.x*at.x+at.y*at.y<beside*beside;
                if (open) material.SetVector(From,from);
                if (open==Open) return;
                glass.SetActive(open);
                skin.SetBlendShapeWeight(shape,open ? 100 : 0);
            }

            internal void Close()
            {
                if (skin) skin.SetBlendShapeWeight(shape,0);
                Object.Destroy(material);
                if (glass) Object.Destroy(glass);
            }

            // A square the size of the glass across; the shader rounds it.
            static Mesh Pane()
            {
                if (pane) return pane;
                pane=new Mesh { name="Sight glass", hideFlags=HideFlags.HideAndDontSave };
                pane.vertices=new[]{new Vector3(-1,-1),new Vector3(1,-1),new Vector3(1,1),new Vector3(-1,1)};
                pane.triangles=new[]{0,1,2,0,2,3};
                // Its real size stands in the material.
                pane.bounds=new Bounds(default,Vector3.one*.1f);
                return pane;
            }
        }
    }
}
