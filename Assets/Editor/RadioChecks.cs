using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    // The company net: what squads say comes from their own roll calls, a
    // fight escalates instead of repeating, the player's orders go out and
    // are answered, every line has a voice for every speaker, and the voices
    // play one at a time with captions that match the clips. The rendered
    // exchanges are written to Logs/siltline/RadioNet.wav to be listened to.
    public static class RadioChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Radio net: "+message);
        }

        static void LoadReports(Vale vale)
        {
            var game=new Skirmish(vale);
            var desk=game.Headquarters;
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            foreach (var role in new[]{Role.IFV,Role.AntiArmor,Role.Tank})
            {
                var team=game.StageCheck(1,role,game.Map.Yard);
                var p=team.People[0];
                void Report(int tick) => desk.Receive(new RollCall(team,tick),tick);
                int Count(Say say) => calls.Count(c=>c.Unit==team.Id && c.Say==say);
                Report(1);
                p.Ammo=1;
                p.BlastAmmo=Math.Min(p.Ammo,team.Stats.BlastCapacity);
                Report(1300);
                Report(2600);
                Check(Count(Say.AmmoLow)==1 && Count(Say.AmmoOut)==0,role+" missed or repeated low report");
                Check(p.SpendRound() && Count(Say.AmmoOut)==0,role+" predicted an empty load");
                Report(2900);
                Report(4200);
                Check(Count(Say.AmmoOut)==1,role+" missed or repeated empty report");
                p.Ammo=team.Stats.PersonalStores;
                p.BlastAmmo=team.Stats.BlastCapacity;
                Report(4400);
                p.Ammo=p.BlastAmmo=0;
                Report(5600);
                Check(Count(Say.AmmoOut)==2,role+" never reset after a refill");
            }
        }

        static Skirmish Flat() => new Skirmish(CheckTerrain.Flat());

        static Vector2 OpenGround(Skirmish game,Vector2 near)
        {
            Check(game.Map.Routes.Nearest(near,Travel.Foot,out var open,12),"no open ground near "+near);
            return open;
        }

        static Vector2 Start(Skirmish game) => OpenGround(game,new Vector2(40.5f,120.5f));

        static bool ReportsFight(RadioCall call) => call.Say is Say.Contact or Say.TakingFire or
            Say.Pinned or Say.Flanked or Say.Surrounded or Say.Swarmed;

        static void Tick(Skirmish game,SquadVoices voices,SquadVoices control=null)
        {
            game.Tick();
            // Three drawn frames a tick: the net keeps up at 1x.
            for (int f=0;f<3;f++)
            {
                voices.Update(false,Skirmish.Step/3);
                control?.Update(false,Skirmish.Step/3);
            }
        }

        public static string Run(Vale vale)
        {
            ReceiverInterference();
            LoadReports(vale);
            Arcs();
            Library();
            FightTiming();
            SpeechMix();

            var previous=SquadVoices.Chatter;
            try
            {
                SquadVoices.Chatter=Chatter.Reduced;
                Interruptions();
                Overlap();
                string recording=Exchanges();
                var full=Busy(Chatter.Full);
                var reduced=Busy(Chatter.Reduced);
                var urgent=Busy(Chatter.Urgent);
                Check(reduced.lines<full.lines,$"no reduction: {full.summary}, {reduced.summary}");
                Check(full.log.SequenceEqual(reduced.log) && full.log.SequenceEqual(urgent.log),
                    "radio chatter changed the text log");
                return $"{recording}. Busy company: {full.summary} / {reduced.summary} / {urgent.summary}";
            }
            finally { SquadVoices.Chatter=previous; }
        }

        static void ReceiverInterference()
        {
            var game=Flat();
            var home=game.Company.Yard;
            var at=home+Vector2.right*90;
            game.Complete(new Assignment { Type=Works.Relay,Side=1,Start=at,End=at });
            var radio=game.RadioFor(1);
            var crew=game.StageCheck(1,Role.Line,home+Vector2.right*7);
            var enemy=game.StageCheck(-1,game.Of(-1).LightTransport,at+Vector2.up*25);
            game.Jammers.Add(new Skirmish.Jammer(enemy,at,-Skirmish.JamDeploy));
            Check(game.PhoneOrder(game.Groups[crew.Id],at,true)==null,"failed to wire relay");

            // Both receivers are in relay range and under the same interference.
            // Only the squad beside the terminal gets the faster order.
            var wired=game.StageCheck(1,Role.Line,at+Vector2.right*5);
            var away=game.StageCheck(1,Role.Line,at+Vector2.right*25);
            game.Stop(game.Groups[wired.Id]);
            game.Stop(game.Groups[away.Id]);
            int fast=Radio.Delay(away,home,true);
            radio.Advance(fast);
            Check(wired.LastReceived>0 && away.LastReceived==0,"jam or wire affected the wrong receiver");
            radio.Advance(Radio.Delay(away,home,false));
            Check(away.LastReceived>0,"interference discarded a delayed order");
        }

        static void Listen(SquadVoices voices,int frames=400,float elapsed=Skirmish.Step)
        {
            for (int i=0;i<frames;i++) voices.Update(false,elapsed);
        }

        static void StartFiltering(SquadVoices voices)
        {
            voices.Update(false,0);
            for (int i=0;i<30 && voices.PreparingClips;i++) voices.Update(false,0);
            Check(!voices.PreparingClips,"clip preparation stalled");
            // A short personal take could finish in the very first block.
            if (!voices.PreparingRecording) voices.Update(false,0);
            Check(voices.Caption==null,"line aired before the interruption");
        }

        static void Interruptions()
        {
            var game=Flat();
            var start=Start(game);
            var team=game.StageCheck(1,Role.Line,start,"Squad 20");
            var first=game.Groups[team.Id];
            var other=game.Groups[game.StageCheck(1,Role.Line,OpenGround(game,start+Vector2.up*18),"Squad 02").Id];
            var net=game.Headquarters.Net;
            var host=new GameObject("Interrupted radio");
            var voices=new SquadVoices(game,host.transform);
            var aired=new List<int>();
            voices.Heard=(_,_,_,_)=>aired.Add(voices.Transmission.call.Serial);
            try
            {
                net.Order(first,1,Tasking.Hold);
                voices.Update(false,0);
                if (!voices.PreparingRecording)
                {
                    // Squad Two, Zero, then the order. Pause between the name
                    // and digit and replace the order before its first sample.
                    Check(voices.PreparingClips,"cold order loaded in one frame");
                    voices.Update(true,30);
                    voices.Update(false,0);
                    Check(voices.PreparingClips && voices.Caption==null,"paused order ran ahead");
                    net.Order(first,1,Tasking.Hold);
                    voices.Update(false,0);
                    Check(!voices.PreparingClips,"replacement stalled on a cached name or digit");
                }
                int original=net.Serial;
                Listen(voices,30,0);
                string caption=voices.Caption;
                voices.Update(true,30);
                voices.Update(false,30);
                Check(caption!=null && voices.Caption==caption && aired.Count==1,"shared pause cut off or replayed a line");
                voices.Update(false,7);

                // Withdraw one take, then interrupt its replacement before the
                // first sample. The same name must be stitched only once.
                net.Order(first,2,Tasking.Hold);
                voices.Update(false,0);
                net.Order(first,3,Tasking.Hold);
                int replacement=net.Serial;
                voices.Update(false,0);
                net.Incoming(other,4);
                int warning=net.Serial;
                Listen(voices,30,0);
                Check(voices.Urgent && aired.SequenceEqual(new[]{original,warning}),"warning failed to take the channel");
                voices.Update(false,7);
                Listen(voices,30,0);
                Check(aired.SequenceEqual(new[]{original,warning,replacement}) && voices.Speaker=="Command" &&
                    (voices.Recorded>0 || voices.Caption!=caption && voices.Caption.StartsWith("Squad Two Zero, ")),
                    "interrupted order was lost, repeated or misaddressed: "+voices.Caption);

                // The second order in a selection is held, but it still
                // supersedes this unit's already prepared acknowledgement.
                net.Answer(first,5,default);
                voices.Update(false,7);
                net.Order(other,6,Tasking.Move);
                int move=net.Serial;
                net.Order(first,6,Tasking.Move);
                voices.Update(true,0);
                Listen(voices);
                Check(aired.SequenceEqual(new[]{original,warning,replacement,move}),"old answer survived a group order");

                net.Arrived(first,100);
                voices.Update(false,0);
                voices.Update(false,7);
                net.Arrived(other,101);
                Listen(voices,30,0);
                Check(aired.Count==5 && aired[4]==net.Serial && voices.Speaker==other.Call,
                    "expired arrival played or silenced the next report");

                net.Home(first,102);
                voices.Update(true,0);
                game.Tick();
                net.Restored(other,103);
                voices.Update(true,0);
                Check(voices.Caption==null && voices.Speaker==null,"local menu kept an old caption");
                Listen(voices);
                Check(aired.Count==5,"menu close replayed radio traffic from an advancing match");
                net.Home(first,104);
                Listen(voices,30,0);
                Check(aired.Count==6 && aired[5]==net.Serial && voices.Speaker==first.Call,"fresh call lost after menu close");

                // Once the first line has aired, a cut-in retires its reply.
                net.Restored(other,105);
                int restored=net.Serial;
                voices.Update(false,7);
                Listen(voices,30,0);
                voices.Update(false,7);
                net.Incoming(first,400);
                Listen(voices);
                Check(aired.Count==8 && aired[6]==restored && aired[7]==net.Serial && voices.Caption==null,
                    "interrupted answer replayed after the warning");

                net.Order(first,401,Tasking.Hold);
                net.Order(other,401,Tasking.Hold);
                game.AdvancePoseClock();
                voices.Update(true,0);
                int held=voices.Held;
                net.Answer(first,402,default);
                int reply=net.Serial;
                net.Answer(other,403,default);
                Listen(voices,30,0);
                Check(aired.Count==9 && aired[8]==reply && voices.Speaker==first.Call && voices.Held==held+1,
                    "menu split one selection into multiple replies");

                // Reorder while the old reply is actually on air. This unit's
                // new order is held, but its answer must follow Command.
                net.Order(other,404,Tasking.Move);
                int command=net.Serial;
                net.Order(first,404,Tasking.Move);
                voices.Update(true,0);
                Check(voices.Speaker==null && voices.Caption==null,"obsolete reply stayed up during pause");
                net.Answer(first,405,default);
                Listen(voices,30,0);
                Check(voices.Speaker=="Command" && aired.Count==10 && aired[9]==command,"answer preceded the new order");
                voices.Update(false,7);
                Listen(voices,30,0);
                Check(voices.Speaker==first.Call && aired.Count==11 && aired[10]==net.Serial,"wrong or duplicate group answer");

                // A later failure can replace an acknowledgement. Supersede
                // the trip as Command is preparing to answer that failure.
                team.Respond("Route blocked",OrderReply.Unreachable);
                net.Answer(first,406,new RollCall(team,406));
                Listen(voices,30,0);
                Check(aired.Count==12 && aired[11]==net.Serial && voices.Transmission.call.Say==Say.Unable,
                    "obsolete acknowledgement masked the refusal");
                voices.Update(false,7);
                net.Order(first,407,Tasking.Hold);
                Listen(voices);
                Check(aired.Count==13 && aired[12]==net.Serial && voices.Caption==null,
                    "Command answered the old refusal after the order changed");

                net.Order(other,408,Tasking.Move);
                Listen(voices,30,0);
                Check(voices.Caption!=null && aired[^1]==net.Serial,"missing routine call before changing chatter");
                net.Order(first,409,Tasking.Move);
                voices.Update(true,0);
                int before=aired.Count;
                SquadVoices.Chatter=Chatter.Urgent;
                voices.Update(true,0);
                Check(voices.Caption==null,"Urgent only retained a routine caption");
                net.Incoming(other,610);
                Listen(voices,30,0);
                Check(voices.Urgent && aired[^1]==net.Serial,"switching chatter silenced the new warning");
                SquadVoices.Chatter=Chatter.Reduced;
                Listen(voices);
                Check(aired.Count==before+1 && voices.Caption==null,"switching back replayed a held order");

                // Two different squads call in multiple casualties a tick apart.
                // Finish the first sentence and let both speak before the medic replies.
                game.StageCheck(1,Role.Medic,start+Vector2.right*12,"Medic 01");
                int Casualties(Section section,int at)
                {
                    for (int i=0;i<2;i++)
                    {
                        section.People[i].Health=Condition.Injured;
                        section.LocalReports[i]=new PersonReport(section.People[i],at);
                    }
                    game.Headquarters.Receive(new RollCall(section,at),at);
                    return net.Serial;
                }
                before=aired.Count;
                int one=Casualties(game.StageCheck(1,Role.Line,start,"Squad 07"),700);
                Listen(voices,30,0);
                Check(voices.Speaker=="Squad 07" && voices.Transmission.call.Say==Say.Wounded,"missing casualty call");
                int two=Casualties(game.StageCheck(1,Role.Line,start+Vector2.up*12,"Squad 08"),701);
                voices.Update(false,Skirmish.Step);
                Check(voices.Speaker=="Squad 07","second casualty cut off the first sentence");
                Listen(voices);
                Check(aired.Skip(before).SequenceEqual(new[]{one,two,two}),"casualty call waited behind a medic reply or lost its answer");

                // A loss and a burst of casualty reports compete for one channel.
                // Name the missing unit, then hear every squad within the original expiry.
                before=aired.Count;
                var machine=game.StageCheck(1,Role.Mole,start+Vector2.up*9,"Excavator 01");
                machine.Leader.Wound(false,800);
                game.Headquarters.Receive(new RollCall(machine,800),800);
                var expected=new List<int>{net.Serial};
                for (int i=3;i<=6;i++)
                    expected.Add(Casualties(game.StageCheck(1,Role.Line,start+Vector2.right*(i*5),$"Squad {i:00}"),800));
                Listen(voices,30,0);
                Check(voices.Speaker=="Command" && voices.Transmission.call.Say==Say.Silent &&
                    (voices.Caption.StartsWith("Excavator One.") || voices.Caption.StartsWith("[Excavator 01]")),
                    "busy loss report did not identify the missing unit: "+voices.Caption);
                Listen(voices,12*60,1f/60);
                Check(aired.Skip(before).Take(expected.Count).SequenceEqual(expected),
                    "a lost-unit exchange displaced an urgent casualty call");
                Listen(voices);
                expected.Add(expected[^1]);
                Check(aired.Skip(before).SequenceEqual(expected),"busy channel repeated a casualty or lost the closing reply");
            }
            finally
            {
                voices.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void Overlap()
        {
            var game=Flat();
            var start=Start(game);
            var team=game.StageCheck(1,Role.Line,start,"Squad 20");
            var other=game.StageCheck(1,Role.Line,OpenGround(game,start+Vector2.up*18),"Squad 02");
            var desk=game.Headquarters;
            other.Leader.Strain=.5f;
            desk.Receive(new RollCall(other,200),200);
            var host=new GameObject("Overlapping reports");
            var early=new SquadVoices(game,host.transform,threaded:true);
            var transmission=host.GetComponentInChildren<AudioSource>().clip;
            var together=new SquadVoices(game,host.transform,threaded:false);
            void Pump()
            {
                for (int i=0;i<30;i++)
                {
                    early.Update(false,0);
                    if (early.Filtering)
                        Check(System.Threading.SpinWait.SpinUntil(()=>!early.Filtering,5000),"radio worker stalled");
                }
                Listen(together,30,0);
            }
            try
            {
                // Keep the optional Command reply out of this exchange.
                desk.Net.Order(game.Groups[other.Id],300,Tasking.Hold);
                Pump();
                early.Update(false,7);
                together.Update(false,7);

                // One handset starts filtering the lower priority report.
                // The other sees both calls together. Compare the actual mix,
                // including the reported fight behind the next speaker.
                team.Leader.Strain=.5f;
                desk.Receive(new RollCall(team,400),400);
                int report=desk.Net.Serial;
                StartFiltering(early);
                desk.Incoming(other,401);
                float[] samples=null;
                var uploaded=new float[transmission.samples];
                early.Heard=(_,_,pcm,n)=>
                {
                    samples=pcm.AsSpan(0,n).ToArray();
                    Check(transmission.GetData(uploaded,0) && uploaded.AsSpan(0,n).SequenceEqual(samples),
                        "worker samples changed on upload");
                    for (int i=n;i<uploaded.Length;i++)
                        if (uploaded[i]!=0) throw new InvalidOperationException("Radio worker left a previous tail");
                };
                together.Heard=(_,_,pcm,n)=>Check(pcm.AsSpan(0,n).SequenceEqual(samples),"interrupted filtering changed the mix");
                Pump();
                Check(early.Spoken==2 && together.Spoken==2 && early.Transmission.call.Say==Say.Incoming &&
                    early.Speaker==other.Call && early.Caption==together.Caption,"a one-step escalation lost to an unplayed report");
                early.Update(false,7);
                together.Update(false,7);
                Pump();
                Check(early.Spoken==3 && together.Spoken==3 && early.Transmission.call.Serial==report &&
                    early.Transmission.call.Say==Say.TakingFire && early.Caption==together.Caption,"interrupted report lost its place");
            }
            finally
            {
                early.Dispose();
                together.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static string Exchanges()
        {
            var game=Flat();
            Vector2 Open(Vector2 near) => OpenGround(game,near);
            var start=Start(game);
            Dispatches(game.Map,start);
            DelayedContacts(game.Map,start);
            var squad=game.StageCheck(1,Role.Line,start,"Squad 01");
            var second=game.StageCheck(1,Role.Line,Open(start+new Vector2(-30,-8)),"Squad 20");
            var medic=game.StageCheck(1,Role.Medic,Open(start+new Vector2(-40,10)),"Medic 01");
            var host=new GameObject("Radio check");
            var voices=new SquadVoices(game,host.transform);
            var transmission=host.GetComponentInChildren<AudioSource>().clip;
            var uploaded=new float[transmission.samples];
            var beforeFilter=new SquadVoices(game,host.transform);
            var control=new List<(string speaker,string caption)>();
            beforeFilter.Heard=(speaker,caption,_,_)=>control.Add((speaker,caption));
            var heard=new List<(string speaker,string caption)>();
            var orders=new List<(int serial,Tasking task)>();
            var recording=new List<float>();
            int previousLength=0;
            voices.Heard=(speaker,caption,samples,length) =>
            {
                heard.Add((speaker,caption));
                var (call,first)=voices.Transmission;
                if (first && call.Say==Say.Order) orders.Add((call.Serial,call.Task));
                int end=Math.Max(length,previousLength);
                Check(transmission.GetData(uploaded.AsSpan(0,end),0) &&
                    uploaded.AsSpan(0,end).SequenceEqual(samples.AsSpan(0,end)),"Stale or missing audio in "+caption);
                for (int i=0;i<length;i++)
                {
                    if (!(Mathf.Abs(samples[i])<1)) throw new InvalidOperationException("Invalid radio sample: "+caption);
                    recording.Add(samples[i]);
                }
                for (int i=length;i<previousLength;i++)
                    if (samples[i]!=0) throw new InvalidOperationException("Previous transmission bled past "+caption);
                previousLength=length;
                for (int i=0;i<4000;i++) recording.Add(0);
            };
            var net=game.Headquarters.Net;
            var calls=new List<RadioCall>();
            net.Sent+=calls.Add;
            void Run(int ticks)
            {
                for (int i=0;i<ticks;i++) Tick(game,voices,beforeFilter);
            }
            List<RadioCall> Of(Section s) => calls.FindAll(c => c.Unit==s.Id);
            bool Addressed((string speaker,string caption) line,Section unit,string spokenName) =>
                line.speaker=="Command" && (line.caption.StartsWith(spokenName+", ") ||
                    (voices.Recorded>0 && line.caption.StartsWith($"[{unit.Call}] ")));
            try
            {
                Run(20);
                var group=game.Groups[squad.Id];
                // Only one listener starts filtering Hold before Move replaces it.
                game.Stop(group);
                StartFiltering(voices);
                Check(game.Move(group,Open(start+new Vector2(0,24))),"move refused");
                int move=net.Serial;
                voices.Update(true,0);
                beforeFilter.Update(true,0);
                Run(200);
                Check(heard.Count>=2 && heard.SequenceEqual(control),
                    "filtering a withdrawn order changed later calls: "+Transcript(heard)+" vs "+Transcript(control));
                beforeFilter.Dispose();
                beforeFilter=null;
                // This time both orders arrive on paused frames of one tick.
                var other=game.Groups[second.Id];
                Check(game.Move(other,Open(second.Position+Vector2.up*18)),"paused move refused");
                voices.Update(true,0);
                game.Stop(other);
                int hold=net.Serial;
                voices.Update(true,0);
                Run(100);
                Check(orders.SequenceEqual(new[]{(move,Tasking.Move),(hold,Tasking.Hold)}),
                    "expected only the replacement orders: "+Transcript(heard));
                Check(heard.Exists(h => Addressed(h,second,"Squad Two Zero")),
                    "lost a digit of the reinforcement's call sign: "+Transcript(heard));
                // Roster changes stagger the squad's roll call. Keep the same
                // movement deadline, then let the last member report to the
                // leader and the leader's next packet travel back to the FOB.
                if (group.EnRoute)
                {
                    Check(!squad.MembersInTransit,$"squad still moving at {game.Ticks}: {squad.Position} to {squad.Destination}");
                    int deadline=game.Ticks+2*Radio.Delay(squad,game.Company.Yard,false);
                    while (group.EnRoute && game.Ticks<deadline) Run(1);
                }
                var own=Of(squad);
                int order=own.FindIndex(c => c.Serial==move), ack=own.FindIndex(c => c.Say==Say.Ack);
                Check(order>=0 && ack>order && own[ack].Task==Tasking.Move,"move order not sent and answered: "+Describe(own));
                Check(own.Exists(c => c.Say==Say.InPosition),"no arrival call: "+Describe(own));
                Check(heard.Count>=2 && Addressed(heard[0],squad,"Squad One"),
                    "no addressed order: "+Transcript(heard));
                Check(heard[1].speaker=="Squad 01" && !heard[1].caption.Contains("Squad One"),
                    "expected a direct answer without echoing the name: "+Transcript(heard));

                // An enemy squad opens up from 40 m. The squad reports the
                // fight once and only ever gets more urgent until it is over.
                int calm=net.Serial;
                var enemy=game.StageCheck(-1,Role.Line,Open(squad.Position+new Vector2(40,0)));
                foreach (var p in enemy.People) p.Facing=Vector2.left;
                Run(1200);
                var fight=Of(squad).FindAll(c => c.Serial>calm);
                Check(fight.Exists(ReportsFight),"never called the fight: "+Describe(fight));
                var last=new Dictionary<Say,int>();
                foreach (var c in fight)
                {
                    if (c.Say is Say.Ack or Say.InPosition or Say.Order) continue;
                    if (last.TryGetValue(c.Say,out int at))
                        Check(c.At-at>=200 || c.Say is Say.ManDown or Say.Wounded or Say.Killed,
                            $"{c.Say} repeated {c.At-at} ticks apart: "+Describe(fight));
                    last[c.Say]=c.At;
                }
                Check(fight.Count(c => c.Say==Say.TakingFire)<=2,"taking fire told over and over: "+Describe(fight));

                // Wounding an already injured member doesn't increase the reported count.
                calm=net.Serial;
                var casualty=squad.People.FirstOrDefault(p=>p.Mobile && p.Health==Condition.Fit);
                Check(casualty!=null,"no fit soldier left for the casualty report: "+Describe(fight));
                casualty.Wound(false,game.Ticks);
                Check(casualty.Health==Condition.Injured,"failed to inflict a fresh wound");
                Run(120);
                var wounded=Of(squad).FindAll(c => c.Serial>calm);
                Check(wounded.Exists(c => c.Say is Say.ManDown or Say.Wounded or Say.Losses or Say.Killed),
                    $"no call for a new wound in slot {casualty.Slot}, reported {group.Wounded}: {Describe(wounded)}");
                Run(600);
                Check(heard.Exists(h => h.speaker=="Squad 01" && h.caption.StartsWith("Squad One.")),
                    "the squad never identified itself again: "+Transcript(heard));
                Check(voices.Spoken>=6,"the net said too little: "+voices.Spoken);
                Check(heard.TrueForAll(h => Ascii(h.caption)),"a caption the HUD cannot draw");
                for (int i=1;i<heard.Count;i++)
                    Check(heard[i].caption!=heard[i-1].caption || heard[i].speaker!=heard[i-1].speaker,
                        "the same line twice in a row: "+heard[i].caption);
                Check(heard.Exists(h => h.speaker=="Command" && !h.caption.StartsWith("Squad")) ||
                      heard.Exists(h => h.speaker!="Command" && h.speaker!="Squad 01"),
                    "nobody ever answered a call: "+Transcript(heard));
                // Let earlier calls finish, then feed the command post two
                // different sets of reported sightings with no new battlefield
                // sounds. Both warnings must reach the handset and get a reply.
                Listen(voices);
                var third=game.StageCheck(1,Role.Line,Open(start+Vector2.up*40),"Squad 03");
                void Distress(int at,Say expected)
                {
                    for (int i=0;i<third.People.Length;i++)
                    {
                        var member=third.People[i];
                        member.Strain=.6f;
                        var offset=Quaternion.Euler(0,0,90*(i%4))*Vector3.right;
                        Vector2 point=third.Position+(Vector2)offset*22;
                        member.Seen=new Sighting(i%4,at,"Seen",point,Vector2.up,Role.Line);
                        member.Heard=expected==Say.Swarmed ?
                            new Sighting(i+4,at,"Shared",point+Vector2.right,Vector2.up,Role.Line) : member.Seen;
                        third.LocalReports[i]=new PersonReport(member,at);
                    }
                    int before=heard.Count;
                    game.Headquarters.Receive(new RollCall(third,at),at+4);
                    var last=calls[calls.Count-1];
                    Check(last.Unit==third.Id && last.Say==expected && last.Urgency==2,"distress misreported: "+last.Say);
                    voices.Update(true,30);
                    Check(heard.Count==before,"spoke while paused");
                    voices.Update(false,Skirmish.Step);
                    voices.Update(true,30);
                    Check(heard.Count==before && voices.Caption==null,"prepared call played or showed a caption during pause");
                    // Give even a long recording half a second at 60 fps.
                    for (int f=0;f<30 && heard.Count==before;f++)
                    {
                        Check(voices.Caption==null,"caption preceded playback");
                        voices.Update(false,Skirmish.Step/3);
                    }
                    Check(heard.Count==before+1 && voices.Caption==heard[before].caption,"prepared call did not resume with its caption");
                    Listen(voices);
                    Check(heard.Count==before+2 && heard[before].speaker==third.Call && heard[before+1].speaker!=third.Call,
                        "expected one answer to distress: "+expected+" "+Transcript(heard.GetRange(before,heard.Count-before)));
                    if (expected==Say.Swarmed)
                        Check(heard[before+1].speaker=="Command","no command response to escalation");
                }
                Distress(game.Ticks+1,Say.Surrounded);
                Distress(game.Ticks+401,Say.Swarmed);
                var scout=game.StageCheck(1,Role.Sniper,Open(start+Vector2.up*30),"Sniper 01");
                var observer=game.Groups[scout.Id];
                var caller=game.Groups[third.Id];
                var witness=scout.People[0];
                bool Confirms(int key,int age)
                {
                    witness.Seen=new Sighting(key,game.Ticks-age,"Scout",start,Vector2.up,Role.Line);
                    observer.People[0]=new PersonReport(witness,game.Ticks);
                    return voices.SeesSameContact(caller,observer);
                }
                Check(!Confirms(999,0) && !Confirms(1,200) && Confirms(1,0),
                    "unrelated, stale or shared contacts wrongly confirmed");
                witness.Health=Condition.Unable;
                observer.People[0]=new PersonReport(witness,game.Ticks);
                Check(observer.People[0].Direct?.Key==1 && !voices.SeesSameContact(caller,observer,1) &&
                    !voices.SeesSameContact(caller,observer) && !voices.SeesSameContact(observer,caller),
                    "an inactive witness confirmed a contact or lost its history");
                scout.People[1].Seen=witness.Seen;
                observer.People[1]=new PersonReport(scout.People[1],game.Ticks);
                Check(voices.SeesSameContact(caller,observer,1) && voices.SeesSameContact(observer,caller),
                    "a second witness could not confirm the same contact");
                FieldChecks.WriteAudio("RadioNet",recording,22050);
                Debug.Log("RADIO transcript: "+Transcript(heard));
                return $"{net.Serial} calls, {voices.Spoken} lines spoken ({voices.Recorded} local), {voices.Dropped} dropped as stale or superseded, " +
                       $"{recording.Count/22050f:F0} s written";
            }
            finally
            {
                net.Sent-=calls.Add;
                beforeFilter?.Dispose();
                voices.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // The first minute of the same run is quiet. Let the order and its
        // answers finish before anyone has reason to report a fight.
        static void Quiet(List<RadioCall> aired,int lines)
        {
            Check(aired.Count(c=>c.Say==Say.Order)==1,"expected one Command order for the selection");
            Check(aired.Count(c=>c.Say==Say.Ack)==1 && aired.Count(c=>c.Say==Say.InPosition)<=1,
                "expected one reply and at most one arrival: "+Describe(aired));
            Check(lines==aired.Count && aired.TrueForAll(c=>c.Say is Say.Order or Say.Ack or Say.InPosition),
                "unprompted speech in a quiet company: "+Describe(aired));
        }

        static (int lines,List<Dispatch> log,string summary) Busy(Chatter mode)
        {
            var game=Flat();
            var start=Start(game);
            var selection=new List<Section>();
            for (int i=0;i<8;i++)
            {
                var at=OpenGround(game,start+new Vector2(-16*(i/4),(i%4-1.5f)*9));
                selection.Add(game.StageCheck(1,Role.Line,at,$"Squad {i+1:00}"));
            }
            selection.Add(game.StageCheck(1,Role.Medic,OpenGround(game,start+Vector2.left*30),"Medic 01"));

            var net=game.Headquarters.Net;
            var calls=new List<RadioCall>();
            var aired=new List<RadioCall>();
            var history=new List<Dispatch>();
            var host=new GameObject("Company radio check");
            var voices=new SquadVoices(game,host.transform);
            var previous=SquadVoices.Chatter;
            int samples=0;
            void Advance(int seconds)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond;i++)
                {
                    Tick(game,voices);
                    // Save each dispatch before it leaves the rolling log.
                    var log=game.Headquarters.Log;
                    if (log.Count==0) continue;
                    int added=log[0].Serial-history.Count;
                    Check(added>=0 && added<=log.Count,"lost radio history between ticks");
                    for (int j=added-1;j>=0;j--) history.Add(log[j]);
                }
            }
            try
            {
                SquadVoices.Chatter=mode;
                net.Sent+=calls.Add;
                voices.Heard=(speaker,caption,pcm,length)=>
                {
                    samples+=length;
                    var (call,first)=voices.Transmission;
                    if (mode==Chatter.Urgent)
                        Check(SquadVoices.Priority(call.Say)>=4 || call.Say==Say.Unable,"routine line in Urgent: "+caption);
                    // Replies add airtime but only the first line voices the call.
                    if (!first) return;
                    Check(calls.Any(c=>c.Serial==call.Serial),"heard a line without a call: "+caption);
                    if (call.Say==Say.Order) Check(speaker=="Command","order from "+speaker);
                    aired.Add(call);
                };
                Advance(1);
                // FieldGame.Issue submits one move per selected group on this tick.
                foreach (var team in selection)
                {
                    var move=new BattleOrder(Request.Move,game.Groups[team.Id])
                        { Point=OpenGround(game,team.Position+Vector2.up*18) };
                    Check(move.Apply(game).Ok,"move refused for "+team.Call);
                }
                Check(calls.Count(c=>c.At==game.Ticks && c.Say==Say.Order)==selection.Count,"incomplete move batch");
                Advance(59);
                if (mode==Chatter.Reduced) Quiet(aired,voices.Spoken);

                // As in Exchanges, guarantee a casualty report even if the
                // encounter is over quickly. Leave time for its reply.
                selection[0].People[2].Wound(false);
                Advance(15);
                int calm=net.Serial;
                for (int i=-1;i<=1;i++)
                {
                    var at=OpenGround(game,start+new Vector2(52,18+i*12));
                    game.StageCheck(-1,Role.Line,at);
                }
                Advance(105);
                Check(calls.Exists(c=>c.Serial>calm && ReportsFight(c)),mode+" had no contact reports");
                var urgent=calls.FindAll(c=>SquadVoices.Priority(c.Say)>=4);
                int voiced=aired.Count(c=>SquadVoices.Priority(c.Say)>=4);
                Check(urgent.Count>0 && voiced>0,mode+" never heard an urgent call");
                if (mode!=Chatter.Full)
                    foreach (var call in urgent)
                        if (game.Groups[call.Unit].LostAt<0)
                            Check(aired.Exists(line=>Covers(line,call)),
                                $"{mode} missed {game.Groups[call.Unit].Call} {call.Say}@{call.At}, sent {Describe(urgent)}, aired {Describe(aired)}");
                int lines=voices.Spoken;
                string summary=$"{mode} {calls.Count} calls, {lines} lines ({lines*60/game.Seconds:F1}/min), "+
                    $"{samples/22050f/game.Seconds:P1} airtime, {voices.Held} held, {voiced}/{urgent.Count} urgent voiced";
                return (lines,history,summary);
            }
            finally
            {
                SquadVoices.Chatter=previous;
                net.Sent-=calls.Add;
                voices.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // A repeated report can represent the same injury. For competing
        // reports in the queue, the worse (or newer on a tie) survives.
        static bool Covers(RadioCall aired,RadioCall call)
        {
            if (aired.Unit!=call.Unit) return false;
            if (aired.Say==call.Say) return true;
            if (aired.Say==Say.ManDown && call.Say==Say.Wounded) return false;
            if (aired.Say==Say.Wounded && call.Say==Say.ManDown && aired.At<=call.At)
                return call.At-aired.At<=30*Production.TicksPerSecond;
            if (Math.Abs(aired.At-call.At)>12*Production.TicksPerSecond) return false;
            int difference=SquadVoices.Priority(aired.Say)-SquadVoices.Priority(call.Say);
            return difference>0 || difference==0 && aired.Serial>call.Serial;
        }

        static void Dispatches(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost();
            var team=new Section(0,1,Role.Hauler,"Truck 01",start,-1,map,1);
            desk.Register(team);
            desk.Incoming(team,0);
            Check(desk.Log.Count==1 && !desk.Log[0].Position.HasValue,"unreported unit revealed its position");

            var radio=new Radio(desk,start);
            radio.Advance(200);
            var sent=team.Position;
            int arrives=200+Radio.Delay(team,start,false);
            radio.Report(team,false);
            team.Leader.Position+=Vector2.right*8;
            radio.Advance(arrives-1);
            Check(desk.Units[0].ReportedAt<0,"roll call arrived early");
            radio.Advance(arrives);
            desk.Incoming(team,arrives);
            var earlier=desk.Log[0];
            Check(earlier.Position==sent && earlier.ObservedAt==200 && earlier.At==arrives,
                "incoming warning used a live position or lost the radio delay");

            team.Leader.Strain=.5f;
            var update=new RollCall(team,400);
            team.Leader.Position+=Vector2.up*12;
            desk.Receive(update,410);
            Check(desk.Log[0].Position==update.AtPoint && desk.Log[0].ObservedAt==400 && desk.Log[0].At==410 &&
                desk.Log[1].Serial==earlier.Serial && desk.Log[1].Position==sent,
                "roll call used an old fix or moved a previous dispatch");

            // Drain a batch newest first. The callback sees the roll call
            // and sends another one, which must wait for its own arrival.
            radio.Advance(500);
            var group=desk.Units[0];
            int observed=-1;
            radio.Send(team,false,() =>
            {
                observed=group.ReportedAt;
                radio.Report(team,false);
            });
            radio.Report(team,false);
            radio.Advance(600);
            Check(observed==500 && group.ReceivedAt==600 && radio.Backlog==1,
                "a callback ran out of order or its reply arrived in the same batch");
            var previous=group.People;
            radio.Advance(700);
            Check(group.ReportedAt==600 && group.ReceivedAt==700 && previous[0].At==500 && radio.Backlog==0,
                "a follow-up report was lost or overwrote the earlier snapshot");

            var reports=new CommandPost();
            var first=new Sighting(1,3,"Observer",start,Vector2.up,Role.Line);
            reports.Receive(first,8);
            Check(reports.Log.Count==1 && reports.Log[0].Serial>0 && reports.Log[0].Position==start &&
                reports.Log[0].ObservedAt==3 && reports.Log[0].At==8,"missing first sighting or its original fix");
            int serial=reports.Log[0].Serial;
            var later=new Sighting(1,305,"Observer",start+Vector2.right,Vector2.up,Role.Line);
            reports.Receive(later,307);
            reports.Receive(first,308);
            reports.Receive(later,308);
            Check(reports.Log.Count==1 && reports.Contacts[1].Position==later.Position,
                "cooldown hid a fresh contact or a stale packet announced it");
            reports.Receive(new Sighting(1,306,"Observer",later.Position,Vector2.up,Role.Line),308);
            Check(reports.Log.Count==2 && reports.Log[0].Serial>serial && reports.Log[1].Position==start,
                "sighting cooldown failed at its boundary or the old location changed");
            reports.Receive(new Sighting(2,0,"Observer",start,Vector2.up,Role.Line),CommandPost.Expiry);
            Check(reports.Log.Count==2 && !reports.Contacts.ContainsKey(2),"expired sighting reached the log");
            int last=reports.Log[0].Serial;
            for (int i=0;i<24;i++)
            {
                reports.LogAt(800,"Update");
                var item=reports.Log[0];
                Check(item.Serial>last && !item.Position.HasValue && item.ObservedAt==800,
                    "a same-tick dispatch reused an identity or inherited a position");
                last=item.Serial;
            }
            Check(!reports.Log.Exists(item=>item.Serial==serial),"the first dispatch survived log eviction");
        }

        static void DelayedContacts(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost { Net=new RadioNet() };
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            var team=new Section(0,1,Role.Hauler,"Truck 01",start,-1,map,1);
            desk.Register(team);
            var group=desk.Units[0];
            desk.Receive(new RollCall(team,1),1);
            Sighting Seen(int key,int at,Vector2 offset) => new(key,at,team.Call,team.Position+offset,Vector2.up,Role.Line);

            var old=Seen(41,100,Vector2.right*12);
            desk.Receive(old,100);
            team.Leader.Seen=old;
            var pending=new RollCall(team,180);
            team.Leader.Seen=null;
            desk.ConfirmSurrender(new(){old.Key},old.Position,185,181);
            desk.Receive(pending,190);
            Check(group.ReportedAt==180 && !desk.Contacts.ContainsKey(old.Key) && !group.Contact && calls.Count==0,
                "a delayed roll call announced a confirmed surrender as contact");

            // One sighting aged out in transit. The other is recent but already surrendered.
            team.Leader.Seen=Seen(old.Key,179,Vector2.right*12);
            team.Leader.Heard=Seen(42,107,Vector2.up*24);
            var earlier=new RollCall(team,191);
            desk.Receive(earlier,192);
            Check(group.ReportedAt==191 && !group.Contact && calls.Count==0,"stale or surrendered sighting reported as contact");

            // At 84 ticks the replacement is still fresh, even without a map marker.
            var fresh=Seen(42,110,Vector2.up*24);
            team.Leader.Heard=fresh;
            desk.Receive(new RollCall(team,193),194);
            desk.Receive(earlier,194);
            Check(group.Contact && group.ReportedAt==193 && calls.Count==1 && calls[0].Say==Say.Contact &&
                calls[0].Count==1 && calls[0].Toward==fresh.Position-team.Position,"lost or mislocated the new contact");
            var held=group.People;
            desk.ConfirmSurrender(new(){fresh.Key},fresh.Position,194,193);
            Check(!group.Contact && held[0].Shared?.Key==fresh.Key && calls.Count==1,
                "late confirmation left contact active or rewrote the report");
        }

        static void SpeechMix()
        {
            const int rate=48000;
            var host=new GameObject("Speech mix");
            var clip=AudioClip.Create("Signal",rate,1,rate,false);
            try
            {
                var bus=host.AddComponent<BattleBus>();
                bus.Configure(rate,480);
                var signal=new float[rate];
                Array.Fill(signal,.1f);
                Check(clip.SetData(signal,0),"speech fixture");
                var sound=new BattleBus.Sound(clip);
                var combat=bus.Create();
                var warning=bus.Create();
                combat.Pan=-1;
                warning.Pan=1;
                combat.Gain=warning.Gain=.25f;
                bus.StartVoice(combat,sound,0,0,false,duck:true);
                bus.StartVoice(warning,sound,0,0,false);
                var block=new float[960];
                bus.Mix(block,2);
                float reference=block[^1];
                Check(reference>0 && block[^2]==reference,"unbalanced speech fixture");
                float Ratio(int blocks)
                {
                    for (int i=0;i<blocks;i++) bus.Mix(block,2);
                    Check(block[^1]==reference,"speech masked an incoming warning");
                    return block[^2]/reference;
                }
                bus.Speaking=true;
                float attack=Ratio(4), held=Ratio(20);
                bus.Speaking=false;
                float release=Ratio(20), recovered=Ratio(50);
                Check(attack>.88f && attack<.93f && held>.79f && held<.86f &&
                    release>.92f && release<.97f && recovered>.99f,"combat speech fade or recovery");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void FightTiming()
        {
            // A 40 ms stereo take with signal only on the right. The first
            // half alternates at Nyquist, the second holds a constant level.
            foreach (int rate in new[]{44100,48000})
            {
                var clip=AudioClip.Create("Radio timing",rate/25,2,rate,false);
                try
                {
                    var pcm=new float[clip.samples*2];
                    for (int i=0;i<clip.samples;i++)
                        pcm[i*2+1]=i>=clip.samples/2 || (i&1)==0 ? .5f : -.5f;
                    Check(clip.SetData(pcm,0),"radio timing fixture");
                    var take=SquadVoices.RadioSamples(new BattleBus.Sound(clip));
                    var line=new float[900];
                    SquadVoices.MixFight(take,line,.4f);
                    for (int i=20;i<441;i++) Check(Mathf.Abs(line[i])<.001f,"high frequencies aliased into radio");
                    Check(Mathf.Abs(line[461]-.1f)<.001f && Mathf.Abs(line[881]-.1f)<.001f &&
                        line[882]==0,"background lost a channel or changed duration");
                    SquadVoices.MixFight(take,new Span<float>(line,0,500),.2f);
                    Check(Mathf.Abs(line[499]-.15f)<.001f && Mathf.Abs(line[500]-.1f)<.001f,
                        "background overwrote the voice or crossed the end of the line");
                }
                finally { UnityEngine.Object.DestroyImmediate(clip); }
            }
        }

        // Threats all round, on one side and on a flank.
        static void Arcs()
        {
            var all=new List<Vector2>{ Vector2.right*20,Vector2.up*30,Vector2.left*25,Vector2.down*15 };
            Check(RadioNet.LargestGap(all,80)<130,"four sides not surrounded");
            var flank=new List<Vector2>{ Vector2.right*20,new Vector2(-10,30) };
            float gap=RadioNet.LargestGap(flank,80);
            Check(gap>=130 && gap<270,"front and side not a flank: "+gap);
            var front=new List<Vector2>{ Vector2.right*20,new Vector2(20,4) };
            Check(RadioNet.LargestGap(front,80)>=270,"one front called a flank");
            Check(RadioNet.LargestGap(new List<Vector2>{ Vector2.right*200,Vector2.left*200 },80)==360,"far threats counted close");
        }

        // Every line the net can say has a caption and a clip for every voice.
        static void Library()
        {
            var table=Resources.Load<TextAsset>("Field/Voices/Lines");
            Check(table!=null,"Lines.txt missing");
            foreach (var invalid in new[] { "Copy|0|Yes\nCopy|0|No", "Copy|0|Yes\nCopy|2|No", "Call|x|One|One" })
            {
                try { _=new RadioCatalog(invalid); }
                catch (System.IO.InvalidDataException) { continue; }
                throw new InvalidOperationException("Malformed radio catalog accepted: "+invalid);
            }
            var catalog=new RadioCatalog(table.text);
            void Verify(string folder,string key)
            {
                var clip=Resources.Load<AudioClip>($"Field/Voices/{folder}/{key}");
                Check(clip!=null && clip.channels==1 && clip.length>.15f && clip.length<6,$"bad clip {folder}/{key}");
            }
            foreach (var sign in catalog.Signs.Values)
            {
                Check(Ascii(sign.text),"invalid call sign: "+sign.text);
                Verify("Command",sign.key+"0");
                Verify("Field"+sign.slot,sign.key+"0");
                Verify("Field"+sign.slot,sign.key+"1");
            }
            var needed=new List<string>{ "Copy","CopyUrgent","CopyWounded","CopyContact",
                "CopyIncoming","WellDone","Check","Lost","Unable","InPosition","Paused","Home","Back","ContactMen",
                "ContactArmour","Close","Fifty","Hundred","Far","TakingFire","NeedHelp","Incoming","Engaged","SeeThem",
                "Near","Distant","Steady","MedicHere","Gone","Hit","Burning","Killed","Quiet","FallBack" };
            foreach (Tasking t in Enum.GetValues(typeof(Tasking)))
            {
                needed.Add("Ack"+t);
                needed.Add("Order"+t);
            }
            foreach (var say in new[]{ Say.Pinned,Say.Flanked,Say.Surrounded,Say.Swarmed,Say.Losses,Say.ManDown,Say.Wounded,
                Say.AmmoLow,Say.AmmoOut,Say.Spent }) needed.Add(say.ToString());
            foreach (var b in new[]{ "North","NorthEast","East","SouthEast","South","SouthWest","West","NorthWest" }) needed.Add(b);
            foreach (var call in new[]{ "Squad","Medic","Carrier","Gunners","AT","Tank","IFV","AFV",
                "Sniper","Mortar","Drone","Freight","Ambulance","Excavator","Crew" })
            {
                Check(catalog.Signs.ContainsKey(call),"missing unnumbered call sign for "+call);
                for (int n=1;n<=16;n++)
                    Check(catalog.Signs.ContainsKey($"{call} {n:00}"),$"missing numbered call sign for {call} {n}");
            }
            for (int digit=0;digit<10;digit++) needed.Add("Number"+digit);
            foreach (var key in needed) Check(catalog.Captions.ContainsKey(key),"no line for "+key);
            Check(catalog.Slots.Count>=6,"too few field voices: "+catalog.Slots.Count);
            foreach (var pair in catalog.Captions)
            {
                string line=pair.Key;
                bool chief=line.StartsWith("Order") || line.StartsWith("Copy") || line is "WellDone" or "Check" or "Lost";
                for (int variant=0;variant<pair.Value.Count;variant++)
                {
                    Check(Ascii(pair.Value[variant]),"caption the HUD cannot draw: "+pair.Value[variant]);
                    if (chief || line.StartsWith("Number")) Verify("Command",line+variant);
                    if (!chief) foreach (int slot in catalog.Slots) Verify("Field"+slot,line+variant);
                }
            }
        }

        static bool Ascii(string text)
        {
            foreach (char c in text) if (c<' ' || c>'~') return false;
            return text.Length>0;
        }

        static string Describe(List<RadioCall> calls) =>
            string.Join(", ",calls.ConvertAll(c => $"{c.Unit}/{c.Say}@{c.At}"));

        static string Transcript(List<(string speaker,string caption)> lines) =>
            string.Join(" | ",lines.ConvertAll(l => l.speaker+": "+l.caption));
    }
}
