using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Siltline
{
    // Where an army camps: behind the title and the choice of a battle, and after one in the town that decided it.
    // With the place go the lens that looks at it, the second of the day, and one of two arrangements. What
    // stands there is placed in metres to the right of the lens and ahead of it, with a heading in degrees from
    // the lens's own.
    internal sealed class Camp
    {
        internal Vector2 Eye;
        internal float Bearing, Height=1.2f, Tilt=-3.51f, View=42, Second;
        // How far below the lens's own ground a man may stand before the page's words cover his legs.
        float drop=.2f;
        // A vehicle stands by the front end of the flank it turns to the lens, so that men and packs have
        // the same room beside and before every army's own. The camp goes on beside the picture: the shadow
        // of a second tank there falls on the ground before the lens.
        internal Vector3 Tank, Carrier, Support, Beside;
        internal Vector3[] Squad;
        // By their models, with their height above the ground. A pack is of the army's own make. The ground before the
        // lens stays empty: the page has its words there.
        internal (string thing,Vector4 place)[] Things;

        // On watch, and about to leave. The rest have set their packs down.
        internal const int Watch=5, Leaving=2;
        // The men stand at about this distance, and the lens is sharp there. What is far behind them spreads
        // over a circle of this share of the picture's height.
        internal const float Sharp=11, Softness=.0017f;
        // The widest flat view that still shows everything at its finest. Plants, stones and goods go by their own distance here.
        internal const float Fineness=14;
        internal const float Clear=25, Hazy=460, Horizon=900;

        // The tank turns its bow to the men. The watch looks out beside the carrier.
        static readonly Camp bow=new() {
            Tank=new(-.33f,9.55f,157), Carrier=new(4.62f,18.94f,207), Support=new(-4.75f,27.22f,118), Beside=new(-1.8f,4.3f,0),
            Squad=new Vector3[]{ new(2.15f,9.9f,250), new(3.18f,10.4f,218), new(1.04f,9.5f,72), new(-2.11f,12.22f,259), new(-2.11f,10.8f,195), new(4.7f,13.8f,330) },
            Things=new (string,Vector4)[]{
                ("Pack0",new(-1.4f,11.76f,255,0)), ("Pack1",new(-.69f,10.1f,241,0)), ("Pack0",new(2.89f,10.7f,200,0)),
                ("Pack1",new(.3f,10.6f,170,0)), ("Crate",new(.53f,10.5f,75,0)), ("Tin",new(2.78f,9.8f,30,0)) }
        };
        // The tank lies along the picture. The watch stands close by at the left.
        static readonly Camp broadside=new() {
            Tank=new(0,10.45f,150), Carrier=new(6.86f,19.44f,207), Support=new(-3.58f,24.39f,115), Beside=new(-1.8f,4.3f,0),
            Squad=new Vector3[]{ new(3.19f,10.3f,252), new(1.44f,10.4f,205), new(2.16f,9.8f,72), new(-2.34f,13.31f,252), new(-2.22f,12,188), new(-2.27f,10,256) },
            Things=new (string,Vector4)[]{
                ("Pack0",new(-1.58f,12.94f,248,0)), ("Pack1",new(-.48f,11.04f,234,0)), ("Pack0",new(1,10.7f,185,0)),
                ("Pack1",new(1.92f,11,165,0)), ("Crate",new(.11f,9.47f,320,0)), ("Tin",new(1.16f,9.9f,30,0)) }
        };

        // For the menu, and in every town, by its number on the land, the places for the evening after a battle in the order they are tried.
        // The camp itself goes up on the open ground nearest to them, whatever has been built or shot to pieces there since.
        static readonly Dictionary<District,(Camp[] title,Camp[][] towns)> lands=new(){
            [District.RedSalt]=(new[]{
                // Under the water tower, early in the morning.
                bow.Pitched(496,454,230,716),
                // The square of the salt town in the evening.
                broadside.Pitched(535,459,12,400)
            },new[]{
                new[]{ broadside.Evening(244,200,350), bow.Evening(322,312,130), broadside.Evening(196,272,120), bow.Evening(342,298,20) },
                new[]{ broadside.Evening(380,732,0), bow.Evening(320,752,30), broadside.Evening(318,811,150), broadside.Evening(364,876,120) },
                new[]{ bow.Evening(572,480,20), broadside.Evening(681,467,120), broadside.Evening(690,585,0), broadside.Evening(602,407,0), bow.Evening(708,524,10) },
                new[]{ broadside.Evening(832,197,350), bow.Evening(888,300,140), bow.Evening(808,224,120), broadside.Evening(940,224,350) },
                new[]{ broadside.Evening(992,828,130), bow.Evening(908,764,130), bow.Evening(956,676,30), broadside.Evening(1047,781,150) }
            }),
            [District.Foundry]=(new[]{
                // The market square with its clock tower and church in the evening, out of the high house's shadow.
                bow.Pitched(444,668,0,400),
                // The yard of the railway works, early in the morning, past the brick planters at its edge.
                broadside.Pitched(374.1f,282,255,4)
            },new[]{
                new[]{ bow.Evening(368,300,120), broadside.Evening(432,328,0), broadside.Evening(388,288,350), bow.Evening(384,278,20) },
                new[]{ broadside.Evening(456,692,0), bow.Evening(442,759,140), broadside.Evening(376,680,130), bow.Evening(408,696,30) },
                new[]{ bow.Evening(582,471,140), broadside.Evening(568,512,150), broadside.Evening(696,504,30), bow.Evening(584,496,0), broadside.Evening(620,528,150) },
                new[]{ broadside.Evening(859,391,140), bow.Evening(792,324,30), bow.Evening(878,270,350), broadside.Evening(822,328,20) },
                new[]{ bow.Evening(916,724,150), broadside.Evening(880,704,120), bow.Evening(860,692,20), broadside.Evening(860,740,130) }
            })
        };

        // Surveyed quarters have an open centre. Stand the vehicles across it and look in from its edge.
        static (Camp[] title,Camp[][] towns) Places(Vale layout)
        {
            if (lands.TryGetValue(layout.Id,out var camps)) return camps;
            var towns=Array.ConvertAll(layout.towns,p=>new[]{
                bow.Evening(p.x,p.y-15,0), broadside.Evening(p.x,p.y+15,180)
            });
            var west=layout.towns[1].point;
            var east=layout.towns[3].point;
            return lands[layout.Id]=(new[]{
                bow.Pitched(west.x-15,west.y,90,716), broadside.Pitched(east.x+15,east.y,270,400)
            },towns);
        }

        // The menu shows the two places in turn, each time it opens anew.
        internal static Camp Of(Battlefield map,int visit=0)
        {
            if (menu.map!=map || menu.visit!=visit)
            {
                var title=Places(map.Layout).title;
                menu=(map,visit,title[visit%title.Length].Settled(map));
            }
            return menu.camp;
        }
        static (Battlefield map,int visit,Camp camp) menu;

        internal static IEnumerable<Camp> In(Battlefield map,int town,params Assignment[] works) =>
            Places(map.Layout).towns[town].Select(camp=>camp.Settled(map,works));

        // The first place where the battle left nothing in the way, or the one with the least of it.
        internal static Camp After(Skirmish game,int town)
        {
            var works=game.Armies.SelectMany(army=>army.Works).ToArray();
            Camp best=null;
            int least=int.MaxValue;
            foreach (var camp in In(game.Map,town,works))
            {
                int blocked=camp.Blocked(game.Map,works);
                if (blocked<least) (best,least)=(camp,blocked);
                if (least==0) break;
            }
            return best;
        }

        // Every metre around a place, the nearest first.
        const int Stroll=30;
        static readonly Vector2[] steps=(from z in Enumerable.Range(-Stroll,2*Stroll+1) from x in Enumerable.Range(-Stroll,2*Stroll+1)
            let step=new Vector2(x,z) where step.magnitude<=Stroll orderby step.sqrMagnitude select step).ToArray();

        // The same camp on the nearest open ground, or where it was if there is none.
        Camp Settled(Battlefield map,params Assignment[] works)
        {
            var camp=Copy();
            foreach (var step in steps)
            {
                camp.Eye=Eye+step;
                if (camp.InSight(map) && camp.Blocked(map,works)==0) return camp;
            }
            return this;
        }

        // No tree, stack or house between the lens and the men, the tank or the carrier, none where the vehicles stand, and no man down a slope.
        bool InSight(Battlefield map)
        {
            float lowest=map.Natural(Eye)-drop;
            foreach (var man in Squad) if (map.Natural(At(man))<lowest || !Open(man)) return false;
            return Open(Tank) && Open(Carrier) && Drives(Tank) && Drives(Carrier) && Drives(Support);

            // Each army brings its own vehicles, from a jeep to a rocket truck. Any of them has its middle on ground that wheels take.
            bool Drives(Vector3 place)
            {
                for (float back=2;back<=7;back+=.5f)
                    for (float wide=2.2f;wide<=3.9f;wide+=.8f)
                        if (!map.Routes.Free(Middle(place,new Bounds(Vector3.zero,new(wide,2.5f,2*back))),Travel.Wheel)) return false;
                return true;
            }
            bool Open(Vector2 place)
            {
                for (float d=1,far=place.magnitude;d<far;d+=.25f)
                    if (!map.Routes.Free(At(place*(d/far)),Travel.Foot)) return false;
                return true;
            }
        }

        // Ground that a man can walk on is taken all the same by a wreck, by tank traps and by a building site.
        internal int Blocked(Battlefield map,params Assignment[] works)
        {
            // A hull as long as the longest tank, a man, and the ground the lens looks across.
            var hull=new Bounds(Vector3.zero,new(3.4f,2.5f,8));
            var needed=new[]{ Tank,Carrier,Support,Beside }.Select(place=>(at:Middle(place,hull),reach:3f))
                .Concat(Squad.Select(place=>(at:At(place),reach:.6f)))
                .Concat(Enumerable.Range(0,4).Select(i=>(at:At(new(0,2*i)),reach:1f)));
            return needed.Count(spot=>!map.ClearPlot(spot.at,spot.reach) ||
                map.Routes.Wrecks.Any(wreck=>Vector2.Distance(wreck.At,spot.at)<spot.reach+3) ||
                map.Defences.Any(line=>Battlefield.DistanceToLine(spot.at,line.a,line.b)<spot.reach+1) ||
                works.Any(work=>work.Away(spot.at)<spot.reach+1));
        }

        internal Camp Copy() => (Camp)MemberwiseClone();
        Camp Pitched(float x,float y,float bearing,float second)
        {
            var camp=Copy();
            (camp.Eye,camp.Bearing,camp.Second)=(new(x,y),bearing,second);
            return camp;
        }

        // Low sun from the left, as the arrangements want it, or everything the other way round. The page leaves less
        // of the picture than the title does and covers the ground right before the lens. So this one is wider, and
        // the camp stands in the middle of what is left, with the longest gun and the last man in sight.
        Camp Evening(float x,float y,float bearing)
        {
            const float sun=255;
            var camp=Pitched(x,y,bearing,400);
            (camp.View,camp.Tilt,camp.drop)=(46,-1.5f,.6f);
            bool turned=Mathf.DeltaAngle(bearing,sun)>=0;
            Vector4 Put(Vector4 place) => turned ? new(.9f-place.x,place.y,360-place.z,place.w) : new(place.x-.3f,place.y,place.z,place.w);
            (camp.Tank,camp.Carrier,camp.Support,camp.Beside)=(Put(Tank),Put(Carrier),Put(Support),Put(Beside));
            camp.Squad=Array.ConvertAll(Squad,place=>(Vector3)Put(place));
            camp.Things=Array.ConvertAll(Things,thing=>(thing.thing,Put(thing.place)));
            return camp;
        }

        // The vehicle each army is known for beside its tank and its carrier.
        internal static Role Escort(Faction army) => army switch
        {
            Faction.Frontier=>Role.Katyusha, Faction.FreeTowns=>Role.Warden, Faction.China=>Role.Sokol, Faction.Union=>Role.Himars
        };

        internal Vector2 Toward(float heading) => (Quaternion.Euler(0,Bearing+heading,0)*Vector3.forward).Ground();
        internal Vector2 At(Vector3 place) => Eye+Toward(90)*place.x+Toward(0)*place.y;

        // The middle of a hull that has the front end of its near flank there. A model looks along its own -Z.
        internal Vector2 Middle(Vector3 corner,Bounds hull)
        {
            var (at,side)=(At(corner),Toward(corner.z+90));
            return at+Toward(corner.z)*hull.min.z+side*(Vector2.Dot(side,at-Eye)<0 ? -hull.extents.x : hull.extents.x);
        }
    }

    // The camp is drawn by the field's own hands and stands on its ground, but the battle knows nothing
    // of it: its people are in no roster, take no orders and live by a clock of their own.
    public sealed partial class FieldView
    {
        // Paint keys from here down name an army, whoever fights.
        internal const int Livery=-16;

        sealed class Encampment
        {
            public Camp Site;
            public Faction Army;
            public Section Squad;
            public (Profile unit,Faction army)[] Display;
            public int Team;
            public int[] Bays;
            public readonly List<(Figure body,Motion pose)> Vehicles=new(4);
            public readonly List<Figure> Men=new(6);
            public readonly List<GameObject> Things=new(16);
            public float Clock;
            public float Seen;
        }

        Encampment camp, coming;
        IEnumerator<bool> raising;
        Material sky;
        static readonly int Drift=Shader.PropertyToID("_Drift");
        // An army that has no part in this battle has been here. Its models are still loaded.
        internal bool Guests { get; private set; }
        internal Faction? Camped => camp?.Army;
        internal bool CustomCamp => camp?.Display!=null;

        internal bool CampPoint((Profile unit,Faction army)[] display,int index,out Vector3 point)
        {
            point=default;
            if (camp==null || camp.Seen==0 || camp.Display!=display) return false;
            if (index==camp.Team) point=camp.Men[0].Body.position+Vector3.up*2;
            else
            {
                int bay=Array.IndexOf(camp.Bays,index);
                if (bay<0) return false;
                var body=camp.Vehicles[bay].body;
                point=body.Body.position+Vector3.up*Chassis(display[index].unit.ModelFor(display[index].army)).Hull.max.y;
            }
            return true;
        }
        // Nobody of the battle is around while an army camps. What can no longer walk or drive stays where it is.
        internal bool AtCamp => camp!=null || coming?.Display!=null;
        internal bool Deserted => AtCamp && !showSurvivors;
        bool showSurvivors;

        // Asked for on every frame of the scene. True once this army stands there. A new one is put
        // together out of sight, a few bodies a frame, and only then takes the place of the last, or of the
        // battle's own people when the lens is ready for it.
        internal bool Pitch(Camp site,Faction army,bool open=true,(Profile unit,Faction army)[] display=null)
        {
            const double share=3;
            if (camp!=null && camp.Site==site && camp.Army==army && camp.Display==display)
            {
                Clear(ref coming);
                return true;
            }
            if (coming==null || coming.Site!=site || coming.Army!=army || coming.Display!=display)
            {
                Clear(ref coming);
                if (display!=null || CustomCamp) Clear(ref camp);
                coming=new Encampment { Site=site, Army=army, Display=display };
                raising=Raise(coming).GetEnumerator();
            }
            long start=Timings.Wall;
            while (raising.MoveNext())
                if (!raising.Current || (Timings.Wall-start)*Timings.ToMs>share) return false;
            if (!open) return false;
            Clear(ref camp);
            (camp,coming)=(coming,null);
            Present(float.PositiveInfinity);
            return true;
        }

        // The camp comes into sight as any contact does, so many seconds after the lens has passed the place where the
        // battle's people part. Before that it is out of sight, and the field as deserted as it was.
        internal void Present(float seconds,bool survivors=false)
        {
            showSurvivors=survivors;
            float seen=Mathf.Clamp01(FadeIn*seconds);
            if (camp==null || camp.Seen==seen) return;
            camp.Seen=seen;
            foreach (var (body,_) in camp.Vehicles) Reveal(body);
            foreach (var man in camp.Men) Reveal(man);
            foreach (var thing in camp.Things) thing.SetActive(seen>0);
            void Reveal(Figure body)
            {
                Show(body,seen>0);
                Opacity(body,seen);
            }
        }

        internal void Strike()
        {
            Clear(ref coming);
            Clear(ref camp);
            if (RenderSettings.skybox==sky) RenderSettings.skybox=null;
            Object.Destroy(sky);
        }

        static void Clear(ref Encampment camp)
        {
            if (camp==null) return;
            foreach (var (body,_) in camp.Vehicles) DestroyFigure(body);
            foreach (var man in camp.Men) DestroyFigure(man);
            foreach (var thing in camp.Things) Object.Destroy(thing);
            camp=null;
        }

        // Step by step. False: there is nothing to do until the disk has delivered.
        IEnumerable<bool> Raise(Encampment camp)
        {
            var (site,army)=(camp.Site,camp.Army);
            int paint=Livery-(int)army, key=7302+102*(int)army;
            // Show only the squad and ground vehicles that fit the surveyed camp positions.
            (Profile unit,Faction army)[] yard=camp.Display ?? new[] { (Profile.Find(Role.Line),army), (Profile.Find(Role.Tank),army),
                (Profile.Find(Role.IFV),army), (Profile.Find(Camp.Escort(army)),army), (Profile.Find(Role.Tank),army) };
            var places=new[] { site.Tank,site.Carrier,site.Support,site.Beside };
            camp.Bays=Enumerable.Range(0,yard.Length).Where(i=>!yard[i].unit.Human && !yard[i].unit.Helicopter)
                .Take(places.Length).ToArray();
            camp.Team=Array.FindIndex(yard,p=>p.unit.Human);
            if (camp.Team>=0)
            {
                camp.Squad=new Section(0,1,yard[camp.Team].unit,"",site.At(site.Squad[0]),-1,game.Map,key,null,army);
                game.Map.Residents.Remove(camp.Squad);
            }
            var squad=camp.Squad;
            var people=(squad?.People ?? Array.Empty<Person>()).Take(site.Squad.Length);
            Guests|=!game.Armies.Any(force=>force.Faction==army);
            var things=site.Things.Where(t=>camp.Display==null || !t.thing.StartsWith("Pack")).Select(t =>
                (model:t.thing.StartsWith("Pack") ? squad.Stats.SkinFor(army)+t.thing : t.thing,t.place)).ToArray();

            // The disk brings models and paint beforehand. What it has brought, the calls below get at once.
            var models=new HashSet<string>();
            foreach (int i in camp.Bays) models.Add(yard[i].unit.ModelFor(yard[i].army));
            foreach (var man in people)
            {
                models.Add(man.Member.ModelFor(army));
                models.Add(man.Member.UniformFor(army,squad.Stats.Family,man.Slot).skin);
            }
            var asked=new List<ResourceRequest>();
            foreach (var model in models) asked.Add(Resources.LoadAsync<GameObject>("Field/Models/"+model));
            while (!asked.TrueForAll(static r=>r.isDone)) yield return false;
            var paints=new HashSet<string>();
            foreach (var model in asked)
                foreach (var part in ((GameObject)model.asset).GetComponentsInChildren<Renderer>(true))
                    foreach (var material in part.sharedMaterials)
                    {
                        if (material && PaintOf(material,army) is string own) paints.Add(own);
                        if (material && part is SkinnedMeshRenderer)
                            foreach (string dye in MoreDyes) paints.Add("Field/Materials/"+material.name+dye);
                    }
            foreach (var own in paints) asked.Add(Resources.LoadAsync<Material>(own));
            foreach (var (model,_) in things) asked.Add(Resources.LoadAsync<GameObject>("Field/Models/"+model));
            while (!asked.TrueForAll(static r=>r.isDone)) yield return false;

            foreach (int i in camp.Bays)
            {
                var (profile,equipment)=yard[i];
                var place=places[camp.Vehicles.Count];
                var hull=Chassis(profile.ModelFor(equipment)).Hull;
                yield return true;
                var body=Create(profile,Livery-(int)equipment,key+50+camp.Vehicles.Count);
                Show(body,false);
                camp.Vehicles.Add((body,new Motion(site.Middle(place,hull),site.Toward(place.z),0,Freight.Homebound,loaded:false,idle:true)));
                yield return true;
            }
            foreach (var man in people)
            {
                var skin=man.Member.UniformFor(army,squad.Stats.Family,man.Slot).skin;
                var outfit=Uniform(skin);
                Individual.Prepare(outfit.near);
                Individual.Prepare(outfit.far);
                yield return true;
                var place=site.Squad[camp.Men.Count];
                if (man.Slot is not (Camp.Watch or Camp.Leaving)) man.DropPack();
                man.Previous=man.Position=site.At(place);
                man.Facing=man.PreviousFacing=site.Toward(place.z);
                var figure=Register(man.Member,man.Key,man.Kit);
                BindModel(figure,man.Member,paint,squad.Stats.Family,man.Slot,skin);
                figure.Leads=man==squad.Leader;
                Show(figure,false);
                camp.Men.Add(figure);
                yield return true;
            }
            // They have been here for a while, and one of them smokes.
            int tick=0;
            while (squad!=null && squad.Smoker==null && tick<2000) squad.BreakStep(++tick,true);
            camp.Clock=tick*Skirmish.Step;
            foreach (var (model,place) in things)
            {
                var body=Finished(model,site.At(place),site.Bearing+place.z,paint);
                body.position+=Vector3.up*place.w;
                body.gameObject.SetActive(false);
                camp.Things.Add(body.gameObject);
                yield return true;
            }
        }

        void DrawCamp(float phase,float dt)
        {
            if (FieldCamera.Above(displayed))
            {
                if (sky && RenderSettings.skybox==sky) RenderSettings.skybox=null;
                return;
            }
            if (!sky)
            {
                sky=new Material(Resources.Load<Shader>("Field/Sky"));
                sky.SetTexture("_Turbulence",effects.turbulence);
            }
            if (RenderSettings.skybox!=sky) RenderSettings.skybox=sky;
            // The distant sky moves with the wind, never with the orbit of the lens.
            var breeze=Battlefield.Breeze.Ground();
            var gone=.0008f*phase*breeze+new Vector2(.41f,.33f)-.0159f*(camp?.Site.Eye ?? game.Map.Size.Center);
            breeze.Normalize();
            sky.SetVector(Drift,new(gone.x,gone.y,breeze.x,breeze.y));
            // Nobody moves out of sight. A tank would put on its tracks there, and press its shadow into the ground.
            if (camp is not { Seen:>0 }) return;
            int before=(int)(camp.Clock/Skirmish.Step);
            camp.Clock+=dt;
            int tick=(int)(camp.Clock/Skirmish.Step);
            float fraction=camp.Clock/Skirmish.Step-tick;
            while (camp.Squad!=null && before<tick) camp.Squad.BreakStep(++before,true);
            foreach (var (body,pose) in camp.Vehicles)
                Animate(body,pose,Sample(body,pose).y,phase,dt,false);
            for (int i=0;i<camp.Men.Count;i++)
            {
                var pose=new Motion(camp.Squad.People[i],fraction,tick,forView:true);
                Animate(camp.Men[i],pose,Sample(camp.Men[i],pose).y,phase,dt,false);
            }
        }
    }

    public sealed partial class FieldGame
    {
        // How long the lens takes from the last look at a battle down to the winner's camp, and how much of the way
        // is behind it when the battle's own people go. None of the battle's smoke is older than the last.
        const float Descent=2.4f, Parting=.45f, Aftermath=120;

        internal BattleReport Report { get; private set; }
        Camp evening;
        // The share of the way down the lens has behind it. A review takes it back up. A key or a click asks for the rest at once.
        float way;
        // Smoke can age by two minutes on the report, even when the replay ended mid-battle.
        float aftermath;
        internal float PictureFraction => (Root==Panel.Report && !OnCourse ? aftermath : remainder)/Skirmish.Step;
        // How near the lens is to the field: not at all while the camp is in sight, all of it once it is there.
        internal float Aloft => Mathf.InverseLerp(Parting,0,way);
        bool hurry;
        // The deciding moment stays in the lens this long, with its headline, before the way down to the camp begins. A key
        // or a click ends it.
        internal const float HoldSeconds=3;
        float holdLeft;
        // Without a camp nothing would count the time down, and the page has to open whatever else fails.
        internal bool Holding => holdLeft>0 && !hurry && Menu==Panel.Report && Review==null && !OnCourse && Report!=null && evening!=null;
        // Where the battle was decided: what changed hands to decide it, else what changed last.
        internal Vector2 DecidedAt => Report.Turn>=0 ? Report.Handovers[Report.Turn].At :
            Report.Handovers.Count>0 ? Report.Handovers[^1].At : Game.Map.Layout.towns[Report.Town].point;

        // Seconds until the page listens. A key or a click before that was meant for the battle, and the button for the
        // next one lies where the small map was.
        internal float HandsOff;

        // Where an army camps in the picture: behind the title on the chosen land, behind the report in the town
        // that decided the battle.
        internal Camp Site => AtTitle || Menu==Panel.Army ? Camp.Of(Game.Map,titleVisits) : Root==Panel.Report && !OnCourse ? evening : null;

        // The battle is over and nothing on the field changes any more. The page is the only way on, so it opens whatever
        // becomes of what it has to tell.
        void Conclude()
        {
            (Report,evening,Review)=(null,null,null);
            if (solo!=null) EndRecording();
            MenuTime=aftermath=remainder=way=0;
            hurry=!MenuMotion;
            holdLeft=HoldSeconds;
            HandsOff=.5f;
            SetRoot(Panel.Report);
            Frame.Part(this,static play => play.Report=new BattleReport(play.Game));
            Frame.Part(this,static play => play.evening=Camp.After(play.Game,play.Report?.Town ?? 0));
        }

        // The film holds orders and map traces, not frames. Stay in the finished
        // field until Watch the film hands the scene to the reconstructed battle.
        const float OpeningSeconds=5, ClosingSeconds=20, RevealField=1f/3;
        bool? framedEnd;
        bool keepCamp;
        float pullback;
        bool ClosingShot(Camp camp,float dt)
        {
            if (!MenuMotion || Menu!=Panel.Report || Review!=null || Report==null || Seeking ||
                closingAir>0 || MenuTime<OpeningSeconds || way<1)
            {
                framedEnd=null;
                pullback=0;
                return false;
            }
            if (!(framedEnd??=FrameSurvivors(camp))) return false;
            pullback=Mathf.MoveTowards(pullback,1,dt/(ClosingSeconds-OpeningSeconds));
            return true;
        }

        bool FrameSurvivors(Camp camp)
        {
            var at=Report.Turn>=0 ? Report.Handovers[Report.Turn].At : Game.Map.Layout.towns[Report.Town].point;
            var frame=hud.EndFrame;
            // Leave room above the subject as the lens rises from the street.
            var aim=frame;
            aim.height*=.5f;
            var candidates=from army in Game.Armies
                from team in Game.Teams(army.Side)
                where !team.Isolated && !team.Safe && !team.Stats.Helicopter
                from person in team.People
                where person.Mobile && !person.Inside && !person.Cleared && !person.Recovered
                let distance=(person.Position-at).sqrMagnitude
                where distance<=Town.SearchRadius*Town.SearchRadius
                orderby team.Stats.Human descending,person.LightShare(Game.Ticks) descending,distance
                select person.Position;
            Rig.EndCampShot();
            Rig.Restore(at,44,camp.Bearing);
            var squad=camp.At(camp.Squad[Camp.Watch]);
            bool Visible(Vector2 point)
            {
                var eye=Rig.Lens.transform.position;
                var target=point.World(Game.Map.Natural(point)+1);
                var screen=Rig.Lens.WorldToViewportPoint(target);
                return screen.z>0 && frame.Contains(screen) && Game.Map.SurveyGeometry(eye.Ground(),eye.y,point,target.y,null);
            }

            // Some camps stand on the far side of a town. Don't travel across
            // empty streets if the two groups cannot share the handoff frame.
            keepCamp=false;
            foreach (var point in candidates)
            {
                Rig.Locate(point,aim,immediate:true);
                if (!Visible(point)) continue;
                Rig.CampShot(camp,OpeningSeconds,RevealField,departing:true);
                if (Visible(point) && Visible(squad)) return true;
                Rig.EndCampShot();
            }
            keepCamp=true;
            Rig.Locate(squad,aim,immediate:true);
            return Visible(squad);
        }

        // Behind the menu the battle stands still. Only the camp has time, and the air.
        float Encamp()
        {
            if (Site is not { } camp) return 0;
            float idle=MenuMotion ? Mathf.Min(.05f,Time.deltaTime) : 0;
            if (Holding)
            {
                if (holdLeft==HoldSeconds) Rig.Frame(DecidedAt);
                holdLeft-=Mathf.Min(.1f,Time.deltaTime);
                if (HandsOff<=0 && Mouse.current is { } mouse && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) hurry=true;
                View.Pitch(camp,Game.Rules.FactionFor(Game.Relative(Report.Winner)==1 ? Game.Viewer : Report.Winner),false);
                // The last smoke drifts on.
                aftermath+=idle;
                return idle;
            }
            MenuTime+=idle;
            if (AtTitle || Menu==Panel.Army)
            {
                SetPhase(camp.Second);
                Rig.CampShot(camp,MenuTime);
                View.Pitch(camp,CampArmy,display:Army?.Display);
                return idle;
            }
            bool up=Review is { Over:false };
            // A pair that won has the camp of whoever looks at it.
            int winner=Report?.Winner ?? Game.Winner;
            bool stands=View.Pitch(camp,Game.Rules.FactionFor(Game.Relative(winner)==1 ? Game.Viewer : winner),hurry || up || way>Parting);
            float goal=up ? 0 : 1;
            if (MenuMotion) way=Mathf.MoveTowards(way,goal,Mathf.Min(.1f,Time.deltaTime)/Descent);
            if (hurry && stands) way=goal;
            if (Reviewing) Review.Run(Mathf.Min(.1f,Time.deltaTime));
            bool leaving=stands && ClosingShot(camp,idle);
            float share=leaving ? 1-pullback : way;
            // Keep the actual last fires alive through the pullback. The tactical
            // review alone clears the smoke before laying the traces over it.
            aftermath=Mathf.Max(aftermath+idle,stands && Review!=null ? Aftermath : 0);
            var change=leaving ? RevealField : Parting;
            View.Present(leaving && keepCamp ? Descent : (share-change)*Descent,survivors:leaving && !keepCamp && share<=change);
            const float day=Vale.Day;
            float hour=(Review?.Tick ?? Report?.End ?? Game.Ticks)*Skirmish.Step;
            SetPhase(hour+(Mathf.Repeat(camp.Second-hour+day/2,day)-day/2)*Mathf.SmoothStep(0,1,leaving && keepCamp ? 1 : share));
            if (way>=1 && !up) Review=null;
            if (share>0) Rig.CampShot(camp,leaving ? OpeningSeconds : MenuTime,share,departing:leaving);
            else if (!FieldCamera.Above(Rig.Lens)) Rig.EndCampShot();
            return idle;
        }
    }
}
