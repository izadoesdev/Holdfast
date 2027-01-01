using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Only the reported pose and the model's plain measurements. Never bind a rig for its light.
        void FireOutside(VehicleSpec spec,Role role,int key,in Motion pose,Vector3 point,float time,bool own)
        {
            if (spec?.Plates==null || (pose.Dead ? !Laws.Kindling(pose.ImpactWeapon) :
                !FieldEffects.Alight(spec,pose.Wear))) return;
            var hull=chassis.TryGetValue(spec.Build,out var layout) ? layout.Hull : spec.Plates.Hull;
            float age=Mathf.Max(0,(game.Ticks-pose.DamageTick+tickFraction)*Skirmish.Step);
            if (!pose.Dead) { effects.EngineOutside(role,point,hull,spec.Airframe.Radius>0,age,MotionPhase(key),time); return; }
            if (age>=FieldEffects.SmokeSeconds) return;
            var (_,seed,loose)=WreckOf(spec.Build,pose.ImpactWeapon,pose.LoadedSideLoss,key);
            // As in the visible pose, discovering a wreck must never replay its flash.
            if (!own && age<2 && !game.WitnessedLoss(key,pose.DamageTick)) age=2;
            if (loose) age=Mathf.Max(0,age-FieldEffects.TossAt(seed));
            effects.BurnsOutside(point,hull,FieldEffects.Holds(spec,role,pose.LoadedSideLoss,loose),age,seed);
        }
    }

    public sealed partial class FieldEffects
    {
        // Only visible figures submit a sample. There is no persistent emitter
        // to follow a contact into the fog or to replay on reacquisition.
        internal const float SmokeSeconds=120;
        struct Wake
        {
            public Role Role;
            public FieldView.VehicleRig Rig;
            public Vector3 Point;
            public Quaternion Frame;
            public Vector2 Flight, Rest;
            public float Speed, Sink, Wear, Seed, Age, PreviousAge, Work;
            public float? Held; // For how many seconds nobody has seen it.
            public bool Lost, Burns, Loaded, Idles;

            public readonly Vector3 Lamp(Vector3 lens,int side=1) =>
                Point+Frame*new Vector3(side*lens.x,lens.y,lens.z);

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
            public float Wear => last<0 ? 0 : current.w;
            // For how many seconds the engine has burnt. Its fire dies ten times as fast as it grew once the crew has mended
            // enough. A vehicle that comes into sight alight has burnt since its last hit at the latest.
            public float Fire { get; private set; }
            float fed=-1;

            public void Clear() => (last,fed,Fire)=(-1,-1,0);

            public void Feed(bool alight,float time,float hitAge)
            {
                float passed=time-fed;
                if (fed<0 || passed<0) Fire=alight ? hitAge : 0;
                else if (!alight) Fire=Mathf.Max(0,Fire-10*passed);
                else Fire+=Fire>0 ? passed : Mathf.Min(passed,hitAge);
                Fire=Mathf.Min(Fire,Spreads);
                fed=time;
            }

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
            // The rules count the damage of a hit in the air when the aircraft comes down. It burns from the hit on.
            float wear=pose.Falling && !pose.Dead && Laws.Kindling(pose.ImpactWeapon) ? 1 : pose.Wear;
            if (wear==0) rig.Exhaust.Clear();
            if (rig.LooseGun)
            {
                var gun=rig.GunWay??=new TornGun(map,impactSurface,rig);
                var place=gun.At(rig.DiscoveredWreck ? float.PositiveInfinity : age);
                rig.LooseGun.SetPositionAndRotation(place.position,place.rotation);
            }
            bool idles=frost && pose.Speed<=.25f && !pose.Dead && pose.Health!=Condition.Unable && rig.Rotor==null;
            if (rig.Rotor is { Draught:>0 } rotor) Flatten(rotor,rig.Spec.Airframe,pose.FlightVelocity);
            if (pose.Dead ? age>=SmokeSeconds : !idles && wear==0 && pose.Speed<=.25f && work==0 &&
                !rig.Rolling && rig.Brake<=.04f && role!=Role.Ambulance && !(rig.Rotor?.Wash>0)) return;
            // Motor runs before Render advances the event clocks. Capture the
            // previous age here, even if the last frame had no visible wakes.
            // A new integer tick can follow the same interpolated tick at pause.
            if (rig.Thrown)
            {
                var place=rig.DiscoveredWreck ? rig.Rest : (rig.TurretWay??=new Toss(rig,seed)).Local(age-TossAt(seed));
                rig.Thrown.SetLocalPositionAndRotation(place.position,place.rotation);
            }
            float previous=float.PositiveInfinity;
            if (pose.Dead && started)
                previous=rig.WreckTick>firedThrough ? -1 : (lastTick-rig.WreckTick)*Skirmish.Step;
            fleet.Add(new Wake { Role=role, Point=point, Frame=frame, Flight=pose.FlightVelocity, Rest=pose.Position, Speed=pose.Speed, Sink=pose.SinkRate, Rig=rig, PreviousAge=previous,
                Wear=wear, Lost=pose.Dead, Idles=idles, Seed=seed, Age=age, Work=work, Loaded=pose.LoadedSideLoss,
                Burns=rig.Wreck ? rig.Burns : Laws.Kindling(pose.ImpactWeapon) });
        }

        // Sight of a vehicle comes and goes, at night several times a second. The hull stays in the picture meanwhile
        // (FieldView.ContactAlpha), and so does the fire on it with its light, or both would blink.
        internal void KeepBurning(Role role,Vector3 point,Quaternion frame,float seed,float missing,FieldView.VehicleRig rig)
        {
            if (rig.Exhaust.Wear>0)
                fleet.Add(new Wake { Role=role, Point=point, Frame=frame, Rig=rig, Wear=rig.Exhaust.Wear, Seed=seed,
                    Age=rig.Exhaust.Age, Held=missing });
        }

        void Fleet(Skirmish game,float time,bool thermal)
        {
            Frame.Each((e:this,game,time,thermal),fleet.Count,static (x,i) =>
            {
                var (e,game,time,thermal)=x;
                float size=e.smokeView.Height;
                var v=e.fleet[i];
                float wind=v.Wear>0 ? Gusts(time,v.Point) : 1;
                if (v.Lost)
                {
                    e.Wreck(v,time,wind);
                    return;
                }
                if (v.Held.HasValue)
                {
                    e.Damage(v,time,wind);
                    return;
                }
                if (thermal && v.Speed>.25f)
                    e.Puff(v.Rig.Breach.position+Vector3.up*.18f,e.smokeRight*.92f,e.smokeUp*.68f,new Color(6,5,4,.68f));
                float offset=time+v.Seed*4;
                if (v.Wear>0) e.Damage(v,time,wind);
                else if (!thermal && size<36 && v.Rig.Rotor==null && v.Speed>v.Rig.Speed+.26f)
                {
                    // Only ground vehicles run GroundRide, whose filtered speed lags during acceleration.
                    float throttle=Mathf.SmoothStep(0,1,(v.Speed-v.Rig.Speed-.26f)*1.6f);
                    float zoom=1-Mathf.SmoothStep(0,1,(size-26)/10);
                    var back=v.Frame*Vector3.back*Mathf.Clamp(.5f*v.Rig.ForwardSpeed,-2,2);
                    e.Blaze(v.Rig.Breach.TransformPoint(v.Rig.Pipe.position),.16f*Breakup(v.Role),2.4f*offset,v.Seed>.5f,FuelSmoke,Landscape.Breeze,1,1.3f*zoom*throttle,0,back);
                }
                if (v.Rig.Rotor!=null) e.Downwash(v,game);
                else e.RoadDust(v);
                if (size>36) return;
                if (v.Idles && !thermal) e.Idle(v);
                if (v.Role==Role.Mole)
                {
                    if (v.Work<=0) return;
                    e.Lamp(v.Rig.CabLight,.06f,AmberBeacon,.38f,new Color(3.4f,1.42f,.26f),v.Work*Flash(offset*.87f));
                    var teeth=v.Rig.BucketEdge;
                    e.ScoopDust(teeth,offset,v.Work);
                    if (v.Rig.Spill>0 && size<22) e.Spoil(teeth,v.Rig.Spill,offset);
                    return;
                }
                if (v.Role==Role.Ambulance)
                {
                    var tint=new Color(.48f,1.39f,3.8f);
                    for (int s=-1;s<=1;s+=2)
                        e.Lamp(v.Lamp(v.Rig.RoofLight,s),.07f,BlueBeacon,.41f,tint,Flash(offset*1.28f+s*.25f));
                }
                bool loading=v.Work>0 && Profile.Roster[(int)v.Role].Cargo>0;
                if (v.Rig.Brake>.04f || loading)
                    e.TailLights(v,offset,loading);
            },static (x,i) => ($"Smoke, dust and lights of a {x.e.fleet[i].Role}",x.e.fleet[i].Point.Ground()));
            fleet.Clear();
        }

        // An engine that idles in a frost blows out white puffs, each as soon as the wind has taken the one before it half its width on.
        void Idle(in Wake v)
        {
            var (fumes,litres)=Laws.Idling(v.Rig.Spec.Engine,v.Rig.Spec.Book.Kilowatts,map.Layout.Land.Celsius);
            if (fumes.Gone<=0) return;
            float cubic=litres*.001f, wind=Wind.magnitude, wide=2*Mathf.Sqrt(cubic*Mathf.Max(3,fumes.Shows)/(Mathf.PI*wind));
            float seconds=.5f*wide/wind, beat=seconds/Skirmish.Step, offset=v.Seed*beat;
            int number=Mathf.FloorToInt((lastTick+offset)/beat);
            if (number==Mathf.FloorToInt((priorTick+offset)/beat)) return;
            // It leaves a pipe ten centimetres wide.
            var pipe=v.Rig.Pipe;
            Vapour(fumes,v.Rig.Breach.TransformPoint(pipe.position),v.Rig.Breach.rotation*pipe.forward*Mathf.Max(1,cubic/.0079f),default,litres*seconds,seconds,lastTick,number);
        }

        // Where the exhaust leaves a vehicle, in metres on its model, whose nose points to -Z: where Art/<model>.py lays its soot.
        // The models of the last six show no outlet, so theirs is by eye; the M1085 has it where the HIMARS on the same chassis does. Without a place here it comes out over the engine.
        static Vector3? Outlet(string build) => build switch
        {
            "Tank" => new(0,1.25f,3.85f), "RivalTank" => new(1.904f,1.12f,2.04f), "ChinaTank" => new(-1.832f,1.345f,2.793f), "FreeTank" => new(1.619f,1.313f,1.463f),
            "IFV" => new(-1.39f,1.802f,-1.051f), "RivalIFV" => new(-1.491f,1.333f,2.392f), "ChinaIFV" => new(-1.473f,1.789f,-1.585f), "FreeIFV" => new(.591f,1.645f,-.826f),
            "Badger" => new(-.659f,1.901f,-.25f), "ChinaBadger" => new(1.37f,1.858f,2.059f), "RivalSokol" => new(-1.319f,1.732f,-1.833f), "ChinaSokol" => new(-.63f,.632f,-.8f),
            "Himars" => new(-1.034f,2.624f,-1.456f), "RivalKatyusha" => new(-1.187f,.697f,-3.326f), "RivalTOS1A" => new(1.751f,1.207f,1.983f), "ChinaAFT10" => new(-1.573f,1.723f,-1.632f),
            "FreeWarden" or "FreeSPG9" or "FreeBranik" => new(.63f,.433f,2.752f), "RivalAFV" => new(1.012f,.789f,.705f), "ChinaAFV" => new(-.909f,.565f,2.324f),
            "Mole" => new(-.99f,2.654f,.528f), "RivalMole" => new(.34f,2.9f,3.69f), "ChinaMole" => new(-.36f,2.605f,1.48f), "FreeMole" => new(-.31f,3.03f,-.35f),
            "RivalHauler" => new(-1.121f,.415f,-.811f), "ChinaHauler" => new(-1.114f,.781f,-.893f), "FreeAmbulance" => new(-.513f,.251f,2.657f),
            "Ambulance" => new(-.967f,.553f,2.204f), "RivalAmbulance" => new(-.616f,.419f,2.083f), "FreeFieldBus" => new(.92f,2.89f,4.217f),
            "Hauler" => new(-1.03f,2.62f,-2.47f), "FreeHauler" => new(1.1f,.97f,-1.88f), "AFV" => new(-1.1f,.7f,-.9f), "ChinaAmbulance" => new(-.909f,.565f,3.3f),
            "Workshop" or "RivalWorkshop" => new(1,.6f,.9f),
            _ => null
        };

        // That place and the way it blows, as seen from the part that carries the engine: out over the nearest side or end, or straight up.
        internal static Pose Pipe(string build,Bounds hull,Transform body,Transform carrier)
        {
            if (Outlet(build) is not {} at) return new(Vector3.zero,Quaternion.LookRotation(Vector3.up));
            float up=hull.max.y-at.y, side=hull.extents.x-Mathf.Abs(at.x-hull.center.x), end=hull.extents.z-Mathf.Abs(at.z-hull.center.z);
            var way=up<Mathf.Min(side,end) ? Vector3.up : side<end ? new Vector3(Mathf.Sign(at.x),0,0) : new Vector3(0,0,Mathf.Sign(at.z));
            return new(carrier.InverseTransformPoint(body.TransformPoint(at)),Quaternion.LookRotation(carrier.InverseTransformDirection(body.TransformDirection(way))));
        }

        void TailLights(in Wake v,float clock,bool loading)
        {
            // Steady under braking, paired flashes during loading.
            var red=new Color(3.8f,.15f,.045f);
            var signal=v.Role==Role.IFV ? new Color(3.4f,1.42f,.26f) : red;
            for (int s=-1;s<=1;s+=2)
            {
                if (v.Rig.Brake>.04f)
                    Lamp(v.Lamp(v.Rig.TailLight,s),.06f,StopLamp,.18f,red,v.Rig.Brake);
                if (loading)
                    Lamp(v.Lamp(v.Rig.LoadingLight,s),.04f,Indicator,.31f,signal,v.Work*Flash(clock));
            }
        }

        // The film was made for a vehicle this tall, and dust rises in step with what raises it (EPA haul road report).
        // It holds this many square metres of dust.
        const float RoadTall=2.4f, RoadHolds=74;

        // Each track or row of wheels tears dust loose from the first wheel on. Under the hull it rolls out no higher than
        // the wheels, half as high as the vehicle. Behind the last wheel the air that closes in lifts the other half.
        // The trail gives a column away from far off, and stays where it was raised when the vehicle turns or stops.
        void RoadDust(in Wake v)
        {
            var rig=v.Rig;
            if (!rig.Rolling) return;
            rig.Spec.LoadPlates();
            float size=rig.Spec.Plates.Envelope.max.y/RoadTall, tonnes=rig.Spec.Mass(rig.Load);
            var (first,last)=rig.ForwardSpeed<0 ? (rig.Rear,rig.Front) : (rig.Front,rig.Rear);
            var (point,frame)=(v.Point,v.Frame);
            for (int side=0;side<2;side++)
            {
                float across=(2*side-1)*rig.Track, step=rig.PatchStep(across,last).magnitude, speed=step/rig.SampleStep;
                // Snow is so white that gaps would show between clouds a second apart.
                float before=rig.Dusted[side], run=before+step, apart=size*Mathf.Max(4,frost ? Mathf.Min(speed,7) : speed);
                bool lifted=run>=apart;
                rig.Dusted[side]=lifted ? 0 : run;
                if (lifted || before<.5f*apart && run>=.5f*apart) Raise(first,.5f*size,.125f*apart);
                if (lifted) Raise(last,size,.25f*apart);

                void Raise(float end,float size,float metres)
                {
                    var at=(point+frame*new Vector3(across,0,end)).Ground();
                    if (!map.Size.Inside(at) || map.Bridge(at)) return;
                    var soil=Laws.SoilAt(map,at);
                    var ground=GroundPoint(map,at);
                    var earth=Earth(ground);
                    float hides=map.Snow(at) ? Laws.SnowThrown(2*rig.Spec.Ride.Tread,speed) :
                        Laws.DustCovers*soil.DustTorn(tonnes,speed)*(soil.Exponent==0 ? 1 : Bare(at));
                    earth.a=Mathf.Min(1.5f,metres*hides/(RoadHolds*size*size));
                    if (earth.a>.01f) Burst(Film.Road,ground,size*(.9f+.2f*Noise()),lastTick,earth);
                }
            }
        }

        // A hull the viewer does not see still raises its dust: the same law, with nothing under it.
        void FarDust(Skirmish game)
        {
            const int beat=Production.TicksPerSecond/2;
            float size=Laws.PlumeHeight/RoadTall;
            foreach (var hull in game.OwnDesk.Plumes)
            {
                if (Mathf.FloorToInt((lastTick+hull.Id)/beat)==Mathf.FloorToInt((priorTick+hull.Id)/beat)) continue;
                var driver=hull.Leader;
                var at=driver.Position;
                float speed=driver.Velocity.magnitude;
                var soil=Laws.SoilAt(map,at);
                var ground=GroundPoint(map,at);
                var earth=Earth(ground);
                earth.a=Mathf.Min(1.5f,speed*beat*Skirmish.Step*Laws.DustCovers*soil.DustTorn(hull.Vehicle.Mass(0),speed)/(RoadHolds*size*size));
                if (earth.a>.01f) Burst(Film.Road,ground,size*(.9f+.2f*Noise()),lastTick,earth);
            }
        }

        // Flares a helicopter throws at a missile: white hot points, each on its own falling arc, with a white trail of smoke
        // that hangs in the air and goes with the wind. They burn out in the air or on the ground, and go out in water.
        void DrawDecoys(Skirmish game,float tick,FieldView field)
        {
            // How wide the glare of so bright a point is to a camera, at least four pixels each way, and its smoke, laid in
            // pieces of so many seconds of flight that rise so fast.
            const float glare=.35f, wake=1, piece=.2f, rise=.6f;
            float size=Mathf.Max(glare,4*pixel), smokeLife=TrailLife(wake);
            foreach (var burst in game.Helicopters.Burning)
            {
                float since=(tick-burst.Tick)*Skirmish.Step;
                if (since<0 || since>Decoys.Burn+smokeLife+VehicleCrew.FlareBurst*Decoys.Apart ||
                    burst.Side!=game.Viewer && !field.ShowsBlast(burst.From) || !smokeView.Contains(burst.From,50)) continue;
                // The three to one side light the ground as one, so that a burst leaves lamps for the fires around it.
                Vector3 middleLeft=default, middleRight=default;
                float left=0, right=0;
                for (int i=0;i<VehicleCrew.FlareBurst;i++)
                {
                    float age=since-i*Decoys.Apart, way=0;
                    if (age<0) continue;
                    var tail=burst.At(i,0);
                    Vector3 from=Drifted(tail,age)+Vector3.up*(rise*age), before=default;
                    bool wet=false;
                    for (float t=0;t<Mathf.Min(age,Decoys.Burn) && !wet;t+=piece)
                    {
                        float end=Mathf.Min(t+piece,Mathf.Min(age,Decoys.Burn));
                        var head=Fallen(burst.At(i,end),out wet);
                        // Measured in the moving air, for one that lies still leaves a trail as well.
                        float run=(head-tail-(Wind+Vector3.up*rise)*(end-t)).magnitude, old=age-t, young=age-end;
                        var to=Drifted(head,young)+Vector3.up*(rise*young);
                        if (young<smokeLife) Waft(from,to,before,old,young,way,run,wake,burst.Tick+i,FlareSmoke);
                        way+=run;
                        before=to-from;
                        (tail,from)=(head,to);
                    }
                    if (age>=Decoys.Burn || wet) continue;
                    // Lights in a tenth of a second, dies down over the last one.
                    float light=Mathf.Clamp01(age*10)*Mathf.Clamp01(Decoys.Burn-age)*(1+.08f*Mathf.Sin(61*age+2.1f*i));
                    var star=tail;
                    Streak(Fallen(burst.At(i,Mathf.Max(0,age-.05f)),out _),star,smokeForward,.7f*size,Color.clear,new Color(9,5,1.6f,light));
                    // White in the middle with a rim of yellow flame, which is what tells it from sunlit sand.
                    FlashPuff(star,smokeRight*size*2.2f,smokeUp*size*2.2f,new Color(4,1.9f,.5f,.7f*light));
                    FlashPuff(star,smokeRight*size,smokeUp*size,new Color(16,14.5f,12,light));
                    if (i%2==0) { middleLeft+=star*light; left+=light; }
                    else { middleRight+=star*light; right+=light; }
                }
                Shine(middleLeft,left);
                Shine(middleRight,right);
            }

            Vector3 Fallen(Vector3 p,out bool wet)
            {
                p.y=Mathf.Max(p.y,map.PhysicalHeight(map.Size.Clamp(p.Ground())));
                wet=map.WaterHit(p);
                if (wet) p.y=map.WaterLevel;
                return p;
            }

            // The hand flare's real lux, in compressed metres. It ends where any fire's does: the pool on the ground shrinks to
            // nothing under a star that comes down, while the smoke above it is still brightly lit.
            void Shine(Vector3 sum,float light)
            {
                if (light>0) Illuminate(sum/light,ParachuteFlare.Candela*light/(Person.FootScale*Person.FootScale),size,white:true);
            }
        }

        // The grass and bushes under it lie in the same air as its dust.
        void Flatten(FieldView.RotorRig rotor,in Rotorcraft craft,Vector2 velocity)
        {
            var hub=rotor.Hub;
            float height=hub.y-GroundPoint(map,hub.Ground()).y, peak=1.6f*craft.Radius;
            float wake=rotor.Draught;
            landscape?.Blow(Laws.WashCentre(hub.Ground(),velocity,height,wake),peak,Laws.WashAt(craft,wake,height,peak));
        }

        // A rotor's dust comes in waves so many ticks apart, close enough to read as one steady cloud. The banks are sized for
        // a rotor of this radius.
        const float WashBeat=1.4f/Skirmish.Step, WashRotor=8.18f;

        // The air under a low rotor turns on the ground and tears dust loose all round. It rolls out in banks low over the
        // ground, slows, climbs and drifts off with the wind, and a house in its way stops it. The longer the rotor stays,
        // the more of it goes round again and hangs under the disc, until the men below are hard to see. A helicopter that
        // moves on leaves it behind. Air that carries this much takes up little more.
        void Downwash(in Wake v,Skirmish game)
        {
            const int ways=11, rings=3, veils=2;
            const float laden=1e-5f, fills=5;
            var rotor=v.Rig.Rotor;
            float offset=v.Seed*WashBeat;
            if (rotor.Wash<=0 || Mathf.Floor((lastTick+offset)/WashBeat)==Mathf.Floor((priorTick+offset)/WashBeat)) return;
            var craft=v.Rig.Spec.Airframe;
            var hub=rotor.Hub;
            float height=hub.y-GroundPoint(map,hub.Ground()).y, radius=craft.Radius, size=1.7f*radius/WashRotor;
            var centre=Laws.WashCentre(hub.Ground(),v.Flight,height,rotor.Wash);
            // Past the peak the air slows as one over the distance, so speed times distance is the same everywhere.
            float push=.5f*Laws.WashAt(craft,rotor.Wash,height,2*radius)*2*radius;
            float seconds=(lastTick-rotor.LadenAt)*Skirmish.Step, kept=Mathf.Exp(-Mathf.Max(0,seconds)/fills);
            float share=rotor.Laden*kept, torn=0, first=Noise();
            for (int i=0;i<ways;i++)
            {
                float turn=2*Mathf.PI*(first+(i+.3f*(Noise()-.5f))/ways), from=radius*(.6f+.3f*Noise());
                var way=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                float reach=Room(way,5*radius), lifted=0;
                for (int ring=0;ring<rings;ring++)
                {
                    float far=radius*(1.1f+.5f*ring);
                    if (far<reach) lifted+=game.Helicopters.WashLifts(centre+way*far,Laws.WashAt(craft,rotor.Wash,height,far));
                }
                float thick=1-Mathf.Exp(-lifted/(rings*laden));
                torn+=thick/ways;
                if (reach>from) Raise(way*from,size*(.88f+.24f*Noise()),.5f*thick*(.45f+.55f*share),new Outflow(way,from,push,reach));
            }
            for (int i=0;i<veils;i++)
            {
                float turn=2*Mathf.PI*Noise(), far=.9f*radius*Mathf.Sqrt(Noise());
                Raise(new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*far,size,.4f*torn*share,default);
            }
            // Only air that stays over the same ground fills up.
            if (seconds<2*WashBeat*Skirmish.Step && v.Flight.sqrMagnitude<25) share+=(1-kept)*torn;
            (rotor.Laden,rotor.LadenAt)=(share,lastTick);

            void Raise(Vector2 off,float size,float thick,Outflow way)
            {
                var at=centre+off;
                if (thick<.02f || !map.Size.Inside(at) || map.StructureAt(at,0)!=null) return;
                var ground=GroundPoint(map,at);
                var earth=Earth(ground);
                earth.a=thick;
                Burst(Film.Road,ground,size,lastTick,earth).Out=way;
            }

            float Room(Vector2 way,float far)
            {
                for (float step=1;step<far;step++)
                    if (map.StructureAt(centre+way*step,0)!=null) return step-1;
                return far;
            }
        }

        void Spoil(Vector3 lip,float amount,float clock)
        {
            float drop=lip.y-map.Elevation(lip.Ground());
            if (drop<=.12f) return;
            for (int i=0;i<Particles;i++)
            {
                float t=Mathf.Repeat(clock*1.95f+i*.381f,1);
                var p=lip+new Vector3((i%5-2)*(.11f+.09f*t),-drop*t*t,(i%3-1)*.19f);
                float scale=(.039f+.014f*(i%4))*amount;
                var soil=new Color(.23f,.14f,.073f,Mathf.Clamp01((1-t)*6));
                Quad(p-smokeRight*scale,p+smokeUp*scale,p+smokeRight*scale,p-smokeUp*scale*1.6f,soil,soil);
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

        // Two flashes close together, then a pause.
        static float Flash(float clock)
        {
            float t=Mathf.Repeat(clock,1);
            return Mathf.Clamp01(1-Mathf.Min(Mathf.Abs(t-.14f),Mathf.Abs(t-.34f))/.096f);
        }

        // Candela of a lamp on a vehicle, the middle of what UN Regulations 148 and 65 allow (docs/FORMULAS.md, Lamps on vehicles).
        const float StopLamp=125, Indicator=158, BlueBeacon=452, AmberBeacon=625;

        // The lens, as bright beside the ground as it is at this hour, and the light an eye spreads around it, which daylight
        // outshines. `hue` is the brightest it is drawn, `shines` how much of its light it gives now.
        void Lamp(Vector3 point,float lens,float candela,float glow,Color hue,float shines)
        {
            if (shines<=0 || !smokeView.Contains(point,glow)) return;
            float brightest=.2126f*hue.r+.7152f*hue.g+.0722f*hue.b;
            float face=lamps.Drawn(candela/(Mathf.PI*lens*lens))/brightest;
            float veil=lamps.Drawn(Laws.EyeVeil(candela,.5f*glow))/brightest;
            hue.a=Mathf.Min(.8f,veil)*shines;
            // The glow is in the eye. The plate the lamp sits on must not cut into it.
            if (hue.a>.01f)
            {
                var clear=point-smokeForward*glow;
                Color Fade(float share) => new(hue.r,hue.g,hue.b,share*hue.a);
                Disc(clear,.4f*glow,hue,Fade(.15f));
                for (int i=0;i<8;i++)
                    Quad(RoundEdge(clear,.4f*glow,i),RoundEdge(clear,.4f*glow,i+1),RoundEdge(clear,glow,i+1),RoundEdge(clear,glow,i),Fade(.15f),Fade(0));
            }
            hue*=Mathf.Min(1,face);
            hue.a=shines;
            Disc(point-smokeForward*(2*lens),Mathf.Max(lens,pixel),hue,hue);
        }

        void Disc(Vector3 middle,float radius,Color inside,Color rim)
        {
            for (int i=0;i<8;i+=2)
                Quad(middle,RoundEdge(middle,radius,i),RoundEdge(middle,radius,i+1),RoundEdge(middle,radius,i+2),inside,rim,rim,rim);
        }

        // The corners of an eight-sided disc that faces the lens.
        Vector3 RoundEdge(Vector3 middle,float radius,int i)
        {
            float turn=i*Mathf.PI/4;
            return middle+smokeRight*(radius*Mathf.Cos(turn))+smokeUp*(radius*Mathf.Sin(turn));
        }

        // Scale around the authored opening, not the vehicle's overall length.
        static float Breakup(Role role) => role switch
        {
            Role.Tank => 1.22f,
            Role.Warden => 1.06f,
            Role.IFV => 1.04f,
            Role.Hauler => .98f,
            Role.Mole => .94f,
            Role.Ambulance => .82f,
            Role.AFV => .74f,
            _ => 1
        };

        // What goes up with a vehicle: the fuel in its tank, a truck's cargo as well or as much again in the tanks of a
        // helicopter, the rounds a carrier or a gun holds one after another, or everything at once, which throws a turret
        // or takes a launcher with its rockets.
        internal enum Aboard { Fuel, Cargo, Rounds, Magazine }

        internal static Aboard Holds(VehicleSpec spec,Role role,bool loaded,bool loose) =>
            loose || loaded && Profile.RocketBattery(role) ? Aboard.Magazine :
            spec.Armored || spec.Artillery && !Profile.RocketBattery(role) ? Aboard.Rounds :
            role is Role.Hauler or Role.Workshop || spec.Airframe.Radius>0 ? Aboard.Cargo : Aboard.Fuel;

        // A magazine behind covers in the roof is the whole event. Elsewhere the rounds that are left go off one after
        // another once the ball has risen and the fire under it has reached them.
        internal static (float delay,float width) FirstJet(bool panel,float seed,float metres) =>
            panel ? (PanelVent(seed),.16f*metres) : (2+2*seed,.07f*metres);

        internal static float JetSize(float width,float seed,int i) =>
            width*(.62f-.13f*i)*(.85f+.3f*Variation(seed,i+5));

        // How much of it goes up in the first ball of fire, which Laws.Fireball gives its size and time, and how hard the
        // rest burns after that, as vehicles do in the design fires for road tunnels: a car, a van and a lorry.
        internal static (float kilograms,float megawatts) FuelOf(Aboard load) => load switch
        {
            Aboard.Magazine => (8.5f,20),
            Aboard.Cargo => (1.27f,20),
            Aboard.Rounds => (.6f,15),
            _ => (.33f,5)
        };

        // Not every loss goes up at once. Most of what only carries fuel or freight catches fire where it was hit and burns
        // out over minutes, and about half of the hulls with rounds in them have those roar out through the hatches instead
        // of bursting. By eye, from footage.
        internal static bool Slow(Aboard load,float seed) => load<=Aboard.Cargo && Variation(seed,21)<.7f;
        static bool Roars(Aboard load,float seed) => load==Aboard.Rounds && Variation(seed,22)<.5f;

        // How much of a hull has blackened. By eye: around the openings within seconds, half of it within these, and the far
        // ends only after a minute. A fire that starts small takes as long as it needs to spread.
        internal const float BurnSeconds=60;
        internal static float Charred(float age,bool slow)
        {
            float half=slow ? Spreads : 3;
            return Mathf.Clamp01(age/(age+half)*(1+half/BurnSeconds));
        }

        // How much of the soot has burnt off again, down to rust and ash: none while the flames stand (Left), all of it once the
        // hull has smouldered as long again and more. By eye.
        internal static float Ashen(float age) => Mathf.Clamp01((age-BurnSeconds)/(3*BurnSeconds));

        // A fire that starts in one place grows with the square of the time, as design fires do (NFPA 72). Half a minute
        // until all of a vehicle burns is by eye.
        const float Spreads=30;
        static float Spread(float age,bool slow,float after) => slow ? Mathf.Min(1,.02f+age*age/(Spreads*Spreads)) : Mathf.Clamp01((age-after)/4);

        // An engine that was alight before the hull was lost burns on. It is the first of the seats, whose own fire is at its height
        // when a quarter of the hull has caught (Course), and this is how long that takes.
        static float Ahead(float burnt) => burnt<=0 ? 0 : Spreads*Mathf.Sqrt(Mathf.Max(0,.25f*Spread(burnt,true,0)-.02f));

        int Detail(float zoom) => zoom<42 ? Particles : Particles/2;

        // Stable per-piece variation, without advancing the battle's mote RNG.
        static float Variation(float seed,int index) =>
            Mathf.Repeat(seed*7.83f+index*(.618034f+index*.0371f),1);

        // Hot fragments peel off the outside of the plume. A new path per
        // emission keeps long fires from repeating a single shower of sparks.
        void Cinders(Vector3 root,Vector3 along,Vector3 across,Vector3 draft,
            float age,float seed,float heat,float scale,int count)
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
                float size=Mathf.Max(pixel*.57f,scale*(.008f+.009f*n));
                var glow=new Color(5.3f-2.4f*t,1.82f-1.62f*t,.13f,alpha);
                Streak(head-tangent*(scale*(.014f+.023f*n)),head,smokeForward,size,Color.clear,glow);
                if (n<.42f) continue;
                glow.a*=.3f;
                FlashPuff(head,smokeRight*(size*3),smokeUp*(size*3),glow);
            }
        }

        // Glowing scraps that the smoke carries up. They sink in it, so they fall out of it downwind and go out there.
        void Embers(Vector3 source,in Wake v,float age,float wind,float megawatts)
        {
            float visible=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.08f,pixel));
            if (visible<=0) return;
            var breeze=Landscape.Breeze;
            float blow=wind*breeze.magnitude, floor=map.Natural(source.Ground());
            var downwind=breeze.normalized;
            for (int j=0;j<2*Particles;j++)
            {
                float life=2.5f+2.5f*Variation(v.Seed,j+71), clock=age/life+j*.618f;
                int id=Mathf.FloorToInt(clock);
                float t=(clock-id)*life, n=Variation(v.Seed,(id*7+13*j)&63);
                // As many as the fire had to give when this one rose.
                if (t<.05f || t>age || n>Laws.WreckHeat(age-t,.35f+.65f*v.Seed)) continue;
                var head=Where(t);
                if (head.y<floor) continue;
                float left=1-t/life;
                Streak(Where(t-.05f),head,smokeForward,Mathf.Max(pixel*.6f,.012f+.012f*n),Color.clear,
                    new Color(5.3f*left+.6f,2.4f*left*left,.2f*left,visible*Mathf.Min(1,4*left)));

                // They circle out with the smoke, which widens by an eighth of its height.
                Vector3 Where(float t)
                {
                    float rise=Laws.SmokeRise(megawatts,t,blow), curl=6.28f*n+(1.5f+n)*t;
                    return source+Vector3.up*(rise-(1.5f+2.5f*n)*t)+downwind*(blow*t)+
                        new Vector3(Mathf.Cos(curl),0,Mathf.Sin(curl))*(.4f+.125f*rise);
                }
            }
        }

        // Same weather texture and UV order as Puff. Two independent edges
        // let a hot foot narrow to a cooler, wind-sheared tip.
        void Point(in Vector3 at,in Color tint,float u,float v,float third,float fourth) =>
            Point(at.x,at.y,at.z,tint,u,v,third,fourth);

        void Point(float x,float y,float z,in Color tint,float u,float v,float third,float fourth)
        {
            if (cloudCount==cloud.Length) System.Array.Resize(ref cloud,2*cloudCount);
            ref var p=ref cloud[cloudCount++];
            p.Position.x=x; p.Position.y=y; p.Position.z=z;
            p.Tint=tint;
            p.UV.x=u; p.UV.y=v; p.UV.z=third; p.UV.w=fourth;
        }

        void Vapour(in Vector3 foot,in Vector3 baseEdge,in Vector3 tip,in Vector3 tipEdge,in Color low,in Color high,
                    float radius=0,float phase=0,float detail=0)
        {
            // Weather recovers the ray weight from U's distance outside [0,1] before interpolation.
            Point(foot.x-baseEdge.x,foot.y-baseEdge.y,foot.z-baseEdge.z,low,-detail,0,radius,phase);
            Point(tip.x-tipEdge.x,tip.y-tipEdge.y,tip.z-tipEdge.z,high,-detail,1,radius,phase);
            Point(tip.x+tipEdge.x,tip.y+tipEdge.y,tip.z+tipEdge.z,high,1+detail,1,radius,phase);
            Point(foot.x+baseEdge.x,foot.y+baseEdge.y,foot.z+baseEdge.z,low,1+detail,0,radius,phase);
        }

        void Damage(in Wake v,float time,float wind)
        {
            float zoom=smokeView.Height;
            // Damage smoke follows the engine. The cooling scar and the
            // initial flash stay on the plate that actually took the hit.
            var rig=v.Rig;
            var breach=rig.Breach;
            bool direct=rig.ContactTick>=0 && rig.ContactTick==rig.ImpactTick;
            var vent=breach.position;
            var source=direct ? rig.ContactPoint : vent;
            float hull=Breakup(v.Role);
            float scale=direct ? rig.ContactSize : hull*(.35f+.67f*v.Wear);
            float heat=Mathf.Clamp01(1-v.Age/1.35f);
            if (zoom<42)
            {
                float shown=rig.Shown;
                var vertical=Mathf.Abs(rig.ContactFace.y)>.99f ? Vector3.forward : Vector3.up;
                var across=direct ? rig.ContactPart.TransformDirection(Vector3.Cross(vertical,rig.ContactFace))*scale : breach.right*scale;
                var along=direct ? rig.ContactPart.TransformDirection(vertical)*scale : breach.forward*scale;
                if (!direct || !Scarred(rig)) Puff(source,across*.93f,along*.68f,new Color(.023f,.017f,.012f,.84f*shown));
                var lip=Color.Lerp(new Color(.055f,.035f,.021f,.86f*shown),new Color(3.4f,.72f,.11f,shown),heat*heat);
                var split=across+along*(.52f*Variation(v.Seed,rig.ContactTick&63)-.26f);
                Vapour(source-split*.55f,along*.11f,source+split*.44f,along*.24f,lip,lip);
            }
            // The smoke of a vehicle that nobody sees for a moment goes on rising where it was.
            rig.Exhaust.Record(vent,rig.LastPhase+(v.Held ?? 0),v.Held.HasValue ? float.PositiveInfinity : rig.SampleStep,v.Wear,v.Age);
            rig.Exhaust.Feed(Alight(rig.Spec,v.Wear),rig.LastPhase+(v.Held ?? 0),v.Age);
            Smoulder(v,time,wind,hull);
            float fire=Ablaze(v)*rig.Shown;
            if (fire>0) EngineFire(v,time,hull,fire,zoom<42);
            if (v.Age<.45f && zoom<42) VentSparks(source,v.Age,v.Seed,scale);
        }

        // The crew calls it and the interface writes it from this same moment.
        internal static bool Alight(VehicleSpec rig,float wear) => rig.Burning(Mathf.RoundToInt(wear*rig.Durability));

        // A vehicle that is nearly gone burns where it smoked. The fire takes hold in the second after the hit
        // that lit it, as a small flame, and grows as a wreck's does. What burns in an aircraft is fuel from a torn tank under
        // the wind of its rotor, at its full height at once.
        static float Ablaze(in Wake v) => Mathf.SmoothStep(0,1,v.Rig.Exhaust.Fire);
        static float EngineFlames(float hull,float seconds,bool airborne) => .66f*hull*(airborne ? 1 : FireSize(Spread(seconds,true,0)));

        void EngineLight(Vector3 vent,float flames,float strength) => BlazeLight(vent+Vector3.up*(.75f*flames),flames,strength);

        // Outside the picture only the last hit is known. An older fire is a little brighter once it comes in.
        internal void EngineOutside(Role role,Vector3 point,Bounds hull,bool airborne,float age,float seed,float time)
        {
            var top=point+Vector3.up*hull.max.y;
            float flames=EngineFlames(Breakup(role),age,airborne), grown=Mathf.Clamp01(age);
            BurningOutside.Add((top,grown*Power(flames,0)));
            EngineLight(top,flames,grown*Flicker(time+seed));
        }

        // What that fire throws on the ground around it, and up close the glow on its deck.
        void EngineFire(in Wake v,float time,float hull,float fire,bool close)
        {
            var deck=v.Rig.Breach;
            var vent=deck.position;
            float pulse=fire*(.86f+.1f*Mathf.Sin(11*time+31*v.Seed)+.07f*Mathf.Sin(25.6f*time));
            float flames=EngineFlames(hull,v.Rig.Exhaust.Fire,v.Rig.Rotor!=null);
            Burning.Add((vent,fire*Power(flames,0)));
            EngineLight(vent,flames,pulse);
            if (close)
                FlashPuff(vent+deck.up*(.05f*hull),deck.right*(1.21f*flames),deck.forward*(1.06f*flames),new Color(2.8f,.52f,.035f,.3f*pulse));
        }

        // What rises from a damaged engine, and from a hull that stopped without catching fire: grey-brown at
        // first, black and as tall as a house once it burns. Its crown hangs where the engine was when that smoke
        // left it, so it trails behind a moving vehicle and stands up again when it halts.
        void Smoulder(in Wake v,float time,float wind,float hull)
        {
            const float climb=1.6f;
            var rig=v.Rig;
            var vent=rig.Breach.position;
            float dead=v.Lost ? v.Age : 0, since=rig.Exhaust.Age, cooled=Mathf.Clamp01(.4f*dead);
            // A hit thickens it as the new smoke climbs.
            var past=since>0 ? rig.Exhaust.Sample(Mathf.Max(0,climb-dead)) : new Vector4(vent.x,vent.y,vent.z,0);
            float wear=.5f*(past.w+(since>0 ? rig.Exhaust.Sample(0).w : 0)), fire=Ablaze(v);
            float flames=EngineFlames(hull,rig.Exhaust.Fire,rig.Rotor!=null), grown=fire*flames/(.66f*hull);
            // What smoulders in a hull that stopped is oil, rubber and wiring: black for most of a minute, then a grey thread.
            float chokes=1-Mathf.SmoothStep(0,1,(dead-12)/40);
            float size=hull*Mathf.Lerp(Mathf.Lerp(.22f+.18f*wear,.66f,grown),.4f+.2f*chokes,cooled);
            float thick=Mathf.Lerp(Mathf.Lerp(.08f+.4f*wear,1.2f,grown)*Mathf.Clamp01(.7f*since),(.3f+1.1f*chokes)*Remains(dead),cooled)*rig.Shown;
            float soot=Mathf.Lerp(Mathf.Max(fire,wear*wear),chokes,cooled);
            var smoke=Dust(Color.Lerp(OilPale,SootPale,soot),Color.Lerp(OilDeep,SootDeep,soot));
            var trail=(Vector3)past-vent;
            float clock=1.5f*time+7*v.Seed;
            fire*=(1-cooled)*rig.Shown;
            Column(vent,size,clock,v.Seed>.5f,smoke,Landscape.Breeze,thick,Set.PlumeGlow*fire*grown,Vector3.ClampMagnitude(trail,34*size));
            // Clouds are drawn as near as they are wide. Flames smaller than their smoke's still stand in front of it.
            if (fire>0) Flames(vent,flames,clock,v.Seed>.5f,smoke,Landscape.Breeze,wind,1,fire,Vector3.ClampMagnitude(trail,34*flames),
                behind:.3f*reels[(int)Film.Wreck].spans[0]*(flames-size));
        }

        // How much a wreck still gives off. It dies down over the second half of its time.
        static float Remains(float age) => 1-Mathf.SmoothStep(0,1,(age-.5f*SmokeSeconds)/(.5f*SmokeSeconds));

        // Close by a column ends where the picture does. From higher up it stands to its full height, so that a fight can be
        // found from the other end of the map.
        float Landmark => Mathf.Lerp(MostPlume,5,Mathf.InverseLerp(30,100,smokeView.Height));

        // After a minute the big fire of a loss gives way to what lies in the hull: rubber, oil and seats.
        static float Left(float age) => Mathf.SmoothStep(0,1,(age-63)/12);

        // How hard a lost hull burns. When most of its fuel has gone, low flames stay in the openings until that small fire
        // takes over. Their share is by eye.
        static float Burns(float age,bool slow,float seed) =>
            Mathf.Max(Laws.WreckHeat(slow ? age-.5f*Spreads : age,.35f+.65f*seed),.12f*(1-Left(age)));

        // It burns for some four minutes and then only smoulders, a thin thread of smoke for the rest of the battle. It
        // comes out of the hull wherever that has been pushed, and off the ground once the hull has been carried off.
        void Smoulders(float time)
        {
            foreach (var patch in burnt)
            {
                float age=burning-patch.Wreck*Skirmish.Step, grown=Left(age), left=1-Mathf.SmoothStep(0,1,(age-120)/360);
                if (grown<=0) continue;
                var rig=patch.Rig;
                bool stands=rig.WreckTick==patch.Wreck && rig.Wreck && rig.Wreck.gameObject.activeInHierarchy;
                var mouth=stands ? rig.Vent ? rig.Vent.position : Opening(rig) : patch.At.World(Level(patch.At)+.35f);
                float seed=Mathf.Repeat(patch.At.x*.37f+patch.At.y*.61f,1), wind=Gusts(time,mouth);
                float fire=grown*Mathf.Clamp01(1.6f*left-.6f), size=.35f+.4f*left;
                Blaze(mouth,size,time*(.9f+.3f*seed)+9*seed,seed>.5f,
                    Dust(Color.Lerp(OilPale,SootPale,left),Color.Lerp(OilDeep,SootDeep,left)),Landscape.Breeze,wind,
                    grown*(.18f+.72f*left),fire,megawatts:.3f+3*left,burning:age,most:Landmark);
                if (fire<=0) continue;
                Burning.Add((mouth,fire*(.3f+3*left)));
                BlazeLight(mouth+Vector3.up*size,size,fire*Flicker(time+7*seed));
            }
        }

        void Wreck(in Wake v,float time,float wind)
        {
            float zoom=smokeView.Height;
            var rig=v.Rig;
            float scale=Breakup(v.Role);
            // An aircraft that falls out of the sky throws up as much earth as a charge of the same energy.
            if (rig.Rotor!=null && v.Sink>0 && v.PreviousAge<0)
            {
                const float charge=.5f*4.6e6f; // A drone's half kilo, in joules.
                float energy=.5f*rig.Spec.Airframe.MissionKg*v.Sink*v.Sink;
                // The more it stands on its nose, the more of the blow falls where that dug in.
                var struck=Vector3.Lerp(v.Point,FieldView.Touches(rig.Spec,v.Point,v.Frame),Mathf.Abs((v.Frame*Vector3.forward).y));
                Slam(GroundPoint(map,struck.Ground()),BlastCharge.Drone.Scale*Mathf.Pow(energy/charge,1f/3),rig.WreckTick,v.Seed);
            }
            if (!v.Burns)
            {
                Smoulder(v,time,wind,scale);
                return;
            }
            int detail=Detail(zoom);
            bool flip=v.Seed>.5f;
            var source=Opening(rig);
            var foot=GroundPoint(map,v.Point.Ground());
            var earth=Earth(foot);
            var fuel=new Color(earth.r,FuelSmoke.g,1);
            // Everything a loss does follows from the moment it breaks out. A magazine behind covers in the roof takes the
            // hit a little before it throws them off. The tanks of an aircraft burst when the hull is down on them.
            float fuse=Fuse(rig,v.Seed), breaks=rig.Vent ? PanelVent(v.Seed) : fuse+rig.Lands, age=v.Age-breaks;
            if (fuse>0) Kindle(v,scale,fuse,fuel);
            // Only the model of the remains knows where they open, and it can come in late. Until then the hit is all there is.
            if (!rig.Wreck || age<0) return;

            var load=Holds(rig.Spec,v.Role,v.Loaded,rig.Loose);
            var (kilograms,megawatts)=FuelOf(load);
            var (metres,seconds)=Laws.Fireball(kilograms);
            float born=rig.WreckTick+breaks/Skirmish.Step;
            // The ground burns even if nobody was looking when the hull went up.
            rig.Fragments=Blacken(v,rig.Vent ? rig.Vent.position : source,born,megawatts,.09f*metres,out bool first);
            if (first && age<.25f && !rig.Slow)
            {
                Shake(source,.09f*metres);
                Splinters(foot,.1f*metres,born,true);
                landscape.Stir(foot.Ground(),born,6);
            }
            // Rounds and rockets explode, and their shock sweeps the dust out from the edge of the hull. Petrol only burns.
            bool explosive=load>=Aboard.Rounds;
            if (explosive) PlayOnce(Film.Ring,foot,Swept(rig),age,flip,Soil(foot,.35f),.2f*Bare(foot.Ground()));
            // Fuel bursts out of the opening and burns up in the air. A magazine that opens to the sky roars out through the
            // roof, and so do the rounds in many hulls through their hatches. What starts small has nothing to burst.
            var mouth=rig.Vent ? rig.Vent.position : source;
            var other=rig.Vent ? source : rig.Hatch ? rig.Hatch.position : mouth;
            bool roars=Roars(load,v.Seed);
            if (roars) Roars(v,mouth,other,age,.12f*metres);
            else if (!rig.Vent && !rig.Slow) Fireball(source,metres,seconds,age,v.Seed,fuel,Skin(v));
            if (explosive)
            {
                var jet=FirstJet(rig.Vent,v.Seed,metres);
                CookOff(rig.Vent ? rig.Vent.position : source,v,v.Age-fuse-jet.delay,jet.width);
            }
            if (fuse>0 && rig.Thrown) Airborne(v,age,fuse,scale,wind);
            if (rig.GunWay is {} gun && v.PreviousAge<gun.Lands && v.Age>=gun.Lands)
            {
                var lands=GroundPoint(map,gun.Contact.Ground());
                Burst(Film.Skirt,lands,.14f,rig.WreckTick+gun.Lands/Skirmish.Step,Earth(lands));
            }
            float fire=Burns(age,rig.Slow,v.Seed);
            // The fire that lasts takes over while the burst runs out. What roars out of a roof has to die down first.
            float grown=Spread(age+(rig.Slow ? Ahead(rig.Exhaust.Fire) : 0),rig.Slow,rig.Vent ? 1.1f : roars ? .6f : .3f*seconds), taken=Mathf.Min(1,4*grown);
            Stand(v,mouth,other,megawatts,fire,grown,wind,flip);
            if (fire<=0) return;
            Burning.Add((mouth,megawatts*fire*grown));
            if (taken>0) Burn(mouth,v,scale,wind,fire*taken,detail,zoom<60);
            if (age<.45f && zoom<42 && !rig.Slow) VentSparks(mouth,age,v.Seed,1.6f*scale);
            if (age<FlashLife && !rig.Slow && (breaks>0 || rig.ContactTick!=rig.WreckTick)) BurstLight(mouth,scale,age);
            Brands(rig.Fragments,v,age,.09f*metres,wind,zoom<60);
            Embers(mouth,v,age,wind,megawatts);
        }

        // The film of a ring of dust starts so many metres from its middle, at the edge of the hull that keeps the blast in.
        float Swept(FieldView.VehicleRig rig) => .5f*(rig.Hull.extents.x+rig.Hull.extents.z)/2.4f;

        static float Flicker(float clock) => .8f+.12f*Mathf.Sin(3.1f*clock+Mathf.Sin(1.7f*clock))+.12f*Mathf.Sin(11*clock)+.07f*Mathf.Sin(25.6f*clock);

        // A vehicle that burns just outside the picture still lights what is in it. No hull is drawn there, so all of its
        // fire stands over its middle.
        internal void BurnsOutside(Vector3 point,Bounds hull,Aboard load,float age,float seed)
        {
            var (kilograms,megawatts)=FuelOf(load);
            var (metres,seconds)=Laws.Fireball(kilograms);
            var top=point+Vector3.up*hull.max.y;
            bool slow=Slow(load,seed);
            if (!slow) FuelLight(top,metres,seconds,age,seed);
            float burns=Burns(age,slow,seed)*Spread(age,slow,.3f*seconds);
            float tall=Laws.FlameHeight(burns*megawatts,burns*Bed(hull,megawatts));
            if (burns>0) BurningOutside.Add((top,burns*megawatts));
            BlazeLight(top+Vector3.up*(.4f*tall),tall/reels[(int)Film.Wreck].flame,Flicker(age+7*seed));
        }

        // How many square metres of a hull burn. All of a car does, which gives .45 megawatts for each. The tail and the wings
        // of an aircraft hold nothing that burns, so its fire keeps to as much as it can feed as well as a car's.
        static float Bed(Bounds hull,float megawatts) => Mathf.Min(hull.size.x*hull.size.z,megawatts/.45f);

        // One of the places where a hull burns: its share of the whole fire, and how far that has to have spread to catch it.
        struct Seat { public Vector3 At; public float Share, Catches, Far, Burns; }
        readonly List<Seat> seats=new();

        const float Late=.75f; // how far the fire has spread when it reaches the last seat

        // Fire comes out of a hull wherever it is open: the hole it went up through, the other hatch, the lids that stand open,
        // the engine deck, burning tyres and from under the hull. It spreads from the first of them, and which tyres and
        // sides burn follows from the hull's own number. Shares are by eye: an opening gives more than a tyre.
        void Seats(in Wake v,Vector3 mouth,Vector3 other)
        {
            var rig=v.Rig;
            var hull=rig.Hull;
            float seed=v.Seed;
            seats.Clear();
            bool deck=rig.Slow && (rig.Exhaust.Fire>0 || Variation(seed,23)<.6f); // or a tyre
            void Add(Vector3 at,float share)
            {
                foreach (var seat in seats) if ((seat.At-at).sqrMagnitude<.7f*.7f) return;
                seats.Add(new Seat { At=at, Share=share*(.7f+.6f*Variation(seed,seats.Count+81)) });
            }
            if (deck) Add(rig.Breach.position,.2f);
            var wheels=rig.Wheels.Length>0 ? rig.Wheels : rig.Hubs;
            int from=(int)(wheels.Length*Variation(seed,24));
            void Tyre(int i) { if (wheels.Length>0) Low(wheels[(from+i)%wheels.Length].position,rig.Wheels.Length>0 ? .1f : .05f); }
            // What burns at a tyre or under the side drips down and stands on the ground there, a hand beyond the side of the
            // hull. Under it the hull would cut the flame off along a straight edge.
            var (point,frame)=(v.Point,v.Frame);
            void Low(Vector3 at,float share)
            {
                var from=Quaternion.Inverse(frame)*(at-point)-hull.center;
                from.x=Mathf.Sign(from.x)*(hull.extents.x+.2f);
                Add(GroundPoint(map,(point+frame*(hull.center+from)).Ground())+Vector3.up*.15f,share);
            }
            if (rig.Slow && !deck) Tyre(0);
            Add(mouth,.26f);
            Add(other,.16f);
            Add(rig.Breach.position,.16f);
            for (int i=0,open=0;i<rig.Lids.Length && open<3;i++)
                if (rig.Lids[i].Open) { Add(rig.Lids[i].Mouth,.08f); open++; }
            if (rig.Rotor==null)
            {
                for (int i=0;i<3;i++) Tyre(i*(1+wheels.Length/3));
                for (int side=-1;side<=1;side+=2)
                    Low(v.Point+v.Frame*(hull.center+new Vector3(side,0,hull.extents.z*(1.2f*Variation(seed,25+side)-.6f))),.05f);
            }
            float whole=0, farthest=.1f;
            for (int i=0;i<seats.Count;i++)
            {
                var seat=seats[i];
                seat.Far=(seat.At-seats[0].At).magnitude;
                seats[i]=seat;
                whole+=seat.Share;
                farthest=Mathf.Max(farthest,seat.Far);
            }
            for (int i=0;i<seats.Count;i++)
            {
                var seat=seats[i];
                seat.Share/=whole;
                seat.Catches=i==0 ? 0 : Late*(.8f*seat.Far/farthest+.2f*Variation(seed,i+91));
                seats[i]=seat;
            }
        }

        // A fire travels. It burns hard in one part of the hull until most of what is there has gone, and by then the next
        // part has caught, while the rest keeps low flames. So a hull never burns evenly from end to end. All parts together
        // give what they gave before. Returns the middle of the fire, where its smoke rises.
        Vector3 Course(float age,float grown)
        {
            float front=Mathf.Clamp01(age/63), whole=0, hard=0;
            var middle=Vector3.zero;
            for (int i=0;i<seats.Count;i++)
            {
                var seat=seats[i];
                float caught=seat.Share*Mathf.Clamp01((grown-seat.Catches)/.25f), away=(seat.Catches/Late-front)/.25f;
                seat.Burns=caught*(.12f+.88f*Mathf.Exp(-away*away));
                seats[i]=seat;
                whole+=caught;
                hard+=seat.Burns;
                middle+=seat.Burns*seat.At;
            }
            if (hard<=0) return seats[0].At;
            for (int i=0;i<seats.Count;i++)
            {
                var seat=seats[i];
                seat.Burns*=whole/hard;
                seats[i]=seat;
            }
            return middle/hard;
        }

        // The fire that stays in a hull. Every seat burns its share of what is left, over its share of the hull, and that says
        // how high its flames stand. They die down and flare up one by one. All of them feed one column of smoke, black and
        // so thick at its foot that nothing shows through, and light the street as one flame of the same area.
        void Stand(in Wake v,Vector3 mouth,Vector3 other,float megawatts,float fire,float grown,float wind,bool flip)
        {
            Seats(v,mouth,other);
            float age=v.Age, bed=Bed(v.Rig.Hull,megawatts), dying=1-Left(age), area=0, calm=0;
            var flames=reels[(int)Film.Flame];
            var root=Course(age,grown);
            var middle=Vector3.zero;
            for (int i=0;i<seats.Count && dying>0;i++)
            {
                var seat=seats[i];
                float phase=40*Variation(v.Seed,i+101);
                float burns=fire*seat.Burns*Surge((age+phase)*(.8f+.5f*Variation(v.Seed,i+111)));
                float tall=Laws.FlameHeight(burns*megawatts,burns*bed);
                // The light stands in the middle of what burns on average, and what flares up only makes it stronger. If its middle
                // jumped from flame to flame, so would the shadows of the whole street.
                float usual=.6f*fire*seat.Burns;
                usual=Laws.Square(Laws.FlameHeight(usual*megawatts,usual*bed));
                calm+=usual;
                middle+=usual*(seat.At+Vector3.up*(.4f*tall));
                area+=tall*tall;
                if (tall<.12f) continue;
                // They burn inside, and the edge of the opening hides this much of them. Their tips stand as high as the law says.
                float hidden=.2f*tall, size=(tall+hidden)/flames.flame;
                // The biggest fire draws the air in from all sides, and the smoke of the others with it. Its pull is weaker
                // than their own rise, so none leans in far.
                var drawn=Vector3.ClampMagnitude((root-seat.At).Ground().World(0),.25f*Tall*flames.spans[0]*size);
                Tongue(seat.At,size,(age+phase)/Mathf.Sqrt(size),(i&1)==0==flip,WreckSmoke,Landscape.Breeze,wind,dying,dying*Mathf.Min(1,2*tall),
                    drawn,root:hidden);
            }
            var reel=reels[(int)Film.Wreck];
            float half=.5f+.5f*grown, high=Mathf.Max(Laws.FlameHeight(half*fire*megawatts,half*fire*bed),.5f*Laws.FlameHeight(megawatts,bed)*half);
            float wide=high/reel.flame, full=Laws.FlameHeight(megawatts,bed)/reel.flame, pace=Laws.Surges(Mathf.Sqrt(4*bed/Mathf.PI))/WreckSurges;
            // The wider a cloud is the nearer it is drawn. While this one grows it keeps the place of its full size, or it
            // would jump in front of the burst from one picture to the next.
            float thick=1.9f*Mathf.Min(1,4*grown)*dying*(.45f+.55f*fire);
            Column(root,wide,(age+7*v.Seed)*pace,flip,WreckSmoke,Landscape.Breeze,thick,.3f*fire*grown*dying,behind:-.3f*reel.spans[0]*(full-wide),
                megawatts:Mathf.Max(.2f,fire*grown)*megawatts,burning:age-2,most:Landmark);
            if (calm>0) Flame(middle/calm,FlameShines*Mathf.Sqrt(calm),dying*area/calm*Flicker(age+7*v.Seed));
        }

        // How hard a part of a fire burns at this moment: mostly low, and up now and then for a second or two.
        static float Surge(float clock)
        {
            float wave=.5f+.3f*Mathf.Sin(1.9f*clock)+.2f*Mathf.Sin(4.7f*clock+1.3f*Mathf.Sin(.6f*clock));
            return .25f+1.05f*wave*wave+.12f*Mathf.Sin(11.3f*clock);
        }

        // Rounds that burn out of the hatches one after another from the moment of the hit, and never all at once.
        void Roars(in Wake v,Vector3 mouth,Vector3 other,float age,float size)
        {
            for (int i=0;i<4;i++)
            {
                float n=Variation(v.Seed,i+51), bearing=2.4f*i+9*v.Seed, late=i==0 ? 0 : .35f*i*(.5f+n);
                var way=new Vector3(.35f*Mathf.Cos(bearing),1,.35f*Mathf.Sin(bearing)).normalized;
                var at=(i&1)==0 ? mouth : other;
                var shine=Flare(at,size*(1-.17f*i)*(.7f+.5f*n),age-late,n>.5f,Wind*(.5f*Mathf.Max(0,age-late)),way);
                if (shine.x>0) Flame(at+way*shine.y,shine.x,1+.15f*Mathf.Sin(43*age+i));
            }
        }

        // How often a second the flames in the film of a wreck surge, over a bed 1.9 metres wide.
        const float WreckSurges=1.09f;

        // The rounds under a turret burn out through the hatches before they go together and throw it.
        internal static float TossAt(float seed) => 1.2f+1.1f*seed;
        // A ring of 2.16 metres under a turret of eleven tonnes. A bigger one has more turret over it, so all fly alike.
        // How much of the powder goes at once sets the pressure, and no two go alike.
        const float TurretTonnes=11; // by eye, for the tanks that lose it
        static float TossSpeed(float seed) => Laws.ThrowSpeed(1.2e6f*(.55f+.9f*Variation(seed,60)),2.16f,1000*TurretTonnes);
        internal static float TossFlight(float seed) => 2*TossSpeed(seed)/9.8f;
        internal static float HatchJet(float fuse,int i) => .1f+.42f*fuse*i;
        internal static float PanelVent(float seed) => .1f+.4f*seed;
        internal static float NextJet(float seed,int i) => 1.3f+2*Variation(seed,i+5);

        // How long the big blast waits. A wreck found later went up out of sight.
        static float Fuse(FieldView.VehicleRig rig,float seed) => rig.Loose && !rig.DiscoveredWreck ? TossAt(seed) : 0;

        // How far the side of a hull that faces the lens stands in front of its middle.
        float Skin(in Wake v)
        {
            var half=v.Rig.Hull.extents;
            return half.x*Mathf.Abs(Vector3.Dot(v.Frame*Vector3.right,smokeForward))+
                half.z*Mathf.Abs(Vector3.Dot(v.Frame*Vector3.forward,smokeForward));
        }

        // Where the fire comes out of a hull. The model of its remains, which knows better, can arrive late.
        internal static Vector3 Opening(FieldView.VehicleRig rig) => (rig.Ring ? rig.Ring : rig.Breach).position;

        // Something thrown whose path is known, so the smoke behind it needs no memory of its own.
        internal interface IFlight { Vector3 At(float seconds); }

        // A turret from its ring to where its model rests, upside down on its own hull. The gas throws it up and turns it by
        // pushing off its middle. It spins freely, strikes the deck with whatever is lowest, tips over that edge, slams and
        // slides until it lies. All of it is worked out once, so it is right after a pause or a look away.
        internal readonly struct Toss : IFlight
        {
            const float Step=1/120f, Elastic=.15f, Friction=.3f, Longest=3.2f, Astray=1.6f;
            // Square metres: a turret 2.9 metres wide and .95 high, turning about its gun.
            const float Gyration=(2.9f*2.9f+.95f*.95f)/12;
            static readonly Vector3 middle=new(0,.45f,0);
            readonly FieldView.VehicleRig rig;
            readonly Vector3 from,lands,axis,along;
            readonly float speed,spin;
            // Height of the middle, way along the deck and angle, at every step from the first blow until it lies still.
            readonly List<Vector3> ground;
            internal readonly float Flight;
            // How fast it goes when it strikes the deck.
            internal float Falls => 9.8f*Flight-speed;

            internal Toss(FieldView.VehicleRig rig,float seed)
            {
                this.rig=rig;
                speed=TossSpeed(seed);
                var ring=rig.Ring.localRotation;
                from=rig.Ring.localPosition+ring*middle;
                var to=rig.Rest.position+rig.Rest.rotation*middle;
                (rig.Rest.rotation*Quaternion.Inverse(ring)).ToAngleAxis(out float over,out axis);
                over*=Mathf.Deg2Rad;
                along=Vector3.Cross(Vector3.up,axis).normalized;
                if (along==Vector3.zero) along=Vector3.right;
                // How high each corner stands over the middle, and how far along the deck, for the cosine and the sine of the angle.
                var corners=new (float still,Vector2 up,Vector2 way)[rig.Corners.Length];
                for (int i=0;i<corners.Length;i++)
                {
                    var arm=ring*(rig.Corners[i]-middle);
                    var fixedPart=axis*Vector3.Dot(axis,arm);
                    var swings=arm-fixedPart;
                    var turned=Vector3.Cross(axis,arm);
                    corners[i]=(fixedPart.y,new(swings.y,turned.y),new(Vector3.Dot(swings,along),Vector3.Dot(turned,along)));
                }
                float deck=to.y+Lowest(corners,over);
                spin=Flight=0;
                ground=new();
                List<Vector3> trial=new();
                float nearest=float.PositiveInfinity;
                for (int n=0;n<200 && nearest>1;n++)
                {
                    float lever=(.03f+.2f*Variation(seed,2*n+61))*(Variation(seed,2*n+62)<.5f ? 1 : -1);
                    float turns=speed*lever/Gyration, air=2*speed/9.8f;
                    for (int k=0;k<3;k++)
                    {
                        float fall=Mathf.Max(0,speed*speed/19.6f+from.y-deck+Lowest(corners,turns*air));
                        air=speed/9.8f+Mathf.Sqrt(fall/4.9f);
                    }
                    Fall(corners,turns*air,turns,9.8f*air-speed,Vector3.Dot(to-from,along)/air,trial);
                    var end=trial[^1];
                    // One is a throw that stays on the deck and ends on the side its model lies on.
                    float miss=Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(end.z*Mathf.Rad2Deg,over*Mathf.Rad2Deg))/8,
                        Mathf.Max(Mathf.Abs(end.y)/Astray,trial.Count*Step/Longest));
                    if (miss>=nearest) continue;
                    nearest=miss;
                    (spin,Flight,ground,trial)=(turns,air,trial,ground);
                }
                var last=ground[^1];
                lands=to-along*last.y;
                // What little is left goes into the last roll, so it ends exactly where the model lies.
                float rest=Mathf.DeltaAngle(last.z*Mathf.Rad2Deg,over*Mathf.Rad2Deg)*Mathf.Deg2Rad, sink=to.y-deck-last.x;
                for (int i=0;i<ground.Count;i++)
                {
                    float t=Mathf.SmoothStep(0,1,(i+1f)/ground.Count);
                    ground[i]+=new Vector3(deck+sink*t,0,rest*t);
                }
            }

            static float Lowest((float still,Vector2 up,Vector2 way)[] corners,float angle)
            {
                var turn=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                float low=float.PositiveInfinity;
                foreach (var c in corners) low=Mathf.Min(low,c.still+Vector2.Dot(c.up,turn));
                return low;
            }

            // A rigid body on a hard deck. Every corner that strikes takes its share of the blow, and rubs.
            static void Fall((float still,Vector2 up,Vector2 way)[] corners,float angle,float spin,float drop,float drift,List<Vector3> path)
            {
                path.Clear();
                float high=-Lowest(corners,angle), way=0, rise=-drop, calm=0;
                for (float t=0;t<Longest+Step && calm<.25f && Mathf.Abs(way)<2*Astray;t+=Step)
                {
                    rise-=9.8f*Step;
                    high+=rise*Step;
                    way+=drift*Step;
                    angle+=spin*Step;
                    float cos=Mathf.Cos(angle), sin=Mathf.Sin(angle), deep=0;
                    bool touches=false;
                    foreach (var c in corners)
                    {
                        float over=high+c.still+c.up.x*cos+c.up.y*sin;
                        if (over>.004f) continue;
                        deep=Mathf.Min(deep,over);
                        float lift=c.up.y*cos-c.up.x*sin, slide=c.way.y*cos-c.way.x*sin;
                        float into=rise+spin*lift;
                        if (into>=0) continue;
                        touches=true;
                        float blow=-(1+(into<-1.2f ? Elastic : 0))*into/(1+lift*lift/Gyration);
                        float rub=Mathf.Clamp(-(drift+spin*slide)/(1+slide*slide/Gyration),-Friction*blow,Friction*blow);
                        rise+=blow;
                        drift+=rub;
                        spin+=(blow*lift+rub*slide)/Gyration;
                    }
                    high-=.6f*deep;
                    if (touches)
                    {
                        // Bent plate and torn fittings take some of it each time.
                        spin*=1-1.5f*Step;
                        drift*=1-Step;
                    }
                    calm=touches && Mathf.Abs(spin)<.08f && Mathf.Abs(rise)<.15f ? calm+Step : 0;
                    path.Add(new(high,way,angle));
                }
            }

            internal Pose Local(float seconds)
            {
                float down=(seconds-Flight)/Step;
                if (down>=ground.Count) return rig.Rest;
                float t=Mathf.Max(0,seconds), angle=spin*t;
                var at=Vector3.Lerp(from,lands,t/Flight);
                at.y=from.y+t*(speed-4.9f*t);
                if (down>0)
                {
                    int i=(int)down;
                    var now=i==0 ? ground[0] : Vector3.Lerp(ground[i-1],ground[i],down-i);
                    at=lands+along*now.y;
                    at.y=now.x;
                    angle=now.z;
                }
                var turn=Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis)*rig.Ring.localRotation;
                return new(at-turn*middle,turn);
            }

            public Vector3 At(float seconds)
            {
                var place=Local(seconds);
                return rig.Wreck.TransformPoint(place.position+place.rotation*middle);
            }
        }

        // The gun of a pickup comes off its bed with its stand, turns over once, hops and lies still. All of it follows
        // from the hit, so it is right after a pause or a look away, and lies there already when the wreck is found late.
        internal readonly struct TornGun
        {
            readonly TumblingPiece way;
            readonly Quaternion from,to;
            readonly Vector3 over;
            internal float Lands => way.Flight.Hit;
            internal Vector3 Contact => way.Flight.Contact;

            internal TornGun(Battlefield map,LandingSurface surface,FieldView.VehicleRig rig)
            {
                const float reach=1.1f; // from its middle to the muzzle
                var wreck=rig.Wreck;
                var home=wreck.TransformPoint(rig.GunHome.position);
                float high=rig.GunRest.position.y, drop=Mathf.Max(0,home.y-high-GroundPoint(map,home.Ground()).y);
                way=default;
                over=Vector3.right;
                var thrown=rig.ReleaseVelocity;
                // Driven straight up, it falls off to the side.
                if (thrown.Ground().normalized==Vector2.zero) thrown=wreck.right+Vector3.up*Mathf.Max(1,thrown.y);
                // Where the hull lies so deep that the gun has nowhere to fall, the hit lifts it for long enough to get clear.
                const float least=.2f; // seconds
                thrown.y=Mathf.Max(thrown.y,4.9f*least-drop/least);
                // It comes down clear of its own truck and of any house, as near as it can to where the hit drives it.
                for (int n=0;n<6;n++)
                {
                    var speed=Quaternion.AngleAxis(60*((n+1)/2)*(n%2==0 ? 1 : -1),Vector3.up)*thrown;
                    var flat=speed.Ground();
                    float air=(speed.y+Mathf.Sqrt(speed.y*speed.y+2*9.8f*drop))/9.8f;
                    float clear=(Edge(rig.Hull,rig.GunHome.position,wreck.InverseTransformDirection(flat.World(0)).normalized)+reach)/air;
                    if (flat.magnitude<clear) speed=(flat.normalized*clear).World(speed.y);
                    way=new TumblingPiece(map,surface,home,speed,.4f,4,high);
                    over=Vector3.Cross(Vector3.up,speed).normalized;
                    var rests=way.At(float.PositiveInfinity).Ground();
                    if (way.Flight.Hit<4 && map.StructureAt(rests,reach)==null && map.StructureAt((home.Ground()+rests)/2,.3f)==null) break;
                }
                from=wreck.rotation*rig.GunHome.rotation;
                to=Quaternion.FromToRotation(Vector3.up,way.Flight.Normal)*
                    Quaternion.LookRotation(Vector3.ProjectOnPlane(wreck.forward,Vector3.up),Vector3.up)*rig.GunRest.rotation;
            }

            // How far it is from a point over the hull to the hull's side.
            static float Edge(Bounds hull,Vector3 at,Vector3 way)
            {
                float side=way.x==0 ? float.PositiveInfinity : ((way.x>0 ? hull.max.x : hull.min.x)-at.x)/way.x;
                float end=way.z==0 ? float.PositiveInfinity : ((way.z>0 ? hull.max.z : hull.min.z)-at.z)/way.z;
                return Mathf.Max(0,Mathf.Min(side,end));
            }

            internal Pose At(float seconds)
            {
                float t=Mathf.Clamp01(seconds/Lands);
                return new(way.At(seconds),Quaternion.AngleAxis(360*t,over)*Quaternion.Slerp(from,to,t));
            }
        }

        // Burning powder tears out of an opening. A jet that starts goes as far as the root of the time and keeps its shape as it
        // grows (see FORMULAS). Its film starts a tenth of a second later, when it is big enough to show its tongues, so a younger
        // one is the same picture as small as the gas is by then. Gives the radius of what shines there now and how high its middle is.
        const float Folds=.1f;
        Vector2 Flare(Vector3 vent,float size,float age,bool mirrored,Vector3 lean=default,Vector3 along=default)
        {
            if (age<=0) return default;
            float moment=age/Mathf.Sqrt(size), grown=Mathf.Sqrt(moment/(moment+Folds));
            size*=grown;
            Play(Film.Torch,vent,size,moment,mirrored,FuelSmoke,lean*grown,along:along);
            return size*reels[(int)Film.Torch].Shines(moment);
        }

        // The round that did it bursts on the armour. Then flame stands out of the hatch and squeezes out
        // round the ring, harder as each round inside catches.
        void Kindle(in Wake v,float scale,float fuse,Color fuel)
        {
            var rig=v.Rig;
            var ring=Opening(rig);
            var hatch=rig.Hatch ? rig.Hatch.position : ring;
            var (metres,seconds)=Laws.Fireball(FuelOf(Aboard.Rounds).kilograms);
            Fireball(rig.ContactTick==rig.WreckTick ? rig.ContactPoint : ring,metres,seconds,v.Age,1-v.Seed,fuel,0);
            float shines=0, high=0;
            for (int i=0;i<2;i++)
                Shine(Flare(hatch,(.34f+.2f*i)*scale,v.Age-HatchJet(fuse,i),v.Seed>.5f==(i==0),Wind*(.6f*v.Age)));
            for (int i=0;i<3;i++)
            {
                float n=Variation(v.Seed,i+9), bearing=2.1f*i+n+9*v.Seed;
                var way=new Vector3(Mathf.Cos(bearing),0,Mathf.Sin(bearing));
                Shine(Flare(ring+way*(.9f*scale),.2f*scale,v.Age-(.25f+.2f*i)*fuse,n>.5f,along:(way+Vector3.up*.8f).normalized));
            }
            // All five light the street as one flame of the same area.
            if (shines>0) Flame(hatch+Vector3.up*(high/shines),Mathf.Sqrt(shines),1+9f/85*Mathf.Sin(47*v.Age));

            void Shine(Vector2 jet)
            {
                shines+=jet.x*jet.x;
                high+=jet.x*jet.x*jet.y;
            }
        }

        // Tonnes of metal strike the ground: loose earth shoots out in a low ring, and shards with it.
        void Slam(Vector3 ground,float scale,float born,float seed)
        {
            Burst(Film.Skirt,ground,.75f*scale,born,Earth(ground));
            Shake(ground,scale);
            for (int k=0;k<14*scale;k++)
                Clod(ground,FragmentVelocity(Fan(seed,k,default),2.4f+2.8f*Noise()),born,ground.y,.05f+.08f*Noise(),
                    Color.Lerp(new(.012f,.007f,.004f),new(.11f,.068f,.032f),Noise()),.55f,Kind.Shard);
        }

        // The turret goes up on the last of its powder and trails smoke, comes down like the ten tonnes it is,
        // and burns out where it lies.
        void Airborne(in Wake v,float age,float fuse,float scale,float wind)
        {
            var toss=v.Rig.TurretWay??=new Toss(v.Rig,v.Seed);
            Ribbon(toss,age,toss.Flight,1.5f*scale,0,FuelSmoke);
            var at=toss.At(age);
            float down=age-toss.Flight;
            if (down<0)
            {
                float glow=scale*(.55f+.12f*Mathf.Sin(40*age));
                Incandescent(at,smokeRight*glow,smokeUp*glow,.9f,.8f);
                Flare(at,.34f*scale,age,v.Seed>.5f,along:(toss.At(age-.05f)-at).normalized);
                Flame(at,glow,1);
                return;
            }
            var ground=GroundPoint(map,at.Ground());
            if (v.PreviousAge<fuse+toss.Flight && down<.25f)
            {
                Slam(ground,scale,v.Rig.WreckTick+(fuse+toss.Flight)/Skirmish.Step,v.Seed);
            }
            if (down<.45f) VentSparks(ground,down,v.Seed,.8f*scale);
            float fire=Laws.WreckHeat(age,.3f), thickness=Mathf.Clamp01(2*down)*(1-Mathf.Clamp01(down/12))*(.35f+.65f*fire);
            BlazeLight(at,.35f*scale,fire*thickness);
            Blaze(at,.35f*scale,1.5f*age+4*v.Seed,v.Seed<=.5f,FuelSmoke,Landscape.Breeze,wind,thickness,fire);
        }

        // The ammunition inside burns off through the torn deck: a jet of flame that roars, falters
        // and dies, then weaker ones as the next rounds catch.
        static float Roar(float age,float size) =>
            Mathf.Clamp01(9*age)*(1-Mathf.SmoothStep(0,1,(age/Mathf.Sqrt(size)-.8f)/1.2f));

        // How far from the opening the fire of an aircraft burns the paint off its skin.
        internal static float Scorches(FieldView.VehicleRig rig) => Laws.Kindles(FuelOf(Holds(rig.Spec,default,false,false)).megawatts);

        // Until when a loss still moves its hull: the last jet has died down and a thrown turret lies still.
        internal static float Upheaval(FieldView.VehicleRig rig) => rig.Burns && !rig.DiscoveredWreck && rig.Spec.Gun!=null ? 11 : .68f;

        // How the powder that burns out of a hull presses it down in this frame: pitch, roll and heave as the springs keep them.
        // The turret takes the last of it and kicks the hull as hard as itself, and strikes it again when it comes down.
        internal static Vector3 Thrust(FieldView.VehicleRig rig,bool loaded,float seed,float age,float dt)
        {
            // Behind blow-out panels only the ready rounds burn.
            var gun=rig.Spec.Gun;
            float charge=gun==null ? 0 : Laws.Round(rig.Spec.MainCaliber).Charge*(rig.Vent ? gun.ReadyRounds : gun.Capacity);
            if (!rig.Burns || charge==0) return default;
            float tonnes=rig.Spec.Ride.Tonnes, fuse=Fuse(rig,seed), share=0, kick=0;
            if (fuse>0)
            {
                if (age-dt<fuse) share=(Mathf.Min(age,fuse)-Mathf.Max(0,age-dt))/fuse;
                if (age>=fuse && age-dt<fuse) kick=TurretTonnes*TossSpeed(seed)/(tonnes-TurretTonnes);
            }
            else
            {
                var (metres,_)=Laws.Fireball(FuelOf(Holds(rig.Spec,default,loaded,rig.Loose)).kilograms);
                var jet=FirstJet(rig.Vent,seed,metres);
                float since=age-jet.delay, burnt=0, whole=0;
                for (int i=0;i<3;i++)
                {
                    float size=JetSize(jet.width,seed,i);
                    // A jet roars for 1.4 times the root of its size, all in all.
                    whole+=1.4f*Mathf.Sqrt(size);
                    burnt+=since>0 ? Roar(since,size)*dt : 0;
                    since-=NextJet(seed,i);
                }
                share=burnt/whole;
            }
            var turn=Pressed(Laws.Press(charge*share,tonnes)+kick,rig.Vent ? rig.Vent.position : Opening(rig));
            if (fuse>0 && rig.Thrown)
            {
                var toss=rig.TurretWay??=new Toss(rig,seed);
                float lands=fuse+toss.Flight;
                if (age>=lands && age-dt<lands) turn+=Pressed(TurretTonnes*toss.Falls/(tonnes-TurretTonnes),toss.At(toss.Flight));
            }
            return turn;

            Vector3 Pressed(float down,Vector3 at)
            {
                if (down==0) return default;
                var body=rig.Spec.Ride.Body;
                return Laws.RecoilVelocity(Vector3.down*down,rig.Body.InverseTransformPoint(at),body.Height,body.PitchRadius,
                    body.RollRadius,0,0,out _);
            }
        }

        void CookOff(Vector3 deck,in Wake v,float age,float scale)
        {
            // They leave through the same opening, so they all stand the same way. Only the wind bends them.
            float bearing=9*v.Seed;
            var way=new Vector3(Mathf.Cos(bearing),0,Mathf.Sin(bearing));
            for (int i=0;i<3 && age>=0;i++)
            {
                float n=Variation(v.Seed,i+5);
                float size=JetSize(scale,v.Seed,i);
                var shine=Flare(deck,size,age,n>.5f,way*(2.5f*size)+Wind*(.6f*age));
                if (shine.x>0) Flame(deck+Vector3.up*shine.y,shine.x,1+3f/17*Mathf.Sin(47*age+i));
                age-=NextJet(v.Seed,i);
            }
        }

        // Burning pieces arc out of the fireball, each drawing a ribbon of smoke behind it.
        // Rubber and grease on some burn on for a while where they lie.
        void Brands(TumblingPiece[] pieces,in Wake v,float age,float scale,float wind,bool close)
        {
            // They are small, so what they leave is thin enough to see through.
            var smoke=FuelSmoke;
            smoke.a*=.6f;
            for (int i=0;i<Mathf.Min(BrandCount,pieces.Length);i++)
            {
                ref var piece=ref pieces[i];
                Ribbon(piece,age,piece.Flight.Stop,Mathf.Sqrt(scale),i,smoke);
                if (age>=piece.Flight.Stop && close && i%2==0)
                {
                    const float power=.03f, bed=.1f;
                    float left=1-(age-piece.Flight.Stop)/(20+40*Variation(v.Seed,i+41));
                    if (left<=0) continue;
                    float tall=Laws.FlameHeight(power*Mathf.Min(1,3*left),bed);
                    Blaze(piece.At(age),tall/reels[(int)Film.Wreck].flame,age+3.1f*i,i%4==0,FuelSmoke,Landscape.Breeze,wind,
                        .5f*Mathf.Min(1,4*left),Mathf.Min(1,6*left),megawatts:power);
                }
                // The blow of the landing puts out nothing. What still burns on it goes out over the next seconds.
                float ember=1-Mathf.Max(0,age-piece.Flight.Hit)/(1.5f+3*Variation(v.Seed,i+47));
                if (ember<=0) continue;
                float glow=scale*(.2f+.08f*Mathf.Sin(40*age+i))*Mathf.Sqrt(ember);
                Incandescent(piece.At(age),smokeRight*glow,smokeUp*glow,.85f*Mathf.Lerp(.6f,1,ember),.95f*Mathf.Min(1,2*ember));
            }
        }

        // The smoke behind something that burns in the air, until it has drifted apart.
        void Ribbon<T>(in T flight,float age,float land,float size,int coil,Color smoke,float? release=null) where T : struct, IFlight
        {
            const float spacing=.1f;
            float end=Mathf.Min(age,land), old=age, way=0;
            Vector3 tail=flight.At(0), from=Drifted(tail,old,release), before=default;
            for (float t=0;t<end;)
            {
                t=Mathf.Min(end,t+spacing);
                var head=flight.At(t);
                float young=age-t;
                float run=Vector3.Distance(tail,head);
                var to=Drifted(head,young,release+t);
                Rope(from,to,old,young,way,run,size,coil,smoke,release.HasValue,before);
                way+=run;
                before=to-from;
                (tail,from,old)=(head,to,young);
            }
        }

        void VentSparks(Vector3 source,float age,float seed,float scale)
        {
            float t=age/.45f;
            float expansion=t*(2-t);
            for (int i=0;i<Particles;i++)
            {
                float n=Variation(seed,i);
                float a=seed*13+i*2.4f+n*.73f;
                var jet=new Vector3(Mathf.Cos(a),.19f+.32f*(i%5),Mathf.Sin(a));
                var tip=source+jet*(scale*(.14f+expansion*(.86f+n*2.14f)))-Vector3.up*(4.9f*age*age);
                var trail=jet*(scale*.28f*(1-t))-Vector3.up*(age*.28f);
                Streak(tip-trail,tip,smokeForward,.007f*scale,
                    new Color(2.8f,.3f,.02f,0),new Color(4,1.7f-t,.38f*(1-t),1-t*t));
            }
        }

        const int BrandCount=6;

        // The light a fire throws around it, more the harder it burns, and up close the glow on the torn plate and its sparks.
        void Burn(Vector3 source,in Wake v,float scale,float wind,float fire,int detail,bool close)
        {
            float age=v.Age, phase=age*11+v.Seed*31;
            float pulse=.86f+.1f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.33f);
            var opening=v.Rig.Ring ? v.Rig.Ring : v.Rig.Breach;
            var across=opening.right;
            var along=opening.forward;
            var root=source+opening.up*(scale*.05f);
            if (!close) return;
            // Warm spill follows the sloping rim and the moving cab.
            FlashPuff(root,across*(scale*1.14f),along*(scale*.96f),new Color(2.8f,.52f,.035f,.45f*fire*pulse));
            Cinders(root,along,across,Wind*wind,age,v.Seed,fire,scale,detail);
        }
    }
}
