using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // One clock for bleeding and treatment. See "Wounds and first aid" in FORMULAS.
        internal const int WoundClock=5;
        internal const int UnresponsiveLoss=40, FatalLoss=50;
        internal const float WoundedPace=.74f/1.28f; // Hsu table 2, early rehabilitation.
        internal enum Wound { Arm, Leg, Junction }

        // Culhane table 1, restricted to sites represented by the two major bleeding drills.
        // One draw per injury from immutable inputs. Reading a card must never roll the dice.
        internal static Wound WoundSite(int luck,int injuries)
        {
            const int arm=144687, leg=99872, junction=9049+10656+39275;
            uint draw=PersonalKit.MixKey(unchecked((uint)(luck*256+injuries)))%(arm+leg+junction);
            return draw<arm ? Wound.Arm : draw<arm+leg ? Wound.Leg : Wound.Junction;
        }

        // Vega fig. 3C/D and Sussman fig. 3. Constant trainer flows, mL/min.
        internal static int Flow(Wound site) => site switch
        {
            Wound.Arm => 245,
            Wound.Leg => 265,
            _ => 500
        };

        const int MlPerKg=70, AdultKg=70, TicksPerMinute=60*Production.TicksPerSecond;
        internal static float BloodLoss(Wound site,int ticks) =>
            Shed(site,ticks)/(MlPerKg*AdultKg);
        // The same in mL, for the ground it falls on.
        internal static float Shed(Wound site,int ticks) =>
            (float)ticks*Flow(site)*WoundClock/TicksPerMinute;

        // How far a pool reaches, in metres. On hard ground it lies a few millimetres deep. Sand drinks it (Green and Ampt):
        // weight and the pull of dry pores draw it down, so it stops spreading where as much sinks in as flows.
        const float PoolDeep=.003f, SandDrinks=.1178f/3600/4, SandPull=.0495f*.417f;
        internal static float PoolReach(Wound site,float ml,bool sand)
        {
            float volume=ml*1e-6f, area=volume/PoolDeep;
            if (sand)
            {
                // flow = drinks × (area + pull × area² / volume)
                float flow=Flow(site)*1e-6f/60, half=volume/(2*SandPull);
                area=Mathf.Min(area,Mathf.Sqrt(half*half+volume*flow/(SandDrinks*SandPull))-half);
            }
            return Mathf.Sqrt(area/Mathf.PI);
        }

        // First tick at or beyond the chosen loss. Gutierrez's reference adult weighs 70 kg.
        internal static int LossTicks(Wound site,int percent,int kg=AdultKg)
        {
            int rate=Flow(site)*WoundClock*100;
            return (MlPerKg*kg*percent*TicksPerMinute+rate-1)/rate;
        }

        // Pressure controls the loss before the dressing, tourniquet or packing is secure.
        internal static int PressureTicks(bool medical) =>
            Mathf.CeilToInt((medical ? 8f : 18f)*Production.TicksPerSecond/WoundClock);

        // Kabeer table 2. The first dressing held if a second application wasn't needed.
        const float Gauze=1-20f/57, Dressing=1-8f/47;
        internal const float DressingCredit=1-Gauze/Dressing;

        // Expected work with retries = seconds per attempt / probability of success.
        // A medic has a prepared kit. A lone walker holds his own dressing in place.
        internal static float AidSeconds(Wound site,Condition condition,bool medical,bool self=false)
        {
            if (condition==Condition.Injured)
                return (self ? 120 : 51.2f)/(self || medical ? Dressing : Gauze)/WoundClock;
            // Wang table 1, buddy in ordinary vs simulated conditions. Blix, case 2 for packing.
            float seconds=site switch
            {
                Wound.Arm => medical ? 39.36f/.9385f : 48.85f/.9230f,
                Wound.Leg => medical ? 74.32f/.8154f : 85.75f/.8462f,
                _ => 347/(28f/30)
            };
            return seconds/WoundClock;
        }

        // From the first hand on him until he is fit again.
        internal static float CareSeconds(Wound site,bool medical) =>
            AidSeconds(site,Condition.Unable,medical)+AidSeconds(site,Condition.Injured,medical);

        // He has to be reached with time left to establish pressure.
        internal static float RescueCost(int left,float travel,bool medical) =>
            travel<(left-PressureTicks(medical))*Skirmish.Step ?
                left*Skirmish.Step+travel : float.PositiveInfinity;

        // From half of them hurt or fallen a unit is no longer fit to fight (combat ineffective, FM 1-02.1: unit strength
        // below 50 %).
        internal static bool Worn(int lost,int all) => 2*lost>=all;

        // Order the existing emergency band between a guard out of ammunition (100) and reloading (120).
        internal static int AidPriority(in PersonReport p)
        {
            if (p.Condition!=Condition.Unable) return p.Condition==Condition.Injured ? 90 : 50;
            if (p.AidSeconds==0) return 100;
            int longest=LossTicks(Wound.Arm,FatalLoss)/Production.TicksPerSecond;
            return 100+19*Mathf.Clamp(longest-p.AidSeconds,0,longest)/longest;
        }
    }
}
