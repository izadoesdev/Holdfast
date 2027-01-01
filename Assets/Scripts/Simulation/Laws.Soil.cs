using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        internal readonly struct Soil
        {
            internal readonly float Exponent, Kc, Kphi, Cohesion, Friction, Silt;
            readonly float small, large, shear, threshold;
            // Total towed resistance as a percentage of weight, including slip and soil displacement.
            internal readonly byte Tracks, Wheels;

            // Bekker moduli in kN and metres, cohesion in kPa, angle in degrees.
            // Contact area divided by width gives an equivalent loaded length.
            // Silt is a percentage of the ground, or g/m² of what lies on a pavement.
            internal Soil(float n,float kc,float kphi,float cohesion,float angle,float xs,float xzl,
                float silt,byte tracks,byte wheels,float roughness=0,float disturbed=0)
            {
                Exponent=n; Kc=kc; Kphi=kphi; Cohesion=cohesion; Silt=silt; Tracks=tracks; Wheels=wheels;
                // WRAP tables 8-3, 8-5. Convert horizontal speed 30 cm above soil to friction velocity.
                shear=roughness>0 ? .4f/BattleMath.Log(.30f/roughness) : 0;
                threshold=disturbed;
                Friction=BattleMath.Tan(angle*Mathf.Deg2Rad);
                small=xs*.0001f/(.214f*.826f);
                large=xzl*.0001f/(.388f*1.176f);
            }

            // White saltation and the low-clay limit of Marticorena & Bergametti (27,47).
            // Horizontal kg/(m s) times 10^-6 per cm yields fine dust in kg/(m² s).
            internal float DustFlux(float speed)
            {
                float u=speed*shear;
                if (u<=threshold) return 0;
                float sum=u+threshold;
                return 2.61f*SeaLevelAirDensity/Shell.Gravity*(u-threshold)*sum*sum*1e-4f;
            }

            // EPA AP-42 13.2.2 eq. 1a, or 13.2.1 eq. 1 on a pavement: grams of dust up to 30 µm that a vehicle
            // tears loose on every metre. It rises in step with speed (WRAP table 6-6), through the middle of the
            // 8-69 km/h they were measured at.
            internal float DustTorn(float tonnes,float speed)
            {
                float tons=1.102f*tonnes;
                return speed/10.7f*(Exponent==0 ? .00323f*BattleMath.Pow(Silt,.91f)*BattleMath.Pow(tons,1.02f) :
                    1.381f*BattleMath.Pow(Silt/12,.7f)*BattleMath.Pow(tons/3,.45f));
            }

            internal float TyreLength(float diameter) =>
                diameter*Mathf.Lerp(small,large,(diameter-.826f)/(1.176f-.826f));
        }

        // Shibly table 1 and Michelin XS / XZL 2 footprint areas in cm². Silt from AP-42 tables 13.2.1-2 (a quiet
        // street), 13.2.1-3 (a works road, 48 samples, for streets that armies drive dirt onto) and 13.2.2-1 (haul road,
        // sand and gravel) and WRAP table 6-2 (a dirt road).
        internal static readonly Soil Pavement=new(0,0,0,0,0,277,913,.6f,0,0);
        internal static readonly Soil Street=new(0,0,0,0,0,277,913,9.7f,0,0);
        internal static readonly Soil PackedEarth=new(.79f,102,5301,1.30f,31.1f,377,1155,8.4f,6,7,.00133f,.51f);
        internal static readonly Soil Sand=new(1.10f,.99f,1528.4f,1.04f,28,542,1584,4.8f,12,17,.00007f,.32f);
        internal static readonly Soil Field=new(.73f,41.6f,2471,.691f,33.3f,377,1155,11,6,7);
        // Wong, table 2.3. Rubicon sandy loam stands in for freshly turned soil.
        internal static readonly Soil Ploughed=new(.66f,6.9f,752,3.7f,29.8f,542,1584,11,14,15,.00031f,.55f);

        // A gram of raised dust covers this many square metres, by eye and the same for all. The trail hangs about twice as
        // high as a hull, and is a cloud when it takes half the light from what stands behind it: 1-exp(-cover/height).
        // The picture and the lookouts share both.
        internal const float DustCovers=18, PlumeHeight=5;
        internal static bool RaisesPlume(in Soil soil,float tonnes,float speed) =>
            DustCovers*soil.DustTorn(tonnes,speed)>=PlumeHeight*.6931f;

        // A house that comes down leaves a third of its length × width × height as debris, air included (FEMA 329). Tipped
        // rubble stands at 35 to 45 degrees in the handbooks. The middle of that is a slope of .84.
        const float RubbleShare=.33f;
        internal const float RubbleSlope=.8391f;
        // As high as a man steps without climbing, or a wheel rolls over. Below this the toe of a heap closes nothing.
        internal const float RubbleStep=.3f;

        // What one hit takes from a house, by its breach and the floor it has on all storeys. A game choice, no engineering:
        // four direct hits of a howitzer (.2) bring down 60 m², and the hits grow with the outside of the house, so with the
        // floor to the power of 2/3. Light rounds count in proportion, heavy ones with the
        // fourth power: a mortar bomb does two fifths as much, and the fires it starts do the rest.
        internal static float HouseLoss(float breach,float floor)
        {
            float x=breach/.2f;
            return (.4f*x+.6f*x*x*x*x)/(3.5f*BattleMath.Pow(floor/60,2f/3));
        }

        internal static float RubbleVolume(Vector2 half,float height) => RubbleShare*4*half.x*half.y*height;

        // The heap a fallen house leaves, in the measures of the house. It lies as steep as tipped rubble, runs out equally far
        // on every side, so the corners of its foot are round, and goes no higher than its top.
        internal readonly struct Heap
        {
            internal readonly Vector2 Half;
            internal readonly float Spill,Top; // How far it runs out beyond the walls, and its height.
            Heap(Vector2 half,float spill,float top) => (Half,Spill,Top)=(half,spill,Mathf.Min(top,RubbleSlope*(spill+Mathf.Min(half.x,half.y))));

            internal float At(Vector2 at)
            {
                var past=new Vector2(Mathf.Abs(at.x),Mathf.Abs(at.y))-Half;
                return Mathf.Min(Top,RubbleSlope*Mathf.Max(0,Spill-(past.x>0 && past.y>0 ? past.magnitude : Mathf.Max(past.x,past.y))));
            }

            // Heaped up evenly to a ridge. The part over the lot holds slope × (short² × (3 long - short) / 12 + lot × spill), the part
            // outside slope × (half the way round × spill² + π/3 × spill³). Solved here for the spill.
            internal static Heap Ridge(Vector2 half,float height)
            {
                float wide=2*Mathf.Min(half.x,half.y), deep=2*Mathf.Max(half.x,half.y), round=Mathf.PI/3, spill=0;
                float rest=RubbleVolume(half,height)/RubbleSlope-wide*wide*(3*deep-wide)/12;
                for (int i=0;i<8;i++)
                    spill-=(((round*spill+wide+deep)*spill+wide*deep)*spill-rest)/((3*round*spill+2*(wide+deep))*spill+wide*deep);
                return new Heap(half,Mathf.Max(0,spill),float.PositiveInfinity);
            }

            // Where it came down: as deep all over the lot as the debris of what stood there. Only its edge slumps, as far outside the
            // walls as inside them. A house too narrow for that ends in a ridge.
            internal static Heap Level(Vector2 half,float height)
            {
                float deep=RubbleShare*height, spill=.5f*deep/RubbleSlope;
                return spill<Mathf.Min(half.x,half.y) ? new Heap(half,spill,deep) : Ridge(half,height);
            }
        }

        // How long the roof takes to the ground, and how much of the height of the heap is there by then. Crushing a storey takes
        // 1/8.4 of what its fall releases (Bažant and Zhou 2002). What has come down grows with the square of the time, and a heap grows in height more
        // slowly than in volume.
        internal const float Sinking=Shell.Gravity*(1-1/8.4f);
        internal static float FallTime(float height) => Mathf.Sqrt(2*height/Sinking);
        internal static float Heaped(float seconds,float fall) => Mathf.Clamp01(seconds/fall);

        internal static Soil SoilAt(Battlefield map,Vector2 at)
        {
            if (map.Bridge(at)) return Pavement;
            if (map.Paved(at)) return Street;
            if (map.Layout.Land.Desert)
                return map.Soft(at) && !map.OnRoad(at) ? Sand : PackedEarth;
            if (map.OnRoad(at)) return Street;
            return map.Soft(at) ? Ploughed : Field;
        }

        // Directional rise per metre. The survey stores centimetres at corners, so the average
        // of each pair of edges is exact in half centimetres. Flat hard ground is all zeroes.
        internal readonly struct Ground
        {
            readonly short x,z;
            readonly byte tracks,wheels;
            readonly bool snow;
            internal Ground(float dx,float dz,in Soil soil,bool snow=false)
            {
                this.snow=snow;
                x=(short)Mathf.RoundToInt(dx*200);
                z=(short)Mathf.RoundToInt(dz*200);
                tracks=soil.Tracks;
                wheels=soil.Wheels;
            }
            internal bool Level => x==0 && z==0;
            internal float Grade(Vector2 direction) => (x*direction.x+z*direction.y)/200;
            // Pandolf et al. (1976), doi:10.1080/00140137608931583. At fixed
            // walking power, speed is inverse to the cost per kilometre.
            internal const float PrintCm=10;
            internal float Walk(Vector2 direction,bool road,bool walking=true)
            {
                float pace=FootGrade(Grade(direction),road);
                return snow && !road && walking ? pace*(1.18f/(1.18f+.089f*PrintCm)) : pace;
            }
            internal float Drag(bool tracked) => (tracked ? tracks : wheels)*.01f;
        }

        // Irmischer & Clarke (2018), equations 2 and 4. Tabulate the Gaussian at survey
        // resolution for the eight-way search. Beyond this range BattleMath.Exp returns zero.
        static readonly float[] hill=HillCurve();
        static float[] HillCurve()
        {
            var values=new float[Mathf.CeilToInt(Mathf.Sqrt(104*7200))];
            for (int i=0;i<values.Length;i++) values[i]=BattleMath.Exp(-i*i/7200f);
            return values;
        }

        internal static float FootGrade(float grade,bool road)
        {
            int peak=road ? 10 : 4, i=Mathf.Abs(Mathf.RoundToInt(grade*200)+peak);
            float scale=road ? 1 : .67f;
            return (.11f+scale*(i<hill.Length ? hill[i] : 0))/(.11f+scale*hill[peak]);
        }

        // One traveller for a search or a braking look-ahead. Default is a walker.
        internal readonly struct GroundPace
        {
            readonly VehicleSpec hull;
            readonly float power;
            // A clearance query without a chassis asks for distance alone.
            internal readonly bool DistanceOnly;
            internal GroundPace(VehicleSpec hull,float load=0,bool wheels=false)
            {
                this.hull=hull;
                DistanceOnly=wheels && hull==null;
                // Convert to the same length scale as this chassis (including slow machinery).
                float rated=hull?.Book.SpeedKmh ?? 0;
                float scale=rated>0 ? hull.Speed/(rated/3.6f) : DriveScale;
                power=hull==null ? 0 : scale*SpecificPower(hull.Book.Kilowatts,hull.Mass(load),hull.Tracked)/Shell.Gravity;
            }

            internal bool HasChassis => hull!=null;
            internal bool Same(in GroundPace other) => hull==other.hull && power==other.power && DistanceOnly==other.DistanceOnly;
            internal bool Tracked => hull?.Tracked==true;
            internal int OffRoad => hull?.OffRoadPrice ?? 100;

            // Rated speed is a ceiling. At equilibrium the power at the wheels pays
            // for both rolling resistance and grade, r cos(theta) + sin(theta).
            internal float Limit(in Ground ground,Vector2 direction,bool road,float cruise=0)
            {
                // During a road exit GroundSpeed already includes the coast down to dirt speed.
                float ceiling=cruise>0 ? cruise : road ? hull.Speed : hull.OffRoadSpeed;
                float grade=ground.Grade(direction);
                if (road && grade==0 || power<=0) return ceiling;
                float drag=(road ? Rolling(hull.Tracked) : ground.Drag(hull.Tracked))+grade;
                return drag<=0 ? ceiling : Mathf.Min(ceiling,power*Mathf.Sqrt(1+grade*grade)/drag);
            }

            internal int Price(in Ground ground,Vector2 direction,bool road) =>
                DistanceOnly ? 100 : hull==null ? Mathf.RoundToInt(100/ground.Walk(direction,road)) :
                Mathf.RoundToInt(100*hull.Speed/Limit(ground,direction,road));
        }

        // The colour of dust off ground of this colour. Kubelka and Munk: light goes in and out of a powder until it is
        // absorbed, so what comes back follows from absorption over scattering, (1 - R)² ÷ 2R, and that falls in step
        // with the grain. Dust that hangs behind a tank matches grains half as wide as those on the ground.
        internal static Color Finer(Color ground)
        {
            return new Color(Finer(ground.r),Finer(ground.g),Finer(ground.b));
            static float Finer(float r) => Back(.5f*Held(r));
        }

        // The colour of two powders stirred together, so much of it the second. Absorption over scattering adds up, not colour.
        internal static Color Stirred(Color a,Color b,float share)
        {
            return new Color(Stir(a.r,b.r),Stir(a.g,b.g),Stir(a.b,b.b));
            float Stir(float x,float y) => Back(Mathf.Lerp(Held(x),Held(y),share));
        }

        static float Held(float r) => (1-r)*(1-r)/(2*r);
        static float Back(float held) => 1+held-Mathf.Sqrt(held*(held+2));

        // Maximum shear divided by normal load. Dry pavement uses tyre adhesion.
        internal static float Grip(in Soil soil,float pressure) =>
            soil.Exponent==0 ? .8f : soil.Friction+soil.Cohesion/pressure;

        // Depth under load in metres, pressure in kPa, two new ruts' compaction
        // resistance in kN. Following axles travel in the same two ruts.
        internal static (float Depth,float Pressure,float Resistance) Contact(
            in Soil soil,float tonnes,float width,float length,int patches)
        {
            float pressure=tonnes*Shell.Gravity/(patches*width*length);
            if (soil.Exponent==0) return (0,pressure,0);
            float modulus=soil.Kc/Mathf.Min(width,length)+soil.Kphi;
            float depth=BattleMath.Exp(BattleMath.Log(pressure/modulus)/soil.Exponent);
            return (depth,pressure,2*width*pressure*depth/(soil.Exponent+1));
        }

        // How deep a step sinks. Schulze et al. (2013): soldiers of 81.7 kg with 21.13 kg of helmet, vest, pack and rifle, and
        // 198 cm² of sole on the ground when the whole weight is on one foot. A foot is 10 cm wide.
        internal static float BootDepth(in Soil soil) => Contact(soil,.10283f,.10f,.198f,1).Depth;
    }

    public sealed partial class Skirmish
    {
        // Once a second: whose trail does an army see standing over whatever hides the hull? Only the log and the picture
        // read this, and it names no vehicle: a direction, and the dust itself.
        internal void SightDust()
        {
            foreach (var f in drawn)
            {
                var desk=Desk(f.Side);
                if (desk.Net==null) continue;
                desk.Plumes.Clear();
                if (Map.SightShare(Ticks)<1) continue;
                float sight=Map.SightLimit(Ticks,float.MaxValue);
                foreach (var other in drawn)
                {
                    if (!Hostile(f.Side,other.Side)) continue;
                    foreach (var hull in Teams(other.Side))
                    {
                        if (hull.Stats.Human || hull.Stats.Helicopter || hull.Wiped) continue;
                        var driver=hull.Leader;
                        var at=driver.Position;
                        float speed=driver.Velocity.magnitude;
                        if (speed<.5f || !Map.Size.Inside(at) || Map.Bridge(at) || Map.Snow(at) ||
                            !Laws.RaisesPlume(Laws.SoilAt(Map,at),hull.Vehicle.Mass(0),speed) ||
                            desk.Contacts.TryGetValue(driver.Key,out var seen) && !seen.ByEar && Ticks-seen.At<CommandPost.FightQuiet) continue;
                        foreach (var squad in Teams(f.Side))
                        {
                            var p=squad.Leader;
                            if (squad.Wiped || squad.Stats.Helicopter || squad.Riding!=null || !p.Mobile ||
                                DistanceSquared(p.Position,at)>sight*sight ||
                                !Map.ClearSight(p.Position,Laws.StandingEye,at,Laws.PlumeHeight)) continue;
                            desk.SeeDust(hull,p,at,Ticks);
                            break;
                        }
                    }
                }
            }
        }
    }
}
