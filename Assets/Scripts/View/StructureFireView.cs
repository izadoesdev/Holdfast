using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Flames and black smoke out of every window that has caught, light on the wall and the street,
        // and sparks. The column over the roof is the smoke that blocks the view, so GroundSmoke draws it.
        // Where bombs have opened the roof, a share of all that leaves there instead.
        void DrawFire(Skirmish game,FieldView field,float tick)
        {
            Frame.Each((e:this,game,field,tick),field.buildings.Live.Count,static (x,i) =>
            {
                var (e,game,field,tick)=x;
                var b=field.buildings.Live[i].Data;
                if (b.Embers>0 && !b.Cleared && b.FellAt is int fell) e.Smoulder(field,b,fell,tick);
                if (b.Fire is not StructureFire fire) return;
                // Our own squad knows its house is alight, though nobody inside sees the outer wall.
                bool held=!field.AirFeed && b.Inside>0 && b.Side==game.Viewer;
                bool heard=false, seen=held;
                float megawatts=fire.Megawatts(b,tick), rooms=fire.Rooms(b,tick);
                var (windows,roof)=WaysOut(b,fire,tick);
                float kept=windows/Mathf.Max(windows+roof,.001f);
                foreach (var vent in fire.Vents)
                {
                    var (post,start)=vent;
                    float age=(tick-start)*Skirmish.Step;
                    if (age<=0) continue;
                    var outward=b.Facing(post).World(0);
                    var mouth=StructureFire.Mouth(b,post)+outward*.24f;
                    e.Blacken(b,post,age,held);
                    // Never light or sound an unwitnessed fire.
                    float burns=kept*StructureFire.Flame(b,vent,tick,rooms,megawatts), share=e.SourceShare(start,mouth,tick,(held,field,mouth),static s=>s.held || s.field.ShowsBlast(s.mouth));
                    seen|=share>0;
                    float heat=burns*share;
                    if (heat<=0) continue;
                    // A headwind rolls it along the wall.
                    float seed=Variation(b.Id*.137f,post), grown=FireSize(burns);
                    var draft=Landscape.Breeze-outward*Mathf.Min(0,Vector3.Dot(Landscape.Breeze,outward));
                    float gust=Gusts(tick*Skirmish.Step,mouth);
                    float phase=age*10+seed*37, pulse=.91f+.12f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.4f);
                    var throat=mouth+outward*.18f+Vector3.up*.28f;
                    float size=(.9f+.2f*seed)*WindowFire;
                    e.BlazeLight(throat,size,heat*pulse);
                    // A fire beside the picture is still heard.
                    if (!heard) { e.Burning.Add((mouth,megawatts*share)); heard=true; }
                    if (!e.smokeView.Contains(mouth+Vector3.up*4,10)) continue;
                    // The flames stand in the opening, where the hot half of it begins, and the wind takes only what is over that.
                    // The smoke of a smaller picture is thinner by itself (Play), and so are its flames.
                    var sill=StructureFire.Sill(b,post)+outward*.05f;
                    e.Blaze(sill+Vector3.up*(Laws.Neutral*Laws.Glass+e.FlameFoot(size*grown)),size*grown,1.5f*age+5*seed,seed>.5f,
                        FuelSmoke,draft,gust,WindowSoot*share,grown*share,megawatts:kept*megawatts);
                    var across=Vector3.Cross(Vector3.up,outward);
                    // The room behind the opening glows.
                    e.Incandescent(sill+Vector3.up*(.5f*Laws.Glass),across*Mathf.Min(.82f,b.PortHalfWidth(post)+.13f),Vector3.up*(.5f*Laws.Glass+.13f),.79f*pulse,.6f*heat);
                    e.Cinders(throat,outward,across,.5f*gust*draft,age,seed,heat,1,e.Detail(e.smokeView.Height));
                }
                if (roof<=0) return;
                // Nobody in the street sees the deck behind a parapet, but the smoke that comes from there and the windows under it.
                seen=seen || e.SmokeSeen(game,field,b,fire,tick);
                for (int j=0;j<b.FractureCount;j++) e.RoofFire(field,b,fire,b.Fracture(j),(1-kept)*megawatts/roof,megawatts/windows,seen,tick);
            },static (x,i) => Frame.Of(x.field.buildings.Live[i].Data));
        }

        // A full fire behind a window: the size of its picture and how much denser its smoke is than that of a free
        // fire of that size.
        const float WindowFire=.41f, WindowSoot=2.2f;
        // The size of the picture in which all smoke over a house ends, 22 m up.
        const float RoofColumn=.8f;

        // A fire that burns with so large a share of its heat is this much smaller (Laws.FlameHeight).
        static float FireSize(float share) => BattleMath.Pow(share,.4f);

        // Hot gas shares the ways out by how much each lets through: the windows that have caught, once their glass is
        // gone, and the holes in the roof.
        static (float windows,float roof) WaysOut(Structure b,StructureFire fire,float tick)
        {
            float windows=0, roof=0;
            foreach (var vent in fire.Vents)
                windows+=StructureFire.Air(b,vent.post)*Mathf.SmoothStep(0,1,.6f*StructureFire.Seconds(tick-vent.tick));
            for (int i=0;i<b.FractureCount;i++) roof+=RoofDraws(b,fire,b.Fracture(i),tick);
            return (windows,roof);
        }

        // Over a block's top flat lie more storeys, and a hole at the far end of a hall draws nothing from the fire.
        static float RoofDraws(Structure b,StructureFire fire,in Structure.WallHit hit,float tick)
        {
            if (!hit.OnRoof || !hit.Opened || b.Tower) return 0;
            var at=b.ToWorld(hit.Point.Ground());
            bool near=false;
            foreach (var vent in fire.Vents) near|=(b.Port(vent.post)-at).sqrMagnitude<Laws.Dwelling*Laws.Dwelling;
            if (!near) return 0;
            var gap=hit.Opening(b).size;
            return Laws.VentedFire(gap.x,gap.z)*Mathf.SmoothStep(0,1,StructureFire.Seconds(tick-hit.Tick));
        }

        // Whether anybody sees the smoke that stands over this house.
        bool SmokeSeen(Skirmish game,FieldView field,Structure b,StructureFire fire,float tick)
        {
            foreach (var cloud in map.Smoke)
                if (cloud.Side==0 && !cloud.Dust && cloud.Tick<=tick)
                    foreach (var vent in fire.Vents)
                        if (StructureFire.Plume(b,vent.post)==cloud.Origin && SmokeShare(game,field,cloud,tick)>0) return true;
            return false;
        }

        // Each hole gives off so many megawatts for each that it could feed. The room shows through it and glows as
        // it burns. Once there is enough heat the flames stand out of it, and the smoke climbs on over the house.
        void RoofFire(FieldView field,Structure b,StructureFire fire,in Structure.WallHit hit,float drawn,float glows,bool seen,float tick)
        {
            float megawatts=drawn*RoofDraws(b,fire,hit,tick);
            if (megawatts<=0) return;
            var gap=hit.Opening(b).size;
            // When the rest of the roof has gone, it leaves over the walls.
            var at=b.ToWorld(hit.Point.Ground()).World(b.Foundation+(b.RoofRemains ? hit.Point.y : b.Eaves));
            int start=fire.Vents[0].tick;
            float share=SourceShare(start,at,tick,(seen,field,at),static s=>s.seen || s.field.ShowsBlast(s.at));
            if (share<=0) return;
            float age=StructureFire.Seconds(tick-start), seed=Variation(b.Id*.137f,32+Mathf.RoundToInt(4*hit.Point.x));
            float high=BattleMath.Pow(megawatts/FlamePower,.4f), size=high/reels[(int)Film.Wreck].flame;
            float flames=share*Mathf.Min(1,Laws.FlameHeight(megawatts,gap.x*gap.z)/high);
            float phase=age*9+seed*37, pulse=.91f+.12f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.4f);
            if (flames>0) BlazeLight(at+Vector3.up*(.4f*high),size,flames*pulse);
            if (!smokeView.Contains(at+Vector3.up*8,18)) return;
            float gust=Gusts(tick*Skirmish.Step,at);
            Blaze(at,size,1.5f*age+5*seed,seed>.5f,FuelSmoke,Landscape.Breeze,gust,share,flames,megawatts:megawatts,burning:age,
                most:RoofColumn/size,root:b.RoofRemains ? .75f*gap.z : 0);
            // The glow lies right under the covering, as steep as that.
            Pitched(b,at,out var pitch);
            var across=Slanted(Vector2.right);
            Incandescent(at+Vector3.down*.35f,across*(.5f*gap.x),Slanted(Vector2.up)*(.5f*gap.z),.79f*pulse,
                .6f*share*Mathf.Min(1,glows)*Mathf.SmoothStep(0,1,StructureFire.Seconds(tick-hit.Tick)));
            Cinders(at,Vector3.up,across,.5f*gust*Landscape.Breeze,age,seed,flames,1,Detail(smokeView.Height));

            Vector3 Slanted(Vector2 side)
            {
                var way=b.ToWorld(side)-b.Center;
                return way.World(-pitch.Slope*Vector2.Dot(way,pitch.Down));
            }
        }

        // The column over the roof carries on where the picture at its window ends: so many times as high, thinner, and
        // darker the harder it burns there now. It stands as high as that heat has lifted it, no higher.
        void RoofSmoke(in SmokeCloud cloud,int index,float share,float tick)
        {
            var origin=cloud.Origin;
            float opacity=cloud.Opacity(tick);
            // The next cloud from the same window takes the column over once it has formed.
            for (int i=0;i<map.Smoke.Count;i++)
            {
                var other=map.Smoke[i];
                if (i==index || other.Side!=0 || other.Dust || other.Origin!=origin || other.Tick>tick) continue;
                float thick=other.Opacity(tick);
                if (thick>opacity || thick==opacity && i>index) return;
            }
            float seed=Mathf.Repeat(origin.x*.173f+origin.z*.47f,1), full=(.875f+.25f*seed)*RoofColumn, size=full, torn=0, burns=1;
            if (map.StructureAt(origin.Ground(),.8f) is Structure house)
            {
                // When the house falls it tears off, and the wind takes it away behind the dust.
                if (house.FellAt is int fell) torn=StructureFire.Seconds(tick-fell);
                else
                {
                    if (house.Fire is not StructureFire fire) return;
                    int from=fire.Vents.Count-1;
                    while (from>=0 && StructureFire.Plume(house,fire.Vents[from].post)!=origin) --from;
                    if (from<0) return;
                    var (windows,roof)=WaysOut(house,fire,tick);
                    burns=fire.Flame(house,fire.Vents[from],tick)*windows/Mathf.Max(windows+roof,.001f);
                    if (burns<=0) return;
                    size=Mathf.Min(size,Laws.SmokeRise(fire.Megawatts(house,tick),StructureFire.Seconds(tick-fire.Vents[from].tick),
                        Landscape.Breeze.magnitude)/(Tall*reels[(int)Film.Wreck].spans[0]));
                }
            }
            if (torn>=4) return;
            float thickness=Mathf.Min(1.9f,WindowSoot*2*WindowFire*Laws.PlumeThins(full/(WindowFire*burns)));
            Blaze(origin+Vector3.up*2,size,tick*Skirmish.Step+9*seed,seed>.5f,FuelSmoke,
                Landscape.Breeze,1,thickness*share*opacity,0,WindAt(10)*torn,torn,torn>0 ? Buried : 0);
        }

        // What a fire leaves round an opening: how many seconds it has burnt there, how many of them the player knows of,
        // and the soot on that wall as it will be in the end. Over holds how far up each corner lies, so it creeps upwards.
        sealed class Char
        {
            internal int House, Post, Shape;
            internal float Burnt, Known, Drawn;
            internal Vector3 Mouth, Before;
            internal int Asked=-1; // the tick somebody was last asked for who sees it
            internal bool Seen;
            internal TintVertex[] Points;
            internal float[] Full, Over;
        }
        readonly List<Char> soots=new();
        const float SootStarts=1.2f, SootDone=9;

        void Blacken(Structure b,int post,float age,bool held)
        {
            Char soot=null;
            foreach (var one in soots) if (one.House==b.Id && one.Post==post) { soot=one; break; }
            if (soot==null)
            {
                var mouth=StructureFire.Mouth(b,post);
                soots.Add(soot=new Char { House=b.Id, Post=post, Mouth=mouth, Before=mouth+b.Facing(post).World(0)*.24f });
            }
            soot.Burnt=Mathf.Max(soot.Burnt,age);
            if (held) soot.Known=soot.Burnt;
        }

        // For how many seconds a fire has burnt right behind what hangs there before the wall.
        float Scorched(Structure house,Vector3 at,Vector3 outward)
        {
            float burnt=0;
            foreach (var soot in soots)
                if (soot.House==house.Id && house.Level(soot.Post)==0 && Vector3.Dot(house.Facing(soot.Post).World(0),outward)>.7f)
                {
                    var off=StructureFire.Mouth(house,soot.Post)-at;
                    off-=outward*Vector3.Dot(off,outward);
                    if (off.Ground().magnitude<house.PortHalfWidth(soot.Post)+.45f) burnt=Mathf.Max(burnt,soot.Known);
                }
            return burnt;
        }

        // It stays until the house is repaired or falls. When a hit changes the walls it is laid anew, one opening to a picture
        // and in turn. The others keep theirs until then.
        void DrawSoot(FieldView field)
        {
            Char laid=null;
            for (int i=soots.Count-1;i>=0;i--)
            {
                var soot=soots[i];
                var b=map.Structures[soot.House];
                if (b.Collapsed || b.Burnt==0 && b.Fire==null) { soots.RemoveAt(i); continue; }
                // Who sees it changes with the battle, not with the picture.
                if (soot.Known<soot.Burnt && soot.Asked!=sourceTick) (soot.Asked,soot.Seen)=(sourceTick,field.ShowsBlast(soot.Before));
                if (soot.Seen) soot.Known=soot.Burnt;
                if (soot.Known<=SootStarts || soot.House>=field.WallCount || !smokeView.Contains(soot.Mouth+Vector3.up,3)) continue;
                var (shape,cut)=field.WallState(soot.House);
                if (cut) continue;
                if (laid==null && (soot.Points==null || soot.Shape!=shape))
                {
                    (laid,soot.Shape)=(soot,shape);
                    Settle(field,b,soot);
                }
                if (soot.Points==null) continue;
                float known=Mathf.Min(soot.Known,SootDone);
                if (soot.Drawn!=known)
                {
                    soot.Drawn=known;
                    float up=1.9f*(known-SootStarts)/(SootDone-SootStarts);
                    for (int k=0;k<soot.Points.Length;k++)
                        soot.Points[k]=new(soot.Points[k].Position,Black(soot.Full[k]*Mathf.SmoothStep(0,1,(up-soot.Over[k])/.7f)));
                }
                stainPoints.AddRange(soot.Points);
            }
            // To the end of the queue, which is read from the back.
            if (laid==null) return;
            soots.Remove(laid);
            soots.Insert(0,laid);
        }

        // The blue below zero as in Lit.
        static Color Black(float cover) => new(.005f,.0043f,-.004f,cover);

        // Lay it on the wall that stands there: over the opening as high as flames and smoke reach, narrower beside it, and
        // no further than there is wall. A church window is taller than others and a gate wider, with a post at each leaf, so
        // the head and the sides of the opening are looked for on the wall itself.
        void Settle(FieldView field,Structure b,Char soot)
        {
            const float bottom=-.3f; // under the sill
            // In front of the frame and the lintel. The chapel's pointed stone (Art/parish.py) stands .15 m out of the wall and
            // ends .9 m over the glass. Soot fills the arch first and spreads over the wall from there. In front (-1)
            // and behind (1) the gable carries that wall on, though it belongs to the roof. A damaged chapel has lost the front one.
            bool chapel=b.Model=="Chapel";
            float end=b.ToLocal(b.Center+b.Facing(soot.Post)).y;
            bool gable=chapel && (end>.5f || end<-.5f && !b.Damaged);
            var (lift,arch)=chapel ? (.17f,.9f) : (.08f,0f);
            float half=b.PortHalfWidth(soot.Post), high=Mathf.Max(.5f,StructureFire.Above(b,soot.Post)), seed=b.Id*.137f;
            var outward=b.Facing(soot.Post).World(0);
            var across=Vector3.Cross(Vector3.up,outward);
            var head=StructureFire.Sill(b,soot.Post)+Vector3.up*Laws.Glass;
            Vector3 face=default;
            soot.Points=System.Array.Empty<TintVertex>();
            soot.Drawn=0;
            float tall=Laws.Glass;
            for (;!Wall(0,.05f);head.y+=.05f,tall+=.05f) if (tall>Laws.Glass+1.2f) return;
            float from=-Jamb(-1), to=Jamb(1);
            float left=from-Ends(from,.15f,-1,0,.62f), right=to+Ends(to,.15f,1,0,.62f), top=arch+Mathf.Min(1.6f*high,gable ? 1.1f : 9);
            for (int k=0;k<=2 && !gable;k++) top=Mathf.Min(top,Ends(Mathf.Lerp(from,to,.5f*k),0,0,1,top));
            float middle=.5f*(from+to);
            half=.5f*(to-from);
            face=head+outward*(Vector3.Dot(face-head,outward)+lift);

            System.Span<float> columns=stackalloc[] { from-.62f,from-.32f,from-.13f,from,middle-.4f*half,middle+.4f*half,to,to+.13f,to+.32f,to+.62f };
            System.Span<float> rows=stackalloc[] { bottom-tall,-tall,-.58f*tall,-.25f*tall,0,
                arch+.12f*high,arch+.3f*high,arch+.5f*high,arch+.72f*high,arch+.96f*high,arch+1.25f*high,arch+1.6f*high };
            foreach (ref float x in columns) x=Mathf.Clamp(x,left,right);
            foreach (ref float y in rows) y=Mathf.Min(y,top);
            var points=new List<TintVertex>();
            var full=new List<float>();
            var over=new List<float>();
            for (int r=1;r<rows.Length;r++)
                for (int c=1;c<columns.Length;c++)
                {
                    if (rows[r]<=rows[r-1] || columns[c]<=columns[c-1]) continue;
                    Corner(columns[c-1],rows[r-1]); Corner(columns[c],rows[r-1]); Corner(columns[c],rows[r]); Corner(columns[c-1],rows[r]);
                    int n=full.Count-4;
                    if (Mathf.Max(Mathf.Max(full[n],full[n+1]),Mathf.Max(full[n+2],full[n+3]))>=HalfAlphaStep) continue;
                    points.RemoveRange(n,4); full.RemoveRange(n,4); over.RemoveRange(n,4);
                }
            (soot.Points,soot.Full,soot.Over)=(points.ToArray(),full.ToArray(),over.ToArray());

            void Corner(float x,float y)
            {
                // Under the slates of the gable, which rises 2.57 m from the side walls to the middle.
                if (gable) y=Mathf.Min(y,b.Foundation+b.Plan.top+2.57f*(1-Mathf.Abs(b.ToLocal((face+across*x).Ground()).x)/b.Half.x)-.12f-face.y);
                points.Add(new(face+across*x+Vector3.up*y,default));
                full.Add(Thick(x,y));
                over.Add(Mathf.Max(0,(y-arch)/high));
            }

            float Thick(float x,float y)
            {
                x-=middle;
                float beside=Mathf.Abs(x)-half, down=-y/tall;
                if (y>=0)
                {
                    float up=Mathf.Max(0,y-arch)/high, lobe=Mathf.PerlinNoise(x/.23f+31,seed)-.5f, ragged=Mathf.PerlinNoise(y/.31f+2*x,seed+7)-.5f;
                    float side=1-Smooth(.6f,1.25f,Mathf.Abs(x-.06f*y)/(half*(1.2f+.45f*up))+.25f*ragged);
                    return .94f*side*(1-Smooth(.1f,1.35f,up+.8f*lobe));
                }
                if (down<=1) return beside<=.001f ? .74f-.32f*down : .85f*(1-Smooth(0,.34f,beside+.15f*down))*(1-.55f*down);
                return .4f*(1-Smooth(0,-bottom,-tall-y))*(1-Smooth(0,.3f,beside));
            }

            static float Smooth(float from,float to,float at) => Mathf.SmoothStep(0,1,(at-from)/(to-from));

            // How far to that side the opening goes: up to the wall beside it, or to where the next leaf has its own post.
            float Jamb(int side)
            {
                float x=half;
                while (x<half+.3f && !Wall(side*x,-.3f)) x+=.04f;
                return x;
            }

            // Walk from there until the wall ends, at the most so far, then halve the last step.
            float Ends(float x,float y,int sideways,int up,float most)
            {
                float held=0, next=.18f;
                while (held<most)
                {
                    next=Mathf.Min(next,most);
                    if (!Wall(x+sideways*next,y+up*next)) break;
                    held=next;
                    next+=.35f;
                }
                if (held>=most) return most;
                for (int k=0;k<3;k++)
                {
                    float middle=.5f*(held+next);
                    if (Wall(x+sideways*middle,y+up*middle)) held=middle; else next=middle;
                }
                return held;
            }

            // A seam between two walls counts as an edge, so what stands on one is looked for on both sides of it.
            bool Wall(float x,float y) => Stands(x,y) || Stands(x-.03f,y-.02f) || Stands(x+.03f,y+.02f);

            bool Stands(float x,float y)
            {
                var to=head+across*x+Vector3.up*y;
                if (field.WallSupport(b.Id,to+outward,to-outward,.01f,out var at,out var normal)<=0 || Vector3.Dot(normal,outward)<.9f) return false;
                face=at;
                return true;
            }
        }

        // The dust of a falling house reaches this far out from its middle, and hides the smoke of its fire.
        const float Buried=15;

        // A house that falls presses its fire down. After a second or two thin smoke comes out of the top of the
        // dust, at first in the colour of that dust. As the dust clears it reaches down to the heap, black again,
        // and flames break through in two places until the fuel is gone.
        void Smoulder(FieldView field,Structure ruin,int fell,float tick)
        {
            var (age,heat,wide)=StructureFire.Smoulder(ruin,tick-fell);
            if (heat<=0) return;
            var middle=ruin.Center.World(ruin.Foundation+1);
            float share=SourceShare(fell,middle,tick,(field,middle),static s=>s.field.ShowsBlast(s.middle+Vector3.up))*heat;
            if (share<=0) return;
            float seed=Variation(ruin.Id*.137f,0);
            float grown=Mathf.SmoothStep(0,1,age/7), above=1-Mathf.SmoothStep(0,1,(age-2.2f)/3.6f);
            // It burns hottest under where it was hit (Glazing.shader chars the same place).
            var hit=.4f*(ruin.BreakOrigin-ruin.Center).World(0);
            float flames=share*StructureFire.BreakThrough(age);
            float main=wide*(.68f+.2f*seed), other=wide*(.42f-.1f*seed);
            if (flames>0)
            {
                float phase=age*9+seed*37;
                float pulse=flames*(.9f+.1f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.4f));
                BlazeLight(middle+hit+Vector3.up*.6f,main,pulse);
                BlazeLight(middle-1.1f*hit+Vector3.up*.6f,other,pulse);
                Burning.Add((middle+hit,flames*(Power(main,0)+Power(other,0))));
            }
            if (!smokeView.Contains(middle+Vector3.up*8,18)) return;
            var smoke=Mixed(Masonry(ruin).dust,FuelSmoke,.6f+.4f*grown);
            float gust=Gusts(tick*Skirmish.Step,middle);
            Blaze(middle+hit+Vector3.up*(10*wide*above),main,age+9*seed,seed>.5f,smoke,Landscape.Breeze,gust,
                share*Mathf.SmoothStep(0,1,age)*(.55f+.15f*grown),flames,torn:1.4f*above,behind:Buried);
            if (flames<=0) return;
            Blaze(middle-1.1f*hit,other,age+4*seed,seed<=.5f,smoke,Landscape.Breeze,gust,.5f*flames,flames);
        }
    }
}
