using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        Mesh ewMast,ewHead;

        void ClearEw()
        {
            if (ewMast) Object.Destroy(ewMast);
            if (ewHead) Object.Destroy(ewHead);
        }

        void DrawEw()
        {
            if (game.Jammers.Count==0) return;
            float now=game.Ticks+tickFraction;
            foreach (var jam in game.Jammers)
            {
                var team=jam.Carrier;
                if (now>=jam.End+Skirmish.JamDeploy || !team.Leader.Mobile) continue;
                Figure f;
                if (team.Side==game.Viewer) f=groups[team.Id][0];
                else
                {
                    // A fading contact or remembered wreck must never update its mast.
                    int key=team.Leader.Key;
                    if (!InSight.Contains(key) || !sightings.TryGetValue(key,out f) || !CurrentPose(f)) continue;
                }
                if (!f.Shown || f.Vehicle==null || f.Renderers[0] is not MeshRenderer paint) continue;
                if (!ewMast) (ewMast,ewHead)=kit.EwArray();
                paint.GetPropertyBlock(fade);
                var draw=new RenderParams(paint.sharedMaterial) {
                    matProps=fade, rendererShaderUserValue=paint.GetShaderUserValue(),
                    receiveShadows=true, shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On
                };

                // Rear roof at local +1.9 m on the three chassis. Extend the sleeve before the head.
                float roof=f.Vehicle.Spec.Model switch { "AFV"=>2.57f, "RivalAFV"=>2.4f, _=>2.37f };
                float travel=Mathf.Clamp01(1+(Mathf.Min(now,jam.End)-jam.Online)/Skirmish.JamDeploy)-
                    Mathf.Max(0,(now-jam.End)/Skirmish.JamDeploy);
                float sleeve=Mathf.SmoothStep(-.7f,.84f,travel*1.6f);
                float head=sleeve+Mathf.SmoothStep(0,.74f,(travel-.4f)/.6f);
                var mount=f.Body.localToWorldMatrix*Matrix4x4.Translate(new Vector3(0,roof,1.9f));
                Graphics.RenderMesh(draw,ewMast,0,mount*Matrix4x4.Translate(Vector3.up*sleeve));
                Graphics.RenderMesh(draw,ewHead,0,mount*Matrix4x4.Translate(Vector3.up*head));
                fade.Clear();
            }
        }

        internal sealed partial class ConstructionKit
        {
            internal (Mesh,Mesh) EwArray()
            {
                ResetParts();
                Block(0,Armor,0,-.79f,0,.65f,.21f,.44f);
                Block(0,Tile.Steel,0,-.36f,0,.132f,.72f,.132f);
                Block(0,Black,0,-.06f,0,.168f,.09f,.168f);
                for (int s=-1;s<=1;s+=2)
                    Beam(0,Tile.Alloy,new(s*.27f,-.72f,0),new(0,-.36f,0),.052f,.072f);
                var mast=EndDistrict("Radio mast");
                ResetParts();
                Block(0,Tile.Alloy,0,-.38f,0,.08f,.8f,.08f);
                Block(0,Enamel,0,0,0,1.32f,.085f,.115f);
                Block(0,Armor,0,.04f,0,.34f,.21f,.24f);
                for (int s=-1;s<=1;s+=2)
                {
                    Block(0,Black,s*.6f,.055f,0,.125f,.17f,.14f);
                    Block(0,Panel,s*.6f,.344f,0,.085f,.42f,.092f);
                    Block(0,Tile.Cream,s*.6f,.524f,0,.09f,.034f,.096f);
                    Block(0,Black,s*.34f,.17f,0,.041f,.34f,.041f);
                }
                return (mast,EndDistrict("Antenna array"));
            }
        }
    }

    public sealed partial class FieldHud
    {
        void HudEw()
        {
            if (Game.Jammers.Count==0 || play.Mode!=Tool.Select || play.Selection.Count!=1 || ExpandedMap && layer!=MapLayer.Field) return;
            var g=play.First;
            if (g.Side!=Game.Viewer || !g.Ready || !OnMap(g)) return;
            var team=Game.Sections(g.Side)[g.Id];
            var bounds=ExpandedMap ? chart : new Rect(0,HeaderBottom,w-Side,h-HeaderBottom);
            var origin=SupportScreen(g.Position,ExpandedMap);
            if (g.Role==Role.Drone && g.FlightState!=DroneState.Refitting &&
                team.CanScout(Game.Ticks,out var pad) && Game.DroneJammed(team,pad))
                SupportCaption(bounds,origin,"Drone link jammed",accent);
            var jam=Game.JammerOf(team);
            if (jam==null || !team.Leader.Mobile) return;
            if (Game.Ticks>=jam.End)
            {
                SupportCaption(bounds,origin,Phrase("Jammer ready in {0}s",SecondsUntil(jam.Ready)),quiet);
                return;
            }
            bool setting=Game.Ticks<jam.Online;
            var tint=setting ? amber : calm;
            var arc=SupportRing(bounds,ExpandedMap,jam.Center,Skirmish.JamRadius,tint,setting);
            string time=Phrase(setting ? "Deploying  /  {0}s" : "Jamming  /  {0}s",SecondsUntil(setting ? jam.Online : jam.End));
            RangeCaption(bounds,ExpandedMap,arc,"",time,time,tint);
        }
    }
}
