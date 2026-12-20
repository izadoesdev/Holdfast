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
            if (game.Equipment.Count==0 && equipmentModels.Count==0) return;
            // Deployment appends in order. A gap means that project was cleared or destroyed.
            int i=0;
            foreach (var item in game.Equipment)
            {
                while (i<equipmentModels.Count && equipmentModels[i].item!=item)
                {
                    equipmentModels[i].project?.Clear();
                    equipmentModels.RemoveAt(i);
                }
                if (i==equipmentModels.Count) equipmentModels.Add((item,null));
                var project=equipmentModels[i].project;
                bool visible=game.EquipmentVisible(item,game.Viewer);
                if (visible && project==null)
                {
                    var body=new GameObject(item.Kind.ToString()).transform;
                    body.SetParent(root,false);
                    body.SetPositionAndRotation(item.At.World(game.Map.Elevation(item.At)),Quaternion.LookRotation(item.Front.World(0)));
                    project=new Project { Body=body, Main=kit.Emplace(item.Kind,body,game.Map) };
                    project.Main.Panels.sharedMaterial=Team(kit.Paint,PaintSide(item.Side));
                    equipmentModels[i]=(item,project);
                }
                if (project!=null && project.Body.gameObject.activeSelf!=visible) project.Body.gameObject.SetActive(visible);
                if (visible) project.Main.Show(item.Progress(game.Ticks),Time.unscaledDeltaTime);
                ++i;
            }
            while (equipmentModels.Count>i)
            {
                equipmentModels[^1].project?.Clear();
                equipmentModels.RemoveAt(equipmentModels.Count-1);
            }
        }

        internal sealed partial class ConstructionKit
        {
            internal Build Emplace(EquipmentKind kind,Transform body,Battlefield map)
            {
                ResetParts();
                float Floor(float x,float z) => map.Elevation(body.TransformPoint(x,0,z).Ground())-body.position.y;
                void Upright(int step,Tile tile,float x,float z,float top,float width)
                {
                    float low=Floor(x,z)-.13f;
                    Block(step,tile,x,(low+top)*.5f,z,width,top-low,width,101);
                }

                if (kind==EquipmentKind.Roadblock)
                {
                    // Four linked trestles follow the camber separately.
                    for (int i=0;i<4;i++)
                    {
                        int step=i*22;
                        float x=i*2-3, y=Floor(x,0);
                        for (int s=-1;s<=1;s+=2)
                        {
                            float end=x+.78f*s, ground=Floor(end,0);
                            Block(step,Tile.Concrete,end,ground+.08f,0,.36f,.28f,.99f,101);
                            Upright(step+4,Tile.Steel,end,0,y+1.12f,.115f);
                            Beam(step+8,Tile.Alloy,new(end,ground+.17f,.41f*s),new(end,y+.78f,0),.077f,.08f,101);
                            Block(step+19,Tile.Red,end,y+1.17f,0,.135f,.11f,.135f,101);
                        }
                        Block(step+12,Tile.Steel,x,y+.42f,0,1.98f,.13f,.18f,101);
                        Block(step+16,Tile.Hazard,x,y+.92f,0,1.98f,.34f,.19f,101);
                    }
                }
                else if (kind==EquipmentKind.Observation)
                {
                    // Tripod with paired glass, a field radio and a stayed whip.
                    for (int i=0;i<3;i++)
                    {
                        float a=i*2*Mathf.PI/3,x=.73f*Mathf.Cos(a),z=.73f*Mathf.Sin(a);
                        Beam(i*9,Tile.Steel,new(x,Floor(x,z)-.04f,z),new(0,1.48f,0),.074f,.074f,101);
                    }
                    Block(28,Tile.Crate,-.85f,Floor(-.85f,0)+.19f,0,.51f,.39f,.66f,101);
                    Block(42,Tile.Panel,-.85f,Floor(-.85f,0)+.53f,0,.42f,.29f,.56f,101);
                    Upright(53,Tile.Alloy,-1,-.16f,2.94f,.038f);
                    Block(62,Tile.Steel,0,1.53f,0,.44f,.16f,.21f,101);
                    for (int s=-1;s<=1;s+=2)
                    {
                        Block(70,Tile.Web,s*.13f,1.7f,0,.2f,.2f,.48f,101);
                        Block(78,Tile.Glass,s*.13f,1.7f,.25f,.16f,.16f,.026f,101);
                    }
                    Pennant(-1,2.79f,-.16f,.47f,88,101);
                }
                else
                {
                    // Loose strips sag between the four poles, leaving gaps to read the squad below.
                    for (int x=-1;x<=1;x+=2)
                    for (int z=-1;z<=1;z+=2)
                        Upright(6+4*x+2*z,Tile.Wood,x*4,z*4,3.6f,.095f);
                    // Warp the shared edge vertices together, including the lashing cords.
                    int first=points.Count;
                    for (int z=-4;z<=4;z++)
                    for (int x=-4;x<4;x++)
                    {
                        Block(20+z,Tile.Rope,x+.5f,2.95f,z,1,.034f,.034f,101);
                        Block(20+z,Tile.Rope,z,2.96f,x+.5f,.034f,.034f,1,101);
                        int patch=(x+5)*17+(z+4)*13+x*z;
                        if (z==4 || patch%7==0) continue;
                        var cloth=(patch%4) switch { 0=>Tile.Tarp, 1=>Tile.Canvas, _=>Tile.Web };
                        Block(58+8*z,cloth,x+.5f,2.97f,z+.5f,1,.028f,.55f+.09f*(patch%5),101);
                    }
                    for (int i=first;i<points.Count;i++)
                    {
                        var p=points[i];
                        points[i]=p+Vector3.up*(.02f*(p.x*p.x+p.z*p.z));
                    }
                }
                return new Build(this,body,null,true);
            }
        }
    }

    public sealed partial class FieldHud
    {
        void HudEquipment()
        {
            if (ExpandedMap) return;
            foreach (var item in Game.Equipment)
            {
                if (item.Side!=Game.Viewer || !Project(item.At.World(Game.Map.Elevation(item.At)+1),out var at)) continue;
                if (!item.Ready)
                {
                    Block(at.x-21,at.y-3,42,6,ink);
                    Block(at.x-20,at.y-2,40*item.Progress(Game.Ticks),4,amber);
                    continue;
                }
                bool post=item.Kind==EquipmentKind.Observation;
                var tint=post && item.Observer?.Spotter!=true ? amber : calm;
                if (post || play.Rig.Wideness>.5f)
                {
                    Dot(at,10,ink);
                    Dot(at,7,tint,post);
                }
                if ((mouse-at).sqrMagnitude>18*18) continue;
                if (item.Kind!=EquipmentKind.Roadblock) SupportRing(FieldArea,false,item.At,FieldEquipment.Reach,tint,true);
                string label=post ? item.Observer?.Spotter==true ? "Observation post · Watching" : "Observation post · Needs a lookout" :
                    item.Kind==EquipmentKind.Roadblock ? "Roadblock · Stops all vehicles" : "Camouflage · Conceals from drones";
                SupportCaption(FieldArea,at,label,tint);
            }
        }
    }
}
