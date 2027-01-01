using UnityEngine;

namespace Siltline
{
    // One public visibility for the whole field. Neither the order of observation nor a replay consumes a draw.
    internal readonly struct Weather
    {
        internal const string FlightHold="Flights grounded by poor visibility";
        // The draw that staged pictures of a storm are made with.
        internal const int Staged=int.MinValue;
        internal const float Warning=60, Speed=40*1609.344f/3600;
        // A game scale: how long fog keeps its full thickness. By the day clock alone it would thin from the first step
        // and be gone before anybody meets. A dust wall takes as long as the wind needs to carry it over.
        internal const float FogStays=240;
        internal static readonly Vector2 Wind=Battlefield.Breeze.Ground().normalized;
        internal readonly float Visibility, Arrival;
        internal readonly bool Dust;
        internal float Sight => Visibility/Person.FootScale;
        internal bool Grounded => Sight<Sortie.Radius;
        internal bool Approaching => Dust && Arrival>0 && Arrival<=Warning;

        // Seconds the front takes over the whole field.
        internal static float Crossing(Vale layout) => Vector2.Dot(Wind,layout.Size.Center*2)/Speed;

        // A storm is chosen before the first step: the weather of the land stands over the field from the start.
        internal Weather(Vale layout,int seed,int tick,bool storm=false,Sky sky=Sky.Drawn)
        {
            var land=layout.Land;
            Visibility=land.Visibility;
            Dust=land.Desert;
            Arrival=float.PositiveInfinity;
            uint draw=PersonalKit.MixKey(unchecked((uint)seed));
            if (!storm && (sky==Sky.Clear || sky==Sky.Drawn && draw>>30!=3)) return;
            float seconds=tick*Skirmish.Step, timing=(draw&65535)/65535f;
            float minimum=Mathf.Lerp(100,200,((draw>>16)&16383)/16384f);
            float share;
            if (Dust)
            {
                float crossing=Crossing(layout);
                Arrival=(storm ? -crossing : Warning+timing*crossing)-seconds;
                // A leading edge, one field under dust and a trailing edge, all carried by the same wind.
                share=Mathf.SmoothStep(0,1,Mathf.Min(-Arrival/crossing,3+Arrival/crossing));
            }
            else
            {
                float lift=Vale.SecondOf(land.Id,land.Morning+1+timing);
                share=Mathf.SmoothStep(1,0,(seconds-FogStays)/lift);
                minimum*=2;
            }
            // The obscured share adds extinction, not metres of visibility.
            if (share>0) Visibility=1/Mathf.Lerp(1/Visibility,1/minimum,share);
        }
    }

    public sealed partial class Battlefield
    {
        [LanLocal("Forecast derived from the fingerprinted match seed, weather choice, opening, district and tick")]
        (int seed,bool storm,Sky sky,int tick,Weather value) forecast;

        internal void SetWeather(int seed,Sky sky,bool storm=false) => forecast=(seed,storm,sky,int.MinValue,default);

        internal float SightLimit(int tick,float reach) => Mathf.Min(reach,WeatherAt(tick).Sight);

        // The shortest sight in the wall that is coming or here, for the picture of its face.
        internal float WorstSight(int tick) => new Weather(Layout,forecast.seed,
            tick+Mathf.RoundToInt((WeatherAt(tick).Arrival+1.5f*Weather.Crossing(Layout))/Skirmish.Step),forecast.storm,forecast.sky).Sight;

        internal Weather WeatherAt(int tick)
        {
            if (forecast.tick!=tick || forecast.value.Visibility==0)
                forecast=(forecast.seed,forecast.storm,forecast.sky,tick,new Weather(Layout,forecast.seed,tick,forecast.storm,forecast.sky));
            return forecast.value;
        }
    }
}
