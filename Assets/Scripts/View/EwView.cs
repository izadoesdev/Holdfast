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
                if (!ewMast) (ewMast,ewHead)=EwArray(kit);
                paint.GetPropertyBlock(fade);
                // The mast uses the construction atlas even when the carrier fades.
                var draw=new RenderParams(SeeThrough(paint.sharedMaterial) ? Thin(WorksPaint) : WorksPaint) {
                    matProps=fade, rendererShaderUserValue=paint.GetShaderUserValue(),
                    receiveShadows=true, shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On
                };

                var foot=f.Vehicle.Model.Jammer;
                float travel=Mathf.Clamp01(1+(Mathf.Min(now,jam.End)-jam.Online)/Skirmish.JamDeploy)-
                    Mathf.Max(0,(now-jam.End)/Skirmish.JamDeploy);
                var mount=f.Body.localToWorldMatrix*Matrix4x4.TRS(foot.position-Vector3.up*ewMast.bounds.min.y,foot.rotation,Vector3.one);
                Graphics.RenderMesh(draw,ewMast,0,mount);
                Graphics.RenderMesh(draw,ewHead,0,mount*Matrix4x4.Translate(Vector3.up*Mathf.SmoothStep(0,.74f,travel)));
                fade.Clear();
            }
        }

        internal static (Mesh,Mesh) EwArray(Blockwork kit)
        {
            const Tile Enamel=(Tile)53, Armor=(Tile)54, Panel=(Tile)58, Black=(Tile)10;
            kit.Start();
            kit.Block(0,Armor,0,-.79f,0,.65f,.21f,.44f);
            kit.Block(0,Tile.Steel,0,-.36f,0,.132f,.72f,.132f);
            kit.Block(0,Black,0,-.06f,0,.168f,.09f,.168f);
            for (int s=-1;s<=1;s+=2)
                kit.Beam(0,Tile.Alloy,new(s*.27f,-.72f,0),new(0,-.36f,0),.052f,.072f);
            var mast=Bake(kit,"Radio mast");
            kit.Start();
            kit.Block(0,Tile.Alloy,0,-.38f,0,.08f,.8f,.08f);
            kit.Block(0,Enamel,0,0,0,1.32f,.085f,.115f);
            kit.Block(0,Armor,0,.04f,0,.34f,.21f,.24f);
            for (int s=-1;s<=1;s+=2)
            {
                kit.Block(0,Black,s*.6f,.055f,0,.125f,.17f,.14f);
                kit.Block(0,Panel,s*.6f,.344f,0,.085f,.42f,.092f);
                kit.Block(0,Tile.Cream,s*.6f,.524f,0,.09f,.034f,.096f);
                kit.Block(0,Black,s*.34f,.17f,0,.041f,.34f,.041f);
            }
            return (mast,Bake(kit,"Antenna array"));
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
                SupportCaption(bounds,origin,"Drone link jammed",enemyMark);
            var jam=Game.JammerOf(team);
            if (jam==null || !team.Leader.Mobile) return;
            if (Game.Ticks>=jam.End)
            {
                SupportCaption(bounds,origin,Join("Jammer ready in ",TimeLabel.Seconds(SecondsUntil(jam.Ready))),muted);
                return;
            }
            bool setting=Game.Ticks<jam.Online;
            var tint=setting ? white : friendlyMark;
            var arc=SupportRing(bounds,ExpandedMap,jam.Center,Skirmish.JamRadius,tint,setting);
            string time=Join(setting ? "Deploying · " : "Jamming · ",TimeLabel.Seconds(SecondsUntil(setting ? jam.Online : jam.End)));
            RangeCaption(bounds,ExpandedMap,arc,"",time,tint);
        }
    }
}
