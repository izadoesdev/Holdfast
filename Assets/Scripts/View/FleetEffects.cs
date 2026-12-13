using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Only visible figures submit a sample. There is no persistent emitter
        // to follow a contact into the fog or to replay on reacquisition.
        internal const float SmokeSeconds=26;
        struct Wake
        {
            public Role Role;
            public FieldView.VehicleRig Rig;
            public Vector3 Point;
            public Quaternion Frame;
            public float Speed, Wear, Seed, Age, Landed, Work;
            public bool Lost;
        }
        readonly List<Wake> fleet=new(32);

        internal void Motor(Role role,Vector3 point,Quaternion frame,in Motion pose,float seed,
                            float age,float landed,float work,FieldView.VehicleRig rig)
        {
            if (pose.Dead ? landed>=SmokeSeconds : pose.Wear==0 && pose.Speed<.45f && work==0 &&
                role is not (Role.Kestrel or Role.Kite or Role.Ambulance)) return;
            fleet.Add(new Wake { Role=role, Point=point, Frame=frame, Speed=pose.Speed, Rig=rig,
                Wear=pose.Wear, Lost=pose.Dead, Seed=seed, Age=age, Landed=landed, Work=work });
        }

        void Fleet(Camera camera,float time,Vector3 right,Vector3 up)
        {
            float size=camera.orthographicSize;
            foreach (var v in fleet)
            {
                float wind=v.Wear>0 ? .72f+.55f*Landscape.Gust(time,v.Point.x,v.Point.z) : 1;
                if (v.Lost)
                {
                    Wreck(v,right,up,size,wind);
                    continue;
                }
                var aft=v.Frame*Vector3.forward;
                var side=v.Frame*Vector3.right;
                float offset=time+v.Seed*4;
                if (v.Wear>0) Damage(v,right,up,size,wind);
                if (size>36) continue;
                if (v.Role is Role.Kestrel or Role.Kite)
                {
                    bool kite=v.Role==Role.Kite;
                    for (int s=-1;s<=1;s+=2)
                    {
                        var lamp=kite ? v.Point+v.Frame*new Vector3(s*.258f,.2f,.295f) : v.Rig.WingLight(s);
                        Beacon(lamp,right,up,kite ? .049f : .136f,offset+s*.16f,
                            s<0 ? new Color(2.6f,.28f,.11f) : new Color(.23f,1.49f,1.14f));
                    }
                    if (!kite && v.Speed<10) Surface(v.Point,right,up,offset,1-v.Speed*.1f,true);
                    continue;
                }
                if (v.Role==Role.Ambulance)
                {
                    var roof=v.Point+v.Frame*new Vector3(0,2.695f,-1.4f);
                    for (int s=-1;s<=1;s+=2)
                        Beacon(roof+side*(s*.57f),right,up,.205f,offset*1.28f+s*.17f,new Color(.48f,1.39f,3.8f));
                }
                else if (v.Work>0 && v.Role is Role.Hauler or Role.IFV)
                {
                    // Loading marks at the existing rear light clusters.
                    var lamp=v.Role==Role.IFV ? new Vector3(1.115f,1.94f,3.31f) : new Vector3(1.04f,1.025f,4.32f);
                    for (int s=-1;s<=1;s+=2)
                        Beacon(v.Point+v.Frame*new Vector3(s*lamp.x,lamp.y,lamp.z),right,up,
                            .156f*v.Work,offset,new Color(3.2f,.48f,.054f));
                }
                else if (v.Work>0 && v.Role is Role.Workshop or Role.Mole)
                {
                    bool digging=v.Role==Role.Mole;
                    var lamp=digging ? v.Rig.CabLight : v.Point+v.Frame*new Vector3(0,2.61f,-1.437f);
                    Beacon(lamp,right,up,.188f*v.Work,offset,new Color(3.4f,1.42f,.26f));
                    if (digging) Surface(v.Rig.BucketEdge,right,up,offset,v.Work,false);
                }
                float strength=Mathf.Clamp01((v.Speed-.5f)*.19f);
                if (strength<=0 || map.Bridge(v.Point.Ground())) continue;
                float length=v.Role is Role.Hauler or Role.Warden ? 3.38f : 2.22f;
                for (int i=0;i<6;i++)
                {
                    float t=Mathf.Repeat(offset*1.15f+i*.382f,1);
                    float r=(.22f+t*.69f)*(.57f+strength*.56f);
                    var point=v.Point+aft*(length+t*v.Speed*.31f)+side*((i%2==0?1:-1)*(1.075f+t*.34f));
                    point.y+=.15f+t*.49f;
                    Puff(point,right*r,up*(r*.76f),new Color(.58f,.45f,.311f,.36f*strength*(1-t)*(1-t)));
                }
            }
            fleet.Clear();
        }

        // A low hover fans out dust or river spray. At the excavator only
        // the part of the scoop stroke close to the ground disturbs it.
        void Surface(Vector3 source,Vector3 right,Vector3 up,float clock,float strength,bool hover)
        {
            var at=source.Ground();
            if (map.Bridge(at)) return;
            float soil=hover ? map.Natural(at) : map.Elevation(at);
            bool spray=soil<0 && map.Shore(at)<1.28f;
            float height=spray ? .04f : soil;
            if (!hover) strength*=1-Mathf.SmoothStep(0,1,(source.y-height-.12f)/.55f);
            if (strength<=0) return;
            source.y=height;
            var tint=spray ? new Color(.67f,.82f,.89f) : new Color(.58f,.45f,.31f);
            for (int i=0;i<(hover ? 12 : 6);i++)
            {
                float t=Mathf.Repeat(clock*(hover ? .81f : 1.38f)+i*.371f,1);
                float a=i*2.4f+clock*.25f;
                float radius=hover ? 2.8f+4*t : .14f+.75f*t;
                float r=(.45f+t)*(hover ? 1.89f : .53f);
                var point=source+new Vector3(Mathf.Cos(a)*radius,.13f+r*.32f,Mathf.Sin(a)*radius);
                tint.a=strength*t*(1-t)*(hover ? .56f : 1.62f);
                Puff(point,right*r,up*(r*.62f),tint);
            }
        }

        void Beacon(Vector3 point,Vector3 right,Vector3 up,float radius,float clock,Color tint)
        {
            float t=Mathf.Repeat(clock,1);
            float light=Mathf.Clamp01(1-Mathf.Min(Mathf.Abs(t-.14f),Mathf.Abs(t-.34f))/.096f);
            if (light<=0) return;
            tint.a=.8f*light;
            Puff(point,right*(radius*2),up*(radius*1.6f),tint);
            var u=right*(radius*.67f);
            var w=up*(radius*.44f);
            Quad(point-u,point+w,point+u,point-w,tint,tint);
        }

        enum Scrap { Plate, Tread, Sheet }

        // Scale around the authored opening, not the vehicle's overall length.
        static (Scrap material,float scale) Breakup(Role role) => role switch
        {
            Role.Tank => (Scrap.Plate,1.22f),
            Role.IFV => (Scrap.Plate,1.04f),
            Role.Mole => (Scrap.Plate,.94f),
            Role.Warden => (Scrap.Tread,1.06f),
            Role.AFV => (Scrap.Tread,.74f),
            Role.Hauler => (Scrap.Sheet,.98f),
            Role.Workshop => (Scrap.Sheet,.9f),
            Role.Ambulance => (Scrap.Sheet,.82f),
            _ => (Scrap.Sheet,1f)
        };

        int Detail(float zoom) => zoom<42 ? Particles : Particles/2;

        void Damage(in Wake v,Vector3 right,Vector3 up,float zoom,float wind)
        {
            // The recess mesh is hidden until death. Lay soot and a cooling
            // seam on its roof pivot so they turn and pitch with the vehicle.
            var breach=v.Rig.Breach;
            var source=breach.position;
            float scale=Breakup(v.Role).scale*(.35f+.67f*v.Wear);
            float heat=Mathf.Clamp01(1-v.Age/1.35f);
            if (zoom<42)
            {
                var across=breach.right*scale;
                var along=breach.forward*scale;
                Puff(source,across*.93f,along*.68f,new Color(.023f,.017f,.012f,.84f));
                var lip=Color.Lerp(new Color(.055f,.035f,.021f,.86f),new Color(3.4f,.72f,.11f,1),heat*heat);
                Quad(source-across*.53f,source+along*.12f,source+across*.4f-along*.09f,
                    source-along*.16f,lip,lip);
            }
            Plume(source,v.Age,v.Seed,scale,.28f+.72f*v.Wear,wind,Detail(zoom),v.Wear);
            if (v.Age<.45f) Rupture(source,right,up,v.Age,v.Seed,scale,zoom);
        }

        void Wreck(in Wake v,Vector3 right,Vector3 up,float zoom,float wind)
        {
            float age=v.Age;
            var (material,scale)=Breakup(v.Role);
            var source=v.Rig.Breach.position;
            int detail=Detail(zoom);
            bool water=InRiver(v.Point);
            if (age<2)
            {
                var ground=v.Rig.Debris.position;
                Impact(ground,right,up,v,material,scale,detail,water);
                if (!water && zoom<42) ScatterScrap(source,ground,right,up,v,material,scale,detail);
            }
            if (water) return;

            // Oily black smoke lightens to grey as the flames die down.
            float smoke=1-Mathf.SmoothStep(0,1,(age-9)/(SmokeSeconds-9));
            float fire=1-Mathf.SmoothStep(0,1,(age-2)/8);
            float soot=material==Scrap.Sheet ? .55f : 1;
            float growth=Mathf.SmoothStep(0,1,age/.65f);
            Plume(source,v.Age,v.Seed,scale*(.78f+.51f*growth),smoke,wind,detail,soot*fire);
            if (fire<=0) return;
            Burning.Add(source);
            Burn(source,right,up,v,scale,wind,fire,detail,zoom<42);
            if (age<.45f) Rupture(source,right,up,age,v.Seed,scale*1.75f,zoom);
            // A second vent through the torn deck after the heavy hull drops.
            float vent=age-.38f-v.Seed*.24f;
            if (material==Scrap.Plate && vent>=0 && vent<.45f)
                Rupture(source+Vector3.up*(.42f*scale),right,up,vent,1-v.Seed,scale,zoom);
        }

        void Rupture(Vector3 source,Vector3 right,Vector3 up,float age,float seed,float scale,float zoom)
        {
            float t=age/.45f;
            var core=source+Vector3.up*(scale*t*.82f);
            float radius=scale*(.58f+1.34f*t);
            Puff(core,right*radius,up*(radius*1.2f),new Color(3.8f,1.84f*(1-t),.24f,(1-t)*(1-t)));
            if (zoom>=42) return;
            var toward=Vector3.Cross(right,up);
            for (int i=0;i<Particles;i++)
            {
                float a=seed*13+i*2.4f;
                var jet=new Vector3(Mathf.Cos(a),.31f+.29f*(i%5)-t*.56f,Mathf.Sin(a));
                var tip=source+jet*(scale*(.14f+t*(1.1f+i%4*.44f)));
                Streak(tip-jet*(scale*.45f*(1-t)),tip,toward,.023f*scale,
                    new Color(2.8f,.3f,.02f,0),new Color(4,1.7f,.38f,1-t*t));
            }
        }

        // Low pressure front at the footprint, independent of the roof fire.
        // Spray goes up and comes back down; dust rolls out and hangs.
        void Impact(Vector3 ground,Vector3 right,Vector3 up,in Wake v,Scrap material,float scale,int detail,bool water)
        {
            float t=v.Age/(water ? 1.18f : material==Scrap.Plate ? 1.8f : 1.32f);
            if (t>=1) return;
            float travel=1-(1-t)*(1-t)*(1-t);
            bool deck=!water && map.Bridge(ground.Ground());
            var dust=water ? new Color(.72f,.88f,.95f,.81f) :
                deck ? new Color(.52f,.51f,.48f,.32f) : Soil(.61f);
            dust.a*=1-t*t;
            var side=v.Rig.Debris.right;
            var aft=v.Rig.Debris.forward;
            for (int i=0;i<detail;i++)
            {
                float a=v.Seed*9+i*2.4f;
                var outward=side*Mathf.Cos(a)+aft*(Mathf.Sin(a)*1.5f);
                var p=ground+outward*(scale*(.8f+travel*(2.8f+.42f*(i%4))));
                float r=scale*(.51f+1.77f*t+.19f*(i%3));
                if (water) p.y=.06f+scale*t*(1-t)*(5+2*(i%4));
                else p.y=map.Elevation(p.Ground())+r*(.19f+.11f*(i%3));
                Puff(p,right*r,up*(r*(water ? 1.56f : .62f)),dust);
            }
        }

        // Reconstruct each flight and skip from age. The landing point is
        // fixed in the debris frame, even while the chassis is still rocking.
        void ScatterScrap(Vector3 source,Vector3 ground,Vector3 right,Vector3 up,in Wake v,Scrap material,float scale,int detail)
        {
            bool heavy=material==Scrap.Plate;
            float reach=heavy ? 3.1f : 3.7f;
            var paint=v.Role switch
            {
                Role.Ambulance => new Color(.67f,.61f,.46f),
                Role.Hauler => new Color(.39f,.25f,.13f),
                Role.Mole => new Color(.58f,.32f,.07f),
                _ => new Color(.29f,.32f,.33f)
            };
            for (int i=0;i<detail;i++)
            {
                bool rubber=material==Scrap.Tread && i%2==0;
                float age=v.Age-(i%3)*(heavy ? .115f : .056f);
                float flight=(heavy ? .61f : .78f)+.091f*(i%5);
                float after=age-flight;
                if (age<0 || after>=.62f) continue;
                float a=v.Seed*17+i*2.4f;
                var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var across=new Vector3(-dir.z,0,dir.x);
                var end=ground+dir*(scale*(reach+.51f*(i%4)));
                end.y=map.Elevation(end.Ground())+.04f*scale;
                if (InRiver(end)) continue;
                float t=Mathf.Clamp01(age/flight);
                float hop=Mathf.Clamp01(after/(rubber ? .4f : .21f));
                var p=Vector3.Lerp(source,end,t)+dir*(scale*hop*(heavy ? .21f : .63f));
                if (hop>0) p.y=map.Elevation(p.Ground())+.04f*scale;
                p.y+=scale*(t*(1-t)*(heavy ? 3.6f : 6.4f)+hop*(1-hop)*(rubber ? 1.44f : .49f));
                if (after>=0 && after<.36f && i%2==0)
                {
                    float r=scale*(.21f+after*1.4f);
                    Puff(end+Vector3.up*(r*.25f),right*r,up*(r*.68f),Soil(.46f*(1-after/.36f)));
                }
                float spin=(t-1)*(heavy ? 7 : 15+i%4)+Mathf.Sin(hop*Mathf.PI)*1.7f;
                float length=scale*(.19f+.045f*(i%3));
                var u=(dir*Mathf.Cos(spin)+Vector3.up*Mathf.Sin(spin))*length;
                var w=across*(length*(rubber ? .34f : .57f));
                float alpha=1-Mathf.SmoothStep(0,1,(after-.24f)/.38f);
                var face=rubber ? new Color(.034f,.029f,.025f) : paint*(.42f+.53f*Mathf.Abs(Mathf.Cos(spin)));
                var edge=Color.Lerp(face*.24f,new Color(3.4f,.72f,.09f),Mathf.Clamp01(1-age/.24f));
                face.a=edge.a=alpha;
                Quad(p-u-w,p-u*.62f+w,p+u+w*.61f,p+u*.83f-w,face,edge);
            }
        }

        void Burn(Vector3 source,Vector3 right,Vector3 up,in Wake v,float scale,float wind,float fire,int detail,bool close)
        {
            float age=v.Age, phase=age*9+v.Seed*31;
            float pulse=.89f+.13f*Mathf.Sin(phase)+.09f*Mathf.Sin(phase*2.33f);
            float radius=scale*fire*pulse;
            var root=source+Vector3.up*(scale*.21f);
            Puff(root,right*radius,up*(radius*.78f),new Color(3.5f,.97f,.06f,.91f*fire));
            for (int i=0;i<detail*3/4;i++)
            {
                float t=Mathf.Repeat(age*(1.24f+i*.107f)+v.Seed+i*.39f,1);
                float r=radius*(.25f+.45f*(1-t));
                var drift=Wind*(t*t*wind)+new Vector3((i%3-1)*.38f+Mathf.Sin(phase+i)*.14f,
                    t*(1.73f+i%4*.34f),(i%2-.5f)*.63f);
                var tint=new Color(2.85f-1.37f*t,.048f+.79f*(1-t)*(1-t),.012f,fire*(1-t*t));
                Puff(root+drift*(scale*fire),right*r,up*(r*1.72f),tint);
                if (!close) continue;
                float rise=Mathf.Repeat(age*(.63f+.073f*i)+v.Seed+i*.69f,1);
                if (rise>age) continue;
                var spark=root+(Wind*(wind*rise*rise*2.7f)+new Vector3(Mathf.Sin(i*31+rise*5)*(.26f+rise),
                    rise*(2.8f+i%4*.43f),Mathf.Cos(i*17)*(.34f+rise*.49f)))*scale;
                var glow=new Color(2.87f,.83f,.1f,fire*(1-rise*rise));
                var width=right*(scale*.023f);
                var height=up*(scale*.056f);
                Quad(spark-width,spark+height,spark+width,spark-height,glow,glow);
            }
        }

        void Plume(Vector3 source,float age,float seed,float scale,float opacity,float gust,int count,float soot)
        {
            for (int i=0;i<count;i++)
            {
                float t=Mathf.Repeat(age*.286f+seed+i/(float)count,1);
                if (t>age*.286f) continue;
                float curl=i*2.4f+t*7+seed*11;
                float spread=t*(.61f+t*.68f);
                var drift=Wind*(t*t*gust*6.3f)+new Vector3(Mathf.Sin(curl)*spread,
                    t*6.37f,Mathf.Cos(curl)*spread);
                float radius=(.59f+t*(2.47f+.32f*(i%3)))*scale;
                float shade=.026f+.105f*t+.14f*(1-soot);
                var tint=new Color(shade,shade*.94f,shade*.89f,opacity*(1-t*t)*Mathf.Clamp01(t*13));
                Puff(source+drift*scale,puffRight[i]*radius,puffUp[i]*(radius*1.13f),tint);
            }
        }
    }
}
