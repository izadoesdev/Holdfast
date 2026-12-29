using UnityEngine;

namespace Siltline
{
    // The exported blade set and its gearbox. Without a known ratio (rpm 0) its tips run as fast as the main blades'.
    // Phase in degrees. A scissor rotor sets its second pair Pair degrees from the first and Depth metres along the shaft.
    internal readonly struct TailRotor
    {
        internal readonly int Blades;
        internal readonly float Radius, Root, Chord, Phase, Rpm, Pair, Depth;
        internal TailRotor(int blades,float radius,float root,float chord,float phase,float rpm=0,float pair=0,float depth=0) =>
            (Blades,Radius,Root,Chord,Phase,Rpm,Pair,Depth)=(blades,radius,root,chord,phase,rpm,pair,depth);
    }

    [LanState]
    internal readonly struct Rotorcraft
    {
        const string fixedData="Never changes, both machines read it here";
        [LanLocal(fixedData)] internal readonly TailRotor Tail; // None on coaxial rotors.
        internal float TailRpm => Tail.Rpm>0 ? Tail.Rpm : Rpm*Radius/Tail.Radius;
        [LanLocal(fixedData)] internal readonly int Blades, Discs, Engines, Crew, Seats;
        [LanLocal(fixedData)] internal readonly float EngineWatts, SourceDb;
        [LanLocal(fixedData)] internal readonly float Radius, Length, Rpm, MissionKg, MaxKg, FuelKg, MaxSpeed, PassengerKg;
        [LanLocal(fixedData)] internal readonly float DiscArea, TipSpeed, BladeScale, DragArea, Solidity;
        internal float BeatHz => Blades*Rpm/60;
        // ADS-33E table VI, aggressive (attack) and moderate (lift), degrees/s.
        internal float PitchRate => Seats>0 ? 13 : 30;
        internal float YawRate => Seats>0 ? 22 : 60;
        internal const float RollRate=50;
        // Seen from above. The hull wants to turn the other way.
        [LanLocal(fixedData)] internal readonly bool Clockwise;
        internal float RotorRate => Rpm*(2*Mathf.PI/60);
        internal float MeanChord => Solidity*DiscArea/(Blades*Discs*Radius);
        // Share of full speed. The picture and the sound run up and down together with the power.
        internal float Spin(float before,bool powered,float seconds) =>
            Mathf.MoveTowards(before,powered ? 1 : 0,seconds*Rpm/(120*Blades));

        // Rotor dimensions follow the corresponding Art rigs. Coaxial discs share one footprint
        // and divide the thrust between them, so profile and coning use all the blade area.
        internal Rotorcraft(float radius,float length,int blades,float rpm,float maxKg,float fuelKg,float maxSpeed,
            float chord=0,float? solidity=null,float? dragArea=null,float dragFactor=2.5f,float? missionKg=null,
            (float emptyKg,int crew,int seats) cabin=default,int engines=2,float engineWatts=Laws.T700Watts,int discs=1,
            float? sourceDb=null,bool clockwise=false,TailRotor tail=default)
        {
            Tail=tail;
            Radius=radius; Length=length; Blades=blades; Rpm=rpm;
            Crew=cabin.crew>0 ? cabin.crew : 2; Seats=cabin.seats;
            PassengerKg=Seats>0 ? Laws.TroopKg : 0;
            Engines=engines; EngineWatts=engineWatts; Discs=discs;
            SourceDb=sourceDb??Laws.Flyover(Seats>0 ? 86 : 90);
            // FAA AC 120-27E table 2-3 flight crew without bags, UH-60 equipped troop proxy.
            float loaded=cabin.emptyKg+cabin.crew*190*Laws.Pound+Seats*PassengerKg;
            if (cabin.emptyKg>0) fuelKg=Mathf.Min(fuelKg,maxKg-loaded);
            MissionKg=missionKg??(cabin.emptyKg>0 ? loaded+fuelKg : maxKg);
            MaxKg=maxKg; FuelKg=fuelKg; MaxSpeed=maxSpeed;
            // UMD Triton fig. 11.1 equivalent flat plate vs gross lb, 1980 trend (Vietnam era for Huey).
            DragArea=dragArea??dragFactor*BattleMath.Exp((2f/3)*BattleMath.Log(MissionKg/(1000*Laws.Pound)))*Laws.Foot*Laws.Foot;
            Solidity=solidity??blades*discs*chord/(Mathf.PI*radius);
            DiscArea=Mathf.PI*radius*radius;
            TipSpeed=2*Mathf.PI*radius*rpm/60;
            BladeScale=Laws.SeaLevelAirDensity*DiscArea*Solidity*TipSpeed*TipSpeed;
            Clockwise=clockwise;
        }
    }

    internal static partial class Laws
    {
        internal const float Foot=.3048f, Pound=.45359237f, Knot=1852f/3600;
        internal const float TroopKg=290*Pound; // A soldier with his equipment in the UH-60M's mission mass.
        internal const float Mi8Length=25.352f;
        internal const float T700Watts=1279000; // GE -701D maximum continuous, per engine.
        internal const float SeaLevelAirDensity=1.225f; // kg/m³
        internal const float JetFuelKgPerGallon=6.7f*Pound; // JP-8, US gallon.
        // Fort Carson ICUZ table 5-3 and DoD flyover table 1. Invert the hearing law at 200 ft.
        internal static float Flyover(float db) => db+FreeFieldLoss((200*Foot)*(200*Foot));

        // Gross mission masses include the load. Length includes both turning rotors.
        // MOD 701 (Feb 2026) E drawing and tanks, Boeing performance, Flightfax Apr 2025 rpm.
        // Earlier Apache rotor solidity (NASA TM 89145) and Longbow drag (Capasso table 5.3).
        internal static readonly Rotorcraft AH64E=new(
            radius:49*Foot/2,length:(58+7f/12)*Foot,blades:4,rpm:284,missionKg:6838,maxKg:10433,
            fuelKg:2517*Pound,maxSpeed:150*Knot,solidity:.0928f,dragArea:41.60f*Foot*Foot,
            tail:new(4,55*.0254f,.276f,.187f,19,1341,pair:55,depth:2.95f*.0254f));

        // Sikorsky UH-60M, FM 3-04 table 5-2 (JP-8 at 6.7 lb/US gal).
        // Shinoda table 1 wide-chord rotor, Yeo et al. UH-60L zero-incidence drag proxy.
        internal static readonly Rotorcraft UH60M=new(
            radius:(53+8f/12)*Foot/2,length:64.80f*Foot,blades:4,rpm:258,missionKg:19398*Pound,
            maxKg:22000*Pound,fuelKg:362*JetFuelKgPerGallon,maxSpeed:149*Knot,solidity:.0909f,
            dragArea:35.04f*Foot*Foot,cabin:(0,4,11),
            tail:new(4,66*.0254f,.276f,.245f,45,1190));

        static float JetFuel(float litres) => litres/3.785411784f*JetFuelKgPerGallon;

        // Rosoboronexport Ka-52 normal gross and cruise. VFS VK-2500 takeoff rating as power
        // ceiling, VR-80 input/reduction as rpm proxy. Ka-50 chord and internal tank estimate.
        internal static readonly Rotorcraft Ka52=new(
            radius:14.5f/2,length:16,blades:3,discs:2,chord:.53f,rpm:6231/19.9f,
            missionKg:10400,maxKg:10800,fuelKg:JetFuel(1800),maxSpeed:260/3.6f,engineWatts:1790000);

        // Mi-8AMTSh via Mi-8AMT (Czech CAA pp. 7-8, UTair tanks), Mi-17 seating and Mi-8 rpm.
        // Mi-171 TCDS 90-171 TV3-117VM continuous rating in metric hp.
        internal static readonly Rotorcraft Mi8=new(
            radius:21.30f/2,length:Mi8Length,blades:5,chord:.52f,rpm:192,
            cabin:(7055,3,24),maxKg:13000,fuelKg:JetFuel(1977),maxSpeed:230/3.6f,engineWatts:1700*735.499f,clockwise:true,
            tail:new(3,1.954f,.327f,.305f,22,1124));

        // Taiwan MND and Singapore Airshow 2024 figures, early WZ-9 peak. Fully loaded gross.
        // Estimated chord, Apache tip speed and internal fuel fraction of maximum gross as proxies.
        internal static readonly Rotorcraft Z10=new(
            radius:6.50f,length:6.50f+7.65f+1.12f,blades:5,chord:.413f,rpm:AH64E.Rpm*AH64E.Radius/6.50f,
            maxKg:7000,fuelKg:7000*AH64E.FuelKg/AH64E.MaxKg,maxSpeed:230/3.6f,engineWatts:957000,clockwise:true,
            tail:new(4,1.12f,.224f,.185f,-18,pair:-48));

        // Z-8L 15 t class. Earlier Z-8 equipped empty, cruise, seats and WZ-6 takeoff ratings.
        // SA 321 rpm and tank proxies (FAA AC 36-2C, ALAT museum), estimated chord.
        internal static readonly Rotorcraft Z8L=new(
            radius:18.90f/2,length:23.05f,blades:6,chord:.53f,rpm:207,
            cabin:(7550,4,27),maxKg:15000,fuelKg:JetFuel(3975),maxSpeed:255/3.6f,engines:3,engineWatts:1128000,clockwise:true,
            tail:new(5,2,.4f,.245f,18,990));

        // SA 342L/M full gross and tank (US Army WEG), Forecast SA 342L1 max cruise, BEAD-air
        // T-2007-021-A rpm. SA 341 chord and SA 342J installed limit (EASA R.125) as proxies.
        internal static readonly Rotorcraft Gazelle=new(
            radius:10.5f/2,length:11.972f,blades:3,chord:.30f,rpm:387,
            maxKg:2000,fuelKg:JetFuel(445),maxSpeed:260/3.6f,engines:1,engineWatts:440000,sourceDb:Flyover(87),clockwise:true,
            tail:new(13,.3475f,.131f,.039f,0,5912));

        // UH-1H, FAA H7SO continuous limit, FM 101-20 §1-55 transport cruise. Travis County
        // example empty, TM 55-1520-210-10 crashworthy tank. Nine loaded seats limit fuel.
        internal static readonly Rotorcraft Huey=new(
            radius:24*Foot,length:685*Foot/12,blades:2,chord:21*Foot/12,rpm:324,
            cabin:(5285*Pound,4,9),maxKg:9500*Pound,fuelKg:206.5f*JetFuelKgPerGallon,
            maxSpeed:105*Knot,engines:1,engineWatts:1100*745.7f,dragFactor:5,sourceDb:Flyover(91),
            tail:new(2,1.2954f,.239f,8.41f*.0254f,0,1654));

        // NOE training references above obstacles (FM 3-04.203 §5-11, Flightfax Apr 2003).
        // The usual height keeps a helicopter clear of small arms aimed level, and inside the 80 to 200 ft of low-level training.
        internal const float LowHeight=25*Foot, CruiseHeight=100*Foot, LowSpeed=40*Knot;

        // 14 CFR 91.151(b). Use normal low-level cruise at mission mass for both legs.
        internal static float ReturnFuel(in Rotorcraft craft,float seconds) =>
            Flight(craft,craft.MissionKg,craft.MaxSpeed*DriveScale).FuelKgPerSecond*(seconds+20*60);
        // TC 21-24 ch. 5 rope limits, and the 40 ft hover the 101st Airborne recommends.
        // The manual leaves descent rate to proficiency. Use the middle of Kragh & Taylor's controlled range, with a braking phase.
        internal const float RopeHeight=40*Foot, RopeLength=90*Foot, RopeSlack=15*Foot;
        internal const float RopeLimitKg=1500*Pound; // TC 21-24 §5-35, per UH-60 attachment.
        internal const float RopeSpeed=12.5f*Foot, RopeGrip=.25f;
        internal static int RopeTicks(float drop) =>
            Mathf.CeilToInt((drop/RopeSpeed+RopeSpeed/Shell.Gravity)*Production.TicksPerSecond);

        internal static float RopeProgress(float elapsed,int ticks)
        {
            // Equal acceleration and braking ramps. The in-between section runs at constant speed.
            float t=Mathf.Clamp01(elapsed/ticks);
            float ramp=Mathf.Min(.5f,RopeSpeed/Shell.Gravity/(ticks*Skirmish.Step));
            float edge=Mathf.Min(t,1-t);
            float moved=(edge<ramp ? .5f*edge*edge/ramp : edge-.5f*ramp)/(1-ramp);
            return t<.5f ? moved : 1-moved;
        }

        // The other way round: the share of the time that has gone by when he is this far down.
        internal static float RopeElapsed(float moved,int ticks)
        {
            float ramp=Mathf.Min(.5f,RopeSpeed/Shell.Gravity/(ticks*Skirmish.Step));
            float left=Mathf.Clamp01(Mathf.Min(moved,1-moved))*(1-ramp);
            float edge=left<.5f*ramp ? Mathf.Sqrt(2*ramp*left) : left+.5f*ramp;
            return moved<.5f ? edge : 1-edge;
        }

        // How long a camera's shutter stays open for a helicopter in daylight (FORMULAS, rotor exposure), or for all of a shorter picture.
        internal const float Shutter=1f/250;
        internal static float BladeSweep(float rpm,float seconds) =>
            rpm*(2*Mathf.PI/60)*Mathf.Min(seconds,Shutter);

        internal static float BladeCoverage(float chord,float radius,float radians) =>
            chord/Mathf.Max(chord,radius*radians);

        internal const float BankLimit=30; // Transport Canada TP 9982, upper end of a medium turn.

        internal static float Bank(float acceleration) => BattleMath.Atan(acceleration/Shell.Gravity)*Mathf.Rad2Deg;
        internal static float TiltAcceleration(float degrees) => Shell.Gravity*BattleMath.Tan(degrees*Mathf.Deg2Rad);

        internal static readonly float NormalAcceleration=TiltAcceleration(BankLimit);

        // A constant acceleration ramp at g times the angular rate stays under that
        // rate at every inclination, since d atan(a/g)/dt <= |a'|/g.
        internal static float FlightRamp(float rate) => Shell.Gravity*rate*Mathf.Deg2Rad;

        // ADS-33E §§3.11.1, 3.11.7 and table VI. Sample once per leg so the
        // braking calculation can rely on the same limits through the flare.
        internal static float Departure(float distance,float speed) =>
            Mathf.Clamp01(Mathf.Max(distance/(800*Foot),(speed-10*Knot)/(LowSpeed-10*Knot)));

        internal static (float Rate,float Acceleration) FlightLimits(in Rotorcraft craft,float departure,bool breaking)
        {
            if (craft.Seats==0 || breaking) return (craft.PitchRate,NormalAcceleration);
            return (Mathf.Lerp(6,craft.PitchRate,departure),TiltAcceleration(Mathf.Lerp(15,BankLimit,departure)));
        }

        // From a hover until it has moved this far, breaking away as hard as it can: the bank first, then the way.
        internal static float Sidestep(in Rotorcraft craft,float distance)
        {
            var (rate,acceleration)=FlightLimits(craft,1,true);
            return .5f*acceleration/FlightRamp(rate)+Mathf.Sqrt(2*distance/acceleration);
        }

        // And how far off his old way that takes him in a time.
        internal static float Swerve(in Rotorcraft craft,float seconds)
        {
            var (rate,acceleration)=FlightLimits(craft,1,true);
            float banked=Mathf.Max(0,seconds-.5f*acceleration/FlightRamp(rate));
            return .5f*acceleration*banked*banked;
        }

        // ADS-33E §3.11.14, transient turn: half a circle within ten seconds from up to 120 kt, near the ground. In radians a second.
        internal const float CombatTurn=Mathf.PI/10;

        // Half the time he takes to roll into it he still flies straight on.
        internal static float RollIn(float speed) => .5f*speed*speed*CombatTurn/FlightRamp(Rotorcraft.RollRate);

        // How fast the nose comes round after this step, for what is left to turn, both in degrees, positive to the left. It takes a
        // second to reach the full rate and as long to stop, by eye.
        internal static float Yaw(float rate,float left,float most,float full,float step)
        {
            float change=full*step, half=.5f*change;
            float stops=Mathf.Sqrt(half*half+2*full*Mathf.Abs(left))-half;
            return Mathf.MoveTowards(rate,Mathf.Sign(left)*Mathf.Min(most,stops),change);
        }

        // The last moment to turn off so that his circle passes them at this distance. Until he has rolled into it he flies on.
        internal static float RunBreak(float speed,float clear)
        {
            float radius=speed/CombatTurn;
            return Mathf.Sqrt((radius+clear)*(radius+clear)-radius*radius)+RollIn(speed);
        }

        internal static float BrakeDistance(float speed,float forward,float ramp,float limit)
        {
            // Shift time to the instant of level attitude. From there a symmetric
            // flare ramps to peak deceleration and back, with a plateau at the limit.
            float level=forward/ramp;
            float v=speed+.5f*forward*level;
            float peak=Mathf.Min(limit,Mathf.Sqrt(v*ramp));
            if (peak==0) return 0;
            return Mathf.Max(0,level*(speed+forward*level/3)+.5f*v*(v/peak+peak/ramp));
        }

        // The deceleration that ends exactly there. Of what is left, the last ramp back to level takes a third of the time
        // it would take at this speed, so 2v²/3d is what the ramp asks for. Before it, the plateau that covers the rest.
        internal static float StopWithin(float distance,float speed,float forward,float ramp,float limit)
        {
            if (distance<=0) return limit;
            float low=.5f*limit, high=limit;
            for (int i=0;i<10;i++)
            {
                float middle=.5f*(low+high);
                if (BrakeDistance(speed,forward,ramp,middle)>distance) low=middle;
                else high=middle;
            }
            return Mathf.Min(high,2*speed*speed/(3*distance));
        }

        // The pull that ends at rest on that point, with this braking along the way. Minimum-effort guidance to a place and a
        // velocity there, 6r/T² - 4v/T, asks for 2v²/3d along the way when T is 3d/v, and takes 4v/T off what drifts aside.
        internal static Vector2 StopAt(Vector2 left,Vector2 velocity,float braking)
        {
            float distance=left.magnitude;
            if (distance==0) return -velocity;
            var way=left/distance;
            float closing=Vector2.Dot(velocity,way);
            return -way*braking-(velocity-way*closing)*DriftPull(1,closing,distance);
        }

        // What takes out a drift by the time he is there.
        internal static float DriftPull(float drift,float closing,float distance) => 4*closing*drift/(3*distance);

        // The pull that brings it to rest on a place close by without swinging past it. A spring and a damper, in the time the
        // tilt needs for what is left of the way, the speed and the pull: each grows by the ramp per second, so by its power
        // of the time. The damper is by eye, for the quickest rest from any start.
        internal static Vector2 Settle(Vector2 left,Vector2 velocity,float pull,float ramp)
        {
            float time=SettleTime(left,velocity,pull,ramp);
            return left/(time*time)-velocity*(1.5f/time);
        }

        static float SettleTime(Vector2 left,Vector2 velocity,float pull,float ramp)
        {
            float distance=left.magnitude, cube=distance>0 ? BattleMath.Exp(BattleMath.Log(distance/ramp)/3) : 0;
            return Mathf.Max(Mathf.Max(cube,Mathf.Sqrt(velocity.magnitude/ramp)),Mathf.Max(pull/ramp,2*Skirmish.Step));
        }

        // How long that takes: twice its time, measured on landings.
        internal static float RestTime(Vector2 left,Vector2 velocity,float pull,float ramp) => 2*SettleTime(left,velocity,pull,ramp);

        // A crew begins to brake as if it had a tenth less than it has, so what it misjudged doesn't carry it past the place.
        internal const float BrakePlan=.9f;

        // Braking takes rate²/(2*ramp) of the remaining change, plus half a time step.
        static float BrakingRate(float remaining,float ramp)
        {
            float half=.5f*ramp*Skirmish.Step;
            return Mathf.Sign(remaining)*(Mathf.Sqrt(2*ramp*Mathf.Abs(remaining)+half*half)-half);
        }

        // Half the hull gone costs an engine. A crew flies home one hit before that, and is not sent out again like that.
        internal static bool NextHitCrippling(int hull,int durability) => (durability-hull+1)*2>=durability;

        internal const float Descent=300*Foot/60;
        // FAA-H-8083-21B: a normal approach comes down at 7 to 12 degrees and ends in a hover, whose usual height is 3 to 10 ft.
        // Only with speed: at a slow walk the rotor would sink into its own wash, so there Descent stays the limit.
        // Out of danger he lowers the collective all the way and sinks as without power, if he is faster than the 24 kt under
        // which the same book warns of the rotor's own wash.
        internal static float DiveRate(in Rotorcraft craft,float kg,float speed) =>
            speed<24*Knot ? Descent : Mathf.Max(Descent,-Flight(craft,kg,speed,0).Climb);
        // Straight down with nothing close below. Its own wash turns a rotor unstable from about half the speed at which it
        // blows the air down in the hover (Johnson, NASA/TP-2005-213477, p. 12). He keeps a fifth away from that.
        internal static float SinkRate(in Rotorcraft craft,float kg) =>
            Mathf.Max(Descent,.4f*Mathf.Sqrt(kg*Shell.Gravity/(2*SeaLevelAirDensity*craft.DiscArea)));
        internal const float HoverHeight=10*Foot, ApproachSlope=.176f;
        // And a steep one at 15. He uses the difference to catch up when he started down late.
        internal const float SteepSlope=.268f;

        // A pilot's hover as a slow wander on each axis, within what ADS-33E asks of a precise one: 3 ft along and across,
        // 2 ft up and down, 5 degrees of heading. For the picture alone. In metres forward, up and left, then the
        // acceleration forward and left that goes with it, and degrees of heading.
        internal static (Vector3 way,Vector2 push,float yaw) HoverDrift(float seconds,float seed)
        {
            var (x,ax)=Wander(.45f,8.1f,.17f,4.7f,0);
            var (z,az)=Wander(.4f,9.3f,.15f,5.2f,.31f);
            var (y,_)=Wander(.32f,11.3f,.1f,6.1f,.57f);
            var (yaw,_)=Wander(2.4f,12.7f,.9f,5.7f,.83f);
            return (new Vector3(x,y,z),new Vector2(ax,az),yaw);

            (float at,float push) Wander(float wide,float slow,float little,float quick,float shift)
            {
                float a=2*Mathf.PI/slow, b=2*Mathf.PI/quick;
                float s=wide*BattleMath.Sin(a*seconds+2*Mathf.PI*(seed+shift)), t=little*BattleMath.Sin(b*seconds+2*Mathf.PI*(3*seed+2*shift));
                return (s+t,-a*a*s-b*b*t);
            }
        }

        internal static float VerticalRate(float speed,float height,float climb,float descent=Descent)
        {
            float step=NormalAcceleration*Skirmish.Step;
            float demand=Mathf.Abs(height)<=step*Skirmish.Step ? height/Skirmish.Step : BrakingRate(height,NormalAcceleration);
            return Mathf.MoveTowards(speed,Mathf.Min(climb,Mathf.Max(-descent,demand)),step);
        }

        // Rest to rest, with a constant-rate leg only if the rise allows it. Whoever is high enough needs no time.
        internal static float ClimbTime(float rise,float climb)
        {
            if (rise<=0) return 0;
            float peak=Mathf.Min(climb,Mathf.Sqrt(NormalAcceleration*rise));
            return peak>0 ? rise/peak+peak/NormalAcceleration : float.PositiveInfinity;
        }

        // From the hover up, and as long at the top as a report counts as news. Whoever hasn't shown himself by then isn't there.
        internal static int RiseTicks(float rise,float climb) =>
            Mathf.CeilToInt(ClimbTime(rise,climb)*Production.TicksPerSecond)+Sighting.ReportLife;

        internal static Vector2 FlightTilt(Vector2 tilt,Vector2 error,float pitchRate,float limit)
        {
            float pitch=FlightRamp(pitchRate), roll=FlightRamp(Rotorcraft.RollRate);
            var current=new Vector2(-TiltAcceleration(tilt.x),-TiltAcceleration(tilt.y));
            // Straight along the change asked for, at the ramp both axes can follow together.
            float size=error.magnitude;
            var way=size>0 ? error/size : default;
            float ramp=1/Mathf.Max(Mathf.Abs(way.x)/pitch,Mathf.Abs(way.y)/roll,1e-6f);
            var target=way*Mathf.Min(limit,BrakingRate(size,ramp));
            var change=target-current;
            float time=Mathf.Max(Mathf.Abs(change.x)/pitch,Mathf.Abs(change.y)/roll);
            var a=time<=Skirmish.Step ? target : current+change*(Skirmish.Step/time);
            return new Vector2(-Bank(a.x),-Bank(a.y));
        }

        // Advection during the travel time from the hub to the ground, in metres.
        internal static Vector2 WashCentre(Vector2 hub,Vector2 velocity,float hubHeight,float wash) =>
            wash>0 && hubHeight>0 ? hub-velocity*(hubHeight/wash) : hub;

        // Beaufort 7, from which walking against the wind is hard work, in m/s.
        internal const float NearGale=13.9f;

        // NASA T613, figures 12–13. Peak radial outflow ~1.8 vi at r=1.6R, z=1.14R.
        // Approximate the developing wall jet by a linear ramp, then conserve momentum
        // across rings with thickness proportional to radius. Hub height in m, radial speed at 0.30 m above ground.
        internal static float WashAt(in Rotorcraft craft,float wash,float hubHeight,float distance)
        {
            if (craft.Radius<=0 || wash<=0 || distance<=0) return 0;
            float peak=1.6f*craft.Radius;
            // Ramasamy et al. fig. 32: about 92% of peak speed remains at 2R.
            // Continue the fit to 3 diameters, then use inverse distance for the far jet (fig. 9).
            float height=hubHeight/craft.Radius;
            float heightLoss=height<=1.14f ? 1 : BattleMath.Exp(.15f*BattleMath.Log(Mathf.Min(height,6)/1.14f));
            if (height>6) heightLoss*=height/6;
            return .9f*wash*Mathf.Min(distance/peak,peak/distance)/heightLoss;
        }

        // Level flight out of ground effect. Climb and acceleration each use the same spare power.
        // Actual vertical speed and along-track acceleration set fuel flow, not the level power reference.
        internal static (float RequiredWatts,float AvailableWatts,float Climb,float Wash,
            float FuelKgPerSecond,float Coning,float Acceleration) Flight(in Rotorcraft craft,
            float kg,float speed,int engines=int.MaxValue,float bank=0,float verticalSpeed=0,float acceleration=0)
        {
            if (craft.Radius<=0 || kg<=0) return default;
            speed=Mathf.Abs(speed);
            engines=Mathf.Clamp(engines,0,craft.Engines);
            float weight=kg*Shell.Gravity;
            float lateral=bank==0 ? 0 : TiltAcceleration(Mathf.Clamp(bank,-BankLimit,BankLimit));
            float thrust=bank==0 ? weight : kg*Mathf.Sqrt(Shell.Gravity*Shell.Gravity+lateral*lateral);

            // Seddon (1990) 7.9–10. Rationalize the positive inflow root to avoid cancellation at speed.
            float hoverSq=thrust/(2*SeaLevelAirDensity*craft.DiscArea);
            float halfSpeedSq=.5f*speed*speed;
            float induced=hoverSq/Mathf.Sqrt(Mathf.Sqrt(halfSpeedSq*halfSpeedSq+hoverSq*hoverSq)+halfSpeedSq);

            // Newman AFM-11/07 p. 17 main rotor drag coefficient, Seddon §5.3 speed correction.
            float tipSq=craft.TipSpeed*craft.TipSpeed;
            float profile=.011f/8*craft.BladeScale*craft.TipSpeed*(1+4.65f*speed*speed/tipSq);
            float parasite=SeaLevelAirDensity*craft.DragArea*halfSpeedSq*speed;
            float overhead=Mathf.Lerp(1.15f,1.08f,speed/craft.MaxSpeed); // Tail rotor, drive and accessories.
            float required=overhead*(1.15f*thrust*induced+profile+parasite);
            float available=engines*craft.EngineWatts;

            // Specific excess power (7.12), a first-order estimate near hover and in descent.
            float spare=(available-required)/overhead;
            float limit=Mathf.Sqrt(Mathf.Max(0,NormalAcceleration*NormalAcceleration-lateral*lateral));
            float forward=spare<=0 ? 0 : speed==0 ? limit : Mathf.Min(limit,spare/(kg*speed));

            // Newman AFM-11/07 (24–25). Extrapolate the T700 curve to other engines at equal
            // fractional power, scaling the idle flow to retain GE's 78 µg/J at rated power.
            const float noLoad=46.5f/3600, slope=78e-9f-noLoad/T700Watts;
            float shaft=Mathf.Clamp(required+overhead*(weight*verticalSpeed+kg*speed*acceleration),0,available);
            float fuel=engines*noLoad*(craft.EngineWatts/T700Watts)+slope*shaft;
            // Seddon §5.3.6, generic Lock number 8 and lift slope 5.7/rad. Wash is the far wake.
            float coning=6*thrust/(5.7f*craft.BladeScale)*Mathf.Rad2Deg;
            return (required,available,spare/weight,2*induced,fuel,coning,forward);
        }

        // A pilot in cruise needs a second to answer a dead engine. In the hover he flies with his hands on it and only his
        // own reaction counts (14 CFR 29.143(e), hover up to 15 kn in ADS-33E).
        internal static int PowerLossTicks(float speed) =>
            Mathf.CeilToInt((speed>RunOn ? 1 : SimpleReaction)*Production.TicksPerSecond);
        // The ground speed a landing without an engine is flown to and the blade loading at which the rotor stalls
        // (NTRS 19860020337, §4.1.1 and §4.3).
        internal const float RunOn=15*Knot;
        const float RotorStall=.15f;

        // The slowest speed at which these engines still climb 100 ft/min, what 14 CFR 29.67(a)(1) asks of one engine out.
        // Infinite if no speed does.
        internal static float HoldSpeed(in Rotorcraft craft,float kg,int engines,float bank=0)
        {
            const float climb=100*Foot/60;
            for (float speed=0;speed<=craft.MaxSpeed;speed+=Knot)
                if (Flight(craft,kg,speed,engines,bank).Climb>=climb) return speed;
            return float.PositiveInfinity;
        }

        // The steepest turn in which these engines still climb like that, and the slowest speed for it. No bank if only
        // straight on, or not even that, is left.
        internal static (float Speed,float Bank) TurnSpeed(in Rotorcraft craft,float kg,int engines)
        {
            for (float bank=BankLimit;bank>0;bank-=5)
                if (HoldSpeed(craft,kg,engines,bank) is var speed && !float.IsInfinity(speed)) return (speed,bank);
            return (float.PositiveInfinity,0);
        }

        // The height it costs to get from one speed to another at the bank limit. It pays for the speed itself and for what
        // the engines are short of on the way, first of all while the nose goes down.
        internal static float SpeedHeight(in Rotorcraft craft,float kg,int engines,float speed,float goal)
        {
            float lost=Mathf.Max(0,-Flight(craft,kg,speed,engines).Climb)*.5f*NormalAcceleration/FlightRamp(craft.PitchRate);
            for (float v=speed;v<goal;v+=Knot)
                lost+=Knot*(v/Shell.Gravity-Flight(craft,kg,v,engines,BankLimit).Climb/NormalAcceleration);
            return lost;
        }

        // One tick on too little power, or none. The rotor lives on what the engines still give, the height and the speed it
        // gives up, and its own turning. Speed and the share of full turning go in and out squared energy, so nothing is won
        // or lost on the way. Rise is the way to the height it wants, braking the loss of speed in m/s².
        internal static float Glide(in Rotorcraft craft,float kg,int engines,float speed,float braking,float rise,float sink,
            bool held,ref float rotor,float bank=0)
        {
            // Generic Lock number 8 and lift slope 5.7 as in the coning. ½IΩ² = slope/(2 Lock)·BladeScale·R.
            float store=5.7f/16*craft.BladeScale*craft.Radius/kg;
            float gain=speed*braking, lift=RotorStall*craft.BladeScale*rotor*rotor/kg-Shell.Gravity;
            var level=Flight(craft,kg,speed,engines,bank);
            float given=level.AvailableWatts/kg, spare=(given-level.RequiredWatts/kg+gain)/Shell.Gravity;
            // Come down as fast as keeps the blades turning, and spend what they hold on the last metres.
            float next=held ? sink : -VerticalRate(-sink,rise,engines>0 ? Mathf.Max(0,spare) : 0,
                Mathf.Max(engines>0 ? Descent : 0,-spare));
            next=Mathf.Max(next,sink-lift*Skirmish.Step);
            float thrust=1-(next-sink)/(Shell.Gravity*Skirmish.Step);
            float used=thrust>0 ? Flight(craft,kg*thrust,speed,engines,bank).RequiredWatts/kg : 0;
            rotor=Mathf.Sqrt(Mathf.Clamp(rotor*rotor+(given+gain+Shell.Gravity*thrust*next-used)*Skirmish.Step/store,.01f,1));
            return next;
        }

        // Unhurt up to what the gear takes. The hull keeps its cabin up to 42 ft/s downwards, and up to 40 ft/s along the
        // ground against something solid (MIL-STD-1290). In between the damage follows the energy.
        internal static float LandingDamage(float sink)
        {
            const float hull=42*Foot;
            return Mathf.Max(0,(sink*sink-GearLimit*GearLimit)/(hull*hull-GearLimit*GearLimit));
        }
        internal static float CrashDamage(float speed) => speed*speed/(40*Foot*40*Foot);

        // Mean radii of gyration over rotor radius in roll, pitch and yaw. UH-60A 16825 lb, 4659/38512/36796 slug ft²
        // (NTRS 19940006440 table 3.1). AH-1S 8000 lb, 2700/12800/10800 (NASA TM 84281 table J-1).
        internal static readonly Vector3 Gyration=new(.131f,.323f,.306f);
        static Vector3 Inertia(in Rotorcraft craft,float kg)
        {
            var k=Gyration*craft.Radius;
            return Vector3.Scale(k,k)*kg;
        }

        // Tail surface times arm over R³. Stabilator 45 ft² and fin 32.3 ft² (NASA CR-166309) at 1.07R, AH-1S 14.7 and
        // 18.6 ft² (TM 84281). Both means come to .045 with the arm near one radius.
        // Helmbold lift slope at the UH-60A aspect ratios, 4.6 and 1.92.
        const float TailVolume=.045f, StabilizerSlope=4.1f, FinSlope=2.5f;
        // The cabin ahead of the mast pushes the other way. Fitted to one published case, CAA Paper 2003/1 fig. 2-1:
        // a Lynx at 140 kn reaches 60° of slip two seconds after its tail rotor stops.
        const float NetStability=.3f;

        // Angular momentum of the blow about the centre of gravity under the mast. Axes forward, up, left.
        internal static Vector3 BlowTurn(in Rotorcraft craft,float kg,Vector3 arm,Vector3 push)
        {
            var i=Inertia(craft,kg);
            return new Vector3((arm.x*push.y-arm.y*push.x)/i.y,(arm.z*push.y-arm.y*push.z)/i.x,
                (arm.x*push.z-arm.z*push.x)/i.z)*Mathf.Rad2Deg;
        }

        // Without the tail rotor the engine turns the hull against the main rotor, power over speed of rotation.
        internal static float TorqueTurn(in Rotorcraft craft,float kg,float speed) =>
            (craft.Clockwise ? 1 : -1)*Flight(craft,kg,speed).RequiredWatts/craft.RotorRate/Inertia(craft,kg).z*Mathf.Rad2Deg;

        // One tick of a fall nobody controls. Stabilizer and fin swing the nose into the path and slow the swing. Roll has
        // no such surface. Wind is the velocity along the nose, up and to the left. The engine drives on until it hits.
        internal static void Tumble(in Rotorcraft craft,float kg,float torque,Vector3 wind,
            ref Vector2 tilt,ref Vector3 turn)
        {
            float radius=craft.Radius;
            var i=Inertia(craft,kg);
            float Swing(float slope,float inertia) => .5f*SeaLevelAirDensity*TailVolume*radius*radius*radius*slope/inertia;
            float path=BattleMath.Atan2(wind.y,wind.x)*Mathf.Rad2Deg, slip=BattleMath.Atan2(wind.z,wind.x)*Mathf.Rad2Deg;
            float falling=wind.x*wind.x+wind.y*wind.y, level=wind.x*wind.x+wind.z*wind.z;
            float up=Swing(StabilizerSlope,i.y), across=Swing(FinSlope,i.z);
            // The turning tail meets wind of its own, which is all that limits a spin from the hover.
            float Drag(float along,float rate)
            {
                float own=rate*Mathf.Deg2Rad*radius;
                return Mathf.Sqrt(along+own*own)*radius*rate;
            }
            turn.x+=up*(NetStability*falling*BattleMath.Sin((path-tilt.x)*Mathf.Deg2Rad)*Mathf.Rad2Deg-
                Drag(falling,turn.x))*Skirmish.Step;
            turn.z+=(torque+across*(NetStability*level*BattleMath.Sin(slip*Mathf.Deg2Rad)*Mathf.Rad2Deg-
                Drag(level,turn.z)))*Skirmish.Step;
            tilt.x=Mathf.Clamp(tilt.x+turn.x*Skirmish.Step,-85,85);
            tilt.y=Mathf.DeltaAngle(0,tilt.y+turn.y*Skirmish.Step);
        }

        // The closing speed landing gear takes, 1.5 times its 8 inch drop (14 CFR 29.725, 29.727). Above it the gear folds.
        internal static readonly float GearLimit=Mathf.Sqrt(2*Shell.Gravity*1.5f*8*Foot/12);

        // What is left of the ground speed after a hull has come down. The ground stops the sink with an impulse and holds
        // on with friction while it does. NASA dropped a CH-46 on soil at 33 ft/s forward and 25 ft/s down, and it ran on
        // for 8 ft (NTRS 20150001249, p. 30). This law gives 6.4 ft on field soil.
        internal static float Skid(float speed,float sink,float grip) => Mathf.Max(0,speed-grip*sink);
        internal static float SkidDistance(float speed,float grip) => speed*speed/(2*grip*Shell.Gravity);
        // Under a hull that lands on its belly only the friction of the soil counts, its cohesion is soon sheared.
        internal static float HullGrip(in Soil soil) => Grip(soil,float.PositiveInfinity);

        // A blade hangs on a hinge. Struck at its tip it bends by x − x³ along its length, most at 1/√3 of it, and snaps there.
        internal static readonly float BladeBreak=1/Mathf.Sqrt(3);
        // The tip of the outer end stops dead. Of a free rod the middle then loses a quarter of the tip speed and the rod
        // spins the other way. In the air a flat plate (drag 1.2, Hoerner) slows it over this many metres, mass from the
        // Lock number above.
        internal static (float speed,float turn) BladeThrow(in Rotorcraft craft,float spin,float length)
        {
            float tip=craft.TipSpeed*spin;
            return (tip*(.75f-.5f*length/craft.Radius),tip*(1.5f/length-1/craft.Radius));
        }
        internal static float BladeReach(in Rotorcraft craft) => .75f*5.7f*craft.Radius/1.2f;

        // How much of the closing speed a crushed hull gives back, .03 to .2 in frontal barrier tests (J.S. Held).
        const float CrushRebound=.1f;

        // The lowest point of an airframe, forward, up and to the right of its own datum: nose, gear or tail. Up is which way
        // is up from inside it, in the same axes. Once the gear has folded the belly takes its place.
        internal static Vector3 Lowest(VehicleSpec spec,Vector3 up,bool bellied=false)
        {
            var hull=spec.Plates.Hull;
            var craft=spec.Airframe;
            float mast=spec.Plates.Rotor.x, half=hull.extents.z, low=float.PositiveInfinity;
            Vector3 lowest=default;
            void Reach(float forward,float height,float right)
            {
                var point=new Vector3(forward,height,right);
                float at=Vector3.Dot(point,up);
                if (at>=low) return;
                low=at;
                lowest=point;
            }
            for (int side=-1;side<=1;side+=2)
            {
                Reach(hull.max.x,hull.min.y,side*half);
                Reach(mast,bellied ? hull.min.y : 0,side*half);
                if (bellied) Reach(hull.min.x,hull.min.y,side*half);
                Reach(hull.max.x,hull.max.y,side*half);
                Reach(hull.min.x,hull.max.y,side*half);
            }
            Reach(mast-(craft.Length-craft.Radius),hull.center.y,0);
            return lowest;
        }

        // How far that point hangs below the datum on level ground, nose up and rolled right by so many degrees.
        internal static float Overhang(VehicleSpec spec,Vector2 tilt)
        {
            float pitch=tilt.x*Mathf.Deg2Rad, bank=tilt.y*Mathf.Deg2Rad, level=BattleMath.Cos(pitch);
            var up=new Vector3(BattleMath.Sin(pitch),BattleMath.Cos(bank)*level,BattleMath.Sin(bank)*level);
            return -Vector3.Dot(Lowest(spec,up),up);
        }

        // A hull that comes down on one edge turns about it, and falls towards its bed or past the balance point onto its
        // side. Returns the share of the angle still to go. Each rebound keeps a tenth of the speed.
        // Angle in degrees, lever from the edge to the centre of gravity and its height in metres.
        internal static float Topple(float angle,float lever,float height,float gyration,float sink,float seconds,out bool resting)
        {
            resting=true;
            angle=Mathf.Abs(angle)*Mathf.Deg2Rad;
            if (angle<.001f) return 0;
            var (down,speed,pull)=Tips(angle,lever,height,gyration,sink);
            resting=false;
            if (seconds<down) return 1-(speed+.5f*pull*seconds)*seconds/angle;
            seconds-=down;
            for (float back=CrushRebound*(speed+pull*down);back*back/(2*pull)>.002f;back*=CrushRebound)
            {
                float hop=2*back/pull;
                if (seconds<hop) return (back-.5f*pull*seconds)*seconds/angle;
                seconds-=hop;
            }
            resting=true;
            return 0;
        }

        // The seconds until it is down, how fast it turns as it strikes, and how hard gravity then turns it. Radians.
        internal static (float seconds,float speed,float pull) Tips(float angle,float lever,float height,float gyration,float sink)
        {
            float inertia=gyration*gyration+lever*lever+height*height;
            float pull=Shell.Gravity*lever/inertia, speed=sink*lever/inertia;
            return ((Mathf.Sqrt(speed*speed+2*pull*angle)-speed)/pull,speed,pull);
        }
    }
}
