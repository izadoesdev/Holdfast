using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Siltline.Editor
{
    public static class ConstructionChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Construction: "+reason);
        }

        public static void Run()
        {
            var kit=new FieldView.ConstructionKit();
            foreach (var plan in Blueprint.Catalog)
            {
                // Research uses the two models tested in Compound.
                if (!plan.Placeable || plan.Line || plan.Type is Works.Research or Works.Outpost) continue;
                Model(kit,plan.Model);
                if (plan.Adaptable) Model(kit,plan.Model+"Sign");
            }
            Compound(kit);
            Repair(kit);
            Galleries(kit);
            Require(!FieldView.ShowWork(new Assignment { Type=Works.Research, Side=-1 }),"opposing plan drawn");
            Require(!FieldView.ShowWork(new Assignment { Type=Works.Trench }),"duplicate trench");
        }

        static void Galleries(FieldView.ConstructionKit kit)
        {
            var routes=new Routes();
            foreach (var model in new[]{"Farm","Mill","Hangar"})
            {
                var b=new Structure(2,model,model,new Vector2(210,211),32,4,routes);
                CheckDeck(b.HasTerrace ? kit.Terrace(b,false) : kit.Gallery(b.Floor));
                if (b.HasTerrace) CheckDeck(kit.Terrace(b,true));

                void CheckDeck(Mesh mesh)
                {
                    try
                    {
                        CheckDeckSupport(b,mesh.vertices,mesh.triangles);
                    }
                    finally { Object.DestroyImmediate(mesh); }
                }
            }
        }

        // Horizontal, upward-facing surface at the requested point in model space.
        internal static bool Supports(Vector3[] vertices,int[] indices,Vector2 local,float height,float tolerance=.001f)
        {
            var at=new Vector3(-local.x,height,local.y);
            for (int j=0;j<indices.Length;j+=3)
            {
                var a=vertices[indices[j]];
                var u=vertices[indices[j+1]]-a;
                var v=vertices[indices[j+2]]-a;
                if (Mathf.Abs(a.y-at.y)>tolerance || Mathf.Abs(u.y)+Mathf.Abs(v.y)>.001f) continue;
                var delta=at-a;
                float area=Vector3.Cross(u,v).y;
                if (area<=0) continue;
                float x=Vector3.Cross(delta,v).y, z=Vector3.Cross(u,delta).y;
                if (x>=-.001f && z>=-.001f && x+z<=area+.001f) return true;
            }
            return false;
        }

        internal static void CheckDeckSupport(Structure b,Vector3[] vertices,int[] indices)
        {
            bool Board(Vector2 local,float height) => Supports(vertices,indices,local,b.Floor+height);
            for (int i=0;i<b.Capacity;i++)
                if (b.HasTerrace ? b.IsRoof(i) : b.Storey(i)>0)
                    Require(Board(b.ToLocal(b.Post(i)),b.Storey(i)),b.Model+" unsupported post "+i);
            if (b.HasTerrace)
                Require(!Board(new Vector2(-.26f,.85f),Structure.RoofLevel),b.Model+" deck sealed the stairs");
        }

        static void Model(FieldView.ConstructionKit kit,string model)
        {
            var asset=Resources.Load<GameObject>("Field/Models/"+model);
            Require(asset,"missing "+model);
            var body=Object.Instantiate(asset).transform;
            body.name=model;
            var scale=new Vector3(.73f,1,.73f);
            body.localScale=scale;
            var parts=body.GetComponentsInChildren<Renderer>();
            FieldView.ConstructionKit.Build build=null;
            try
            {
                build=kit.Assemble(body,parts);
                var mesh=build.Mesh;
                build.Show(0);
                Require(Array.TrueForAll(parts,r=>r.enabled==r.name.EndsWith("_Site")),model+" already built at mark-out");
                uint last=0;
                int changes=0;
                for (int step=5;step<=95;step+=5)
                {
                    build.Show(step*.01f);
                    uint count=mesh.GetIndexCount(0);
                    if (count!=last) changes++;
                    last=count;
                }
                Require(changes>=6 && last>0,model+" lacks intermediate courses");
                if (model=="Clinic")
                {
                    var vertices=mesh.vertices;
                    float Top(float progress)
                    {
                        build.Show(progress);
                        float top=0;
                        foreach (int index in mesh.triangles) top=Mathf.Max(top,vertices[index].y);
                        return top;
                    }
                    Require(Top(.4f)<1.5f && Top(.5f)>3 && Top(.95f)>3.3f,"grading, trusses and fly out of sequence");
                }
                build.Show(.65f);
                if (!model.EndsWith("Sign"))
                    Require(Array.Exists(parts,r=>r.enabled && r.name.EndsWith("_Frame")),model+" frame not tied in");
                var hold=mesh.GetIndexCount(0);
                build.Show(.65f);
                Require(hold==mesh.GetIndexCount(0) && body.localScale==scale,model+" changed while paused or resized");
                build.Show(1);
                Require(mesh.GetIndexCount(0)==0 && Array.TrueForAll(parts,
                    r=>r.enabled!=(r.name.EndsWith("_Site") || r.name.EndsWith("_Frame"))),model+" dirty handoff");
            }
            finally
            {
                if (build!=null) Object.DestroyImmediate(build.Mesh);
                Object.DestroyImmediate(body.gameObject);
            }
        }

        // Both builds see one renderer array, inherit one compact footprint
        // and borrow the same index scratch. Neither may advance its neighbour.
        static void Compound(FieldView.ConstructionKit kit)
        {
            var plan=Blueprint.Of(Works.Research);
            var root=new GameObject(plan.Model).transform;
            root.localScale=new Vector3(plan.Scale,1,plan.Scale);
            Transform Add(string name,float x)
            {
                var child=Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+name),root,false).transform;
                child.name=name;
                child.localPosition=Vector3.right*x;
                return child;
            }
            FieldView.ConstructionKit.Build a=null,b=null;
            try
            {
                var hall=Add("Bunkhouse",-3.5f);
                var relay=Add("Relay",5);
                var parts=root.GetComponentsInChildren<Renderer>();
                a=kit.Assemble(hall,parts);
                b=kit.Assemble(relay,parts);
                a.Show(.67f);
                uint count=a.Mesh.GetIndexCount(0);
                b.Show(.2f);
                Require(count>0 && a.Mesh.GetIndexCount(0)==count &&
                    Array.Exists(parts,r=>r.enabled && r.name.EndsWith("_Frame") && r.transform.IsChildOf(hall)) &&
                    Array.Exists(parts,r=>r.enabled && r.name.EndsWith("_Site") && r.transform.IsChildOf(relay)),
                    "compound stages interfere");
            }
            finally
            {
                if (a!=null) Object.DestroyImmediate(a.Mesh);
                if (b!=null) Object.DestroyImmediate(b.Mesh);
                Object.DestroyImmediate(root.gameObject);
            }
        }

        static void Repair(FieldView.ConstructionKit kit)
        {
            var house=new Structure(0,"Barn","Repair",new Vector2(40,40),31,5,new Routes()) { Integrity=.2f };
            house.BreakOrigin=Footprint.ToWorld(new Vector2(0,house.Half.y),house.Center,house.Yaw);
            var job=new Assignment { Type=Works.Clinic, Building=house };
            Require(!FieldView.ShowWork(job),"conversion on a ruined shell");
            job.Type=Works.Fortify;
            Require(FieldView.ShowWork(job),"repair hidden");
            var root=new GameObject("Repair");
            FieldView.ConstructionKit.Build build=null;
            try
            {
                build=kit.Assemble(root.transform,null,house);
                build.Show(.8f);
                Require(build.Mesh.bounds.center.z>house.Half.y && build.Mesh.GetIndexCount(0)>0 &&
                    house.Integrity==.2f,"shoring on wrong face or changed integrity");
                house.Integrity=0;
                Require(!FieldView.ShowWork(job),"shoring after collapse");
            }
            finally
            {
                if (build!=null) Object.DestroyImmediate(build.Mesh);
                Object.DestroyImmediate(root);
            }
        }
    }
}
