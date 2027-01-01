using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal readonly struct ParachuteFlare
    {
        // M127, FM 3-05.70 §19-19. Use the lower launch height and rated intensity.
        internal const float Loft=2, Burn=25, Height=200/Person.FootScale, Fall=2.1f/Person.FootScale;
        internal const float Candela=90000;
        internal static readonly Vector3 Bend=Vector3.up*(.5f*Shell.Gravity*Loft*Loft);
        internal readonly int Side, Tick;
        internal readonly Vector3 Launch, Open;

        internal ParachuteFlare(int side,int tick,Vector3 launch,Vector3 open) =>
            (Side,Tick,Launch,Open)=(side,tick,launch,open);

        internal float Age(float tick) => (tick-Tick)*Skirmish.Step-Loft;
        internal static float Strength(float age) =>
            Mathf.SmoothStep(0,1,age/.28f)*Mathf.SmoothStep(0,1,(Burn-age)/4);

        // The canopy catches at the ordered point. The wind carries the light with the star.
        internal Vector3 At(float age,FieldSize size) => age<0
            ? ShotPath.At(Launch,Open,Bend,1+age/Loft)
            : size.Clamp(Open.Ground()+Battlefield.Breeze.Ground()*(age*.3f)).World(Open.y-age*Fall);
    }

    internal sealed partial class Person
    {
        internal float FlareLight, LocalLux;
        // What lamps and fires alone gave him when they were last worked out.
        internal float LampLux;
        internal NightAid NightSight => Issue.Night(Team.Stats,Slot);
        internal bool FlashVisible(int tick) => tick<RevealUntil &&
            (!Team.Stats.Human || Launcher || Member.Sidearm.HandWeapon is not (Weapon.Rifle or Weapon.Marksman) || !PersonalWeapon.Quiet);
        internal float LightShare(int tick) => Team.Field.SightShare(tick,LocalLux+(FlashVisible(tick) ? Laws.FlashLux : 0));
    }

    public sealed partial class Battlefield
    {
        // Each survey can derive the same light without asking about a single hidden unit.
        [LanLocal("Sun and moon from the district and clock")]
        (int tick,float lux,float share) sky=(int.MinValue,0,0);
        internal float SightShare(int tick,float localLux=0)
        {
            if (sky.tick!=tick)
            {
                float hour=Vale.Hour(Layout.Id,tick*Skirmish.Step);
                float height=BattleMath.Asin(Vale.Sun(Layout.Id,hour).y)*Mathf.Rad2Deg;
                float lux=Laws.Daylight(height).ground+Laws.Moonlit.ground;
                sky=(tick,lux,Laws.SightShare(lux));
            }
            return localLux>0 && sky.share<1 ? Laws.SightShare(sky.lux+localLux) : sky.share;
        }
    }

    public sealed partial class Vale
    {
        // An eight-minute day and four-minute night. The clock starts in this land's
        // morning and runs on the same time as wind and waves.
        internal const float Day=720, DaylightSeconds=480;
        internal static float Hour(District land,float seconds)
        {
            var field=Land.Of(land);
            float t=Mathf.Repeat(seconds+field.DayHour*(field.Morning-field.Dawn),Day);
            return t<DaylightSeconds ? field.Dawn+t/field.DayHour : Mathf.Repeat(field.Sunset+(t-DaylightSeconds)/field.NightHour,24);
        }

        // Seconds of real weather to a second of the match.
        internal static float Haste(District land,float seconds)
        {
            var field=Land.Of(land);
            return 3600/(field.Daytime(Hour(land,seconds)) ? field.DayHour : field.NightHour);
        }

        // The second of the match at which this land's clock first shows the hour.
        internal static float SecondOf(District land,float hour)
        {
            var field=Land.Of(land);
            float t=field.Daytime(hour) ? field.DayHour*(hour-field.Dawn) : DaylightSeconds+field.NightHour*Mathf.Repeat(hour-field.Sunset,24);
            return Mathf.Repeat(t-field.DayHour*(field.Morning-field.Dawn),Day);
        }
    }

    public sealed partial class Force
    {
        internal int NextFlare;
    }

    public sealed partial class Skirmish
    {
        internal const int LightCost=20, LightRange=120;
        internal static readonly float LightRadius=Mathf.Sqrt(Laws.LightPool(ParachuteFlare.Height,ParachuteFlare.Candela));
        internal readonly Illumination Light;
        internal List<ParachuteFlare> Flares => Light.Flares;
        internal sealed class Illumination
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            [LanLocal("Fixed lamp locations from the layout, minus cleared posts")]
            readonly List<Vale.Prop> lamps=new();
            [LanLocal("Index in the map's clearance log used to refresh lamps")]
            int cleared;

            internal Illumination(Skirmish game)
            {
                this.game=game;
                foreach (var prop in game.Map.Layout.props)
                    if (Powered(game.Map.Layout,prop)) lamps.Add(prop);
            }

            // EN 13201 class P3, 7.5 lux below the head (Art/landmarks.py). Base porch lamps by eye.
            internal const float Street=400, Mast=7.3f, Porch=35, LitSquare=30;
            internal static bool Powered(Vale land,Vale.Prop prop) => prop.variety=="StreetLamp" &&
                System.Array.Exists(land.towns,town => (town.point-prop.Point).sqrMagnitude<LitSquare*LitSquare);
            internal static Vector2 Head(Vale.Prop post) =>
                Footprint.ToWorld(Vector2.down*(2.16f*post.size),post.Point,post.yaw);
            internal static Vector3 PorchAt(int side) => new(.6f+1.075f*side,2.33f,-4.18f);

            internal readonly List<ParachuteFlare> Flares=new(4);
            internal static bool LightHours(District land,int tick) => !Siltline.Land.Of(land).Daytime(Vale.Hour(land,tick*Skirmish.Step));

            internal string Order(Group unit,Vector2 at,bool apply)
            {
                // FieldOrder checks player ownership. The resident commander also uses this rule.
                if (unit?.Role!=Role.Line || !game.Able(unit)) return "Select an infantry squad";
                if (!LightHours(game.Map.Layout.Id,game.Ticks)) return game.Map.Layout.Land.Snows ? "Flares available from sunset to sunrise" : "Flares available from 18:00 to 06:00";
                if (!game.Map.Size.Inside(at)) return "Off the map";
                var team=game.Team(unit);
                var force=team.Company;
                if (game.ProtectedYard(force,at)) return YardNotice;
                if (team.Wiped || team.Isolated) return "This squad can't do it now";
                if (team.Work!=null || team.Garrison!=null || unit.Boarding!=null || team.AwaitingOrder(unit)) return Occupied;
                if (DistanceSquared(team.Position,at)>LightRange*LightRange) return Distant;
                if (game.Ticks<force.NextFlare) return NextFlare;
                if (force.Wants(LightCost) is string error) return error;

                var open=at.World(game.Map.Natural(at)+ParachuteFlare.Height);
                bool available=false;
                foreach (var p in team.People)
                {
                    if (!p.Mobile || p.Climbing || !p.HasTeamOrder || p.Pinned || p.Ducked || p.InCare || p.InPassage ||
                        p.Building!=null || p.Gunner || game.Ticks<p.DiveUntil || game.Ticks<p.ThrowUntil || game.Ticks<p.FireUntil) continue;
                    available=true;
                    var launch=p.Position.World(game.Map.Elevation(p.Position)+BodyHeight(game.Map,p,game.Ticks));
                    if (!ClearFlare(force,launch,open)) continue;
                    if (!apply) return null;
                    force.Supplies-=LightCost;
                    force.NextFlare=game.Ticks+45*Production.TicksPerSecond;
                    Flares.Add(new ParachuteFlare(team.Side,game.Ticks,launch,open));
                    game.Desk(team.Side).LogAt(game.Ticks,DeskUpdate.Info,unit.Call+" / Flare away",position:at,unit:unit.Id);
                    return null;
                }
                return available ? "Something is in the way of the flare" : UnderFire;
            }

            // As in the gun preview, use only the roofs of sites it has seen and never probe hidden vehicles.
            bool ClearFlare(Force force,Vector3 launch,Vector3 open)
            {
                var path=ShotPath.Toss(game.Map,launch,open,ParachuteFlare.Bend,skipServices:true);
                if (!path.Passed) return false;
                var from=launch.Ground();
                var to=open.Ground();
                foreach (var owner in game.sides)
                foreach (var site in owner.Sites)
                {
                    if (site.Host!=null || !site.SeenBy(force.Side)) continue;
                    var roof=game.Map.ServiceCover(site,owner.Faction);
                    if (Battlefield.DistanceToLine(site.Position,from,to)<=roof.Radius &&
                        path.Trace(roof,launch,open)) return false;
                }
                return true;
            }

            // Each lamp asks for a clear line to every man near it. Five times a second is enough for that: a runner gets a metre
            // further in between, and they take turns, so no tick pays for all.
            const int LampInterval=4;
            [LanLocal("Worked out anew each tick")] readonly List<Person> due=new();

            void Shine(Vector2 at,float height,float candela,bool lamp=false,Structure from=null,float glass=0)
            {
                if (height<=0 || candela<=0) return;
                float pool=lamp ? Laws.Square(Laws.LampReach(candela,height)) : candela/Laws.Moon;
                foreach (var p in due)
                {
                    float d=DistanceSquared(at,p.Position);
                    if (d>=pool || p.Inside && !p.AtPost || p.Aboard || p.Team.Safe || p.Recovered) continue;
                    float lux=lamp ? Laws.LampLight(candela,height,d) : candela/(height*height+d);
                    if (lux>=Laws.Moon && game.Map.ClearSight(at,glass>0 ? glass : height,p.Aperture,BodyHeight(game.Map,p,game.Ticks),from,p.Inside ? p.Building : null))
                        p.LampLux+=lux;
                }
            }

            void GroundLights()
            {
                var map=game.Map;
                for (;cleared<map.Cleared.Count;cleared++)
                {
                    var gone=map.Cleared[cleared].prop;
                    if (gone.variety=="StreetLamp") lamps.RemoveAll(post=>post.Point==gone.Point);
                }
                // The light originates inside the casting. Start the ray on the glass below it (Art/landmarks.py).
                foreach (var post in lamps) Shine(Head(post),Mast*post.size,Street,true,glass:7.23f*post.size);
                foreach (var force in game.sides)
                    foreach (var site in force.Sites)
                        if (site.Plan.Base && site.Host==null && site.Powered)
                            for (int side=-1;side<=1;side+=2)
                            {
                                var porch=PorchAt(side);
                                Shine(Footprint.ToWorld(porch.Ground(),site.Position,site.Yaw),porch.y,Porch,true);
                            }
                foreach (var b in map.Structures)
                {
                    if (b.Embers>0 && !b.Cleared && b.FellAt is int fell)
                    {
                        var (age,heat,width)=StructureFire.Smoulder(b,game.Ticks-fell);
                        if (heat>0)
                        {
                            float top=b.Heap.Top;
                            Shine(b.Center,top+width,Laws.FlameCandela(width,heat*StructureFire.BreakThrough(age)),from:b);
                        }
                    }
                    if (b.Fire is not StructureFire fire) continue;
                    foreach (var vent in fire.Vents)
                    {
                        var mouth=StructureFire.Mouth(b,vent.post);
                        Shine(mouth.Ground(),mouth.y-map.SightBase(mouth.Ground(),b),
                            Laws.FlameCandela(b.PortHalfWidth(vent.post),fire.Flame(b,vent,game.Ticks)),from:b);
                    }
                }
                foreach (var p in game.people)
                {
                    if (p.Team.Vehicle==null || p.Team.Safe || p.Recovered || p.Cleared) continue;
                    bool wreck=p.Health==Condition.Dead;
                    if (!p.OnFire) continue;
                    float heat=wreck ? Laws.WreckHeat((game.Ticks-p.DamageTick)*Skirmish.Step,.5f) : 1;
                    Shine(p.Position,p.Team.Stats.Eye,Laws.FlameCandela(Routes.WreckSize(p.Team.Stats).y,heat));
                }
            }

            // All: everybody at once, for checks that set a scene by hand.
            internal void Step(bool all=false)
            {
                bool dark=game.Map.SightShare(game.Ticks)<1;
                due.Clear();
                foreach (var p in game.people)
                {
                    bool turn=all || (p.ScanTurn+game.Ticks)%LampInterval==0;
                    if (!dark || turn) p.LampLux=0;
                    if (dark && turn) due.Add(p);
                }
                if (due.Count>0) GroundLights();
                foreach (var p in game.people) (p.FlareLight,p.LocalLux)=(0,p.LampLux);
                for (int i=Flares.Count-1;i>=0;i--)
                {
                    var flare=Flares[i];
                    float age=flare.Age(game.Ticks);
                    if (age>=ParachuteFlare.Burn) { Flares.RemoveAt(i); continue; }
                    if (age<=0) continue;
                    var star=flare.At(age,game.Map.Size);
                    var center=star.Ground();
                    float height=star.y-game.Map.Elevation(center), light=ParachuteFlare.Strength(age);
                    float pool=Laws.LightPool(height,ParachuteFlare.Candela*light);
                    foreach (var p in game.people)
                    {
                        float d=DistanceSquared(p.Position,center);
                        if (d>=pool || p.Inside || p.Aboard || p.Team.Safe || p.Recovered) continue;
                        float slant=height*height+d;
                        float exposure=light*height*height*height/(slant*Mathf.Sqrt(slant));
                        if (!game.Map.ClearSight(center,height,p.Position,BodyHeight(game.Map,p,game.Ticks))) continue;
                        p.FlareLight=Mathf.Max(p.FlareLight,exposure);
                        p.LocalLux+=ParachuteFlare.Candela*exposure/Laws.Square(height*Person.FootScale);
                    }
                }
            }

            internal void State(ref LanHash h)
            {
                foreach (var force in game.sides)
                    if (force.NextFlare>game.Ticks) { h.Add(force.Side); h.Add(force.NextFlare); }
                h.Add(Flares.Count);
                foreach (var flare in Flares)
                {
                    h.Add(flare.Side); h.Add(flare.Tick); h.Add(flare.Launch); h.Add(flare.Open);
                }
                // The next movement scan reads the previous combat sample.
                foreach (var p in game.people)
                    if (p.LocalLux>0 || p.FlareLight>0 || p.LampLux>0) { h.Add(p.Key); h.Add(p.FlareLight); h.Add(p.LocalLux); h.Add(p.LampLux); }
            }
        }
    }
}
