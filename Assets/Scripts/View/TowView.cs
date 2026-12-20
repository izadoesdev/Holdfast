using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        Mesh towCable;
        MeshRenderer towRenderer;

        // A fading contact must never point to the other end of a line.
        Figure TowFigure(Group g,out Quaternion rotation)
        {
            rotation=default;
            Figure f;
            if (g.Side==game.Viewer)
            {
                if (!g.Ready) return null;
                var pose=game.FriendlyMotion(g,0,tickFraction);
                if (pose.Dead) return null;
                f=groups[g.Id][0];
                // Both bumpers may be out of frame when inspecting the cable.
                if (!f.Shown)
                {
                    rotation=VehicleTilt(pose.Position)*Quaternion.LookRotation(-pose.Facing.World(0));
                    return f;
                }
            }
            else if (!sightings.TryGetValue(g.Reports[0].Key,out f) || !CurrentPose(f) || f.Down) return null;
            rotation=f.Body.rotation;
            return f;
        }

        static Vector3 Hitch(Figure f,Quaternion rotation,Vector3 other)
        {
            var hull=f.Vehicle.Hull;
            var point=HullFace(hull,Quaternion.Inverse(rotation)*(other-f.DisplayPoint),out var normal);
            point.y=Mathf.Clamp(.8f,hull.min.y+.08f,hull.max.y-.08f);
            return f.DisplayPoint+rotation*(point-normal*.12f);
        }

        void DrawTow()
        {
            bool any=false;
            foreach (var tow in game.Tows)
            {
                if (tow.Start<0) continue;
                var winch=TowFigure(tow.Winch,out var a);
                var load=TowFigure(tow.Load,out var b);
                if (winch==null || load==null) continue;
                if (!any) kit.StartDistrict();
                any=true;
                float age=game.Ticks-1+tickFraction-tow.Start;
                float tension=Mathf.SmoothStep(0,1,age/Skirmish.Tow.TakeUp);
                kit.TowLine(game.Map,Hitch(winch,a,load.DisplayPoint),Hitch(load,b,winch.DisplayPoint),
                    tension,Mathf.Lerp(.095f,.046f,levels.FineBlend(16)));
            }
            if (any)
            {
                if (!towCable)
                {
                    towCable=new Mesh { name="Recovery lines" };
                    towCable.MarkDynamic();
                    towRenderer=AttachMesh(root,towCable,kit.Paint);
                }
                kit.EndDistrict("Recovery lines",towCable);
            }
            if (towRenderer) towRenderer.enabled=any;
        }

        internal sealed partial class ConstructionKit
        {
            internal void TowLine(Battlefield map,Vector3 a,Vector3 b,float tension,float gauge)
            {
                var axis=(b-a).normalized;
                float sag=Mathf.Min(.84f,Vector3.Distance(a,b)*.095f)*Mathf.Lerp(1,.08f,tension);
                var previous=a;
                for (int i=1;i<=12;i++)
                {
                    float t=i/12f;
                    var p=Vector3.Lerp(a,b,t);
                    float ground=map.Natural(p.Ground());
                    p.y=Mathf.Max(ground+gauge,p.y-4*t*(1-t)*sag);
                    Beam(0,Tile.Steel,previous,p,gauge,gauge);
                    if (i==1 || i==12)
                    {
                        var end=i==1 ? a : b;
                        var along=(i==1 ? p-previous : previous-p).normalized;
                        Beam(0,Tile.Alloy,end,end+along*.32f,.15f,.15f);
                        Beam(0,Tile.Red,end+along*.32f,end+along*.5f,.12f,.12f);
                    }
                    previous=p;
                    if (i!=6) continue;
                    // A weighted safety blanket drapes over the cable as it lifts.
                    var turn=Quaternion.LookRotation(Vector3.Cross(axis,Vector3.up),Vector3.up);
                    float foldAngle=Mathf.Acos(Mathf.Clamp((p.y-ground-.035f)/.34f,0,.96f))*Mathf.Rad2Deg;
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var fold=turn*Quaternion.Euler(sign*foldAngle,0,0);
                        Block(0,Tile.Hazard,p-fold*Vector3.up*.17f,new Vector3(.52f,.34f,.055f),fold,Clad);
                    }
                }
            }
        }
    }
}
