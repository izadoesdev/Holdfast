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
            public float Speed, Wear, Seed, Age, PreviousAge, Work, Dust;
            public bool Lost;

            public readonly Vector3 Lamp(Vector3 lens,int side=1) =>
                Point+Frame*new Vector3(side*lens.x,lens.y,lens.z);

            // Trace the actual axle sweep back to the birth of this puff.
            // The sprung body's speed and yaw can linger after a stop.
            public readonly Vector3 PatchAt(float x,float z,float age) =>
                Point+Frame*new Vector3(x,0,z)-Rig.PatchStep(x,z).World(0)*(age/Rig.SampleStep);
        }
        readonly List<Wake> fleet=new(32);

        // A visible moving source leaves its older parcels behind. Keep one
        // sample every eighth of a game second, independent of view frame rate
        // and particle quality. Never interpolate across a sighting gap.
        internal sealed class ExhaustPath
        {
            public const float Life=3.5f;
            const int Rate=8, Count=(int)(Life*Rate)+2;
            // Each parcel keeps the engine position and wear at emission.
            readonly Vector4[] samples=new Vector4[Count];
            Vector4 current;
            float last=-1, first;
            public float Age => last<0 ? 0 : (last-first)/Rate;

            public void Clear() => last=-1;

            public void Record(Vector3 position,float time,float elapsed,float wear,float hitAge)
            {
                var sample=new Vector4(position.x,position.y,position.z,wear);
                float now=time*Rate;
                if (last<0 || now<last || now-last>(elapsed+.01f)*Rate || now-last>=Count)
                {
                    first=now-hitAge*Rate;
                    System.Array.Fill(samples,sample);
                }
                else
                    for (int i=(int)last+1;i<=now;i++)
                        samples[i%Count]=Vector4.LerpUnclamped(current,sample,(i-last)/(now-last));
                current=sample;
                last=now;
            }

            public Vector4 Sample(float age)
            {
                float t=Mathf.Max(0,last-age*Rate);
                int i=(int)t;
                var start=samples[i%Count];
                if (i==(int)last) return last==i ? current : Vector4.Lerp(start,current,(t-i)/(last-i));
                return Vector4.LerpUnclamped(start,samples[(i+1)%Count],t-i);
            }
        }

        internal void Motor(Role role,Vector3 point,Quaternion frame,in Motion pose,float seed,
                            float age,float work,FieldView.VehicleRig rig)
        {
            // GroundRide clears these slots on reacquisition. A seek backwards
            // must also discard future contacts before they can play again.
            if (rig.LastPhase<trackTime && rig.DustUntil>0)
            {
                System.Array.Clear(rig.Dust,0,rig.Dust.Length);
                rig.DustUntil=0;
            }
            // Slow turns can scrub the ground even when the hubs are hidden.
            float scrub=Mathf.Abs(rig.YawRate)*rig.Track;
            float dust=Mathf.Clamp01((rig.Speed-.22f)*.19f+scrub*(rig.Hubs.Length>0 ? .47f : .16f)+rig.Brake*.31f);
            if (!rig.Rolling) dust=0;
            if (pose.Wear==0) rig.Exhaust.Clear();
            if (pose.Dead ? age>=SmokeSeconds : pose.Wear==0 && pose.Speed<=.25f && work==0 &&
                dust==0 && rig.DustUntil<=rig.LastPhase && rig.Brake<=.04f && role!=Role.Ambulance) return;
            // Motor runs before Render advances the event clocks. Capture the
            // previous age here, even if the last frame had no visible wakes.
            // A new integer tick can follow the same interpolated tick at pause.
            float previous=float.PositiveInfinity;
            if (pose.Dead && started)
                previous=rig.WreckTick>firedThrough ? -1 : (lastTick-rig.WreckTick)*Skirmish.Step;
            fleet.Add(new Wake { Role=role, Point=point, Frame=frame, Speed=pose.Speed, Rig=rig, PreviousAge=previous,
                Wear=pose.Wear, Lost=pose.Dead, Seed=seed, Age=age, Work=work, Dust=dust });
        }

        void Fleet(Camera camera,float time,Vector3 right,Vector3 up,bool thermal)
        {
            float size=camera.orthographicSize;
            foreach (var v in fleet)
            {
                float wind=v.Wear>0 ? .72f+.55f*Landscape.Gust(time,v.Point.x,v.Point.z) : 1;
                if (v.Lost)
                {
                    Wreck(v,camera,right,up,size,wind);
                    continue;
                }
                if (thermal && v.Speed>.25f)
                    Puff(v.Rig.Breach.position+Vector3.up*.18f,right*.92f,up*.68f,new Color(6,5,4,.68f));
                var side=v.Frame*Vector3.right;
                float offset=time+v.Seed*4;
                if (v.Wear>0) Damage(v,right,up,size,wind);
                else if (!thermal && size<36 && v.Speed>v.Rig.Speed+.26f)
                {
                    // GroundRide filters hull speed. Its lag measures acceleration and vanishes at cruise.
                    float throttle=Mathf.SmoothStep(0,1,(v.Speed-v.Rig.Speed-.26f)*1.6f);
                    float zoom=1-Mathf.SmoothStep(0,1,(size-26)/10);
                    float t=Mathf.Repeat(offset*2.2f,1);
                    var at=v.Rig.Breach.position+Vector3.up*(.16f+t*.6f)+
                        (v.Frame*Vector3.forward*(v.Rig.ForwardSpeed*.22f)+Wind*.2f)*t;
                    var tint=new Color(.088f,.081f,.075f,.25f*zoom*throttle*(4*t*(1-t)));
                    Volume(at,.23f+.4f*t,tint,tint,0,t);
                }
                RoadDust(v,offset,size,right,up,side);
                if (size>36) continue;
                if (v.Role==Role.Mole)
                {
                    if (v.Work<=0) continue;
                    Beacon(v.Rig.CabLight,right,up,.188f*v.Work,offset*.87f,new Color(3.4f,1.42f,.26f));
                    var teeth=v.Rig.BucketEdge;
                    ScoopDust(teeth,offset,v.Work);
                    if (v.Rig.Spill>0 && size<22) Spoil(teeth,v.Rig.Spill,offset,right,up);
                    continue;
                }
                if (v.Role==Role.Ambulance)
                {
                    // The roof lenses use the viewer's team paint on either body.
                    var tint=v.Rig.Livery switch
                    {
                        <0 => new Color(3.8f,.64f,.24f),
                        0 => new Color(2.6f,2.5f,2.2f),
                        _ => new Color(.48f,1.39f,3.8f)
                    };
                    for (int s=-1;s<=1;s+=2)
                        Beacon(v.Lamp(v.Rig.RoofLight,s),right,up,.205f,offset*1.28f+s*.25f,tint);
                }
                bool loading=v.Work>0 && Profile.Roster[(int)v.Role].Cargo>0;
                if (v.Rig.Brake>.04f || loading)
                    TailLights(v,offset,right,up,loading);
            }
            fleet.Clear();
        }

        void TailLights(in Wake v,float clock,Vector3 right,Vector3 up,bool loading)
        {
            // Steady under braking, paired flashes during loading.
            var red=new Color(3.8f,.15f,.045f,.88f*v.Rig.Brake);
            var signal=v.Role==Role.IFV ? new Color(3.4f,1.42f,.26f) : red;
            for (int s=-1;s<=1;s+=2)
            {
                if (v.Rig.Brake>.04f)
                    Puff(v.Lamp(v.Rig.TailLight,s),right*.29f,up*.18f,red);
                if (loading)
                    Beacon(v.Lamp(v.Rig.LoadingLight,s),right,up,.156f*v.Work,clock,signal);
            }
        }

        internal struct TyrePuff
        {
            public Vector3 Origin, Drift;
            public float Born, Strength;
            public bool Wet;
            public Vector3 SprayOrigin, SprayVelocity;
            public float SprayBorn, Spray;
        }

        // Damp ground binds loose soil well before a puddle forms.
        internal static float LooseDust(Color weather) => 1-Mathf.SmoothStep(0,1,weather.g*2);

        // Fast tyres lift more dust from the hard-packed streets until rain binds it.
        internal static float TrackDust(float strength,float speed,bool road,Color weather) =>
            strength*LooseDust(weather)*(road ? Mathf.Lerp(.34f,.72f,Mathf.Abs(speed)/6) : 1);

        // A parked chassis still loads the ground. Release the dust once,
        // at the two contact strips, so it stays behind when the hull moves.
        void SettleDust(FieldView.VehicleRig rig,float tick,bool heavy)
        {
            var body=rig.Turret.parent;
            var side=body.right;
            int count=heavy ? 5 : 2;
            for (int s=-1;s<=1;s+=2)
            for (int i=0;i<count;i++)
            {
                float z=Mathf.Lerp(rig.Front,rig.Rear,(i+Noise())/count);
                var contact=body.TransformPoint(s*(rig.Track+rig.PrintWidth),0,z).Ground();
                if (!map.Size.Inside(contact) || map.Bridge(contact)) continue;
                var at=contact.World(map.Elevation(contact));
                bool wet=InRiver(at);
                var tint=wet ? new Color(.69f,.82f,.86f,.48f) : Soil(map.OnRoad(contact) ? .21f : .49f);
                if (wet) at.y=0;
                else tint.a*=LooseDust(ContactWeather(contact,tick*Skirmish.Step));
                float weight=(heavy ? 1 : .61f)*(.74f+.46f*Noise());
                var drift=side*(s*(1.8f+Noise()*2.3f)*weight)+Vector3.up*(wet ? 1.6f : .54f);
                ref var m=ref Add(wet ? Kind.Puff : Kind.Dust,at+Vector3.up*.09f,drift,tick+.65f+Noise()*2.2f,
                    (wet ? .43f : .85f+Noise()*.54f)*weight,.56f*weight,tint);
                m.Grow=1.15f*weight;
                m.Drag=2.5f;
            }
        }

        void RoadDust(in Wake v,float clock,float size,Vector3 right,Vector3 up,Vector3 side)
        {
            var rig=v.Rig;
            bool tracked=rig.Hubs.Length>0;
            float scrub=Mathf.Abs(rig.YawRate)*rig.Track;
            float strength=v.Dust;
            if (strength<=0 && rig.DustUntil<=rig.LastPhase) return;
            if (map.Bridge(v.Point.Ground())) strength=0;
            // Zoom controls drawing, not which contacts happened. A paused
            // close-up can reveal the same spray that left the tyre at range.
            float detail=Mathf.InverseLerp(30,16,size);
            float main=Mathf.InverseLerp(45,25,size);
            var aft=v.Frame*Vector3.forward;
            for (int s=-1;s<=1;s+=2)
            {
                float speed=rig.ForwardSpeed+s*rig.YawRate*rig.Track;
                var along=speed<0 ? -aft : aft;
                if (weather)
                    RoadSpray(v,clock,s,Mathf.Clamp(speed,-v.Speed-scrub,v.Speed+scrub),detail,right,up);
                for (int i=0;i<Particles/4;i++)
                {
                    // Stagger births in simulation time. Once released the
                    // puff has no link to the next turn or stop of the tyre.
                    ref var puff=ref rig.Dust[(s<0 ? 0 : 4)+i];
                    bool leading=i==2;
                    float life=leading ? .38f : .95f;
                    float age=Mathf.Repeat(clock+(i*.41f+s*.17f)*life,life);
                    if (age<rig.SampleStep && strength>0)
                    {
                        float axle=leading!=(speed<0) ? rig.Front : rig.Rear;
                        var contact=v.PatchAt(s*rig.Track,axle,age);
                        var at=contact.Ground();
                        bool road=map.OnRoad(at);
                        if (map.Bridge(at) || leading && road) continue;
                        contact.y=map.Elevation(at);
                        puff.Wet=contact.y<0 && map.Shore(at)<1.28f;
                        if (puff.Wet) contact.y=.04f;
                        puff.Origin=contact+side*(s*.14f);
                        puff.Drift=side*(s*(.34f+scrub*.23f))+along*.16f;
                        puff.Strength=strength*(leading ? .61f : 1);
                        puff.Born=rig.LastPhase-age;
                        if (!puff.Wet)
                        {
                            puff.Strength=TrackDust(puff.Strength,speed,road,ContactWeather(at,puff.Born));
                            puff.Drift+=along*(Mathf.Min(10,Mathf.Abs(speed))*.09f);
                        }
                        rig.DustUntil=Mathf.Max(rig.DustUntil,puff.Born+life);
                    }
                    float fade=i==0 ? main : detail;
                    if (fade==0) continue;
                    float t=(rig.LastPhase-puff.Born)/life;
                    if (puff.Strength<=0 || t<0 || t>=1) continue;
                    float r=(.2f+t*.83f)*(tracked ? 1.12f : .87f)*(.62f+puff.Strength*.54f);
                    var p=puff.Origin+puff.Drift*t+Wind*(t*t*.61f);
                    p.y+=.1f+t*(puff.Wet ? .72f : .47f);
                    float opacity=puff.Strength*Mathf.Clamp01(t*9)*(1-t)*(1-t)*.64f*fade;
                    if (!puff.Wet)
                    {
                        r+=.32f*t;
                        opacity*=1+t;
                    }
                    var tint=puff.Wet ? new Color(.69f,.82f,.86f,opacity) : Soil(opacity);
                    if (puff.Wet) Puff(p,right*r,up*(r*.91f),tint);
                    else Volume(p,r*.85f,tint,tint,i+s*7,t*life);
                }
            }
        }

        // Two short flights per axle and side. Even at low detail, sample
        // before the slower dust interval can carry a wheel past a hollow.
        void RoadSpray(in Wake v,float clock,int sign,float speed,float fade,Vector3 right,Vector3 up)
        {
            const float interval=.32f, halfGravity=4.9f;
            var rig=v.Rig;
            float pace=Mathf.InverseLerp(.65f,6,Mathf.Abs(speed));
            for (int i=0;i<4;i++)
            {
                ref var jet=ref rig.Dust[(sign<0 ? 0 : 4)+i];
                float age=Mathf.Repeat(clock+interval*(i*.25f+sign*.17f),interval);
                if (pace>0 && rig.Rolling && age<rig.SampleStep)
                {
                    float axle=i%2==0 ? rig.Rear : rig.Front;
                    var at=v.PatchAt(sign*(rig.Track+rig.PrintWidth*.7f),axle,age).Ground();
                    jet.SprayBorn=rig.LastPhase-age;
                    jet.Spray=RoadWater(at,ContactWeather(at,jet.SprayBorn))*pace;
                    if (jet.Spray>0)
                    {
                        float flight=interval*(.63f+.37f*jet.Spray);
                        jet.SprayOrigin=at.World(map.Bed(at)+.035f);
                        jet.SprayVelocity=v.Frame*new Vector3(sign*(1+1.85f*pace),0,speed*.12f);
                        jet.SprayVelocity.y=halfGravity*flight;
                        rig.DustUntil=Mathf.Max(rig.DustUntil,jet.SprayBorn+flight);
                    }
                }
                if (fade==0 || jet.Spray<=0) continue;
                float elapsed=rig.LastPhase-jet.SprayBorn;
                float t=elapsed*halfGravity/jet.SprayVelocity.y;
                if (t<0 || t>=1) continue;
                var wind=RainWind(jet.SprayOrigin.Ground(),jet.SprayBorn);
                var fall=wind-Vector3.up*halfGravity;
                var p=jet.SprayOrigin+(jet.SprayVelocity+fall*elapsed)*elapsed;
                float alpha=jet.Spray*fade*Mathf.Clamp01(t*8)*(1-t);
                float width=(.12f+.19f*t)*(.7f+.6f*jet.Spray);
                Puff(p,right*width,up*(width*.59f),new Color(.42f,.46f,.48f,alpha*.54f));
                for (int j=0;j<Particles/4;j++)
                {
                    float n=Variation(jet.SprayBorn,j);
                    var velocity=jet.SprayVelocity*(.85f+.46f*n);
                    var head=jet.SprayOrigin+(velocity+fall*elapsed)*elapsed;
                    var tail=head-(velocity+fall*(2*elapsed))*.037f;
                    var rim=Vector3.Cross(head-tail,smokeForward).normalized*.019f;
                    var tint=new Color(.49f,.55f,.6f,alpha);
                    Vapour(head,rim,tail,rim*.43f,tint,tint);
                }
            }
        }

        void Spoil(Vector3 lip,float amount,float clock,Vector3 right,Vector3 up)
        {
            float drop=lip.y-map.Elevation(lip.Ground());
            if (drop<=.12f) return;
            for (int i=0;i<Particles;i++)
            {
                float t=Mathf.Repeat(clock*1.95f+i*.381f,1);
                var p=lip+new Vector3((i%5-2)*(.11f+.09f*t),-drop*t*t,(i%3-1)*.19f);
                float scale=(.039f+.014f*(i%4))*amount;
                var soil=new Color(.23f,.14f,.073f,Mathf.Clamp01((1-t)*6));
                Quad(p-right*scale,p+up*scale,p+right*scale,p-up*scale*1.6f,soil,soil);
            }
        }

        // Only the part of the scoop stroke close to the ground disturbs it.
        void ScoopDust(Vector3 source,float clock,float strength)
        {
            float height=map.Elevation(source.Ground());
            strength*=1-Mathf.SmoothStep(0,1,(source.y-height-.12f)/.55f);
            if (strength<=0) return;
            source.y=height;
            for (int i=0;i<Particles/2;i++)
            {
                float t=Mathf.Repeat(clock*1.38f+i*.371f,1);
                float a=i*2.4f+clock*.25f;
                float radius=.14f+.75f*t;
                float r=(.45f+t)*.53f;
                var point=source+new Vector3(Mathf.Cos(a)*radius,.13f+r*.32f,Mathf.Sin(a)*radius);
                var tint=Soil(strength*t*(1-t)*1.62f);
                Volume(point,r*.82f,tint,tint,i,t/1.38f);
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
            Role.Ambulance => (Scrap.Sheet,.82f),
            _ => (Scrap.Sheet,1f)
        };

        int Detail(float zoom) => zoom<42 ? Particles : Particles/2;

        // Stable per-piece variation, without advancing the battle's mote RNG.
        static float Variation(float seed,int index) =>
            Mathf.Repeat(seed*7.83f+index*(.618034f+index*.0371f),1);

        // The wind shader rolls a sheet of flame from its anchored foot to
        // the tip. Sort it with the soot so a hot vent can shine through gaps.
        void Flame(Vector3 foot,Vector3 tip,Vector3 halfWidth,float heat,float alpha,float clock)
        {
            if (alpha<=0) return;
            var rise=(tip-foot)*.5f;
            float softness=Mathf.Min(.22f,FlashDepth(halfWidth,halfWidth,minRadius));
            var tint=new Color(heat,softness,0,alpha);
            QueueBillow(new Billow { Center=foot+rise, Across=halfWidth, Rise=rise, Low=tint, High=tint,
                Phase=-4-Mathf.Repeat(clock,1) });
        }

        // Hot fragments peel off the outside of the plume. A new path per
        // emission keeps long fires from repeating a single shower of sparks.
        void Cinders(Vector3 root,Vector3 along,Vector3 across,Vector3 draft,Vector3 right,Vector3 up,
            float age,float seed,float heat,float scale,int count,float pixel)
        {
            float visible=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.09f,pixel));
            if (visible<=0) return;
            for (int j=0;j<count;j++)
            {
                float elapsed=age*(.57f+.65f*Variation(seed,j+17));
                float clock=elapsed+seed+j*.618f;
                int id=Mathf.FloorToInt(clock);
                float t=clock-id;
                if (t>elapsed) continue;
                float n=Variation(seed,(id+13*j)&63);
                float angle=j*2.4f+6.28f*n+t*4.3f;
                float spin=Mathf.Sin(angle),turn=Mathf.Cos(angle);
                var curl=across*spin+along*(.45f*turn);
                var lift=Vector3.up*(3.6f+3.1f*n)+along*(1.28f-t);
                var head=root+scale*(lift*t+draft*(2*t*t)+curl*(.44f+.96f*t));
                var tangent=lift-along*t+draft*(4*t)+curl*.96f+
                    (across*turn-along*(.45f*spin))*(4.3f*(.44f+.96f*t));
                float alpha=visible*heat*Mathf.Clamp01(t*10)*(1-t*t);
                float size=Mathf.Max(pixel*.74f,scale*(.01f+.013f*n));
                var glow=new Color(5.3f-2.4f*t,1.82f-1.62f*t,.13f,alpha);
                Streak(head-tangent*(scale*(.014f+.023f*n)),head,smokeForward,size,Color.clear,glow);
                if (n<.42f) continue;
                glow.a*=.48f;
                FlashPuff(head,right*(size*4),up*(size*4),glow);
            }
        }

        // Same weather texture and UV order as Puff. Two independent edges
        // let a hot foot narrow to a cooler, wind-sheared tip.
        void Vapour(Vector3 foot,Vector3 baseEdge,Vector3 tip,Vector3 tipEdge,Color low,Color high,
                    float radius=0,float phase=0,float detail=0)
        {
            // Weather recovers the ray weight from U's distance outside [0,1] before interpolation.
            vertices.Add(new(foot-baseEdge,low,new(-detail,0,radius,phase)));
            vertices.Add(new(tip-tipEdge,high,new(-detail,1,radius,phase)));
            vertices.Add(new(tip+tipEdge,high,new(1+detail,1,radius,phase)));
            vertices.Add(new(foot+baseEdge,low,new(1+detail,0,radius,phase)));
        }

        void Damage(in Wake v,Vector3 right,Vector3 up,float zoom,float wind)
        {
            // Damage smoke follows the engine. The cooling scar and the
            // initial flash stay on the plate that actually took the hit.
            var rig=v.Rig;
            var breach=rig.Breach;
            bool direct=rig.ContactTick>=0 && rig.ContactTick==rig.ImpactTick;
            var source=direct ? rig.ContactPoint : breach.position;
            float hull=Breakup(v.Role).scale;
            float scale=direct ? rig.ContactSize : hull*(.35f+.67f*v.Wear);
            float heat=Mathf.Clamp01(1-v.Age/1.35f);
            if (zoom<42)
            {
                var vertical=Mathf.Abs(rig.ContactFace.y)>.99f ? Vector3.forward : Vector3.up;
                var across=direct ? rig.ContactPart.TransformDirection(Vector3.Cross(vertical,rig.ContactFace))*scale : breach.right*scale;
                var along=direct ? rig.ContactPart.TransformDirection(vertical)*scale : breach.forward*scale;
                Puff(source,across*.93f,along*.68f,new Color(.023f,.017f,.012f,.84f));
                var lip=Color.Lerp(new Color(.055f,.035f,.021f,.86f),new Color(3.4f,.72f,.11f,1),heat*heat);
                var split=across+along*(.52f*Variation(v.Seed,rig.ContactTick&63)-.26f);
                Vapour(source-split*.55f,along*.11f,source+split*.44f,along*.24f,lip,lip);
            }
            rig.Exhaust.Record(breach.position,rig.LastPhase,rig.SampleStep,v.Wear,v.Age);
            Plume(breach.position,v,hull,wind,Detail(zoom),0);
            if (v.Age<.45f) Rupture(source,right,up,v.Age,v.Seed,scale,zoom);
        }

        void Wreck(in Wake v,Camera camera,Vector3 right,Vector3 up,float zoom,float wind)
        {
            float age=v.Age;
            var (material,scale)=Breakup(v.Role);
            var source=v.Rig.Breach.position;
            int detail=Detail(zoom);
            bool water=InRiver(v.Point);
            // A short white-hot core reads through the first smoke, even on
            // a wide shot. Drive it from wreck age, never camera entry time.
            float framing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(15,65,zoom));
            float burst=scale*(1.16f+.48f*framing);
            if (age<2)
            {
                var ground=v.Rig.Debris.position;
                Impact(ground,right,up,v,material,scale,detail,water,wind);
                if (!water && zoom<42) ScatterScrap(source,ground,v,material,scale,detail);
            }
            bool first=v.PreviousAge<0 && age<.25f;
            if (first && v.Rig.ContactTick!=v.Rig.WreckTick)
                Shockwave(v.Rig.Debris.position,v.Rig.WreckTick,scale);
            if (water) return;

            // Impulses cross a clock edge once; they never track the burning
            // hull. Use the same max-combined, render-only kick as other blasts.
            float delay=.38f+v.Seed*.24f;
            float vent=age-delay;
            // Use identical tick precision on both sides of the crossing,
            // including a paused frame late in a long game.
            bool second=material==Scrap.Plate && v.PreviousAge<delay &&
                (lastTick-v.Rig.WreckTick)*Skirmish.Step>=delay && vent<.25f;
            if (zoom<50 && (first || second))
            {
                var at=camera.WorldToViewportPoint(source);
                if (at.z>0 && at.x>=0 && at.x<=1 && at.y>=0 && at.y<=1)
                {
                    float kick=material switch { Scrap.Plate=>1, Scrap.Tread=>.91f, _=>.8f };
                    Shake(camera,source,Mathf.Min(1,scale*(first ? kick : .49f)));
                }
            }

            float fuel=Mathf.SmoothStep(0,1,(v.Seed-(material==Scrap.Sheet ? .3f : .13f))*1.7f);
            float fire=WreckHeat(age,fuel);
            float soot=material switch { Scrap.Sheet=>.63f, Scrap.Tread=>1, _=>.91f };
            Plume(source,v,scale,wind,detail,soot,fuel);
            if (fire<=0) return;
            Burning.Add(source);
            Burn(camera,source,right,up,v,scale,wind,fire,detail,zoom<42);
            if (age<.96f) WreckFireball(source,v,burst,wind,detail);
            if (age<.45f) Rupture(source,right,up,age,v.Seed,burst*1.75f,zoom);
            if (age<FlashLife)
            {
                if (v.Rig.ContactTick!=v.Rig.WreckTick) Illuminate(camera,source,BlastEnergy(scale,age));
                float t=age/FlashLife;
                float radius=burst*(1.1f+1.8f*t);
                Incandescent(source+Vector3.up*(t*burst),right*radius,up*(radius*.85f),1-.31f*t,.84f*(1-t)*(1-t));
            }
            // A second vent through the torn deck after the heavy hull drops.
            if (material==Scrap.Plate && vent>=0 && vent<.45f)
            {
                var deck=source+Vector3.up*(.42f*scale);
                Illuminate(camera,deck,BlastEnergy(scale*.55f,vent));
                Rupture(deck,right,up,vent,1-v.Seed,scale,zoom);
            }
        }

        // A fast outward push stalls and rolls upward. The cooler cap lingers
        // above the bright underside as the sustained fire comes into view.
        void WreckFireball(Vector3 source,in Wake v,float scale,float wind,int detail)
        {
            float t=v.Age/.96f;
            float push=1-(1-t)*(1-t)*(1-t)*(1-t);
            float fade=1-Mathf.SmoothStep(0,1,(t-.32f)/.68f);
            var center=source+scale*(Vector3.up*(.22f+3.05f*t)+Wind*(wind*t*t));
            for (int i=0;i<2+detail/2;i++)
            {
                float n=Variation(v.Seed,i+9);
                float a=i*2.4f+v.Seed*21;
                float roll=push*(1.15f+n*.78f)+t*.79f;
                var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var p=center+scale*(radial*(Mathf.Sin(roll)*(1.29f+n))+
                    Vector3.up*(push*(n-.43f)-Mathf.Cos(roll)*.59f));
                float r=scale*(.37f+push*(1.14f+.68f*n));
                float hot=1-Mathf.SmoothStep(0,1,(t-.13f-.19f*n)/.43f);
                Fireball(p,r,t,n,.95f*fade,.94f*hot);
            }
        }

        void Rupture(Vector3 source,Vector3 right,Vector3 up,float age,float seed,float scale,float zoom)
        {
            float t=age/.45f;
            float flash=Mathf.Clamp01(1-age/.105f);
            float expansion=t*(2-t);
            var core=source+Vector3.up*(scale*t*.94f);
            float radius=scale*(.51f+1.14f*expansion);
            // The hot rupture rolls over into dirty brown smoke. Only its
            // first tenth of a second is bright enough to wash out detail.
            for (int i=0;i<1+Detail(zoom)/4;i++)
            {
                float a=seed*9+i*2.4f;
                var offset=new Vector3(Mathf.Cos(a),Variation(seed,i),Mathf.Sin(a));
                var p=core+offset*(scale*expansion*.88f);
                float r=radius*(.71f+.31f*offset.y);
                float heat=Mathf.Clamp01(1-t*(1.28f+.81f*offset.y));
                Incandescent(p,puffRight[i]*r,puffUp[i]*r,.77f*heat,.86f*(1-t*t));
            }
            if (flash>0) Incandescent(source,right*radius,up*radius,1,flash);
            if (zoom>=42) return;
            var toward=Vector3.Cross(right,up);
            for (int i=0;i<Particles;i++)
            {
                float n=Variation(seed,i);
                float a=seed*13+i*2.4f+n*.73f;
                var jet=new Vector3(Mathf.Cos(a),.19f+.32f*(i%5),Mathf.Sin(a));
                var tip=source+jet*(scale*(.14f+expansion*(.86f+n*2.14f)))-Vector3.up*(4.9f*age*age);
                var trail=jet*(scale*.28f*(1-t))-Vector3.up*(age*.28f);
                Streak(tip-trail,tip,toward,.008f*scale,
                    new Color(2.8f,.3f,.02f,0),new Color(4,1.7f-t,.38f*(1-t),1-t*t));
            }
        }

        // Low pressure front at the footprint, independent of the roof fire.
        // Spray goes up and comes back down; dust rolls out and hangs.
        void Impact(Vector3 ground,Vector3 right,Vector3 up,in Wake v,Scrap material,float scale,int detail,bool water,float wind)
        {
            float t=v.Age/(water ? 1.18f : material==Scrap.Plate ? 1.8f : 1.32f);
            if (t>=1) return;
            bool deck=!water && map.Bridge(ground.Ground());
            var dust=water ? new Color(.72f,.88f,.95f,.81f) :
                deck ? new Color(.52f,.51f,.48f,.27f) : map.OnRoad(ground.Ground()) ? Soil(.34f) : Soil(.61f);
            var side=v.Rig.Debris.right;
            var aft=v.Rig.Debris.forward;
            if (!water && v.Age<.28f)
            {
                float light=1-v.Age/.28f;
                Puff(ground+Vector3.up*.09f,side*(4.6f*scale),aft*(5.4f*scale),
                    new Color(2.91f,1.21f,.29f,.61f*light*light));
            }
            for (int i=0;i<detail;i++)
            {
                float n=Variation(v.Seed,i);
                float a=v.Seed*9+i*2.4f+.57f*n;
                var across=side*Mathf.Cos(a);
                var along=aft*Mathf.Sin(a);
                float u=Mathf.Clamp01((t-.12f*n)/(1-.12f*n));
                if (u<=0) continue;
                float travel=1-(1-u)*(1-u)*(1-u);
                var outward=across+along*1.5f;
                var p=ground+outward*(scale*(1.08f+travel*(1.7f+2.26f*n)))+Wind*(u*u*wind);
                float r=scale*(.39f+1.86f*u+.23f*(i%3));
                if (water) p.y=.06f+scale*u*(1-u)*(5+2*(i%4));
                else p.y=map.Elevation(p.Ground())+r*(.19f+.11f*(i%3));
                var tint=dust;
                tint.a*=Mathf.Clamp01(u*16)*(1-u*u);
                if (water)
                {
                    var lift=up*(r*1.56f);
                    Vapour(p-lift,right*r,p+lift,right*(r*1.16f),tint,tint*.48f);
                }
                else Volume(p,r*(.77f+.18f*n),tint,tint*.48f,i,v.Age);
            }
        }

        void ScatterScrap(Vector3 source,Vector3 ground,in Wake v,Scrap material,float scale,int detail)
        {
            bool heavy=material==Scrap.Plate;
            float reach=heavy ? 3.1f : 3.7f;
            var pieces=v.Rig.Fragments??=new TumblingPiece[PuffCount];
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
                float n=Variation(v.Seed,i+17);
                float age=v.Age-n*(heavy ? .21f : .13f);
                if (age<0) continue;
                float a=v.Seed*17+i*2.4f+.92f*n;
                var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                ref var piece=ref pieces[i];
                if (piece.Flight.Hit==0)
                {
                    // The outbound speed sets the spread on level ground. A
                    // bank can intercept it early, or a ditch extend the drop.
                    float flight=(heavy ? .72f : .86f)+.36f*Variation(v.Seed,i);
                    var speed=(ground-source+dir*(scale*(reach-.63f+2.7f*n)))/flight;
                    speed.y+=4.9f*flight;
                    piece=new TumblingPiece(map,impactSurface,source,speed,rubber ? 1.8f : heavy ? .64f : 1);
                }
                ref readonly var path=ref piece.Flight;
                float after=age-path.Hit;
                if (age>=path.Stop+(path.Wet ? 0 : .46f)) continue;
                var p=piece.At(age);
                float floor=map.Elevation(p.Ground());
                float clearance=p.y-floor;
                float alpha=1-Mathf.SmoothStep(0,1,(age-path.Stop-.08f)/.38f);
                float length=scale*(.12f+.23f*n);
                float t=Mathf.Clamp01(age/Mathf.Min(2,path.Hit));
                float hop=path.Stop>path.Hit ? Mathf.Clamp01(after/(path.Stop-path.Hit)) : 0;
                var normal=Vector3.Lerp(Vector3.up,path.Normal,Mathf.Clamp01(1-clearance*2)).normalized;
                if (normal==Vector3.zero) normal=Vector3.up;
                dir=Vector3.ProjectOnPlane(dir,normal).normalized;
                var across=Vector3.Cross(dir,normal);
                if (clearance<1.3f && detail>=8)
                {
                    var contact=p;
                    contact.y=floor+.033f;
                    Puff(contact,dir*(length*1.6f),across*length,new Color(.012f,.009f,.007f,
                        .72f*alpha*(1-clearance/1.3f)));
                }
                if (i%2==0) ContactDust(path,after,scale,i+7);
                float spin=(t-1)*(heavy ? 6+4*n : 13+8*n)+Mathf.Sin(hop*Mathf.PI)*(rubber ? 2.5f : .81f);
                float tilt=Mathf.Cos(spin);
                float rise=Mathf.Sin(spin)*length;
                // Support the low edge of a tumbling plate, not just its centre.
                p+=normal*Mathf.Max(0,Mathf.Abs(rise)+.01f-clearance*normal.y);
                var u=dir*(tilt*length)+normal*rise;
                var w=across*(length*(rubber ? .34f : .57f));
                var face=rubber ? new Color(.034f,.029f,.025f) : paint*(.34f+.56f*Mathf.Abs(tilt));
                var edge=Color.Lerp(face*.24f,new Color(3.4f,.72f,.09f),rubber ? 0 : Mathf.Clamp01(1-age/.24f));
                face.a=edge.a=alpha;
                Quad(p-u-w,p-u*.62f+w,p+u+w*.61f,p+u*.83f-w,face,edge);
                if (rubber || detail<8) continue;
                // A narrow folded edge catches light as the sheet tumbles.
                var glint=face*1.24f+Color.white*(.78f*Mathf.Clamp01(1-9*Mathf.Abs(tilt-.74f)));
                glint.a=alpha;
                Quad(p-u-w,p-u*.62f+w,p-u*.44f+w,p-u*.82f-w,glint,edge);
            }
        }

        internal static float WreckHeat(float age,float fuel) =>
            1-Mathf.SmoothStep(0,1,(age-1-fuel)/(1+7*fuel));

        void Burn(Camera camera,Vector3 source,Vector3 right,Vector3 up,in Wake v,float scale,float wind,float fire,int detail,bool close)
        {
            float age=v.Age, phase=age*11+v.Seed*31;
            float pulse=.86f+.1f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.33f);
            float radius=scale*fire;
            var opening=v.Rig.Breach;
            var across=opening.right;
            var along=opening.forward;
            var root=source+opening.up*(scale*.15f);
            var draft=Wind*wind;
            if (age>=FlashLife) Illuminate(camera,root+Vector3.up*(.48f*radius),17*radius*radius*pulse);
            if (close)
            {
                // Warm spill follows the sloping rim and the moving cab.
                Puff(root,across*(scale*1.63f),along*(scale*1.42f),new Color(3.21f,.54f,.035f,.53f*fire*pulse));
                Cinders(root,along,across,draft,right,up,age,v.Seed,fire,scale,detail,
                    2*camera.orthographicSize/Mathf.Max(1,camera.pixelHeight));
            }
            // The torn deck vents through its centre and both edges. Keep
            // those feet on the pitching chassis as hot gas turns vertical.
            int streams=2+detail/3;
            for (int i=0;i<streams;i++)
            {
                float n=Variation(v.Seed,i);
                float fold=Mathf.Sin(phase*(.41f+.37f*n)+i*2.4f);
                float height=i==0 ? 3.9f : 1.85f+1.48f*n;
                var edge=i==0 ? Vector3.zero : across*((i%2==0 ? 1 : -1)*(.24f+.48f*n))+along*((i%3-1)*.55f);
                var foot=root+edge*radius;
                var tip=foot+radius*(Vector3.up*(height+.51f*fold)+draft*(.32f+.31f*height)+
                    across*(fold*.52f)+edge*.48f);
                Flame(foot,tip,right*(radius*(i==0 ? 1.16f : .54f+.4f*n)),i==0 ? .98f : .78f+.13f*n,
                    fire*(i==0 ? 1 : .84f),age*(.81f+n*.56f)+n);
            }
            Incandescent(root+Vector3.up*(.29f*radius),right*(radius*pulse),up*(radius*.79f),.97f,.93f*fire);
        }

        void Plume(Vector3 source,in Wake v,float hull,float wind,int count,float soot,float fuel=0)
        {
            // Sample a train of emissions oldest first. Heat belongs to the
            // instant each parcel left the opening, not the entire column.
            const float life=ExhaustPath.Life;
            var path=v.Rig.Exhaust;
            float wreckAge=v.Lost ? v.Age : 0;
            float clock=(path.Age+wreckAge)/life;
            float fade=1-Mathf.SmoothStep(0,1,(wreckAge-9)/(SmokeSeconds-9));
            float phase=(clock+v.Seed)*count;
            int newest=Mathf.FloorToInt(phase);
            for (int i=count-1;i>=0;i--)
            {
                int id=newest-i;
                float t=(phase-id)/count;
                if (t>clock) continue;
                float n=Variation(v.Seed,id&63);
                float since=t*life-wreckAge;
                bool burning=v.Lost && (since<=0 || path.Age==0);
                var sample=burning ? default : path.Sample(since);
                float heat=burning ? WreckHeat(-since,fuel) : 0;
                float density=burning ? soot*heat : sample.w;
                float scale=hull*(burning ? 1.25f : .35f+.67f*density);
                float opacity=burning ? fade*Mathf.Lerp(.26f+.74f*fuel,1,heat) : .28f+.72f*density;
                float curl=n*6.28f+t*6.4f;
                float spread=t*(.46f+1.14f*t+.64f*heat);
                var drift=Wind*(t*t*wind*6.6f)+new Vector3(Mathf.Sin(curl)*spread,
                    t*(5.4f+.94f*n+heat*(4.1f-1.45f*t)),Mathf.Cos(curl)*spread);
                var origin=burning ? source : (Vector3)sample;
                var p=origin+drift*scale;
                float radius=(.43f+t*(2.08f+1.13f*n+.49f*heat))*scale;
                float light=.017f+.081f*t+.16f*(1-density);
                float glow=heat*Mathf.Clamp01(1-2.74f*t);
                float alpha=opacity*(1-t*t)*Mathf.Clamp01(t*13)*Mathf.Lerp(1,Mathf.SmoothStep(0,1,t*4),heat);
                var low=new Color(light*.43f+glow*.93f,light*.4f+glow*.19f,light*.39f,alpha);
                var high=new Color(light*1.53f,light*1.47f,light*1.41f,alpha*.74f);
                Volume(p+Wind*(wind*t*radius*.27f),radius,low,high,id,t*life,impact:burning);
                if (count<8 || (id&1)!=0) continue;
                // Smaller eddies turn out of the sunlit rim, breaking up the
                // silhouette without a second material or emitter.
                int turn=id&(PuffCount-1);
                float size=radius*(.43f+.29f*n);
                high.a*=.56f;
                var roll=new Vector3(Mathf.Cos(curl),.45f,Mathf.Sin(curl));
                Volume(p+roll*(radius*.63f),size,high,high,turn+7,t*life,impact:burning);
            }
        }
    }
}
