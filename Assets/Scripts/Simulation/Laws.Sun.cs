using UnityEngine;

namespace Siltline
{
    internal static partial class Laws
    {
        // The way to the sun: x east, y up, z north. Latitude and declination in degrees, the hour by the sun.
        internal static Vector3 SunAt(float latitude,float declination,float hour)
        {
            float p=latitude*Mathf.Deg2Rad, d=declination*Mathf.Deg2Rad, turn=(hour-12)*15*Mathf.Deg2Rad;
            float over=BattleMath.Cos(d)*BattleMath.Cos(turn);
            return new(-BattleMath.Cos(d)*BattleMath.Sin(turn),
                BattleMath.Sin(p)*BattleMath.Sin(d)+BattleMath.Cos(p)*over,
                BattleMath.Cos(p)*BattleMath.Sin(d)-BattleMath.Sin(p)*over);
        }

        // The hour after noon at which the sun has come down to this height, in degrees. It stood as high as long before noon.
        // A winter sun that never climbs so high is asked for at its highest, at noon, and one that never sinks so low at midnight.
        internal static float HourAt(float latitude,float declination,float height)
        {
            float p=latitude*Mathf.Deg2Rad, d=declination*Mathf.Deg2Rad;
            return 12+BattleMath.Acos(Mathf.Clamp((BattleMath.Sin(height*Mathf.Deg2Rad)-BattleMath.Sin(p)*BattleMath.Sin(d))/
                (BattleMath.Cos(p)*BattleMath.Cos(d)),-1,1))*Mathf.Rad2Deg/15;
        }

        // How many times the air overhead a ray crosses at this height above the horizon in degrees
        // (Kasten and Young).
        static float AirMass(float height) =>
            1/(BattleMath.Sin(height*Mathf.Deg2Rad)+.50572f*BattleMath.Pow(height+6.07995f,-1.6364f));

        internal const float SunDiameterDegrees=.53f;

        // Lux of a clear day: the sun on a face turned to it, the open sky on level ground, and both on level ground.
        // US Naval Observatory by day, Explanatory Supplement from sunset to the end of civil twilight. Below that the
        // curve runs on as steeply as it ends. Haze takes this much out of the ray for each air mass it crosses and
        // gives it back from the whole sky. By eye, so that the shade of the accepted noon stays.
        const float Veil=.04f, GreenDepth=.21f;
        internal static (float sun,float sky,float ground) Daylight(float height)
        {
            float mass=AirMass(Mathf.Max(height,0)), up=BattleMath.Sin(Mathf.Max(height,0)*Mathf.Deg2Rad);
            float sky=3866*BattleMath.Exp(-.042f*mass)*(1+(height+90)*Mathf.Deg2Rad*up);
            if (height<=0)
            {
                float x=Mathf.Max(height,-6)/90;
                sky*=BattleMath.Exp((21.81f*x-258.11f*x*x-858.36f*x*x*x)*2.302585f);
                if (height<-6) sky*=BattleMath.Exp(1.147f*(height+6));
                return (0,sky,sky);
            }
            // The disc is half a degree wide and sets bit by bit.
            float sun=133775*BattleMath.Exp(-GreenDepth*mass)*Mathf.Clamp01(height/SunDiameterDegrees), left=BattleMath.Exp(-Veil*mass);
            float ground=sun*up+sky;
            return (sun*left,ground-sun*left*up,ground);
        }

        // Moonlight is sunlight that comes through the same air. The full moon overhead gives Laws.Moon on level ground.
        internal static readonly float MoonShare=Moon/Daylight(90).ground;
        internal static (float sun,float sky,float ground) Moonlight(float height)
        {
            var (sun,sky,ground)=Daylight(height);
            return (sun*MoonShare,sky*MoonShare,ground*MoonShare);
        }

        // Air takes blue light out of the sun's rays before red. Shares of red, green and blue left at this height
        // for each that is left at noon: Rayleigh scattering at 610, 550 and 465 nm and haze by Angstrom's 1.3.
        internal static Vector3 SunColour(float height,float noon)
        {
            float more=AirMass(Mathf.Max(height,0))-AirMass(noon);
            return new(BattleMath.Exp(-.162f*more),BattleMath.Exp(-GreenDepth*more),BattleMath.Exp(-.335f*more));
        }

        // What an eye among houses and vehicles adapts to with the sun at this height: half level ground, half faces turned
        // to the sun. The sky is brightest around the sun. By the CIE's standard clear sky such a face gets 1.13 times the
        // skylight of level ground at 59 degrees and 1.5 to 1.6 times with a low sun.
        internal static float Glare(float height)
        {
            var (sun,sky,ground)=Daylight(height);
            float up=BattleMath.Sin(Mathf.Max(height,0)*Mathf.Deg2Rad);
            return .5f*(ground+sun+(1.6f-.65f*up*up)*sky);
        }

        // Seen from above, walls only take the sunlight that the ground in their shade lacks. So however long the shadows,
        // what falls on the whole picture is the light of level ground. The factor keeps both lands' noon as accepted.
        internal static float FromAbove(float ground) => 1.2f*ground;

        // The accepted noon, and the moon, a few days before it is full. By eye, for a night that can be played: this share
        // of the moon's beam comes from everywhere, and its shadows let so much of the rest through.
        internal const float NoonHeight=59, MoonHeight=35, MoonSpread=.1f, MoonThrough=.35f;
        internal static readonly (float sun,float sky,float ground) Moonlit=Moonlight(MoonHeight); // the night of every battle
        internal static readonly float Noon=Daylight(NoonHeight).ground;

        // The picture keeps this power of the light the lens gets, a straight line in the logarithm of light. It is as steep
        // as makes the darkest open ground, in the shade of a house, as bright under the moon as on the darkest land at noon.
        // Then a man there stands out as well at both, on any screen and in any room. Brighter ground needs less light for that.
        internal const float DarkLand=.173f;
        internal static float Kept(float ground)
        {
            var day=Daylight(NoonHeight);
            var moon=Moonlit;
            float beam=moon.ground-moon.sky, shade=moon.sky+beam*(MoonSpread+(1-MoonSpread)*MoonThrough);
            return BattleMath.Log(ground/DarkLand*shade/moon.ground/(day.sky/day.ground))/BattleMath.Log(day.ground/moon.ground);
        }

        // How much of the colour of the light an eye takes up that looks at so many cd/m² in the open (CIECAM02).
        internal static float TakesUp(float luminance) => 1-BattleMath.Exp(-(luminance+42)/92)/3.6f;

        // A colour in linear light as an eye sees it that has gone this share of the way from taking `white` for white to
        // `light`. Bradford's transform: each kind of cone adapts for itself.
        internal static Color Whitened(Color colour,Color light,Color white,float share)
        {
            Vector3 c=Cones(colour), l=Cones(light), w=Cones(white);
            float even=(.2126f*light.r+.7152f*light.g+.0722f*light.b)/(.2126f*white.r+.7152f*white.g+.0722f*white.b);
            for (int i=0;i<3;i++) c[i]*=1+share*(even*w[i]/l[i]-1);
            return new(2.53818f*c.x-1.29334f*c.y-.04031f*c.z,-.14578f*c.x+1.11647f*c.y-.02233f*c.z,
                -.04223f*c.x-.07162f*c.y+1.02254f*c.z);

            static Vector3 Cones(Color c) => new(.42266f*c.r+.49138f*c.g+.02739f*c.b,
                .05562f*c.r+.9616f*c.g+.02319f*c.b,.02135f*c.r+.08765f*c.g+.98071f*c.b);
        }

        // How far the lens opens when it gets this share of the light it was set for.
        internal static float Lens(float share,float kept) => BattleMath.Pow(share,kept-1);

        // How bright ground is drawn that gets as much lamplight as it has light at this hour. At the accepted noon that is 1.6,
        // by eye. At night 12 lux from a lamp then look as bright as Foundry's ground in the noon sun. A lux of moonlight is
        // drawn 2.5 to 3 times as bright, and by that measure ground under a lamp would outshine ground in the sun.
        internal static float Lamplit(float lux,float kept) => 1.6f*lux/Noon*Lens(lux/Noon,kept);

        // A room whose walls, floor and ceiling give back half of their light. All that comes in through its
        // openings lands somewhere on so many square metres and is thrown about until nothing is left (Sumpner). What each
        // square metre gets of it per lumen, on the first landing and with all that bounced after.
        const float RoomGives=.5f;
        internal static float FirstLight(float inside) => 1/inside;
        internal static float RoomLight(float inside) => 1/(inside*(1-RoomGives));

        // The share of the open sky that a floor sees through a square hole so many metres above it and so many aside (the
        // configuration factor of a rectangle for a point, Howell B-3, from its four corners).
        internal static float SkyThrough(float side,float height,float aside)
        {
            float half=.5f*side/height, away=aside/height;
            return 2*(Corner(half,away+half)-Corner(half,away-half));

            static float Corner(float x,float y)
            {
                float wide=Mathf.Sqrt(1+x*x), deep=Mathf.Sqrt(1+y*y);
                return (x/wide*BattleMath.Atan(y/wide)+y/deep*BattleMath.Atan(x/deep))/(2*Mathf.PI);
            }
        }

        internal const float GivenBack=.26f; // the share of its light that open ground gives back
    }
}
