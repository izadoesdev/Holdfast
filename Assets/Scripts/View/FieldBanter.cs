using System.Collections.Generic;
using UnityEngine;
using Pair=System.ValueTuple<int,int>;

namespace Siltline
{
    // Perform the exchange together, play each turn from its speaker.
    // The mixer clock owns both the words and their captions.
    internal sealed class FieldBanter
    {
        internal enum Scene
        {
            None, Boots, Clean, Deep, Sit, Again, Coffee, Sock, Watch, Home,
            Bread, Night, Close, Way, Rub, Tick, Pace, Orange, Hair, Message,
            Pen, Seam, Knot, Gloves, Knee, Window, Bag, Root, Turn, Dirt,
            Ear, Water, Lost, Stars, Snore, Kitchen, Treads, Wave, Wash, Repeat,
            Latch, Shoes, Sleeve, Talk, Back, Seat, Street, Socks, Flavour, Heel,
            QuietSpoon, Belt, Grease, Size, Wire, Hammer, Turf, Step, Idle, Cards,
            Cut, USHurry, USApr, USMap, USCan, USCharger, USPorch, USGravel, USCollege, USName,
            USMail, USCup, USFlat, USRental, USRadio, USLaundry, RULunch, RUMilk, RUTea, RUDays,
            RUBalcony, RUKey, RURide, RUThermos, RUBench, RUPie, RURug, RUMushroom, RUPatch, RUParcel,
            RURoll, CNQuilt, CNCook, CNHot, CNChilli, CNVoice, CNDumpling, CNDoor, CNBus, CNHand,
            CNEarth, CNLaces, CNBench, CNChess, CNExam, CNPears, FTLine, FTOven, FTPickup, FTBook,
            FTBell, FTFence, FTWedding, FTApricot, FTScore, FTTiles, FTTools, FTFlour, FTJar, FTLake,
            FTHinge, FLastLight, FDistance, FRide, FGuns, FWait, FDawn, FClimb, FUnload,
        }

        [System.Flags]
        internal enum Occasion : ulong
        {
            None=0, March=1UL<<0, Halt=1UL<<1, Stand=1UL<<2, Night=1UL<<3,
            ProneNight=1UL<<4, NightMarch=1UL<<5, LongMarch=1UL<<6, LongHalt=1UL<<7,
            StepOff=1UL<<8, LeavingBase=1UL<<9, Climb=1UL<<10, AfterRun=1UL<<11,
            Wait=1UL<<12, Base=1UL<<13, Thermos=1UL<<14, Dawn=1UL<<15, Dusk=1UL<<16,
            Dig=1UL<<17, StartDig=1UL<<18, SecondDig=1UL<<19, Bags=1UL<<20,
            Wire=1UL<<21, Hammer=1UL<<22, Belt=1UL<<23, Repair=1UL<<24,
            TankRepair=1UL<<25, TruckRepair=1UL<<26, Idle=1UL<<27, WaitingToBoard=1UL<<28,
            Board=1UL<<29, Desert=1UL<<30, Unload=1UL<<31, Medic=1UL<<32,
            Return=1UL<<33, Close=1UL<<34, Cover=1UL<<35, Door=1UL<<36, House=1UL<<37,
            Tile=1UL<<38, Street=1UL<<39, Delivery=1UL<<40, Guns=1UL<<41,
            PassingTank=1UL<<42, Wash=1UL<<43, AfterRotor=1UL<<44
        }

        // Moments that are gone before ordinary talk is due again.
        internal const Occasion Moments=Occasion.StepOff|Occasion.LeavingBase|Occasion.WaitingToBoard|
            Occasion.Board|Occasion.Unload|Occasion.Climb|Occasion.AfterRun|Occasion.Return|Occasion.Delivery|
            Occasion.PassingTank|Occasion.Wash|Occasion.AfterRotor|Occasion.Door;

        internal sealed class Stories
        {
            readonly Dictionary<Scene,int> remaining=new();
            readonly Dictionary<Scene,(Pair pair,int issued,Vector2 point)> finished=new();

            // Only the cooldown follows the player out of the battle.
            internal void Follow(Stories previous)
            {
                if (previous==null) return;
                foreach (var entry in previous.remaining)
                    if (entry.Value>1) remaining.Add(entry.Key,entry.Value-1);
            }

            internal bool Available(Scene line) => !remaining.ContainsKey(line);
            internal void Begin(Scene line) => remaining[line]=4;
            internal void Finish(Scene line,Pair pair,int issued,Vector2 point) => finished[line]=(pair,issued,point);

            internal int Priority(Scene line,Pair pair,int issued,Vector2 point)
            {
                if (!Available(line)) return 0;
                var earlier=line switch
                {
                    Scene.Again=>Scene.Sit, Scene.Clean=>Scene.Boots,
                    Scene.Cut=>Scene.Hair, Scene.QuietSpoon=>Scene.Tick,
                    _=>Scene.None
                };
                if (earlier==Scene.None) return 1;
                if (!finished.TryGetValue(earlier,out var last) || last.pair!=pair) return 0;
                if (line is Scene.Clean or Scene.Cut && issued<=last.issued) return 0;
                if (line==Scene.Again && (point-last.point).sqrMagnitude<=10*10) return 0;
                return 2;
            }
        }

        internal sealed class Script
        {
            internal Occasion When;
            internal readonly List<(int ms,int actor,string words)> Cues=new();
            internal int Count;

            // Answer the last other speaker. The opener looks at whoever replies first.
            internal int Partner(int index)
            {
                int actor=Cues[index].actor;
                for (int i=index-1;i>=0;i--)
                    if (Cues[i].actor!=actor) return Cues[i].actor;
                for (int i=index+1;i<Cues.Count;i++)
                    if (Cues[i].actor!=actor) return Cues[i].actor;
                return -1;
            }
        }

        internal static Dictionary<Scene,Script> Read(string text)
        {
            var scripts=new Dictionary<Scene,Script>();
            foreach (var row in text.Split('\n'))
            {
                if (row.Length==0) continue;
                var cells=row.TrimEnd('\r').Split('\t');
                if (cells.Length!=5 || !System.Enum.TryParse<Scene>(cells[0],out var id) || id==Scene.None ||
                    !System.Enum.TryParse<Occasion>(cells[1],out var when) || when==Occasion.None ||
                    !int.TryParse(cells[2],out int ms) || cells[3] is not ("A" or "B" or "C") ||
                    string.IsNullOrWhiteSpace(cells[4])) return null;
                if (!scripts.TryGetValue(id,out var script)) scripts.Add(id,script=new Script { When=when });
                if (script.When!=when || (script.Cues.Count==0 ? ms!=0 : ms<=script.Cues[^1].ms)) return null;
                int actor=cells[3][0]-'A';
                script.Count=Mathf.Max(script.Count,actor+1);
                script.Cues.Add((ms,actor,cells[4]));
            }
            return scripts;
        }

        struct Actor
        {
            internal Group Group;
            internal int Slot, Key, Line;
            internal Motion Pose;
        }

        readonly Skirmish game;
        readonly string folder;
        readonly Dictionary<Scene,Script> scripts;
        internal string Caption { get; private set; }
        internal string Speaker => Caption!=null ? cast[0].Group.Call : null;
        internal string Heading { get; private set; }
        readonly BattleBus bus;
        internal readonly Stories Book=new();
        internal readonly EnemyShouts Shouts;
        readonly List<BattleBus.Channel> turns=new();
        readonly List<Actor> nearby=new();
        readonly Actor[] cast=new Actor[3];
        readonly FieldAcoustics.Path[] paths=new FieldAcoustics.Path[3];
        bool Talking => scene!=Scene.None && !Book.Available(scene);
        ResourceRequest loading;
        Pair pair;
        Scene scene;
        int order;
        float next, soon, scan, ready, effort;
        (Group squad,int order) ride;
        uint dice;

        internal FieldBanter(Skirmish game,BattleBus bus)
        {
            this.game=game;
            this.bus=bus;
            Shouts=new EnemyShouts(game,bus);
            dice=unchecked((uint)game.MatchSeed*0x9e3779b9u+0x753ab8d1);
            folder="Field/Banter/"+game.Own.Faction;
            if (Resources.Load<TextAsset>(folder+"/Words") is TextAsset words) scripts=Read(words.text);
        }

        // Only sample the field while the men are considering speaking. Freeze
        // that reading at the first word so they never compete with themselves.
        internal sealed class Noise
        {
            internal volatile bool Listen;
            internal volatile float Power;
            RadioSet.Biquad high, low;
            int rate;
            internal void Measure(float[] data,int channels,int hz)
            {
                if (!Listen) return;
                if (rate!=hz)
                {
                    high=RadioSet.Biquad.Pass(250,hz,true);
                    low=RadioSet.Biquad.Pass(4000,hz,false);
                    rate=hz;
                }
                float sum=0;
                for (int i=0;i<data.Length;i+=channels)
                {
                    float v=channels==1 ? data[i] : .5f*(data[i]+data[i+1]);
                    float x=low.Run(high.Run(v));
                    sum+=x*x;
                }
                int n=data.Length/channels;
                Power+=Mathf.Min(1,n/(.35f*rate))*(sum/n-Power);
            }
        }

        // How loud a voice plays at one metre: a quiet pair at 55 dBA, and the loudest a man gets, at 72.
        const float QuietVoice=.24f, Loudest=72-55;
        internal static readonly float Shout=QuietVoice*Mathf.Pow(10,Loudest/20);

        // Rindel (2010), eq. 1. A quiet pair speak at 55 dBA at one metre.
        // Map the 45 dBA threshold to the quiet field before the listening window.
        internal static float Effort(float noise,float gain)
        {
            const float quiet=.0007943f; // -62 dBFS
            float rise=Mathf.Clamp(5*Mathf.Log10(Mathf.Max(1,noise/(quiet*quiet))),0,Loudest);
            float effort=QuietVoice*Mathf.Pow(10,rise/20);
            float speech=effort*gain*BattleBus.Reference*BattleBus.FieldGain*.066f; // allow a softer turn at -23.6 dBFS
            return speech*speech>=noise ? effort : 0; // Table 5: satisfactory from 0 dB over the noise
        }

        internal void Stop()
        {
            foreach (var turn in turns) if (turn.Playing) bus.StopVoice(turn);
            bus.LocalNoise.Listen=false;
            Caption=Heading=null;
            Release();
            scene=Scene.None;
        }

        void Release()
        {
            if (loading is { isDone:true } && Application.isPlaying && loading.asset is AudioClip clip)
                Resources.UnloadAsset(clip);
            loading=null;
        }

        // A lookout or gunner can react before the next roll call reaches the radio.
        internal bool QuietSquad(Group g)
        {
            if (game.Ticks-g.IncomingAt<Group.FireQuietTicks) return false;
            var squad=game.Teams(g.Side)[g.Id];
            foreach (var man in squad.People)
                if (man.InContact(game.Ticks)) return false;
            return !game.NoticesDrone(squad);
        }

        bool Safe(Group g) => g.Side==game.Viewer && g.Ready && g.ReportedAt>=0 && g.LostAt<0 &&
            !g.Pending && !g.Entry.Active && !g.Contact && !g.UnderFire && !g.PinnedDown && !g.RecentFire(game.Ticks) &&
            QuietSquad(g);

        static bool AfterLoss(Section team,int now) => now-team.LastLossAt<=120*Second;

        internal static bool Fits(Section team,int now,Scene line) =>
            !AfterLoss(team,now) || line is Scene.Close or Scene.Water or Scene.Sleeve or Scene.Talk or Scene.RUPatch;

        bool Present(Group g,int slot,out Actor actor)
        {
            actor=default;
            if ((uint)slot>=g.Reports.Length) return false;
            ref readonly var r=ref g.Reports[slot];
            if (r.At<0 || game.Ticks-r.At>=CommandPost.Expiry || r.Recovered || r.Crew.DriverHurt ||
                r.Condition is not (Condition.Fit or Condition.Injured)) return false;
            var team=game.Teams(game.Viewer)[g.Id];
            var man=team.People[slot];
            if (team.Isolated || man.Key!=r.Key || man.Crew.DriverHurt || man.Pinned ||
                man.UnderFire(game.Ticks) || man.HasNews(game.Ticks) || man.Building?.Fire!=null) return false;
            var pose=game.FriendlyMotion(g,slot,1);
            if (pose.Health is not (Condition.Fit or Condition.Injured) || pose.Recovered || pose.Alert || pose.Aiming ||
                pose.Diving || pose.Throwing || pose.Firing || pose.QuietSteps || pose.ClimbTicks>0) return false;
            actor=new Actor { Group=g, Slot=slot, Key=r.Key, Pose=pose };
            return true;
        }

        static bool Together(in Actor a,in Actor b,float reach) =>
            a.Pose.Building==b.Pose.Building && a.Pose.Storey==b.Pose.Storey &&
            (a.Pose.Position-b.Pose.Position).sqrMagnitude<=reach*reach;

        bool Find(FieldAcoustics ear,float time)
        {
            if (time<scan || scripts==null) return false;
            bool waiting=time<soon, idle=time>=next;
            scan=time+(waiting ? .75f : .24f);
            float best=0;
            var groups=game.OwnGroups;
            for (int i=0;i<groups.Count;i++)
            {
                var g=groups[i];
                if (!g.Stats.Human || (g.Position-ear.Focus).sqrMagnitude>32*32 || !Safe(g)) continue;
                nearby.Clear();
                for (int slot=0;slot<g.Reports.Length;slot++)
                {
                    if (slot==g.LeaderSlot || !Present(g,slot,out var a) || a.Pose.Helping ||
                        (a.Pose.Position-ear.Focus).sqrMagnitude>Radio.VoiceReach*Radio.VoiceReach) continue;
                    if (a.Pose.Health==Condition.Injured)
                    {
                        if (!waiting && game.FriendlyHelper(g,slot,out int id,out int helper))
                            Support(a,groups[id],helper);
                        continue;
                    }
                    if (g.Wounded!=0) continue;
                    if (a.Pose.Aboard || a.Pose.Transit<0)
                    {
                        if (!waiting && (g.Boarding!=null || g.Riding?.Purpose==MovePurpose.Unload))
                            Support(a,g.Boarding ?? g.Riding,0);
                        continue;
                    }
                    if (g.Riding!=null || a.Pose.Transit!=0) continue;
                    Observe(a);
                    if (waiting) continue;
                    if (a.Pose.Labour==Labour.Repair)
                    {
                        foreach (var work in game.Engineering.Jobs)
                            if (work.Unit==g && work.Vehicle!=null && work.Elapsed>0) Support(a,work.Vehicle,0);
                        continue;
                    }
                    if (!g.ActiveOrder && !a.Pose.Indoors && a.Pose.Stance==Stance.Stand)
                        for (int j=0;j<groups.Count;j++)
                        {
                            var truck=groups[j];
                            if (truck.Role==Role.Hauler && truck.Stats!=Profile.FieldBus &&
                                (truck.Position-a.Pose.Position).sqrMagnitude<8*8) Support(a,truck,0);
                        }
                    nearby.Add(a);
                }
                for (int j=0;j<nearby.Count;j++)
                {
                    var a=nearby[j];
                    // One man can mutter even when the rest are out of earshot.
                    for (int k=0;k<nearby.Count;k++)
                    {
                        var b=nearby[k];
                        if (Together(a,b,5)) Consider(a,b);
                    }
                }
            }
            if (scene==Scene.None) return false;
            pair=(cast[0].Key,cast[1].Key);
            order=cast[0].Group.Issued;
            bus.LocalNoise.Listen=true;
            ready=time+.35f; // One time constant of the noise reading.
            return true;

            // Whoever treats him may talk to him, a mate as well as a medic.
            void Support(in Actor a,Group group,int slot)
            {
                if (group!=null && Safe(group) && (group.Wounded==0 || a.Pose.Health==Condition.Injured) && Present(group,slot,out var b) &&
                    Together(a,b,5)) Consider(a,b);
            }

            void Consider(in Actor a,in Actor b)
            {
                var options=Suitable(a,b,ear);
                // Climbing aboard is a moment. The rest of the ride is ordinary talk.
                bool settled=ride==(a.Group,a.Group.Issued);
                if (!idle) options&=settled ? Moments&~Occasion.Board : Moments;
                if (options==Occasion.None) return;
                var at=(a.Pose.Position+b.Pose.Position)*.5f;
                float near=1-(at-ear.Focus).sqrMagnitude/(Radio.VoiceReach*Radio.VoiceReach);
                var teams=game.Teams(game.Viewer);
                foreach (var entry in scripts)
                {
                    var script=entry.Value;
                    if ((options&script.When)==0 || (a.Key==b.Key)!=(script.Count==1)) continue;
                    if (!Fits(teams[a.Group.Id],game.Ticks,entry.Key) ||
                        b.Group!=a.Group && !Fits(teams[b.Group.Id],game.Ticks,entry.Key)) continue;
                    int priority=Book.Priority(entry.Key,(a.Key,b.Key),a.Group.Issued,at);
                    if (priority==0) continue;
                    // A brief opportunity takes precedence over ordinary talk.
                    float score=(priority==2 ? 4 : script.When switch
                    {
                        Occasion.March or Occasion.Halt or Occasion.Dig=>1,
                        Occasion.Board when settled=>1,
                        Occasion.Stand or Occasion.Base or Occasion.Night or Occasion.LongHalt or Occasion.LongMarch=>2,
                        _=>3
                    })+Dice.Roll(ref dice)*near;
                    if (score<=best) continue;
                    if (script.Count==3)
                    {
                        int i=0;
                        for (;i<nearby.Count;i++)
                        {
                            var c=nearby[i];
                            if (c.Key==a.Key || c.Key==b.Key || !Together(a,c,5) || !Together(b,c,5) ||
                                !CanJoin(c,script.When)) continue;
                            cast[2]=c;
                            break;
                        }
                        if (i==nearby.Count) continue;
                    }
                    best=score;
                    scene=entry.Key;
                    cast[0]=a;
                    cast[1]=b;
                }
            }
        }

        bool CanJoin(in Actor c,Occasion when)
        {
            if (c.Pose.ReloadSpan>0) return false;
            // A sap detail only puts two people on the shovels. A third can offer to take over.
            if (when==Occasion.StartDig) return c.Pose.Labour==Labour.Dig || c.Pose.Pose==Duty.Waiting;
            return game.Teams(game.Viewer)[c.Group.Id].People[c.Slot].QuietAt(game.Ticks);
        }

        const int Second=Production.TicksPerSecond;
        int gunUntil, surveyAt=-1;
        Vector2 gunFocus;
        Battlefield.SurveyMask survey;

        // Keep the report local to where the player heard it.
        internal void HeardGun(Vector2 focus) => (gunFocus,gunUntil)=(focus,game.Ticks+6*Second);

        // Keep observations with a person. A new recruit in his slot inherits none of them.
        struct Recent
        {
            internal int Last, Order, HaltAt, RunUntil, LeftBaseUntil, FirstDig, RotorUntil, LookedAt;
            internal Occasion Noticed;
        }
        readonly Dictionary<int,Recent> recent=new();

        // Keep tracking short-lived details even between conversations.
        void Observe(in Actor a)
        {
            var g=a.Group;
            var man=game.Teams(game.Viewer)[g.Id].People[a.Slot];
            recent.TryGetValue(man.Key,out var seen);
            int now=game.Ticks;
            if (g.ActiveOrder || !man.QuietAt(now) || seen.Order!=g.Issued || now-seen.Last>Second)
                seen.HaltAt=now;
            seen.Last=now;
            seen.Order=g.Issued;
            if (man.Running) seen.RunUntil=now+16*Second;
            if (a.Pose.Labour==Labour.Dig && seen.FirstDig==0) seen.FirstDig=man.Team.Work.Ticket;
            if (AtBase(a.Pose.Position)) seen.LeftBaseUntil=now+15*Second;
            recent[man.Key]=seen;
        }

        bool AtBase(Vector2 point)
        {
            foreach (var site in game.Own.Sites)
                if (site.Plan.Base && Skirmish.ServiceOpen(site) &&
                    (point-site.Position).sqrMagnitude<=game.Own.ResupplyReach*game.Own.ResupplyReach) return true;
            return false;
        }

        Occasion Suitable(in Actor a,in Actor b,FieldAcoustics ear)
        {
            var g=a.Group;
            var team=game.Teams(game.Viewer)[g.Id];
            var man=team.People[a.Slot];
            ref readonly var one=ref a.Pose;
            ref readonly var two=ref b.Pose;
            int now=game.Ticks;
            bool scare=AfterLoss(team,now) || now-Mathf.Max(g.LastFireReport,g.IncomingAt)<40*Second;
            if (one.Health==Condition.Injured)
                return two.Helping && two.Pose==Duty.Assisting &&
                    game.FriendlyHelper(g,a.Slot,out int id,out int slot) && id==b.Group.Id && slot==b.Slot
                    ? Occasion.Medic : Occasion.None;
            if (one.Aboard || one.Transit<0)
                return !scare && (g.Boarding ?? g.Riding)==b.Group && !two.Disabled ? Ride(g,one) : Occasion.None;
            if (two.Aboard || one.Transit!=0 || two.Transit!=0 || one.Helping || two.Helping) return Occasion.None;
            if (b.Group!=g) return scare ? Occasion.None : BesideVehicle(g,man,one,b.Group,two);
            var mate=team.People[b.Slot];
            if (scare)
            {
                if (one.Labour!=Labour.None || two.Labour!=Labour.None || man.Running || mate.Running) return Occasion.None;
                bool covered=one.Indoors || man.Sheltered && mate.Sheltered || man.InTrench && mate.InTrench;
                return covered ? Occasion.Close|Occasion.Cover : Occasion.Close;
            }

            bool halt=!g.ActiveOrder && man.QuietAt(now) && mate.QuietAt(now);
            // A casualty isn't watched. Once he is fit again, his talk with the helper is over.
            if (!recent.TryGetValue(man.Key,out var seen)) return Occasion.None;
            var result=OnFoot(g,man,mate,one,two,halt,ear,ref seen);
            recent[man.Key]=seen;
            return result;
        }

        Occasion Ride(Group g,in Motion passenger)
        {
            var truck=g.Boarding ?? g.Riding;
            if (truck is not { Role:Role.Hauler } || truck.Stats==Profile.FieldBus ||
                passenger.CarrierKey!=truck.Reports[0].Key)
                return Occasion.None;
            if (truck.Purpose==MovePurpose.Unload)
                return passenger.Kit.Load!=FieldLoad.NoPack ? Occasion.Unload : Occasion.None;
            if (!passenger.Aboard) return Occasion.None;
            return game.Map.Layout.Land.Desert ? Occasion.Board|Occasion.Desert : Occasion.Board;
        }

        Occasion BesideVehicle(Group g,Person man,in Motion one,Group vehicle,in Motion two)
        {
            if (vehicle.Stats.Human || two.Speed>.08f) return Occasion.None;
            if (one.Labour==Labour.Repair)
            {
                foreach (var work in game.Engineering.Jobs)
                    if (work.Unit==g && work.Vehicle==vehicle && work.Elapsed>0)
                        return vehicle.Role switch
                        {
                            Role.Tank=>Occasion.TankRepair|Occasion.Repair,
                            Role.Hauler when vehicle.Stats!=Profile.FieldBus=>Occasion.TruckRepair|Occasion.Repair,
                            _=>Occasion.Repair
                        };
            }
            return vehicle.Role==Role.Hauler && !two.Disabled && !two.Transferring && !vehicle.ActiveOrder &&
                !g.ActiveOrder && one.Stance==Stance.Stand && man.QuietAt(game.Ticks) ? Occasion.Idle : Occasion.None;
        }

        static Occasion Working(Person man,in Motion one,in Motion two,in Recent seen)
        {
            var work=one.Labour==two.Labour ? one.Labour switch
            {
                Labour.Dig=>Occasion.Dig,
                Labour.Bags=>Occasion.Bags,
                Labour.Wire=>Occasion.Wire,
                _=>Occasion.None
            } : Occasion.None;
            if (one.Labour==Labour.Dig)
            {
                var job=man.Team.Work;
                if (job.Metres<4 && (two.Labour==Labour.Dig || two.Pose==Duty.Waiting)) work|=Occasion.StartDig;
                if (seen.FirstDig!=job.Ticket) work|=Occasion.SecondDig;
            }
            if (FieldView.Hammering(one,man.Key)) work|=Occasion.Hammer;
            return work;
        }

        Occasion OnFoot(Group g,Person man,Person mate,in Motion one,in Motion two,bool halt,
            FieldAcoustics ear,ref Recent seen)
        {
            if (one.Belt && one.ReloadSpan>0) return Occasion.Belt;
            if (one.ReloadSpan>0 || two.ReloadSpan>0) return Occasion.None;
            if (one.Indoors)
            {
                var room=man.Building;
                if (one.Storey!=0 || room is not { CanAdapt:true } || (one.Position-room.Doorway).sqrMagnitude>5*5)
                    return Occasion.None;
                if (one.CrossingDoor || two.CrossingDoor)
                    return room.DoorRemains && man.SeekingEntry && mate.SeekingEntry ? Occasion.Door : Occasion.None;
                if (one.Speed>.1f || two.Speed>.1f) return Occasion.None;
                return room.Underfoot(0)=="tile" ? Occasion.House|Occasion.Tile : Occasion.House;
            }
            if (one.Labour!=Labour.None || two.Labour!=Labour.None)
                return Working(man,one,two,seen);
            if (man.Running || mate.Running) return Occasion.None;
            if (g.Boarding!=null)
                return g.Boarding.Ready && !g.Boarding.Pending && !man.Walking && !mate.Walking &&
                    one.Transit==0 && two.Transit==0 ? Occasion.WaitingToBoard : Occasion.None;

            var point=(one.Position+two.Position)*.5f;
            bool atBase=AtBase(one.Position);
            float light=Landscape.DaylightFactor;
            if (!halt)
            {
                if (one.Pose!=Duty.Moving || two.Pose!=Duty.Moving || one.Speed<.2f || two.Speed<.2f ||
                    one.Stance==Stance.Prone || two.Stance==Stance.Prone) return Occasion.None;
                var walk=light<.25f ? Occasion.March|Occasion.NightMarch : Occasion.March;
                if (one.Kit.Carried==Special.Thermos && !one.Kit.Spent) walk|=Occasion.Thermos;
                if (!atBase && seen.LeftBaseUntil>game.Ticks) walk|=Occasion.LeavingBase;
                if (g.Order==Intent.Move && g.Purpose==MovePurpose.Direct)
                {
                    if ((g.Destination-point).sqrMagnitude>80*80)
                        walk|=game.Ticks-g.OrderedAt<10*Second ? Occasion.StepOff : Occasion.LongMarch;
                    float floor=game.Map.ViewedFloor(one.Position);
                    if (floor>game.Map.ViewedFloor(man.Previous)+.05f*one.Speed*Skirmish.Step &&
                        game.Map.ViewedFloor(g.Destination)>floor+.5f)
                        walk|=Occasion.Climb;
                }
                return walk;
            }

            var options=Occasion.Halt;
            if (atBase) options|=Occasion.Base;
            if (game.Ticks<seen.RunUntil && man.Team.RunOrder==g.Issued && g.ArrivalReported==g.Issued) options|=Occasion.AfterRun;
            bool waited=game.Ticks-seen.HaltAt>=25*Second;
            if (waited) options|=Occasion.LongHalt;
            if (one.Stance==Stance.Stand)
            {
                options|=Occasion.Stand;
                if (waited && one.Kit.Load!=FieldLoad.NoPack) options|=Occasion.Wait;
            }
            if (light<.25f)
            {
                options|=Occasion.Night;
                if (one.Stance==Stance.Prone) options|=Occasion.ProneNight;
            }
            else if (light<1)
                options|=Vale.Hour(game.Map.Layout.Id,game.Seconds)<12 ? Occasion.Dawn : Occasion.Dusk;
            if (game.Ticks<gunUntil && (gunFocus-point).sqrMagnitude<12*12) options|=Occasion.Guns;
            if (Returned(g,man)) options|=Occasion.Return;
            if (seen.LookedAt!=game.Ticks)
            {
                seen.LookedAt=game.Ticks;
                seen.Noticed=RecentNews(one.Position)|Passing(man,ear,ref seen);
            }
            return options|seen.Noticed;
        }

        bool Returned(Group g,Person man)
        {
            if (g.Service==null) return false;
            ref readonly var record=ref g.Service[man.Slot];
            return record.Key==man.Key && record.Latest.What==Milestone.Returned && game.Ticks-record.Latest.At<24*Second;
        }

        Occasion RecentNews(Vector2 point)
        {
            // Public captures and actual deliveries. A full supply truck on the road is neither.
            foreach (var item in game.OwnDesk.Log)
            {
                if (game.Ticks-item.At>30*Second) break;
                if (item.Position is not Vector2 at) continue;
                if (item.Kind==DeskUpdate.Delivery && item.Load.HasValue &&
                    (at-point).sqrMagnitude<=game.Own.ResupplyReach*game.Own.ResupplyReach) return Occasion.Delivery;
                if (item.Kind is not (DeskUpdate.Taken or DeskUpdate.Retaken)) continue;
                for (int i=0;i<game.Towns.Count;i++)
                {
                    var town=game.Towns[i];
                    if (town.Center==at && game.Relative(town.Owner)==1 && !town.Contested &&
                        town.Scoring==town.Owner && town.Contains(point)) return Occasion.Street;
                }
            }
            return Occasion.None;
        }

        Occasion Passing(Person man,FieldAcoustics ear,ref Recent seen)
        {
            if (ear.View==null) return Occasion.None;
            var groups=game.OwnGroups;
            for (int i=0;i<groups.Count && i<ear.View.VisibleGroups;i++)
            {
                var vehicle=groups[i];
                if (vehicle.Role!=Role.Tank && !vehicle.Stats.Helicopter || !vehicle.Ready || vehicle.ReportedAt<0 ||
                    game.Ticks-vehicle.ReportedAt>=CommandPost.Expiry || !ear.View.VehicleHull(vehicle,out _,out _)) continue;
                var pose=game.FriendlyMotion(vehicle,0,1);
                var delta=pose.Position-man.Position;
                bool tank=vehicle.Role==Role.Tank;
                if (pose.Dead || pose.Disabled || pose.Firing || pose.Falling || pose.Speed<1 ||
                    delta.sqrMagnitude>18*18 || !tank && (!pose.RotorPowered || pose.FlightHeight<=0)) continue;
                survey??=new Battlefield.SurveyMask(game.Map);
                if (surveyAt!=game.Ticks)
                {
                    survey.Refresh(game.Armies,game.Viewer);
                    surveyAt=game.Ticks;
                }
                if (!new Look(man,game.Ticks,true).Sees(game.Map,pose.Position,pose.FlightHeight+1.5f,survey:survey)) continue;
                if (tank) return Occasion.PassingTank;
                // Once seen flying away, the helicopter can leave the frame before the reply.
                if (Vector2.Dot(delta,pose.FlightVelocity)>0) seen.RotorUntil=game.Ticks+6*Second;
                var mast=vehicle.Vehicle.Plates.Rotor;
                float height=pose.FlightHeight+mast.y;
                var hub=pose.Position+pose.Facing*mast.x+Vector2.Perpendicular(pose.Facing)*mast.z;
                var wake=Laws.WashCentre(hub,pose.FlightVelocity,height,pose.Wash);
                float wash=Laws.WashAt(vehicle.Vehicle.Airframe,pose.Wash,height,Vector2.Distance(wake,man.Position));
                if (game.Helicopters.WashLifts(man.Position,wash)>0) return Occasion.Wash;
            }
            int left=seen.RotorUntil-game.Ticks;
            return left>0 && left<5*Second ? Occasion.AfterRotor : Occasion.None;
        }

        bool StillHere(Script script)
        {
            var squad=cast[0].Group;
            if (order!=squad.Issued || squad.Wounded!=0 && script.When!=Occasion.Medic) return false;
            for (int i=0;i<script.Count;i++)
            {
                ref var actor=ref cast[i];
                var g=actor.Group;
                if ((i==0 || g!=squad) && (!Safe(g) || !Fits(game.Teams(g.Side)[g.Id],game.Ticks,scene)) ||
                    !Present(g,actor.Slot,out var current) || actor.Key!=current.Key ||
                    current.Pose.Health!=Condition.Fit && !(script.When==Occasion.Medic && i==0) ||
                    current.Pose.Helping && !(script.When==Occasion.Medic && i==1) ||
                    script.When!=Occasion.Unload && (current.Pose.Aboard!=actor.Pose.Aboard ||
                        current.Pose.CarrierKey!=actor.Pose.CarrierKey) ||
                    current.Pose.Aboard && Talking && g.Riding!=cast[1].Group ||
                    current.Pose.Disabled && script.When is not (Occasion.Repair or Occasion.TankRepair or Occasion.TruckRepair)) return false;
                actor=current;
                // A moving file spreads out briefly as it turns a corner.
                for (int j=0;j<i;j++) if (!Together(actor,cast[j],Talking ? 8 : 5)) return false;
            }
            return true;
        }

        // A line exists only while its channel sounds. During an overlap each
        // speaker keeps his own line and a third man follows the latest voice.
        internal (int other,bool speaking,int line)? Conversation(int key)
        {
            if (!Talking) return null;
            var script=scripts[scene];
            int self=-1, active=0;
            for (int i=0;i<script.Count;i++)
            {
                if (cast[i].Key==key) self=i;
                if (cast[i].Line>cast[active].Line) active=i;
            }
            if (self<0 || cast[active].Line==0) return null;
            int line=cast[self].Line;
            if (line==0) return (cast[active].Key,false,cast[active].Line);
            int other=script.Partner(line-1);
            return (other<0 ? -1 : cast[other].Key,true,line);
        }

        internal void Listen(FieldAcoustics ear,float time,bool interrupted,bool radio,SquadVoices voices)
        {
            Shouts.Listen(ear,time,interrupted);
            if (interrupted || radio && Talking || ear is not { Detailed:true, Cut:false, Startled:false } || ear.Span>=68 ||
                SquadVoices.Chatter!=Chatter.Full || SquadVoices.Volume<=0 || FieldAudio.MasterVolume<=0 || game.Winner!=0)
            {
                Stop();
                return;
            }
            if (scene==Scene.None && !Find(ear,time)) return;
            var script=scripts[scene];
            if (!StillHere(script)) { Stop(); return; }
            if (time<ready) return;
            var squad=cast[0].Group;
            if (!Talking)
            {
                // The driver waits for the squad leader to report aboard.
                if (time>ready+9) { Stop(); return; }
                if (radio || cast[0].Pose.Aboard && squad.Riding==null || voices.NewsWaiting()) return;
                loading??=Resources.LoadAsync<AudioClip>(folder+"/"+scene);
                if (!loading.isDone) return;
                if ((Suitable(cast[0],cast[script.Count==1 ? 0 : 1],ear)&script.When)==0 ||
                    script.Count==3 && !CanJoin(cast[2],script.When)) { Stop(); return; }
            }

            float level=1;
            for (int i=0;i<script.Count;i++)
            {
                paths[i]=Source(ear,cast[i]);
                level=Mathf.Min(level,paths[i].Gain);
            }
            if (level<=0) { Stop(); return; }
            var cues=script.Cues;
            if (Talking)
            {
                bool remaining=false;
                for (int i=0;i<cues.Count;i++)
                {
                    var turn=turns[i];
                    if (turn.Started) Caption=cues[i].words;
                    if (!turn.Playing) continue;
                    if (turn.Started) cast[cues[i].actor].Line=i+1;
                    Place(turn,paths[cues[i].actor]);
                    remaining=true;
                }
                if (remaining) return;
                Book.Finish(scene,pair,order,cast[0].Pose.Position);
                // An army has about thirteen exchanges for men standing about, and each rests for four battles.
                next=time+75+Dice.Roll(ref dice)*60;
                soon=time+Breath();
                Stop();
                return;
            }
            // Leave another 6 dB of room for bursts of footfalls and gear.
            bool walking=cast[0].Pose.Pose==Duty.Moving;
            effort=Effort(bus.LocalNoise.Power,walking ? .5f*level : level);
            if (effort==0)
            {
                soon=time+5;
                Stop();
                return;
            }
            // Heard once per battle. Only the mixer needs the decoded samples.
            BattleBus.Sound take=null;
            if (loading.asset is AudioClip clip && clip.channels==1 && cues[^1].ms<clip.length*1000)
            {
                if (clip.loadState==AudioDataLoadState.Unloaded) clip.LoadAudioData();
                if (clip.loadState==AudioDataLoadState.Loading) return;
                if (clip.loadState==AudioDataLoadState.Loaded)
                {
                    try { take=new BattleBus.Sound(clip); }
                    catch (System.InvalidOperationException error) { Debug.LogWarning(error.Message); }
                }
            }
            if (take?.Samples==null)
            {
                scripts.Remove(scene);
                Stop();
                return;
            }
            Release();
            bus.LocalNoise.Listen=false;
            // Only an exchange that is heard out brings the long silence.
            soon=time+Breath();
            if (script.When==Occasion.Board) ride=(squad,squad.Issued);
            long origin=bus.SampleClock;
            float delay=0;
            for (int i=0;i<cues.Count;i++)
            {
                if (i==turns.Count) turns.Add(bus.Create());
                var turn=turns[i];
                var cue=cues[i];
                var path=paths[cue.actor];
                Place(turn,path);
                // Retain the hesitation in the performance. Quick answers can run into the last syllable.
                if (i>0) delay+=(Dice.Roll(ref dice)+Dice.Roll(ref dice)-1)*.16f;
                int end=i+1==cues.Count ? take.Samples.Length : Mathf.RoundToInt(cues[i+1].ms*.001f*take.Rate);
                float start=cue.ms*.001f;
                bus.StartVoice(turn,take,start+delay,start,false,emitted:origin,path:path,send:.14f,
                    route:BattleBus.Route.Battle,turnEnd:end);
            }
            Heading=squad.Call+" (nearby)";
            Book.Begin(scene);
        }

        float Breath() => 8+4*Dice.Roll(ref dice);

        FieldAcoustics.Path Source(FieldAcoustics ear,in Actor actor)
        {
            ref readonly var man=ref actor.Pose;
            var facing=man.Facing;
            var point=man.Position;
            float height=Skirmish.BodyHeight(game.Map,point,true,man.Stance)+.2f+man.Storey;
            if (man.Aboard || !actor.Group.Stats.Human)
            {
                // The report puts both men at the chassis origin. Use the cab and the bench.
                var vehicle=man.Aboard ? actor.Group.Riding : actor.Group;
                var plate=vehicle.Vehicle.Plates;
                var box=man.Aboard ? plate.Cargo : plate.Hull;
                point+=cast[1].Pose.Facing*box.center.x;
                if (man.Aboard)
                {
                    facing=man.SeatFacing;
                    point-=facing*box.extents.z;
                }
                height=box.center.y+.45f;
            }
            var mouth=point.World(game.Map.Elevation(point)+height);
            if (actor.Group.Stats.Human && (man.Aboard || actor.Group.Riding==null))
                ear.View?.LocateVoice(actor.Group,actor.Slot,man.Seat,ref mouth,ref facing);
            return Voice(ear,mouth,facing,Laws.SpeechDb);
        }

        // What of a voice at this mouth reaches the camera: nothing beyond earshot or shut away behind walls.
        // `margin` over the background: talk has to be made out, a shout only heard.
        internal static FieldAcoustics.Path Voice(FieldAcoustics ear,Vector3 mouth,Vector2 facing,float margin)
        {
            var path=ear.Trace(mouth,true);
            var toward=ear.Focus-mouth.Ground();
            float loss=Laws.FreeFieldLoss(toward.sqrMagnitude*Person.FootScale*Person.FootScale);
            if (Laws.VoiceDb-loss<Laws.QuietDb+margin || path.Gain<.45f) return default;
            float front=.5f+.5f*Vector2.Dot(toward.normalized,facing);
            path.Cutoff=Mathf.Min(path.Cutoff,Mathf.Lerp(3300,11500,front));
            path.Gain*=Mathf.InverseLerp(68,54,ear.Span)*Mathf.Pow(10,-Mathf.Max(0,loss-22)/20);
            return path;
        }

        void Place(BattleBus.Channel turn,in FieldAcoustics.Path path)
        {
            turn.Pan=path.Pan;
            turn.Cutoff=path.Cutoff;
            turn.Gain=effort*SquadVoices.Volume*path.Gain;
        }
    }

    // The enemy's own men, shouting what has just happened to their squad, in the voices their army already has.
    // Dry, from the man, and only when one of ours is within earshot of him (Laws.Hears): a camera alone never
    // finds a squad by ear that nobody on the ground could hear.
    internal sealed class EnemyShouts
    {
        // What a squad shouts about, the worst last.
        internal enum News : byte { None, Pinned, Flanked, FallBack, ManDown, Killed, LastMan }

        // Seconds between any two shouts, before one squad shouts again, and after which an unheard one is dropped. By ear.
        const float Apart=5, Again=20, Late=1.5f;
        const int Look=Production.TicksPerSecond/4;

        struct Squad
        {
            internal int Hurt, Dead;
            internal bool Pinned, Flanked, Withdrawing;
            internal float Rests;
        }

        readonly Skirmish game;
        readonly BattleBus bus;
        readonly Dictionary<Faction,VoiceBank> banks=new();
        readonly Dictionary<Section,Squad> squads=new();
        readonly List<Vector2> threats=new();
        readonly List<VoiceBank.Take> takes=new();
        BattleBus.Channel channel;
        ResourceRequest loading;
        Person man;
        float quiet, expires;
        int looked=int.MinValue;
        uint dice;

        internal EnemyShouts(Skirmish game,BattleBus bus)
        {
            this.game=game;
            this.bus=bus;
            dice=unchecked((uint)game.MatchSeed*0x9e3779b9u+0x51ce7a1u);
            // An army without voices of its own stays silent rather than shout in yours.
            foreach (var army in game.Armies)
                if (game.Relative(army.Side)<0 && !banks.ContainsKey(army.Faction) && VoiceBank.Load(army.Faction) is { Ready:true, Interim:false } bank)
                    banks.Add(army.Faction,bank);
        }

        // What has happened to this squad since it was last looked at, and who of it can still shout.
        News Notice(Section team,ref Squad seen,bool first,out Person caller)
        {
            caller=null;
            int now=game.Ticks, hurt=0, dead=0, up=0, able=0, pinned=0, withdrawing=0;
            bool fighting=false;
            foreach (var p in team.People)
            {
                // A tired man is not hurt, and a man in the truck is still one of them.
                if (p.Health is Condition.Injured or Condition.Unable or Condition.Dead) ++hurt;
                if (p.Health==Condition.Dead) ++dead;
                if (p.Health is not (Condition.Unable or Condition.Dead)) ++up;
                if (!p.Mobile) continue;
                ++able;
                if (caller==null || caller.Health!=Condition.Fit && p.Health==Condition.Fit) caller=p;
                if (p.Pinned) ++pinned;
                if (p.BreakingContact) ++withdrawing;
                fighting|=p.UnderFire(now);
            }
            bool stuck=able>0 && pinned*2>=able, leaving=fighting && able>0 && withdrawing*2>able, flanked=false;
            if (fighting && able>1)
            {
                // The same arc as the radio's own call, round the man who shouts, from what the squad has seen.
                threats.Clear();
                foreach (var p in team.People)
                    if (p.Mobile && p.RecentReport(now) is { } enemy) threats.Add(enemy.Position-caller.Position);
                flanked=RadioNet.LargestGap(threats,80)<270;
            }
            var news=first || able==0 ? News.None :
                // The words for a wounded man say he breathes, so a death has its own. A man alone tells no squad.
                hurt>seen.Hurt ? team.People.Length<2 ? News.None : up==1 ? News.LastMan :
                    hurt-dead>seen.Hurt-seen.Dead ? News.ManDown : News.Killed :
                leaving && !seen.Withdrawing ? News.FallBack :
                flanked && !seen.Flanked ? News.Flanked :
                stuck && !seen.Pinned ? News.Pinned : News.None;
            (seen.Hurt,seen.Dead,seen.Pinned,seen.Flanked,seen.Withdrawing)=(hurt,dead,stuck,flanked,leaving);
            return news;
        }

        // One of ours who is not deafened by his own fire hears a shout from there.
        bool Overheard(Vector2 from)
        {
            foreach (var team in game.Teams(game.Viewer))
                if (team.Stats.Human)
                    foreach (var p in team.People)
                        if (p.Mobile && Laws.Hears(p,game.Ticks,(p.Position-from).sqrMagnitude,Laws.VoiceDb)) return true;
            return false;
        }

        // The worst news among the enemy squads within earshot of `focus` that one of ours hears too. Null for none.
        internal (News news,Section team,Person man)? Next(Vector2 focus,float time)
        {
            if (game.Ticks>=looked && game.Ticks<looked+Look) return null;
            // What happened while nobody was listening is old, not news.
            bool lapsed=game.Ticks>looked+2*Look;
            looked=game.Ticks;
            (News news,Section team,Person man)? best=null;
            float reach=Laws.HearingRange(Laws.VoiceDb,Laws.QuietDb), nearest=0;
            for (int i=0;i<game.Armies.Count;i++)
            {
                var army=game.Armies[i];
                if (game.Relative(army.Side)>=0) continue;
                foreach (var team in game.Teams(army.Side))
                {
                    if (!team.Stats.Human || team.Safe || team.Isolated) continue;
                    bool first=!squads.TryGetValue(team,out var seen);
                    var news=Notice(team,ref seen,first || lapsed,out var caller);
                    squads[team]=seen;
                    if (news==News.None || time<quiet || time<seen.Rests) continue;
                    float apart=(caller.Position-focus).sqrMagnitude;
                    if (apart>reach*reach || best is { } b && (news<b.news || news==b.news && apart>=nearest) || !Overheard(caller.Position)) continue;
                    best=(news,team,caller);
                    nearest=apart;
                }
            }
            if (best is not { } chosen) return null;
            var rest=squads[chosen.team];
            rest.Rests=time+Again;
            squads[chosen.team]=rest;
            quiet=time+Apart;
            return best;
        }

        // A short shout this man recorded for that news, or null.
        internal VoiceBank.Take Words(VoiceBank bank,Section team,News news)
        {
            int able=0;
            foreach (var p in team.People)
                if (p.Mobile) ++able;
            var voice=bank.Man(team.Stats.RadioPost,team.Id+1);
            takes.Clear();
            foreach (var line in bank[news.ToString()])
                if (line.Spoken.Length==1 && !line.Drives && !(line.We && able<2) &&
                    !(line.Squad && team.Role is not (Role.Line or Role.Guard)) &&
                    line.Spoken[0].IndexOf('{')<0 && bank.Find(voice,line,0,"") is { } take) takes.Add(take);
            return takes.Count==0 ? null : takes[(int)(Dice.Roll(ref dice)*takes.Count)%takes.Count];
        }

        internal void Stop()
        {
            if (channel is { Playing:true }) bus.StopVoice(channel);
            loading=null;
        }

        FieldAcoustics.Path From(FieldAcoustics ear,Person p) => FieldBanter.Voice(ear,
            p.Position.World(game.Map.Elevation(p.Position)+p.FloorHeight+Skirmish.BodyHeight(game.Map,p,game.Ticks)+.2f),p.Facing,Laws.DetectionDb);

        internal void Listen(FieldAcoustics ear,float time,bool interrupted)
        {
            if (banks.Count==0 || ear is not { Detailed:true, Cut:false } || ear.Span>=68 || game.Winner!=0 ||
                SquadVoices.Volume<=0 || FieldAudio.MasterVolume<=0) return;
            var heard=Next(ear.Focus,time);
            if (channel is { Playing:true } && heard==null)
            {
                Place(From(ear,man));
                return;
            }
            if (interrupted) { loading=null; return; }
            if (heard is { } h && banks.TryGetValue(game.Of(h.team.Side).Faction,out var bank) && Words(bank,h.team,h.news) is { } take)
            {
                loading=take.Load();
                man=h.man;
                expires=time+Late;
            }
            if (loading==null) return;
            if (time>expires || !man.Mobile) { loading=null; return; }
            if (!loading.isDone || loading.asset is not AudioClip clip) return;
            if (clip.loadState==AudioDataLoadState.Unloaded) clip.LoadAudioData();
            if (clip.loadState==AudioDataLoadState.Loading) return;
            loading=null;
            var path=From(ear,man);
            if (path.Gain<=0 || clip.loadState!=AudioDataLoadState.Loaded) return;
            var sound=new BattleBus.Sound(clip);
            Resources.UnloadAsset(clip);
            channel??=bus.Create();
            Place(path);
            bus.StartVoice(channel,sound,0,0,false,path:path,send:.14f,route:BattleBus.Route.Battle);
        }

        void Place(in FieldAcoustics.Path path)
        {
            channel.Pan=path.Pan;
            channel.Cutoff=path.Cutoff;
            channel.Gain=FieldBanter.Shout*SquadVoices.Volume*path.Gain;
        }
    }

    public sealed partial class FieldView
    {
        internal FieldBanter Banter;

        internal static bool Hammering(in Motion pose,int key) => WorkTake(pose,MotionPhase(key))=="Build";

        internal void LocateVoice(Group squad,int slot,int seat,ref Vector3 point,ref Vector2 facing)
        {
            if (slot<0) return;
            var team=squad.Riding ?? squad;
            int member=squad.Riding==null ? slot : 0;
            if ((uint)team.Id>=groups.Count || (uint)member>=groups[team.Id].Length) return;
            var f=groups[team.Id][member];
            if (f is not { Shown:true } || !f.Body || f.Person.Key!=team.Reports[member].Key) return;
            if (squad.Riding!=null)
            {
                if (f.Vehicle!=null && f.Vehicle.TryPassengerSeat(seat,out var hips,out _)) point=hips+Vector3.up*.65f;
                return;
            }
            if (f.Act==null || f.CarryHidden) return;
            var head=f.Act.Bone(Takes.Head);
            if (!head) return;
            point=head.TransformPoint(new Vector3(0,.012f,-.108f));
            facing=(-head.forward).Ground().normalized;
        }
    }
}
