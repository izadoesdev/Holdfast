using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        void WeatherNotice(int before)
        {
            if (before==Game.Ticks || Root!=Panel.Field || Training.Active) return;
            // A minute's warning of the dark and of the light, to plan with.
            int ahead=Production.TicksPerSecond*60;
            bool dark=Skirmish.Illumination.LightHours(Game.Map.Layout.Id,Game.Ticks+ahead);
            if (dark!=Skirmish.Illumination.LightHours(Game.Map.Layout.Id,before+ahead))
                Notify(dark ? "Dusk in a minute · Sight will shorten" : "Dawn in a minute · Sight will return",true);
            var then=Game.Map.WeatherAt(before);
            var now=Game.Map.WeatherAt(Game.Ticks);
            if (now.Approaching && (!then.Approaching || before==0))
            {
                Sounds?.Report(DeskUpdate.DustWall,Game.Map.Size.Center);
                Notify($"Dust wall on the {Group.Compass[Group.Octant(-Siltline.Weather.Wind)]} horizon · {Mathf.CeilToInt(now.Arrival)} s",true);
                Voices?.DustWall();
            }
            else if (now.Grounded && (!then.Grounded || before==0))
                Notify(now.Dust ? "Dust wall · Aircraft returning" : "Morning fog · Flights grounded",true);
            else if (then.Grounded && !now.Grounded)
                Notify(now.Dust ? "Dust clearing · Flights open" : "Fog lifting · Flights open",true);
            else if (now.Grounded && !Game.Map.WeatherAt(Game.Ticks+ahead).Grounded && Game.Map.WeatherAt(before+ahead).Grounded)
                Notify(now.Dust ? "Dust clearing in a minute · Flights will open" : "Fog lifting in a minute · Flights will open",true);
        }
    }
}
