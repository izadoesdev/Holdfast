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
                if (v.Wear>0)
                {
                    var source=v.Rig.Breach.position;
                    Plume(source,right,up,v.Age,v.Seed,.4f+v.Wear*.55f,.35f+.56f*v.Wear,wind);
                    if (v.Age<.3f && size<42) Embers(source,right,up,v.Age,v.Seed,1,1-v.Age/.3f);
                }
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

        void Wreck(in Wake v,Vector3 right,Vector3 up,float zoom,float wind)
        {
            float age=v.Landed;
            float scale=v.Role switch { Role.Kite=>.165f, Role.Kestrel=>1.39f, Role.Tank=>1.13f, Role.AFV=>.78f, _=>1 };
            // Authored on the outer skin, including the moving excavator cab.
            // The effect must not disappear inside a tall body or float above a drone.
            var source=v.Rig.Breach.position;
            if (age<0)
            {
                Plume(source,right,up,v.Age,v.Seed,scale*.74f,.82f,wind);
                return;
            }
            bool water=InRiver(v.Point);
            if (water) source.y=.1f;
            if (age<1.1f)
            {
                float glow=Mathf.Clamp01(1-age/.29f);
                float fade=Mathf.Clamp01(1-age/1.1f);
                var dirt=water ? new Color(.73f,.87f,.9f,.65f) : new Color(.32f,.245f,.172f,.56f);
                var heat=water ? dirt : Color.Lerp(dirt,new Color(3.1f,.78f,.14f,.96f),glow);
                heat.a*=fade;
                for (int i=0;i<12;i++)
                {
                    float a=i*2.4f+v.Seed*11;
                    var radial=new Vector3(Mathf.Cos(a),.35f+(i%3)*.46f,Mathf.Sin(a));
                    float size=scale*(.75f+age*1.26f)*(1+(i%3)*.13f);
                    var ring=source+scale*radial*(.16f+(1-fade*fade)*2.29f);
                    Puff(ring,right*size,up*size,heat);
                    if (zoom>42) continue;
                    var metal=source+scale*age*(radial*(4+i%5)-Vector3.up*age*10);
                    if (metal.y<v.Point.y+.07f) continue;
                    var chip=Color.Lerp(new Color(.09f,.074f,.05f,fade),heat,glow);
                    Quad(metal-right*(.076f*scale),metal+up*(.11f*scale),metal+right*(.076f*scale),metal-radial*(.29f*scale),chip,chip);
                }
            }
            if (water) return;
            Plume(source,right,up,age,v.Seed,scale*1.32f,Mathf.Clamp01((SmokeSeconds-age)/15),wind);
            float fire=1-Mathf.SmoothStep(0,1,(age-2)/8);
            if (fire<=0) return;
            // Heard as a crackle while it burns (FieldAudio).
            Burning.Add(source);
            // The cool, dark column is submitted before the short hot curls
            // at its base, with a separate clock for each tongue of flame.
            int count=zoom<42 ? 9 : 4;
            for (int i=0;i<count;i++)
            {
                float t=Mathf.Repeat(age*(1.24f+i*.107f)+v.Seed+i*.39f,1);
                float r=scale*fire*(.29f+.48f*(1-t));
                float drift=Mathf.Sin(i*2.4f+t*6)*.16f+t*t*.61f;
                var point=source+new Vector3((i%3-1)*.37f+drift,.23f+t*(1.78f+i%4*.29f),
                    (i%2-.5f)*.63f)*scale*fire;
                var tint=new Color(2.68f-.95f*t,.062f+.56f*(1-t)*(1-t),.012f,fire*(1-t*t));
                Puff(point,right*r,up*(r*1.63f),tint);
            }
            if (zoom<42) Embers(source,right,up,age,v.Seed,scale,fire);
        }

        void Embers(Vector3 source,Vector3 right,Vector3 up,float age,float seed,float scale,float fade)
        {
            for (int i=0;i<11;i++)
            {
                float t=Mathf.Repeat(age*(.89f+.09f*i)+seed+i*.69f,1);
                if (t>age*2) continue;
                float r=(.014f+.014f*(1-t))*scale;
                var p=source+new Vector3(Mathf.Sin(i*31)*(.23f+t)+t*t*2.04f,
                    t*(2.8f+i%4*.43f),Mathf.Cos(i*17)*(.34f+t*.49f))*scale;
                var glow=new Color(2.57f,.81f,.13f,fade*(1-t*t));
                Quad(p-right*r,p+up*r*2,p+right*r,p-up*r*2,glow,glow);
            }
        }

        void Plume(Vector3 source,Vector3 right,Vector3 up,float age,float seed,float scale,float opacity,float gust)
        {
            const int count=13;
            for (int i=0;i<count;i++)
            {
                float t=Mathf.Repeat(age*.286f+seed+i/(float)count,1);
                if (t>age*.286f) continue;
                float wind=t*t*gust;
                var point=source+new Vector3(wind*5.1f+.28f*Mathf.Sin(i+t*8),t*6.37f,1.43f*wind)*scale;
                float radius=(.62f+2.71f*t)*scale;
                float shade=.026f+.092f*t;
                var tint=new Color(shade,shade*.92f,shade*.87f,opacity*(1-t*t)*Mathf.Clamp01(t*13));
                Puff(point,right*radius,up*(radius*1.13f),tint);
            }
        }
    }
}
