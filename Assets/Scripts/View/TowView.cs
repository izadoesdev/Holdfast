using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        Mesh towCable;
        MeshRenderer towRenderer;
        readonly List<(Pose Pose,float Length,float Diameter)> spentCases=new();
        readonly List<(Transform Cradle,Transform Bridge,Transform Pack)> hoists=new();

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

        // One dynamic draw for loose vehicle parts, even during a volley.
        void DrawVehicleParts()
        {
            bool any=spentCases.Count>0 || hoists.Count>0;
            if (any)
            {
                kit.Start();
                foreach (var (pose,length,diameter) in spentCases) SpentCase(kit,pose,length,diameter);
                spentCases.Clear();
                foreach (var (cradle,bridge,pack) in hoists) Hoist(kit,cradle,bridge,pack);
                hoists.Clear();
            }
            foreach (var tow in game.Tows)
            {
                if (tow.Start<0) continue;
                var winch=TowFigure(tow.Winch,out var a);
                var load=TowFigure(tow.Load,out var b);
                if (winch==null || load==null) continue;
                if (!any) kit.Start();
                any=true;
                float age=game.Ticks-1+tickFraction-tow.Start;
                float tension=Mathf.SmoothStep(0,1,age/Skirmish.Tow.TakeUp);
                TowLine(kit,game.Map,Hitch(winch,a,load.DisplayPoint),Hitch(load,b,winch.DisplayPoint),
                    tension,Mathf.Lerp(.095f,.046f,levels.FineBlend(16)));
            }
            if (any)
            {
                if (!towCable)
                {
                    towCable=new Mesh { name="Vehicle parts" };
                    towCable.MarkDynamic();
                    towRenderer=AttachMesh(root,towCable,WorksPaint);
                }
                Bake(kit,"Vehicle parts",towCable);
            }
            Toggle(towRenderer,any);
        }

        internal static void Hoist(Blockwork kit,Transform cradle,Transform bridge,Transform pack)
        {
            // The travelling end beam is part of the model. Extend the
            // two nested guides behind it and pay out four hoist lines.
            for (int s=-1;s<=1;s+=2)
            {
                var start=cradle.TransformPoint(new Vector3(s*.604f,.652f,-4.65f));
                var end=bridge.TransformPoint(new Vector3(s*.604f,.652f,BatteryRig.Hook.z));
                kit.Beam(0,Tile.Alloy,start,end,.119f,.104f);
            }
            if (!pack) return;
            var eye=pack.TransformPoint(BatteryRig.PodEye);
            var hook=bridge.TransformPoint(BatteryRig.Hook);
            // The four lines can run across the beam on a side slope.
            var cable=Vector3.up*(Vector3.Dot(hook-eye,bridge.up)/bridge.up.y);
            for (int i=-3;i<=3;i+=2)
            {
                var foot=eye+pack.right*(.024f*i);
                kit.Beam(0,Tile.Steel,foot,foot+cable,.012f,.012f);
            }
        }

        internal static void SpentCase(Blockwork kit,Pose pose,float length,float diameter)
        {
            // A hollow sleeve, a rolled rim and a dark interior. The short
            // remainder of a combustible charge uses the same section.
            var axis=pose.forward;
            var metal=Blockwork.Swatch((int)Tile.Alloy,8,8);
            var dark=Blockwork.Swatch((int)Tile.Steel,8,8);
            var half=axis*(length*.5f);
            for (int i=0;i<10;i++)
            {
                var turn=pose.rotation*Quaternion.Euler(0,0,i*36);
                var radial=turn*Vector3.right;
                var tangent=turn*Vector3.up;
                var along=tangent*(diameter*.15451f);
                var outwards=radial*(diameter*.47553f);
                var edge=pose.position+outwards;
                kit.Face(edge,along,half,radial,tangent,metal);
                kit.Face(edge-outwards*.09f,-along*.91f,half,-radial,-tangent,dark);
                kit.Face(edge+half-outwards*.045f,-along,outwards*.045f,axis,-tangent,metal);
                kit.Face(pose.position-half+outwards*.5f,along,outwards*.5f,-axis,tangent,metal);
            }
        }

        internal static void TowLine(Blockwork kit,Battlefield map,Vector3 a,Vector3 b,float tension,float gauge)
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
                kit.Beam(0,Tile.Steel,previous,p,gauge,gauge);
                if (i==1 || i==12)
                {
                    var end=i==1 ? a : b;
                    var along=(i==1 ? p-previous : previous-p).normalized;
                    kit.Beam(0,Tile.Alloy,end,end+along*.32f,.15f,.15f);
                    kit.Beam(0,Tile.Red,end+along*.32f,end+along*.5f,.12f,.12f);
                }
                previous=p;
                if (i!=6) continue;
                // A weighted safety blanket drapes over the cable as it lifts.
                var turn=Quaternion.LookRotation(Vector3.Cross(axis,Vector3.up),Vector3.up);
                float foldAngle=Mathf.Acos(Mathf.Clamp((p.y-ground-.035f)/.34f,0,.96f))*Mathf.Rad2Deg;
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var fold=turn*Quaternion.Euler(sign*foldAngle,0,0);
                    kit.Block(0,Tile.Hazard,p-fold*Vector3.up*.17f,new Vector3(.52f,.34f,.055f),fold);
                }
            }
        }
    }
}
