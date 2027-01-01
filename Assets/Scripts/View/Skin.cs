using UnityEngine;

namespace Siltline
{
    // The one look of the interface: glass, tile, line, corner, letters, signs and tones. Whatever draws takes them from here.
    public sealed partial class FieldHud
    {
        // The only heights a letter and the only cells a sign can have. No drawing call takes a number instead.
        // A page or a moment has one title at most, everything else is one of the three below it.
        internal enum Letters { Small, Body, Head, Title }
        internal enum Signs { Small, Middle, Large }

        // How many layout units a point of the design has. Body letters are the smallest a running text may have at
        // the distance of the display (ReadingPixels), and every other size keeps its proportion to them. Set by MeasureScreen.
        const float ReadingBody=16.5f, LeastBody=15, MostBody=17, MostHead=21, LargestUnit=17/12f;
        float unit=1, bodyTall=ReadingBody, headTall=20;
        internal float Tall(Letters size) => size switch { Letters.Small=>12*Mathf.Min(unit,LargestUnit), Letters.Head=>headTall, Letters.Title=>2*headTall, _=>bodyTall };
        internal float Cell(Signs size) => Mathf.Min(unit,LargestUnit)*(size switch { Signs.Small=>16, Signs.Middle=>24, _=>32 });

        // Nought on a full window, one on the lowest: pieces have a measure for each and nothing in between is a third layout.
        static float Lowness(float unit) => Mathf.InverseLerp(1,LargestUnit,unit);
        bool Dense => Lowness(unit)>.5f;
        const float LowUnit=26/15f;
        static float Points(float unit,float full,float low) => Mathf.Lerp(full,low*LowUnit,Lowness(unit));
        float Points(float full,float low) => Points(unit,full,low);

        // Everything the interface is painted with. They stand together because one is made from the other, in this order.
        internal static readonly Color32 white=new(247,250,252,255), ink=new(22,25,28,255), raised=new(58,64,69,255), slate=new(40,45,49,255);
        static readonly Color32 paper=new(232,238,242,255), plain=new(207,214,219,255), muted=new(170,181,188,255), keyline=new(110,118,123,255), steel=new(84,90,95,255);
        internal static readonly Color32 friendlyMark=new(173,230,246,255), enemyMark=new(255,141,129,255),
            mateMark=new(196,236,150,255);
        // Ground both sides fight for.
        static readonly Color32 contested=new(255,208,139,255);
        // Only a price that can't be paid. Nothing else has this colour.
        static readonly Color32 shortfall=new(255,189,96,255);
        // How much of a colour lies over the field, as the eye sees it. The screen mixes light, which would let more of the bright ground through.
        static Color32 Seen(Color32 tint,float share) => Fade(tint,1-Mathf.GammaToLinearSpace(1-share));
        static readonly Color32 smoke=Seen(ink,.58f), smokeHot=Seen(raised,.70f);
        // A tile lies on the glass and is a shade darker, so the field still shows through both.
        static readonly Color32 tileFace=Seen(new Color32(16,19,23,255),.30f), tileHot=Seen(raised,.45f);
        static readonly Color32 rim=Fade(Color.white,.13f), rimLit=Fade(Color.white,.62f), tileRim=Fade(Color.white,.035f);
        static readonly Color32 fieldRule=Fade(paper,.25f), shadow=new(4,11,16,128);
        // Whole pages of writing lie on nearly closed glass, and what the pointer is over is a shade lighter.
        static readonly Color32 desk=Seen(ink,.90f), fieldHover=Fade(Color.white,.10f);
        const float Corner=4;
        static readonly Rect disc=new(1697,647,134,134), ring=new(1847,647,134,134);

        // One piece of glass: the field shines through it, a thin line goes round it.
        void Plate(Rect r,Color32 tint,Color32 edge)
        {
            float pixel=1/Scale;
            Vector2 Snap(Vector2 p) => new(Mathf.Round(p.x*Scale)*pixel,Mathf.Round(p.y*Scale)*pixel);
            (r.min,r.max)=(Snap(r.min),Snap(r.max));
            float c=Mathf.Min(Mathf.Round(Corner*unit*Scale)*pixel,Mathf.Min(r.width,r.height)*.5f), wide=r.width-2*c, high=r.height-2*c;
            Block(r.x+c,r.y,wide,c,tint);
            Block(r.x,r.y+c,r.width,high,tint);
            Block(r.x+c,r.yMax-c,wide,c,tint);
            Block(r.x+c,r.y,wide,pixel,edge);
            Block(r.x+c,r.yMax-pixel,wide,pixel,edge);
            Block(r.x,r.y+c,pixel,high,edge);
            Block(r.xMax-pixel,r.y+c,pixel,high,edge);
            // The corners are the quarters of the disc and of the ring on the sheet.
            for (int i=0;i<4;i++)
            {
                bool right=(i&1)!=0, low=i>1;
                var at=new Rect(right?r.xMax-c:r.x,low?r.yMax-c:r.y,c,c);
                Rect Quarter(Rect whole) => new(whole.x+(right?whole.width*.5f:0),whole.y+(low?whole.height*.5f:0),whole.width*.5f,whole.height*.5f);
                Paint(at,tint,Quarter(disc));
                Paint(at,edge,Quarter(ring));
            }
        }

        int NameBreak(string text,float room)
        {
            int cut=-1, middle=text.Length/2;
            if (Length(text,Letters.Small)<=room) return cut;
            for (int i=1;i<text.Length-1;i++)
                if (text[i]==' ' && (cut<0 || Mathf.Abs(i-middle)<Mathf.Abs(cut-middle))) cut=i;
            return cut;
        }

        // One line, or two broken at the space that leaves the shorter longest line. The last one stands at the foot.
        void Name(string text,float center,float foot,Color32 tint,float room)
        {
            text=Upper(text);
            float line=Tall(Letters.Small)*1.1f;
            int cut=NameBreak(text,room);
            System.ReadOnlySpan<char> all=text;
            if (cut>0) TextSpan(all[..cut],center,foot-line*1.5f,Letters.Small,tint,Type.Book,Align.Center,0,room);
            TextSpan(all[(cut+1)..],center,foot-line*.5f,Letters.Small,tint,Type.Book,Align.Center,0,room);
        }

        // Equipment is drawn from its model, all on one scale, so its square is fitted and never the shape in it.
        void WeaponSign(string build,string mount,Rect frame,Color32 tint)
        {
            if (ProfileMark(build,mount,frame,tint)) return;
            if (mount.StartsWith("Missile",System.StringComparison.Ordinal) && ProfileMark("Missile","",frame,tint)) return;
            Sign(mount=="Smoke"?"smoke":"mg",frame.center,Signs.Small,tint);
        }
    }
}
