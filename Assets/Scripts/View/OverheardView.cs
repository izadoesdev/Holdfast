using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // The score carries the newest call. Each town keeps its own mark until it fades.
        internal static (Action action,int town,int side,string text,float alpha) Intercept(CommandPost desk,int now,int town=-1)
        {
            for (int i=desk.Intercepts.Count-1;i>=0;i--)
            {
                var call=desk.Intercepts[i];
                if (town>=0 && call.town!=town) continue;
                int age=now-call.at;
                if (age>=CommandPost.InterceptLife) break;
                return (Action.OverheardTown,call.town,call.side,call.text,1f-(float)age/CommandPost.InterceptLife);
            }
            return default;
        }

        float InterceptHeight => Game.OwnDesk.Intercepts.Count==0 ? 0 : Mathf.Max(Tall(Letters.Small),Cell(Signs.Small))+2*Gap;

        void InterceptLine()
        {
            var call=Intercept(Game.OwnDesk,Game.Ticks);
            if (call.text==null) return;
            float mark=Cell(Signs.Small),width=Length(call.text,Letters.Small,Type.Heavy)+mark+3*Gap;
            var row=new Rect(ObjectiveCenter-width*.5f,objectiveBounds.yMax-InterceptHeight,width,InterceptHeight-Gap);
            bool hot=Hitbox(row,call.action,Join("Go to ",Game.Towns[call.town].Name),call.town);
            Plate(row,hot ? smokeHot : smoke,rim);
            Sign("waveform",new Vector2(row.x+Gap+mark*.5f,row.center.y),Signs.Small,OwnerTint(call.side));
            Text(call.text,row.x+2*Gap+mark,row.center.y,Letters.Small,hot ? white : paper,Type.Heavy);
        }

        void InterceptMark(int town,Vector2 pin,bool label=false)
        {
            var call=Intercept(Game.OwnDesk,Game.Ticks,town);
            if (call.text==null) return;
            var at=label ? pin : pin+new Vector2(10,-10);
            Dot(at,Cell(Signs.Small)+2,Fade(ink,call.alpha));
            Sign("waveform",at,Signs.Small,Fade(OwnerTint(call.side),call.alpha));
        }
    }
}
