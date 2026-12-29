using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A house takes a bomb: its own roof flies up, comes down on the pitch, slides over the eave and lies in the
    // street. Its dust rolls out of the hole and is pushed out through the door and the windows.
    public sealed partial class FieldEffects
    {
        // What a roof breaks into. Tiles and slabs go in lumps, sheet and battens in strips.
        readonly struct Covering
        {
            public readonly Color Grit;
            public readonly Kind Kind;
            readonly float small,large;
            public Covering(Color grit,Kind kind,float small,float large) => (Grit,Kind,this.small,this.large)=(grit,kind,small,large);

            // Few pieces are big.
            public float Size(float dice) => Mathf.Lerp(small,large,dice*dice);
            // What it covered, in square metres. A strip is three times as long as wide.
            public float Area(float size) => (Kind==Kind.Splinter ? 3*.7f : 1)*size*size;
        }

        static readonly Covering
            Tiles=new(new(.3f,.115f,.065f),Kind.Shard,.11f,.34f),
            Slates=new(new(.13f,.135f,.14f),Kind.Shard,.11f,.32f),
            SheetMetal=new(new(.17f,.185f,.16f),Kind.Splinter,.11f,.3f);
        static Covering FlatSlab => new(Concrete.grit,Kind.Shard,.09f,.42f);
        static Covering Screed => new(Plaster.grit,Kind.Shard,.09f,.4f);
        static Covering Battens => new(Timber.grit,Kind.Splinter,.09f,.18f);

        // The covers are those of Art/district.py, parish.py, highstreet.py and industry.py. Three models come in styles.
        static Covering Roofing(Structure house,int style) => house.Desert ? Screed : house.HasTerrace || house.Tower ? FlatSlab : house.Model switch
        {
            "Farm" => style<1 ? Tiles : SheetMetal,
            "Barn" => style==2 ? Tiles : SheetMetal,
            "Bakery" or "Inn" or "Smithy" => Tiles,
            "Lodge" => Slates,
            "Mill" or "Hangar" or "Chapel" or "Schoolhouse" or "TownHall" or "Drapers" or "LoomWorks" or "Creamery" or "GoodsHall" => SheetMetal,
            _ => FlatSlab
        };

        static int RoofStyle(FieldView view,Structure house) =>
            house!=null && (uint)house.Id<(uint)view.buildings.Count ? view.buildings[house.Id].RoofStyle : -1;

        // How a loose piece holds on to a roof. A tile that is only laid there would stay (.6), one that tumbles does not.
        const float RoofGrip=.35f, Gravity=9.8f;

        // The slope where a roof was struck. The way down is one of the house's own axes.
        struct Pitch
        {
            public Vector3 At;
            public Vector2 Down, Along;
            public float Slope, Eave, Ridge, Left, Right; // metres from the hit
        }

        readonly List<Structure> roofed=new(1);

        // The height of the roof there, by the ray that stops the shells themselves.
        float RoofHeight(Structure house,Vector2 at,float near)
        {
            roofed.Clear();
            roofed.Add(house);
            return ShotPath.Landing(map,at,near+3,near-3,roofed);
        }

        // False once the roof has gone, as it may have with this very bomb.
        bool Pitched(Structure house,Vector3 at,out Pitch roof)
        {
            // Just outside the hole, and no further off than the next course of tiles.
            const float beside=.95f, ledge=1.6f, overhang=.3f;
            var spot=house.ToLocal(at.Ground());
            var half=house.Half;
            int steep=0;
            bool stands=false;
            var fall=Vector2.zero;
            for (int axis=0;axis<2;axis++)
            {
                // Away from the middle first, where no ridge can lie between.
                int away=spot[axis]<0 ? -1 : 1;
                for (int side=away;;side=-away)
                {
                    var next=spot;
                    next[axis]+=side*beside;
                    float drop=Mathf.Abs(next[axis])>half[axis] ? ledge : at.y-RoofHeight(house,house.ToWorld(next),at.y);
                    // Another hole, a chimney or the edge says nothing about the pitch.
                    if (Mathf.Abs(drop)<ledge)
                    {
                        stands=true;
                        fall[axis]=side*drop/beside;
                        break;
                    }
                    if (side!=away) break;
                }
            }
            if (Mathf.Abs(fall.y)>Mathf.Abs(fall.x)) steep=1;
            float slope=fall[steep], way=slope<0 ? -1 : 1, outward=way*spot[steep];
            // A saw-tooth falls towards the middle of the house. What comes down there stays in the valley.
            bool level=Mathf.Abs(slope)<.05f || outward<-beside;
            Vector2 Axis(int axis,float sign)
            {
                var unit=Vector2.zero;
                unit[axis]=sign;
                return house.ToWorld(unit)-house.Center;
            }
            roof=new Pitch
            {
                At=at, Down=Axis(steep,way), Along=Axis(1-steep,1), Slope=level ? 0 : Mathf.Abs(slope),
                Eave=half[steep]-outward+(level ? 0 : overhang), Ridge=level ? half[steep]+outward : Mathf.Max(0,outward),
                Left=-half[1-steep]-spot[1-steep], Right=half[1-steep]-spot[1-steep]
            };
            return stands;
        }

        // One piece of the roof, all of its way: up, back down on the pitch, along it and over the eave. A piece that
        // misses the roof falls straight to the ground, one on a flat roof stays up there.
        void Shed(Structure house,in Pitch roof,bool stands,Vector2 from,Vector3 velocity,float born,Covering cover,float size)
        {
            var tint=Broken(cover.Grit);
            // It lies on the tiles, not in them.
            var at=roof.At+(roof.Down*from.x+roof.Along*from.y).World(.35f*size-roof.Slope*from.x);
            var level=velocity.Ground();
            float down=Vector2.Dot(level,roof.Down), along=Vector2.Dot(level,roof.Along);
            for (int side=1;stands && side>=(roof.Slope>0 ? -1 : 1);side-=2)
            {
                // Beyond the ridge the other half falls away as steeply.
                float tilt=side*roof.Slope, climb=velocity.y+tilt*down;
                float above=side>0 ? 0 : -2*roof.Slope*(roof.Ridge+from.x);
                float root=climb*climb+2*Gravity*above;
                if (root<0) continue;
                float flew=(climb+Mathf.Sqrt(root))/Gravity, s=from.x+down*flew, w=from.y+along*flew;
                if (flew<0 || w<roof.Left || w>roof.Right) continue;
                float left=side>0 ? roof.Eave-s : s+2*roof.Ridge+roof.Eave;
                if (left<0 || (side>0 ? s<-roof.Ridge : s>=-roof.Ridge)) continue;

                var contact=at+velocity*flew+Vector3.down*(.5f*Gravity*flew*flew);
                var fell=velocity+Vector3.down*(Gravity*flew);
                float run=Mathf.Sqrt(1+roof.Slope*roof.Slope);
                var way=(roof.Down*side).World(-roof.Slope)/run;
                var normal=(roof.Down*tilt).World(1)/run;
                // The blow takes its speed off the roof and friction part of the rest.
                float start=Mathf.Max(0,Vector3.Dot(fell,way)+RoofGrip*Mathf.Min(0,Vector3.Dot(fell,normal)));
                float pull=Gravity*(roof.Slope-RoofGrip)/run, leaves=start*start+2*pull*left*run;
                leaves=Mathf.Sqrt(Mathf.Max(0,leaves));
                float slid=2*left*run/Mathf.Max(.001f,start+leaves);
                // On a gentle slope it stops, or creeps for so long that it may as well.
                if (roof.Slope==0 || leaves<.2f || slid>LongestSlide)
                {
                    Rest(contact,normal,flew);
                    return;
                }
                ref var m=ref Add(cover.Kind,contact+way*(left*run),way*leaves,born+(flew+slid)/Skirmish.Step,LumpRest,size,tint);
                if (m.Life<=0) return;
                m.Fall=Gravity;
                m.Before=new Descent(way*pull,fell,slid,flew);
                LandClod(ref m,LumpRest);
                return;
            }
            Clod(at,velocity,born,float.NegativeInfinity,size,tint,LumpRest,cover.Kind);

            void Rest(Vector3 contact,Vector3 normal,float flew)
            {
                // Where the roof really is: on a parapet, in a valley, or not there at all.
                float lift=.35f*size, height=RoofHeight(house,contact.Ground(),contact.y-lift)+lift;
                if (height<contact.y-2)
                {
                    Clod(at,velocity,born,float.NegativeInfinity,size,tint,LumpRest,cover.Kind);
                    return;
                }
                contact.y=height;
                ref var m=ref Add(cover.Kind,at,velocity,born,flew+RoofRest,size,tint);
                if (m.Life<=0) return;
                m.Fall=Gravity;
                m.Aloft=true;
                m.Bounce=new Debris(contact,normal,flew);
                m.Land=flew;
            }
        }

        const float LumpRest=1.3f, RoofRest=8, LongestSlide=5;

        // The pieces together are as large as the hole. That in the skin is as large as the rules cut it (Structure.WallHit.Opening) for a mortar's bomb, and goes
        // with the size of the burst.
        const float TornByMortar=1.44f*1.44f;
        static float Torn(float size) => TornByMortar*size/BlastCharge.Mortar.Scale;

        // Steeply up, so that most of it comes down again within ten metres: on the house and in the street before it.
        Vector3 Lofted(float speed)
        {
            float steep=(44+40*Noise())*Mathf.Deg2Rad;
            speed*=3+5*Noise();
            return (Turn(2*Mathf.PI*Noise())*(speed*Mathf.Cos(steep))).World(speed*Mathf.Sin(steep));
        }

        void Unroof(Structure house,int style,Vector3 center,float size,float born)
        {
            bool stands=Pitched(house,center,out var roof);
            float speed=Mathf.Sqrt(size), torn=Torn(size);
            var up=(roof.Down*roof.Slope).World(1).normalized;
            var cover=Roofing(house,style);
            Throw(cover,1);
            bool laid=!house.Desert && !house.HasTerrace && !house.Tower;
            if (laid) Throw(Battens,.15f);

            // The courses around the hole have lost their hold and follow, one by one.
            if (stands && roof.Slope>RoofGrip)
                for (float open=.5f*torn;open>0;)
                {
                    float piece=cover.Size(Noise());
                    open-=cover.Area(piece);
                    var from=Turn(2*Mathf.PI*Noise())*(.75f+1.5f*Noise());
                    if (from.x<-roof.Ridge || from.x>roof.Eave || from.y<roof.Left || from.y>roof.Right) continue;
                    Shed(house,roof,true,from,Vector3.zero,born+(.3f+2.2f*Noise()*Noise())/Skirmish.Step,cover,piece);
                }

            // The dust of the rooms leaves by every other way out.
            var dust=Masonry(house).dust;
            Exhale(house,dust,born+.12f/Skirmish.Step,3.9f*size,-1,4,center.y-8);

            void Throw(Covering stuff,float share)
            {
                for (float open=share*torn;open>0;)
                {
                    float piece=stuff.Size(Noise());
                    open-=stuff.Area(piece);
                    // The fire hides them at first.
                    Shed(house,roof,stands,Turn(2*Mathf.PI*Noise())*(.5f*Noise()),Outward(Lofted(speed),up),
                        born+(.06f+.08f*Noise())/Skirmish.Step,stuff,piece);
                }
            }
        }

        // What a burst beats out of a wall, a roof or a hull, set beside a house blown up in a US Army film (San Pietro, 1945):
        // a pale body of dust that rolls outwards at once, thick enough to hide what is behind it for three seconds, darker
        // where the smoke stands in it. Of the film with the fire only that shows. The small shells of a light cannon leave
        // little smoke: on film their dust is white in the sun.
        void BeatOut(Vector3 center,float scale,float born,Color dust,Vector3 face,Vector3 way)
        {
            // One light cannon round wraps 3 by 4 m within half a second. That and the mortar's cloud lie on a power of two thirds.
            float soot=Mathf.Min(1,scale/.45f);
            scale=Mathf.Max(scale,.45f*Mathf.Pow(soot,2/3f));
            // What rounds on one spot throw up in quick succession rises as one cloud. Its heat adds up, so by the same law of
            // loose clouds it is as much larger, and climbs as much further, as the fourth root of their number.
            float joined=Mathf.Pow(1+Blown(Film.ShellA,center.Ground(),2*CloudHalf*scale,out _),.25f);
            // It stands on what was hit, not half inside it.
            ref var fire=ref Burst(Film.ShellA,center+face*(.4f*reels[(int)Film.ShellA].ball*scale),.8f*scale,born,new(dust.r,dust.g,dust.b,.04f*Fill(Film.ShellA,.8f*scale)),way);
            fire.Life=1.5f;
            // The fire is one bright picture before the dust hides it.
            Blow(center,way,born+1,.8f*scale*reels[(int)Film.ShellA].spans[^1],dust);
            float slow=Mathf.Sqrt(scale/.45f);
            var from=center+face*(2.5f*scale);
            var (body,smoke)=(Mixed(dust,FuelSmoke,.12f*soot),Mixed(dust,FuelSmoke,.5f*soot));
            (body.b,smoke.b)=(0,0);
            Heap(-2.2f,-1,.8f,1.7f,4.2f,2,body);
            Heap(2.4f,.4f,.74f,1.7f,3.8f,3,body);
            Heap(.3f,3.4f,.62f,1.2f,2.6f,4,smoke,1);
            Heap(5,-2.4f,.6f,1.3f,4.2f,6,body);

            void Heap(float aside,float up,float size,float thick,float hang,int late,Color of,float hot=.5f)
            {
                var beside=lens.transform.right*(aside*scale)+Vector3.up*(up*scale);
                Mixes(ref Roll(Film.PuffA,from+beside,.7f*size*scale*joined,born+late*slow,of,Deep(scale)*thick/(joined*joined),1.05f,.75f,hang*slow),slow,Vector3.up*hot,beside);
            }
        }

        // Dust that has rolled over the eaves comes down the walls that show, and what the falling pieces beat up lies along
        // their foot. A wall that already stands in it takes no more.
        void Wrap(Structure house,Vector3 center,float scale,float born,Color dust)
        {
            dust.b=0;
            float slow=Mathf.Sqrt(scale/.45f), floor=map.Elevation(center.Ground());
            var spot=house.ToLocal(center.Ground());
            int walls=0;
            for (int side=0;side<4;side++)
            {
                int across=side&1;
                var normal=Vector2.zero;
                normal[across]=side<2 ? 1 : -1;
                var way=(house.ToWorld(normal)-house.Center).World(0);
                float gap=house.Half[across]-normal[across]*spot[across];
                if (Vector3.Dot(way,smokeForward)>-.2f || gap>14*scale) continue;
                for (int k=0;k<2;k++)
                {
                    var at=normal*house.Half[across];
                    float half=house.Half[1-across];
                    at[1-across]=Mathf.Clamp(spot[1-across]+(k==0 ? -1 : 1)*(1.5f+1.5f*Noise())*scale*2,-.8f*half,.8f*half);
                    float size=(.42f+.1f*Noise())*scale, lower=5.5f+1.3f*walls+2*k;
                    var beside=house.ToWorld(at).World(Mathf.Max(floor+.5f,center.y-lower*scale))+way*(1.9f*scale);
                    if (!Stands(beside,born,size)) Roll(Film.PuffA,beside+Vector3.down*(2.6f*size),size,born+7+4*(walls+2*k),dust,1.1f,1.4f,.55f,4*slow);
                }
                var foot=house.ToWorld(normal*(house.Half[across]+2.8f*scale)+Vector2.Perpendicular(normal)*(.2f*Beside(across)));
                float low=(.55f+.15f*Noise())*scale;
                if (map.Size.Inside(foot) && !Stands(GroundPoint(map,foot),born,low)) Settle(GroundPoint(map,foot),low,born+Drop(center.y-floor)+5*walls,dust);
                walls++;
            }

            float Beside(int across) => Mathf.Clamp(spot[1-across],-house.Half[1-across],house.Half[1-across]);
        }

        // How many ticks something takes to fall so far.
        static float Drop(float metres) => Mathf.Sqrt(2*Mathf.Max(0,metres)/Gravity)/Skirmish.Step;

        // Low dust where pieces have come down. It rolls out a little and hangs.
        void Settle(Vector3 at,float size,float born,Color dust,float thick=.7f,float starts=1.7f)
        {
            dust.b=0;
            Roll(Film.PuffA,at+Vector3.down*(3*size),size,born,dust,thick,starts,.45f,4.4f*Mathf.Sqrt(size/.28f));
        }

        // Whether a cloud from a moment ago, at least half as large, still stands there. Dust as thick as this takes on no more.
        bool Stands(Vector3 at,float born,float size)
        {
            const float within=2, seconds=2;
            for (int i=moteCount-1;i>=0;i--)
            {
                ref var m=ref motes[i];
                if (m.Kind==Kind.Burst && m.Hang>2 && m.Size>=.5f*size && Mathf.Abs(born-m.Born)*Skirmish.Step<seconds && (m.Film is Film.PuffA or Film.PuffB) &&
                    (m.At.Ground()-at.Ground()).sqrMagnitude<within*within) return true;
            }
            return false;
        }

        // A bomb that came in through a hole or a grenade thrown in goes off in the room. The walls keep it in, so more
        // leaves by the openings, and the dust stands up out of the roof a bomb came through.
        void Indoors(Structure house,Vector3 center,float size,float born,bool throughRoof)
        {
            var dust=Masonry(house).dust;
            Exhale(house,dust,born+.05f/Skirmish.Step,5.7f*size,-1,5,float.NegativeInfinity);
            float top=house.Foundation+house.Eaves;
            if (throughRoof && center.y<top) Settle(center.Ground().World(top),.3f*size,born+2,dust);
        }

        // A post or a camp is boards and bags: its timber flies, its bags tear and their fill comes down as dust. So much of
        // the hole was timber: half in a camp, a fifth in a bunker, whose beams lie under bags, and none in an open nest.
        void Splintered(Structure wall,Vector3 center,float size,float born,float floor)
        {
            float speed=Mathf.Sqrt(size), timber=wall?.CrewWork!=true ? .5f : wall.OpenWork ? 0 : .2f;
            for (int k=Mathf.RoundToInt(BagLumps*(1-timber)*Mathf.Sqrt(Torn(size)));k>0;k--)
                Unbag(center+Vector3.up*.3f,Lofted(speed),born+(.06f+.08f*Noise())/Skirmish.Step,floor,k%2==0);
            for (float open=timber*Torn(size);open>0;)
            {
                float piece=Battens.Size(Noise());
                open-=Battens.Area(piece);
                Clod(center+Vector3.up*.3f,Lofted(speed),born+(.06f+.08f*Noise())/Skirmish.Step,floor,piece,Broken(Battens.Grit),LumpRest,Battens.Kind);
            }
            Loosen(center,.3f*size,born+.1f/Skirmish.Step,Dusty(1));
        }

        // Works the viewer can see there. A field work laid in a line has no boards to speak of.
        static bool Camp(Skirmish game,FieldView view,Vector2 at)
        {
            var armies=game.Armies;
            for (int i=0;i<armies.Count;i++)
                foreach (var site in armies[i].Sites)
                    if (!site.Plan.Line && (site.Position-at).sqrMagnitude<.25f*site.Plan.Width*site.Plan.Depth &&
                        view.ShowsSite(site)) return true;
            return false;
        }

        // Air pressed out of the rooms takes dust along through the door (-1) and those windows that show, so many metres wide.
        void Exhale(Structure house,Color dust,float tick,float wide,int first,int most,float above)
        {
            var last=Vector3.positiveInfinity;
            dust.b=0;
            for (int i=first, jets=0;jets<most && (i<0 || house.HasPort(i));i++)
            {
                var way=i<0 ? (house.ToWorld(Vector2.down)-house.Center).World(0) : house.Facing(i).World(0);
                var mouth=i<0 ? house.ToWorld(new(0,-house.Half.y)).World(house.Foundation+house.Floor+.5f*house.DoorHeight) :
                    StructureFire.Mouth(house,i);
                if (i>=0 && house.IsRoof(i) || mouth.y<above || Vector3.Dot(way,smokeForward)>-.2f || (mouth-last).sqrMagnitude<9) continue;
                // A gust out of the opening, and behind it the cloud that rolls out after it and hangs before the wall.
                float late=tick+.12f*jets++/Skirmish.Step, size=1.15f*wide/reels[(int)Film.PuffA].spans[^1];
                last=mouth;
                Roll(Film.PuffA,mouth+way*(.16f*wide)+Vector3.down*(2*size),size,late,dust,1.2f,.9f,1.1f,1.1f*Mathf.Sqrt(wide));
            }
        }

        // The roof goes, and what lay on it goes along.
        void LetGo(Structure house,float tick)
        {
            for (int i=0;i<moteCount;i++)
            {
                ref var m=ref motes[i];
                if (!m.Aloft || m.Life<=0 || !house.Contains(m.Bounce.Contact.Ground(),1)) continue;
                float age=(tick-m.Born)*Skirmish.Step;
                if (age>0)
                {
                    m.At=Where(m,age);
                    m.Velocity=age<m.Land ? m.Velocity+Vector3.down*(Gravity*age) : Vector3.zero;
                    m.Born=tick;
                }
                m.Aloft=false;
                LandClod(ref m,LumpRest);
            }
        }
    }
}
