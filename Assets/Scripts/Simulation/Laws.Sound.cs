using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // Air is uniform over a map. Art direction supplies climate until there
        // is weather data. At 1 atm these are ISO 9613-1:1993, equations 1–5.
        internal sealed class Air
        {
            internal readonly float Speed;
            readonly float classical,oxygen,nitrogen,oRate,nRate;

            static readonly Air desert=Over(District.RedSalt,30), autumn=Over(District.Foundry,70), winter=Over(District.Rimewater,85);
            static Air Over(District land,float humidity) => new(Land.Of(land).Celsius,humidity);
            internal static Air For(Land land) => land.Desert ? desert : land.Celsius<0 ? winter : autumn;
            readonly Spectrum tracks,wheels;
            internal readonly Spectrum Rotor;
            internal Spectrum Engine(VehicleSpec vehicle) => vehicle.Airframe.Radius>0 ? Rotor : vehicle.Tracked ? tracks : wheels;

            Air(float celsius,float humidity)
            {
                float k=273.15f+celsius, q=k/293.15f;
                Speed=Mathf.Sqrt(1.4f*287*k);
                float h=humidity*BattleMath.Pow(10,4.6151f-6.8346f*BattleMath.Pow(273.16f/k,1.261f));
                oRate=24+40400*h*(.02f+h)/(.391f+h);
                nRate=(9+280*h*BattleMath.Exp(-4.17f*(BattleMath.Pow(q,-1f/3)-1)))/Mathf.Sqrt(q);
                classical=1.84e-11f*Mathf.Sqrt(q);
                float u=BattleMath.Pow(q,-2.5f);
                oxygen=u*.01275f*BattleMath.Exp(-2239.1f/k);
                nitrogen=u*.1068f*BattleMath.Exp(-3352/k);

                // A-weighted octave shapes, 63 Hz to 8 kHz. Equipment proxies, not measurements of these vehicles.
                // MAC242161 table 15, D6 and articulated dump truck. Sweco Västervik table 2, EC-145 + IEC 61672 A.
                tracks=new(this,75,93,96,106,106,105,100,92);
                wheels=new(this,89,93,94,99,100,98,91,85);
                Rotor=new(this,132-26.2f,130-16.1f,131-8.6f,132-3.2f,128,123+1.2f,113+1,112-1.1f);
            }

            // ISO 9613-1 eq. 1, dB per real metre at this frequency. One neper is 20/ln(10) dB.
            const float DbPerNeper=8.686f;
            internal float DbPerMetre(float hz)
            {
                float f=hz*hz;
                return DbPerNeper*f*(classical+oxygen/(oRate+f/oRate)+nitrogen/(nRate+f/nRate));
            }

            // Fit the existing one-pole filter at 4 kHz. It cannot reproduce
            // the full atmospheric transfer function at every frequency.
            internal float Cutoff(float metres)
            {
                float excess=BattleMath.Pow(10,DbPerMetre(4000)*metres*.1f)-1;
                return 4000/Mathf.Sqrt(Mathf.Max(.0331f,excess));
            }
        }

        internal sealed class Spectrum
        {
            readonly (float weight,float rate,float hz2)[] bands;
            readonly float meanSquareHz;
            internal Spectrum(Air air,params float[] levels)
            {
                bands=new (float,float,float)[levels.Length];
                float total=0;
                foreach (float db in levels) total+=Power(db);
                for (int i=0;i<levels.Length;i++)
                {
                    float hz=i==0 ? 63 : 125<<(i-1);
                    float weight=Power(levels[i])/total;
                    bands[i]=(weight,air.DbPerMetre(hz)/Decibels,hz*hz);
                    meanSquareHz+=weight*hz*hz;
                }
            }

            // The source level already includes the first real metre. Sum remaining power, never decibels.
            internal float Transmission(float distance)
            {
                float metres=distance*Person.FootScale-1;
                if (metres<=0) return 1;
                float power=0;
                foreach (var band in bands) power+=band.weight*BattleMath.Exp(-band.rate*metres);
                return power;
            }

            // Fit the speaker's one pole at the spectrum's RMS frequency. The filter already takes
            // some power out, so only take the balance in gain. The mix keeps 4 dB of each 6.
            internal float Mix(float distance,out float cutoff)
            {
                float gain=BattleMath.CubeRoot(Transmission(distance));
                float square=Mathf.Min(22000f*22000,meanSquareHz*gain*gain/Mathf.Max(1e-9f,1-gain*gain));
                cutoff=Mathf.Sqrt(square);
                float filtered=0;
                foreach (var band in bands) filtered+=band.weight*square/(square+band.hz2);
                return filtered>0 ? Mathf.Min(1,gain/Mathf.Sqrt(filtered)) : 0;
            }
        }

        // Share of the pressure that open ground sends back at 500 Hz. Delany and Bazley (1970) give the
        // impedance from the flow resistivity in Pa s/m². Kept as pressure at normal incidence.
        static float GroundReturn(float resistivity)
        {
            float x=1.3f*500/resistivity, r=.0571f*BattleMath.Pow(x,-.754f), i=.087f*BattleMath.Pow(x,-.732f);
            return Mathf.Sqrt((r*r+i*i)/((r+2)*(r+2)+i*i));
        }

        // D. G. Albert, NTRS 19910007374: seven snow covers of 10 to 35 kPa s/m², grassland 200.
        internal static readonly float SnowReturn=GroundReturn(20000)/GroundReturn(200000);

        // Moving M1A1, 89 dBA at 50 ft (BAX and CACTF EIS, ch. 4). The mix compresses 6 dB to 4.
        internal static readonly float TankDb=89+FreeFieldLoss(15.24f*15.24f);
        internal const float TankMix=.85f, EngineHeight=1.1f, IdleSpeed=.08f;
        internal const float FlatPitchDb=70.2f-88.0f; // AH-64 idle vs hover, ADA191059 table B2
        internal static float RunningPull(float throttle) => .24f+.76f*throttle;

        // Relative power of the two engine loops and the running gear, before perspective and road surface.
        // Keep the original multiplication order for each audio channel.
        static float EngineLayers(float throttle,float pull,float rolling,float lift,out float motor,out float work)
        {
            motor=lift*(.32f+.19f*throttle)*(1-.44f*pull);
            work=lift*pull*.91f;
            return motor*motor+work*work+rolling*rolling;
        }
        static readonly float FullLoad=EngineLayers(1,1,1,1,out _,out _);

        internal static float EngineDb(VehicleSpec vehicle,float throttle,float pull,float rolling,out float motor,out float work,float lift=1)
        {
            float power=EngineLayers(throttle,pull,rolling,1,out motor,out work);
            if (lift!=1) EngineLayers(throttle,pull,rolling,lift,out motor,out work);
            float volume=vehicle.Volume/VehicleLibrary.For(Profile.Roster[(int)Role.Tank],Faction.Union).Volume;
            return TankDb+1.5f*Decibels*BattleMath.Log(volume*volume*power/FullLoad);
        }

        // A one-second observation samples steady running. Only the mixer smooths starts and stops in real time.
        internal static float EngineDb(Person v)
        {
            if (!v.Mobile || v.Crew.Disabled || v.CrewLost) return float.NegativeInfinity;
            var spec=v.Team.Vehicle;
            if (v.Flight!=null) return !v.RotorTurning ? float.NegativeInfinity :
                spec.Airframe.SourceDb+(v.Airborne ? 0 : FlatPitchDb);
            float speed=Vector2.Distance(v.Position,v.Previous)/Skirmish.Step;
            float pivot=spec.Tracked ? Mathf.Abs(v.Turn)*spec.PivotRate*Mathf.Deg2Rad*spec.HalfTrack : 0;
            float pace=Mathf.Max(speed,pivot);
            float turn=spec.Tracked ? pivot : Mathf.Abs(v.Turn)*speed*.2f;
            float gas=Mathf.Clamp01((speed+turn)/spec.Speed);
            return EngineDb(spec,gas,pace<=IdleSpeed ? 0 : RunningPull(gas),Mathf.Clamp01(pace/spec.Speed),out _,out _);
        }

        // Salomons 2024, JASA 156, 2034–2044, eqs. 1–7 and tables I–II.
        // doi:10.1121/10.0030301. Returns sound exposure levels re 400 µPa²s
        // and positive phase in seconds. Free field, angle averaged. The
        // characteristic length for a muzzle comes from its propellant.
        internal static float MuzzleRadius(float kilograms,float soundSpeed) =>
            kilograms<=0 || soundSpeed<=0 ? 0 :
                .70f*BattleMath.CubeRoot(4.6e6f*kilograms/(1.2f*soundSpeed*soundSpeed));

        internal static (float a,float bass,float seconds) Loudness(float radius,float metres,float soundSpeed)
        {
            if (radius<=0 || soundSpeed<=0) return (float.NegativeInfinity,float.NegativeInfinity,0);
            float bulk=1.2f*soundSpeed*soundSpeed;
            float scaled=System.Math.Max(1.6f,metres/radius);
            float h=(float)System.Math.Sqrt(BattleMath.Log(scaled));
            float pressure=.38f*bulk/(scaled*h), t=.456f*radius/soundSpeed*h;
            // Friedlander energy per log frequency interval. Integrate
            // IEC 61672-1:2013 A weighting and the low band on the same grid.
            double a=0,bass=0;
            const double step=1.029302236643492; // 24 samples per octave
            for (double f=10*1.01454533494;f<20000;f*=step)
            {
                double x=2*System.Math.PI*f*t, u=f*f;
                double energy=x*x*x/((1+x*x)*(1+x*x));
                double gain=1.25892541179*12194*12194*u*u/((u+20.6*20.6)*(u+12194*12194));
                a+=energy*gain*gain/((u+107.7*107.7)*(u+737.9*737.9));
                if (f>=40 && f<120) bass+=energy;
            }
            double scale=pressure*pressure*t/1.6e-9*(4/System.Math.PI)*(.69314718056/24);
            return (Decibels*BattleMath.Log((float)(a*scale)),Decibels*BattleMath.Log((float)(bass*scale)),t);
        }
    }
}
