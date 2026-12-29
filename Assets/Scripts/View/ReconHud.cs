using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void HudRecon(bool map)
        {
            var unit=play.First;
            if (unit?.Role!=Role.Scout || play.Selection.Count!=1 || play.SelectedPerson>=0 ||
                !Game.CanOrder(unit) || !play.PlacingRecon && play.Mode!=Tool.Select) return;
            var team=Game.Sections(unit.Side)[unit.Id];
            bool preview=play.PlacingRecon && (!play.OverHud || chart.Contains(mouse));
            var origin=unit.Position;
            var point=preview ? play.MissionPoint : default;
            var axis=preview ? (point-origin).normalized : team.ReconBearing;
            if (axis==Vector2.zero) return;
            var tint=Game.Ticks<team.Recon.ready || unit.UnderFire ? white : paper;
            if (preview) tint=Game.ReconOrder(unit,point,false)==null ? white : enemyMark;
            var bounds=map ? chart : Grow(FieldArea,-6);
            bool mini=map && !ExpandedMap;
            const int steps=20;
            // Bracket the optical limit only. Fog and ordinary contact marks show actual sight.
            var last=Vector2.zero;
            for (int i=0;i<=steps;i++)
            {
                var ray=Footprint.ToWorld(axis,Vector2.zero,Person.ReconHalfArc*(2f*i/steps-1));
                var end=origin+ray*Person.ReconRange;
                if (i>0) Mark(last,end,tint);
                if (i==0 || i==steps)
                {
                    var edge=Fade(tint,.64f);
                    if (mini) Mark(origin,end,edge);
                    else for (float d=2;d<Person.ReconRange;d+=12)
                        Mark(origin+ray*d,origin+ray*(d+7),edge);
                }
                if (!mini && i%5==0) Mark(end,end-ray*(i==steps/2 ? 9 : 5),tint);
                last=end;
            }

            void Mark(Vector2 from,Vector2 to,Color32 color) => GroundLine(bounds,map,from,to,color,mini ? 1 : 1.6f);
        }
    }
}
