using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly List<(FieldEquipment item,Project project)> equipmentModels=new();

        void ClearEquipment()
        {
            foreach (var (_,project) in equipmentModels) project?.Clear();
            equipmentModels.Clear();
        }

        void DrawEquipment()
        {
            if (game.Deployed.All.Count==0 && equipmentModels.Count==0) return;
            // Deployment appends in order. A gap means that project was cleared or destroyed.
            int i=0;
            foreach (var item in game.Deployed.All)
            {
                while (i<equipmentModels.Count && equipmentModels[i].item!=item)
                {
                    equipmentModels[i].project?.Clear();
                    equipmentModels.RemoveAt(i);
                }
                if (i==equipmentModels.Count) equipmentModels.Add((item,null));
                var project=equipmentModels[i].project;
                bool visible=game.Deployed.Visible(item,game.Viewer);
                if (visible && project==null)
                {
                    var body=new GameObject(item.Kind.ToString()).transform;
                    body.SetParent(root,false);
                    body.SetPositionAndRotation(item.At.World(game.Map.Elevation(item.At)),Quaternion.LookRotation(item.Front.World(0)));
                    project=new Project { Body=body, Main=Emplace(kit,item.Kind,body,game.Map) };
                    equipmentModels[i]=(item,project);
                }
                if (project!=null && project.Body.gameObject.activeSelf!=visible) project.Body.gameObject.SetActive(visible);
                if (visible) project.Main.Show(item.Progress,FilmTime.Step);
                ++i;
            }
            while (equipmentModels.Count>i)
            {
                equipmentModels[^1].project?.Clear();
                equipmentModels.RemoveAt(equipmentModels.Count-1);
            }
        }

        // A camouflage net hangs from four corner poles. It sags by its own weight, and its edges draw in between the poles.
        // -1 to 1 across the net each way.
        const float NetTop=3.6f, NetSag=.45f, NetDraw=.09f;
        static Vector3 Hang(float u,float v)
        {
            float a=1-u*u, b=1-v*v;
            return new(FieldEquipment.Reach*u*(1-NetDraw*b),NetTop-NetSag*.5f*(a+b),FieldEquipment.Reach*v*(1-NetDraw*a));
        }

        // Leaves of scrim on an open mesh, in patches of four colours. They leave gaps, so that the sun and the
        // player's eye get through to whoever is below.
        static void Weave(Blockwork kit)
        {
            const int Leaves=45, First=18, Last=88, Row=3; // One leaf to 18 cm of net.
            var random=new System.Random(649);
            float Any(float from,float to) => from+(to-from)*(float)random.NextDouble();
            for (int side=-1;side<=1;side+=2)
                for (int i=0;i<8;i++)
                {
                    float from=i/4f-1, to=from+.25f;
                    kit.Beam(16,Tile.Web,Hang(from,side),Hang(to,side),.036f,.036f,101);
                    kit.Beam(16,Tile.Web,Hang(side,from),Hang(side,to),.036f,.036f,101);
                }
            for (int j=0;j<Leaves;j++)
            for (int i=0;i<Leaves;i+=Row)
            {
                float u=2f*i/Leaves-1, v=2f*j/Leaves-1, patch=Mathf.Sin(9*u+4*v)+Mathf.Sin(11*v-5*u)+Any(-1,1);
                var cell=kit.Lay(First+(Last-First)*j/Leaves,patch<-.6f ? Tile.Tarp : patch<.5f ? Tile.Web : patch<1.45f ? Tile.Olive : Tile.Bag,101);
                for (int k=i;k<i+Row;k++)
                {
                    // Each leaf hangs its own way, so the sky shows between them.
                    var at=Hang(Mathf.Clamp(2*(k+Any(0,1))/Leaves-1,-.98f,.98f),Mathf.Clamp(2*(j+Any(0,1))/Leaves-1,-.98f,.98f));
                    var along=Quaternion.Euler(Any(-22,22),Any(0,360),Any(-22,22))*Vector3.forward;
                    var across=Vector3.Cross(Vector3.up,along).normalized;
                    float half=Any(.13f,.21f), wide=Any(.07f,.13f), bend=Any(-.3f,.3f)*half;
                    Vector3 a=at-along*half, b=at-across*wide+along*bend, c=at+along*half, d=at+across*wide+along*(bend*.4f);
                    var normal=Vector3.Cross(along,across).normalized;
                    var way=(Vector4)(c-a).normalized;
                    way.w=1;
                    float x=cell.x+Any(0,.7f)*cell.width, y=cell.y+Any(0,.7f)*cell.height, w=.3f*cell.width, h=.3f*cell.height;
                    Vector2 ua=new(x,y), ub=new(x,y+h), uc=new(x+w,y+h), ud=new(x+w,y);
                    kit.Quad(a,b,c,d,normal,way,ua,ub,uc,ud);
                    var under=Vector3.down*.008f;
                    kit.Quad(d+under,c+under,b+under,a+under,-normal,way,ud,uc,ub,ua);
                }
            }
        }

        internal static CourseMesh Emplace(Blockwork kit,FieldOp kind,Transform body,Battlefield map)
        {
            kit.Start();
            float Floor(float x,float z) => map.Elevation(body.TransformPoint(x,0,z).Ground())-body.position.y;
            void Upright(int step,Tile tile,float x,float z,float top,float width)
            {
                float low=Floor(x,z)-.13f;
                kit.Block(step,tile,x,(low+top)*.5f,z,width,top-low,width,101);
            }

            if (kind==FieldOp.Roadblock)
            {
                // Four linked trestles follow the camber separately.
                for (int i=0;i<4;i++)
                {
                    int step=i*22;
                    float x=i*2-3, y=Floor(x,0);
                    for (int s=-1;s<=1;s+=2)
                    {
                        float end=x+.78f*s, ground=Floor(end,0);
                        kit.Block(step,Tile.Concrete,end,ground+.08f,0,.36f,.28f,.99f,101);
                        Upright(step+4,Tile.Steel,end,0,y+1.12f,.115f);
                        kit.Beam(step+8,Tile.Alloy,new(end,ground+.17f,.41f*s),new(end,y+.78f,0),.077f,.08f,101);
                        kit.Block(step+19,Tile.Red,end,y+1.17f,0,.135f,.11f,.135f,101);
                    }
                    kit.Block(step+12,Tile.Steel,x,y+.42f,0,1.98f,.13f,.18f,101);
                    kit.Block(step+16,Tile.Hazard,x,y+.92f,0,1.98f,.34f,.19f,101);
                }
            }
            else if (kind==FieldOp.Observation)
            {
                // Tripod with paired glass, a field radio and a stayed whip.
                for (int i=0;i<3;i++)
                {
                    float a=i*2*Mathf.PI/3,x=.73f*Mathf.Cos(a),z=.73f*Mathf.Sin(a);
                    kit.Beam(i*9,Tile.Steel,new(x,Floor(x,z)-.04f,z),new(0,1.48f,0),.074f,.074f,101);
                }
                kit.Block(28,Tile.Crate,-.85f,Floor(-.85f,0)+.19f,0,.51f,.39f,.66f,101);
                kit.Block(42,Tile.Panel,-.85f,Floor(-.85f,0)+.53f,0,.42f,.29f,.56f,101);
                Upright(53,Tile.Alloy,-1,-.16f,2.94f,.038f);
                kit.Block(62,Tile.Steel,0,1.53f,0,.44f,.16f,.21f,101);
                for (int s=-1;s<=1;s+=2)
                {
                    kit.Block(70,Tile.Web,s*.13f,1.7f,0,.2f,.2f,.48f,101);
                    kit.Block(78,Tile.Glass,s*.13f,1.7f,.25f,.16f,.16f,.026f,101);
                }
            }
            else
            {
                for (int x=-1;x<=1;x+=2)
                for (int z=-1;z<=1;z+=2)
                {
                    Upright(6+4*x+2*z,Tile.Steel,x*FieldEquipment.Reach,z*FieldEquipment.Reach,NetTop+.05f,.06f);
                    // A stay to a peg outside each corner keeps it taut.
                    float px=x*(FieldEquipment.Reach+.95f), pz=z*(FieldEquipment.Reach+.95f), low=Floor(px,pz);
                    kit.Beam(14,Tile.Rope,Hang(x,z),new(px,low+.04f,pz),.022f,.022f,101);
                    kit.Block(12,Tile.Wood,px,low+.05f,pz,.05f,.24f,.05f,101);
                }
                Weave(kit);
            }
            return new CourseMesh(kit,body,null,true);
        }
    }

    public sealed partial class FieldHud
    {
        void HudEquipment()
        {
            if (ExpandedMap) return;
            foreach (var item in Game.Deployed.All)
            {
                if (!item.Ready || item.Side!=Game.Viewer || !Project(item.At.World(Game.Map.Elevation(item.At)+1),out var at)) continue;
                bool post=item.Kind==FieldOp.Observation;
                var tint=post && item.Observer?.Spotter!=true ? white : friendlyMark;
                if (post && Game.Unmanned(item) && !play.Watching && play.Mode==Tool.Select)
                {
                    if (Marker(at,Skirmish.FieldJob.Of(item.Kind).Name,EmptyPost,"eye",white,Action.Block,0,LabelArea,PostKey|Game.Deployed.All.IndexOf(item),
                        host:new HostLine { Post=item, Empty=true, Tint=white })) continue;
                }
                if (post || play.Rig.Wideness>.5f)
                {
                    Dot(at,10,ink);
                    Dot(at,7,tint,post);
                }
                if ((mouse-at).sqrMagnitude>18*18) continue;
                if (item.Kind!=FieldOp.Roadblock) SupportRing(FieldArea,false,item.At,FieldEquipment.Reach,tint,true);
                string label=post ? item.Observer?.Spotter==true ? "Lookout · Watching" : "Lookout · Nobody in it" :
                    item.Kind==FieldOp.Roadblock ? "Roadblock · Stops all vehicles" : "Camouflage · Conceals from drones";
                SupportCaption(FieldArea,at,label,tint);
            }
        }
    }
}
