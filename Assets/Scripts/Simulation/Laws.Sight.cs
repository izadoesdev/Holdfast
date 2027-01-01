using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        internal const float StandingEye=1.59f;
        // Estimate the kneeling eye by keeping the standing eye-to-chest distance.
        internal static readonly float KneelingEye=StandingEye-Skirmish.TorsoHeight(true,Stance.Stand)+Skirmish.TorsoHeight(true,Stance.Crouch);
        internal static readonly float EyeToCrown=Skirmish.TorsoHeight(true,Stance.Stand)+ShotPath.ChestToCrown-StandingEye;
        internal const float ProneEye=(ShotPath.ProneChin+ShotPath.ProneHeight)/2;

        // Johnson/ACQUIRE, Ikeda acuity and Koschmieder contrast. See docs/FORMULAS.md.
        const float Width=.44f, Contrast=24, Visibility=10000, Day=1000;
        // A luminous source seen directly, expressed as the equivalent light on open ground.
        internal const float FlashLux=FlameLuminance*Mathf.PI/GivenBack;
        static readonly float Standing=Skirmish.TorsoHeight(true,Stance.Stand);
        static readonly float Kneeling=Skirmish.TorsoHeight(true,Stance.Crouch)-.10f;
        static readonly float ProneChest=Skirmish.TorsoHeight(true,Stance.Prone);
        static readonly float Detail=Mathf.Sqrt(Width*Standing)/3;
        static readonly float Haze=Extinction(Visibility);

        // The share of contrast each metre of air takes (Koschmieder).
        internal static float Extinction(float visibility) => -BattleMath.Log(.05f)/visibility;

        // How many layers of flakes settle on level ground in a second of real weather. A flake takes twice its own outline out
        // of the light, so the air holds half the extinction as flake area, and that comes down at a metre a second. Flakes land
        // anywhere: so many layers cover 1-exp(-layers) of what lies under them.
        internal static float Snowfall(float visibility) => .5f*Extinction(visibility)*1;

        static float Acuity(float contrast,float luminance=Day)
        {
            float log=BattleMath.Log(contrast);
            float a=1+.85f*BattleMath.Exp(-log/5)/Mathf.Sqrt(Mathf.Sqrt(luminance));
            return 1.7f*BattleMath.Exp(-log/3)*a*a*a*a; // arcminutes per bar
        }

        static float Range(float power,float contrast=Contrast)
        {
            float scale=power*Detail*60*Mathf.Rad2Deg/2, metres=0;
            for (int i=0;i<10;i++)
                metres=scale/Acuity(contrast*BattleMath.Exp(-Haze*metres));
            return metres/Person.FootScale;
        }

        // Ikeda's relative resolving power between the measured full-moon and daylight limits.
        const float MoonMan=85/Person.FootScale;
        static readonly float DayBar=Acuity(Contrast), MoonPower=ResolvingPower(Moon);
        static float ResolvingPower(float lux) => DayBar/Acuity(Contrast,lux*GivenBack/Mathf.PI);

        internal static float SightShare(float lux)
        {
            if (lux*GivenBack>=Day*Mathf.PI) return 1;
            float power=ResolvingPower(lux), moon=MoonMan/Eye.Clear;
            return power<MoonPower ? moon*power/MoonPower :
                Mathf.Lerp(moon,1,(power-MoonPower)/(1-MoonPower));
        }

        // A sweep shares its dwell time across fields. Square-root integration is
        // a search approximation, not the magnification of the glass itself.
        internal sealed class Optic
        {
            internal readonly float Clear;
            internal readonly bool Thermal;
            readonly float night;
            const float TubeAcuity=20/37.5f; // Adjusted goggle acuity, midpoint of 20/35–20/40.

            // From how far it makes out a man who fires lying behind cover, and one who lies still on open ground.
            internal float Firing => Clear*(Share(ProneChest,1)*HalfContrast);
            internal float Still => Clear*Lying;

            // A helmet tube is an alternative to looking through daylight glass. Its power
            // cannot be multiplied by that of binoculars. The field always has moonlight.
            internal float Reach(float share,NightAid aid=NightAid.None) => share>=1 ? Clear :
                Mathf.Max(Clear*share,aid==NightAid.None || Thermal ? night : Eye.Clear*(aid==NightAid.Tube ? TubeAcuity : 1));

            internal float RangeTo(Person target,Vector2 delta,float squared,float silhouette,float share,NightAid aid=NightAid.None) =>
                Reach(share,aid)*(target.Team.Stats.Human ? silhouette : VehicleSize(target,delta,squared));

            internal Optic(float power,int fields=1,bool thermal=false)
            {
                Thermal=thermal;
                Clear=Range(power/Mathf.Sqrt(fields));
                night=thermal ? Clear : 0;
            }

            // Convert the full-vehicle identification distance back to the common reference silhouette.
            internal Optic(Optic day,float vehicleMetres,bool thermal=false)
            {
                Clear=day.Clear;
                Thermal=thermal;
                night=Mathf.Min(Clear,vehicleMetres/Person.FootScale/VehicleScale);
            }
        }

        internal static readonly Optic Eye=new(1);
        static readonly float Backlit=Range(1,92)/Eye.Clear;
        internal static readonly float HalfContrast=Range(1,Contrast/2)/Eye.Clear;
        static readonly float PartialContrast=Range(1,Contrast*2/3)/Eye.Clear;
        static readonly float QuarterContrast=Range(1,Contrast/4)/Eye.Clear;
        static readonly float Lying=Share(ProneChest,0);
        internal static readonly float OnKnee=Share(Kneeling,0);

        internal static float SurveySight(Group g,bool posted,Battlefield map,int tick,int slot=-1)
        {
            var kit=InfantryKit.For(g.Equipment);
            var glass=g.Vehicle?.Optics ?? kit.Instrument(g.Role,posted);
            return map.SightLimit(tick,glass.Reach(map.SightShare(tick),slot<0 ? g.NightSight : kit.Night(g.Stats,slot)));
        }

        // A reported vehicle names its type, requiring eight cycles on its
        // smaller dimension. The whole outline can attract attention sooner.
        static readonly float VehicleDetail=8*Detail;
        internal static readonly float VehicleScale=Skirmish.TorsoHeight(false,default)/VehicleDetail;
        // Nothing else hangs in the sky. A gunship has to be told from no tank or truck, so it is enough to make out what
        // kind of thing it is: four cycles instead of eight, which is twice as far.
        internal const float SkyShare=2;
        static float VehicleSize(Person p,Vector2 delta,float squared)
        {
            if (p.Airborne) return VehicleScale*SkyShare;
            var half=p.Driver?.Half ?? Routes.WreckSize(p.Team);
            if (half.y*2>=Skirmish.TorsoHeight(false,default) || squared==0) return VehicleScale;
            return Mathf.Min(VehicleScale,ProjectedWidth(p,delta,Mathf.Sqrt(squared))/VehicleDetail);
        }

        static float ProjectedWidth(Person p,Vector2 delta,float distance)
        {
            var half=p.Driver?.Half ?? Routes.WreckSize(p.Team);
            float front=Mathf.Abs(Vector2.Dot(p.Facing,delta)), side=Mathf.Abs(p.Facing.x*delta.y-p.Facing.y*delta.x);
            return 2*(half.x*side+half.y*front)/distance;
        }

        // Simple visual reaction time in seconds (Woods et al. 2015, experiment 1).
        internal const float SimpleReaction=.213f;
        internal static readonly int ReactionTicks=Mathf.CeilToInt(SimpleReaction*Production.TicksPerSecond);

        // Conditional on an unobstructed, resolvable target, invert the exponential
        // search CDF once per uninterrupted look.
        internal static int SearchTicks(Person eye,Person target,Vector2 delta,int tick)
        {
            // Spotting a cue still precedes acting on it.
            const float respond=SimpleReaction*Production.TicksPerSecond;
            return Mathf.CeilToInt(delta==default ? respond : respond-SearchMean(eye,target,delta,tick)*BattleMath.Log(eye.SearchQuantile()));
        }

        // The gun's sight sweeps a sector this wide. Whoever stands elsewhere has to wait for the rest of the circle, sector by
        // sector. The wait is exponential, so the chance in one look doesn't depend on how long he has been in view.
        internal const float WatchedSector=50;
        internal static float SweepChance(Person eye,Person target,Vector2 delta,int tick,int look,bool watched=false) =>
            1-BattleMath.Exp(-look*(watched ? 1 : WatchedSector/360)/SearchMean(eye,target,delta,tick));

        // Mean ticks to find him in the sector the eye is on.
        static float SearchMean(Person eye,Person target,Vector2 delta,int tick)
        {
            float squared=delta.sqrMagnitude;
            float distance=Mathf.Sqrt(squared);
            float reach=new Look(eye,tick).Recognise(target,delta,squared,Silhouette(target,tick),false,search:true);
            reach*=LeafShare(eye,eye.Aperture,target,tick);
            float speed=Mathf.Abs(delta.x*target.Velocity.y-delta.y*target.Velocity.x)*Mathf.Rad2Deg/(squared*Person.FootScale);
            const float still=4.5f; // Beintema et al. (2011), fig. 8
            float conspicuity=still+37.5f*(1-BattleMath.Exp(-speed/.83f));
            return SearchSeconds(reach/distance)*Production.TicksPerSecond*still/conspicuity;
        }

        // What the leaves leave of his reach from there to that man, both out of doors.
        internal static float LeafShare(Person eye,Vector2 at,Person target,int tick) => eye.Inside || target.Inside ? 1 :
            eye.Team.Field.LeafShare(at,eye.EyeHeight(eye.Team.Field,tick),
                target.Aperture,target.EyeHeight(eye.Team.Field,tick,target:true)+target.Lift);

        // ACQUIRE, one field per look. Invert Johnson's P∞ directly so close targets never overflow. Beyond about twice
        // the cycles needed the outline itself draws the eye, the sooner the larger it is: 6.8 s over N/N50.
        internal const float SearchTime=3.4f;
        static float SearchSeconds(float cycles) =>
            Mathf.Min(SearchTime*(1+BattleMath.Pow(1/cycles,2.7f+.7f*cycles)),6.8f/cycles);

        internal const float Moon=.26915f; // lux
        // What a lantern with a flat glass, `height` metres up, gives to level ground in lux: so many candela straight down
        // and to the side by Lambert's cosine law. Squared metres on the ground.
        internal static float LampLight(float candela,float height,float squared)
        {
            squared+=height*height;
            return candela*height*height/(squared*squared);
        }
        // Beyond this many metres it gives less than the full moon.
        internal static float LampReach(float candela,float height) =>
            Mathf.Sqrt(height*Mathf.Sqrt(candela/Moon)-height*height);

        // How much of what the eye sees at this many candela a square metre comes from its rods, which know no colours:
        // all of it below 0.01, none above 4 (Jensen, Shirley and others 2000, "Night Rendering").
        internal static float Rods(float luminance) => Mathf.SmoothStep(1,0,(BattleMath.Log(luminance)/BattleMath.Log(10)+2)/2.6f);

        // The share of households with somebody at home and awake at every full hour of a weekday, families of three or
        // four (Flett and Kelly 2016, figure 2, from the UK Time Use Survey).
        static readonly float[] awake={.22f,.10f,.04f,.02f,.02f,.04f,.13f,.58f,.80f,.42f,.45f,.41f,
            .40f,.45f,.43f,.45f,.67f,.82f,.90f,.89f,.91f,.93f,.90f,.62f};
        internal static float Awake(float hour)
        {
            hour=Mathf.Repeat(hour,24);
            int full=(int)hour;
            return Mathf.Lerp(awake[full],awake[(full+1)%24],hour-full);
        }

        // Horizontal illuminance I h/(r²+h²)^(3/2). Solve for squared ground
        // radius at full moon overhead (Vallado table 5-1), in district metres.
        internal static float LightPool(float height,float candela)
        {
            if (height<=0 || candela<=0) return 0;
            float real=height*Person.FootScale;
            float squared=BattleMath.Pow(candela*real/Moon,2f/3);
            return Mathf.Max(0,(squared-real*real)/(Person.FootScale*Person.FootScale));
        }

        // A cloud supplies optical depth, tau. Beer-Lambert scales contrast by
        // exp(-tau). Tabulate the acuity loss through the 5% contrast cutoff.
        internal static readonly float Opaque=BattleMath.Log(Contrast/5);
        static readonly float[] Transmission=SmokeRanges();
        static float[] SmokeRanges()
        {
            var table=new float[65];
            for (int i=0;i<table.Length;i++)
                table[i]=Range(1,Contrast*BattleMath.Exp(-Opaque*i/(table.Length-1)))/Eye.Clear;
            return table;
        }

        internal static bool ThroughSmoke(float depth,float distanceSquared,float reach)
        {
            if (depth>=Opaque) return false;
            if (depth<=0 || reach<=0) return true;
            float x=depth*(Transmission.Length-1)/Opaque;
            int i=Mathf.Min((int)x,Transmission.Length-2);
            reach*=Mathf.Lerp(Transmission[i],Transmission[i+1],x-i);
            return distanceSquared<=reach*reach;
        }

        // Leaves hide and stop nothing. exp(-G LAD m) of a look gets through m metres of them, G = 0.5 for leaves turned
        // every way (Beer and Lambert), and the drawn hedges and hawthorns hold about 2.8 m² of leaf in a cubic metre.
        // The eye's reach goes with the root of the share it sees, as through a window.
        const float LeafDensity=2.8f;
        internal static float LeafShare(float metres) => BattleMath.Exp(-.25f*LeafDensity*metres);

        // Visible fraction of a standing silhouette. The opening, not the floor
        // number, limits what can be resolved through it.
        internal static float Opening(Structure room,int post)
        {
            if (room==null || !room.HasSill(post)) return 1;
            float height=room.Fortification>=Structure.Fortified ? .16f : Standing-room.SillHeight(post);
            return Mathf.Clamp01(height/Standing)*Mathf.Min(1,2*room.PortHalfWidth(post)/Width);
        }

        internal static float Silhouette(Person p,int tick)
        {
            if (!p.Team.Stats.Human) return 1;
            if (p.AtPost)
            {
                float opening=Mathf.Sqrt(Opening(p.Building,p.Post));
                return p.FlashVisible(tick) ? Mathf.Min(1,opening*Backlit) : opening;
            }
            if (p.Exposed || p.Inside) return 1;
            float light=p.RecentlyFired(tick) ? 1 : p.FlareLight;
            // Most looks are at an unlit, settled silhouette. Its apparent size is already known.
            float share=light==0 && p.Change.Over(tick) ?
                p.Stance==Stance.Stand ? 1 : p.Stance==Stance.Crouch ? OnKnee : Lying :
                Share(p.Between(Standing,Kneeling,ProneChest,tick),light);
            return p.Sheltered ? share*HalfContrast : share;
        }

        // Illumination outlines the head above the chest. Cover still masks it.
        static float Share(float chest,float light) =>
            Mathf.Min(1,Mathf.Sqrt((chest+light*(StandingEye-Standing))/Standing)*Mathf.Lerp(1,Backlit,light));

        internal static float Camouflage(Person p,Vector2 facing,Vector2 delta,float distance)
        {
            bool cover=p.Sheltered || p.CrossingDoor || p.Building!=null && (p.Position-p.Building.Door).sqrMagnitude<=4;
            float offAxis=cover ? 1 : 1-Mathf.Clamp01(Vector2.Dot(facing,delta)/distance);
            float contrast=p.Team.Role is Role.Scout or Role.Sniper or Role.Specialist ? QuarterContrast : PartialContrast;
            return Mathf.Lerp(1,contrast,offAxis*(1-p.FlareLight));
        }
    }
}
