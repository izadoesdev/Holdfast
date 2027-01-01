using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Scene=Siltline.FieldBanter.Scene;

namespace Siltline.Editor
{
    // The company net. What squads report comes from their own roll calls, and
    // a fight escalates instead of repeating. What is said of it is the worst
    // news first, once, with room left on the net and a caption the HUD can
    // draw. The set itself is silent until somebody keys it and again after
    // his squelch tail, and every line the game asks for has been recorded.
    public static class RadioChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Radio net: "+message);
        }

        // A squad comes through thinner from the far side of the map than from home, inside a house or not, until a radio
        // station stands beside it. A jammer leaves it no more than the poorest link.
        static void Links(Vale vale)
        {
            var game=new Skirmish(vale);
            using var headset=new Headset(game);
            float Link(Vector2 at) => headset.Voices.Link(game.Groups[game.StageCheck(1,Role.Line,OpenGround(game,at)).Id]);
            var yard=game.Of(-1).Yard;
            float home=Link(game.Company.Yard+Vector2.right*7), away=Link(yard);
            Check(away<home,$"a squad at the enemy's yard comes through at {away:F1} dB, one at home at {home:F1}");
            game.Complete(new Assignment { Type=Works.Relay,Side=1,Start=yard,End=yard });
            Check(Link(yard)>away,"a radio station did not bring a distant squad any nearer");
            var enemy=game.StageCheck(-1,game.Of(-1).LightTransport,OpenGround(game,yard));
            game.Jammers.Add(new Skirmish.Jammer(enemy,yard,-Skirmish.JamDeploy));
            Check(Link(yard)<=away,"a jammed squad came through all the same");
        }

        static void Overheard(Vale vale)
        {
            Check(Blueprint.Of(Works.Relay).Description.Contains("Hears enemy orders nearby"),"radio tile omits listening");
            Skirmish Replay(int viewer,bool named=true)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,aiMask:named ? 2 : 0)) { Viewer=viewer };
                if (!named) game.Handover(-1);
                string surname=game.Resident.Name.Split(' ')[1];
                string full=named ? surname+" is sending " : "Overheard · ";
                string partial=named ? "Overheard · "+surname+" · " : "Overheard · ";
                bool Intercept(Dispatch line) => line.Text.StartsWith("Overheard") || line.Text.Contains(" is sending ");
                var desk=game.Headquarters;
                var enemy=game.Of(-1);
                var radio=game.RadioFor(-1);
                var town=game.Towns[2];
                Check(game.Map.Routes.Nearest(Vector2.MoveTowards(town.Center,enemy.Yard,90),Travel.Wheel,out var at,30),"no road");
                var tank=game.StageCheck(-1,Role.Tank,at);
                var foot=game.StageCheck(-1,Role.Line,at);
                var house=game.Structures.First(b=>b.Holdable && b.BuiltBy==0 && b.Plan!=null &&
                    b.Name.EndsWith(" "+game.Map.Size.Grid(b.Center)) && game.Structures.Count(h=>h.Plan?.label==b.Plan.label)>1 &&
                    !game.Towns.Any(t=>(t.Center-b.Door).sqrMagnitude<81));
                int calls=0,tones=0;
                desk.Reported+=(kind,at,id)=>
                {
                    if (kind!=DeskUpdate.Intercepted) return;
                    Check(at==town.Center,"an intercept gave away more than the town");
                    ++tones;
                };
                desk.Net.Sent+=_=>calls++;
                void Send(Section unit,Vector2 goal,Structure post=null) =>
                    game.Transmit(unit,post==null ? Intent.Move : Intent.Garrison,goal,"private",post,purpose:MovePurpose.Attack);
                void Hear(string why,string expected=null)
                {
                    game.RadioFor(1).Advance(game.Ticks+=100);
                    int before=calls,contacts=desk.Contacts.Count,heard=tones;
                    radio.Advance(game.Ticks);
                    Check(tones-heard==(expected!=null && !expected.EndsWith("…") ? 1 : 0),why+" / wrong intercept signal count");
                    Check(calls==before && desk.Contacts.Count==contacts,why+" changed voice or contacts");
                    var lines=desk.Log.Where(Intercept).ToArray();
                    Check(lines.Length==(expected==null ? 0 : 1),why+" / "+string.Join(", ",lines.Select(d=>d.Text)));
                    if (expected==null) return;
                    var line=lines[0];
                    Check(line.Text==(expected.EndsWith("…") ? partial : full)+expected && line.Kind==DeskUpdate.Info && !line.Urgent &&
                        line.Unit==-1 && line.Position==null,why+" / "+line.Text);
                    if (expected.EndsWith("…"))
                        Check(!desk.Intercepts.Any(c=>c.at==game.Ticks),"fragment changed the field");
                    desk.Log.Remove(line);
                }
                Site Relay(int side,Vector2 point)
                {
                    game.Complete(new Assignment { Type=Works.Relay,Side=side,Start=point,End=point });
                    return game.Of(side).Sites[^1];
                }
                tank.Radio=0;
                Send(game.StageCheck(-1,Role.Line,game.Company.Yard),town.Center);
                Hear("yard alone");
                var relay=Relay(1,at);
                Send(game.StageCheck(-1,Role.Line,game.Company.Yard),town.Center);
                Hear("distant mast");
                Send(tank,town.Center);
                Check(!desk.Log.Any(Intercept),"heard before receipt");
                Hear("spoken move","armour towards "+town.Name);
                var call=FieldHud.Intercept(desk,game.Ticks);
                Check(call.action==Action.OverheardTown && call.town==2 && call.side==-1 &&
                    call.text==full+"armour towards "+town.Name && call.alpha==1,"wrong town under score");
                var click=FieldGame.OrderRow.Of(call.action);
                Check(click.Does==FieldGame.OrderRow.Of(Action.TownLabel).Does && click.Sound==KeySound.None &&
                    click.Has(OrderTrait.LeftOnly) && click.Sign==null,"intercept is not a silent camera link");
                const int second=Production.TicksPerSecond;
                Check(FieldHud.Intercept(desk,game.Ticks+10*second,2).alpha==.5f &&
                    FieldHud.Intercept(desk,game.Ticks,0).text==null &&
                    FieldHud.Intercept(desk,game.Ticks+20*second).text==null,"wrong mark or fade");
                tank.Leader.Driver=new RoadUser(tank.Leader);
                Check(tank.Carries(tank.Accepted,tank.Leader.Asked,default,false),"repeat fixture did not set off");
                Send(tank,tank.Leader.Asked);
                Hear("carry on");
                foot.Radio=0;
                Send(foot,house.Door,house);
                Hear("ambiguous garrison","infantry …");
                Send(foot,game.Company.Yard);
                Hear("private site","infantry …");
                // Buffered with relay support is one word on either side of clear visual range.
                var terminal=Relay(-1,at);
                tank.Radio=1;
                Send(tank,game.Towns[0].Center);
                Hear("one word","armour …");
                Check(desk.Intercepts.Count==0 && FieldHud.Intercept(desk,game.Ticks).text==null,"fragment left a mark");
                terminal.Lost=true;
                tank.Radio=0;
                Send(tank,town.Center);
                game.Transmit(tank,Intent.Hold,at,"cancel");
                Hear("superseded");
                relay.Lost=true;
                Send(foot,town.Center);
                Hear("lost");
                relay.Lost=false;
                Send(tank,town.Center);
                Send(game.StageCheck(-1,Role.Tank,at),town.Center);
                Hear("restored and repeats folded","armour towards "+town.Name);
                game.Transmit(game.StageCheck(-1,Role.Tank,at),Intent.Move,town.Center,"Retake town",purpose:MovePurpose.Attack);
                Hear("what he means by it","armour to retake "+town.Name);
                foreach (int side in new[]{1,-1})
                {
                    var carrier=game.StageCheck(side,game.Of(side).LightTransport,at);
                    game.Jammers.Add(new Skirmish.Jammer(carrier,at,game.Ticks-Skirmish.JamDeploy));
                    Send(game.StageCheck(-1,Role.Line,at),town.Center);
                    Hear("jammed "+side);
                    game.Jammers.Clear();
                }
                terminal.Lost=false;
                var other=Relay(-1,at+Vector2.right*30);
                enemy.Phones.Add(new Skirmish.PhoneLine(new Skirmish.PhoneEnd(terminal),new Skirmish.PhoneEnd(other)));
                Check(game.Phones.Wired(-1,at),"telephone fixture");
                Send(game.StageCheck(-1,Role.Line,at),town.Center);
                Hear("wired");
                enemy.Phones.Clear();
                terminal.Lost=other.Lost=true;
                Relay(1,enemy.Yard);
                Send(game.StageCheck(-1,Role.Line,enemy.Yard),town.Center);
                Hear("silent signal");
                relay.Lost=true;
                game.StageCheck(1,Profile.FieldBus,at);
                Send(game.StageCheck(-1,Role.Line,at),town.Center);
                Hear("deployed bus","infantry towards "+town.Name);
                game.Reclaim(-1);
                Send(game.StageCheck(-1,Role.Line,at),town.Center);
                Hear("human command");
                return game;
            }
            Replay(1,named:false);
            var a=Replay(1);
            var b=Replay(-1);
            Check(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),"overhearing depended on viewer");
            a.Headquarters.Intercepts.Clear();
            Check(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),"town marks changed the battle");
        }

        static void EngineBearings(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true));
            foreach (int side in new[]{1,-1})
            {
                var desk=game.Desk(side);
                var guard=game.StageCheck(side,Role.Line,game.Of(side).Yard);
                int calls=0,tones=0;
                desk.Net.Sent+=_=>calls++;
                desk.Reported+=(_,_,_)=>tones++;
                var hash=game.StateHash();
                var state=game.LanFingerprint();
                int start=desk.Log.Count;
                void Hear(int tick,Vector2 way) => desk.HearEngine(new Sighting(42,tick,guard.Call,
                    guard.Position+way*100,default,Role.Hauler),guard.Position,guard.Id,false);
                Hear(1,Vector2.right);
                var line=desk.Log[0];
                Check(line.Heard && line.Urgent && line.Unit==guard.Id && !line.Position.HasValue &&
                    line.Text.EndsWith("Engine to the east"),"engine bearing missing or located");
                Hear(2,Vector2.right);
                Hear(3,Vector2.right-Vector2.up);
                Hear(4,Vector2.up);
                Check(desk.Log.Count==start+2 && desk.Log[0].Text.EndsWith("Engine to the north"),
                    "a wavering sound repeated or a turn was missed");
                Hear(4+CommandPost.FightQuiet,Vector2.up);
                Check(desk.Log.Count==start+3 && desk.Contacts.Count==0 && calls==0 && tones==2 &&
                    game.StateHash()==hash && game.LanFingerprint()==state,"a returning engine was lost or changed the battle or voice net");
            }
        }

        static void DroneFinds(Vale vale)
        {
            var game=new Skirmish(vale);
            var desk=game.Headquarters;
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            var scout=game.StageCheck(1,Role.Line,game.Map.Yard);
            var tank=new Sighting(9000,1,scout.Call,scout.Position+Vector2.up*300,default,Role.Tank);
            void Watch(int tick,bool news) => desk.Net.Found(desk.Units[scout.Id],tick,tank,news);
            Watch(1,true);
            Watch(2,true);
            Watch(1+CommandPost.FightQuiet,false);
            Check(calls.Count==1 && calls[0].Say==Say.Contact && calls[0].Armour && calls[0].Unit==scout.Id,
                "a tank the drone found was not called exactly once");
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
                void Stock(int rounds)
                {
                    p.BlastAmmo=Math.Min(rounds,team.Stats.BlastFor(team.Equipment));
                    p.Rounds()=rounds;
                }
                Stock(1);
                Report(1300);
                Report(2600);
                Check(Count(Say.AmmoLow)==1 && Count(Say.AmmoOut)==0,role+" missed or repeated low report");
                Check((p.Member.CarriesLauncher ? --p.BlastAmmo==0 : p.SpendRound()) && Count(Say.AmmoOut)==0,role+" predicted an empty load");
                Report(2900);
                Report(4200);
                Check(Count(Say.AmmoOut)==1,role+" missed or repeated empty report");
                Stock(team.Stats.StoresFor(team.Equipment));
                Report(4400);
                Stock(0);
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

        public static string Run(Vale vale)
        {
            ReceiverInterference();
            Links(vale);
            Overheard(vale);
            EngineBearings(vale);
            DroneFinds(vale);
            LoadReports(vale);
            Arcs();
            MissingCrew();
            var flat=Flat();
            Warnings(flat.Map,Start(flat));
            OneFight(flat.Map,Start(flat));
            LossCauses(flat.Map,Start(flat));
            Missed(vale);
            Endangered(vale);
            Arrivals(flat.Map,Start(flat));
            QuietSquad(flat.Map,Start(flat));
            Dispatches(flat.Map,Start(flat));
            DelayedContacts(flat.Map,Start(flat));
            Receiver();
            EnemyVoices();
            SpeechMix();
            AfterLoss();
            Conversations();

            var previous=SquadVoices.Chatter;
            try
            {
                SquadVoices.Chatter=Chatter.Reduced;
                Answers();
                PromptAnswers();
                ReplyInContact();
                FireAfterReplies();
                NamedLoss();
                NewTank();
                SaidOnce();
                HitCalls();
                MateDown();
                WorstFirst();
                OneManTwoTeams();
                LastSpeaker();
                LastWord();
                WoundedSpeaker();
                ShellWarning();
                Contacts();
                FireSide();
                Signals();
                FireReminder();
                ArmourBreaksIn();
                Duels();
                Encounter();
                SilencedCrew();
                LateLine();
                var full=Busy(Chatter.Full);
                var reduced=Busy(Chatter.Reduced);
                var urgent=Busy(Chatter.Urgent);
                Check(urgent.talk<reduced.talk && reduced.talk<=full.talk,
                    $"no reduction: {full.summary}, {reduced.summary}, {urgent.summary}");
                Check(full.log.SequenceEqual(reduced.log) && full.log.SequenceEqual(urgent.log),
                    "radio chatter changed the text log");
                var casts=Enum.GetValues(typeof(Faction)).Cast<Faction>().Select(army=>(army,VoiceBank.Load(army))).ToArray();
                Spoken(casts);
                return $"Busy company: {full.summary} / {reduced.summary} / {urgent.summary}. {Library(casts)}";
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
            Check(game.Phones.Order(game.Groups[crew.Id],at,true)==null,"failed to wire relay");
            for (int i=game.Company.Phones[0].Duration;i>0;i--) game.Phones.Step();
            Check(game.Phones.Wired(1,at),"the wire never reached the relay");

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

        // Every line the game asks for by name. Orders and reports add their own.
        static IEnumerable<string> Wanted()
        {
            foreach (Tasking task in Enum.GetValues(typeof(Tasking))) yield return "Ack"+task;
            foreach (var say in new[]{ Say.Unable,Say.InPosition,Say.Paused,Say.Pinned,Say.Flanked,Say.Surrounded,Say.Swarmed,Say.Incoming,
                Say.ManDown,Say.Wounded,Say.Killed,Say.Losses,Say.AmmoLow,Say.AmmoOut,Say.Spent,Say.FallBack,Say.Quiet,Say.Home,Say.Back })
                yield return say.ToString();
            foreach (string key in new[]{ "VehicleAckMove","VehicleInPosition","VehicleContact","VehicleHit","VehicleBurning",
                "ContactInfantry","ContactTruck","ContactArmour","ContactTank","Where","WhereClose","From","SeeThem",
                "TakingFire","TakingFireUnknown","JointFire","JointStuck","KilledMore","LastMen","NeedFire","NeedSmoke","NeedHelp","NeedMedic",
                "MedicHere","Near","Distant","Engaged","Gone","AnswerWhere","AnswerNoIdea","AnswerHurt","AnswerCant","SelfHit","AnswerSelf",
                "AgainPinned","AgainFire","AgainManDown","AgainContact","AgainArmour" }) yield return key;
            foreach (string key in Desk) yield return key;
        }

        // Those only the command post says.
        static readonly string[] Desk={ "CopyContact","CopyWounded","CopyIncoming","CopyUrgent","AskWhere","AskHurt","AskSelf","AskMove","AskAgain",
            "WarnTank","WarnArmour","GroupPinned","GroupLost","WellDone","Check","CheckAgain","Lost","TownTaken","TownLost","TownContested",
            "BattleWon","BattleLost" };

        // To everybody, so nobody is called first.
        static bool ToAll(string key) => key.StartsWith("Town") || key.StartsWith("Battle");

        // As many as an army has. Squads 11 and 16 share the first.
        static readonly string[] Leaders={ "SquadA","SquadB","SquadC","SquadD","SquadE" };

        // A cast that has said everything, a dozen ways each, two and a half
        // seconds long. There is no sound behind it: the net runs on its list.
        static VoiceBank Cast(Skirmish game)
        {
            var list=new StringBuilder("man\tCommand\tCommand\n");
            foreach (string man in Leaders) list.Append($"man\t{man}\tSquad\n");
            var clips=new StringBuilder();
            foreach (string key in Wanted().Prepend("Name"))
            {
                bool desk=Desk.Contains(key), name=key=="Name", called=desk && !ToAll(key) || key=="Gone";
                for (int variant=0;variant<(name ? 4 : 12);variant++)
                {
                    string slot=key switch { "From" => "dir", "Where" => "range", _ => null };
                    string words=name ? "{unit}" : slot!=null ? $"{{{slot}}}, {variant}." : $"{(called ? "{unit}. | " : "")}{key} {variant}.";
                    if (key is "Check" or "AskHurt" or "AskSelf") words=words.TrimEnd('.')+(key=="AskSelf" ? "？" : "?");
                    // Every other wording of a team speaks for more than one man.
                    list.Append($"line\t{key}\t{variant}\t{(desk || name && variant==0 ? "command" : "calm")}\t{(desk || name || variant%2==0 ? "" : "we")}{(key=="VehicleHit" && variant<6 ? " holds" : "")}\t{words}\t{words.Replace('？','?')}\n");
                    foreach (string man in desk || name && variant==0 ? new[]{ "Command" } : Leaders)
                    {
                        // Nobody but headquarters has the tanks' names on tape.
                        if (name) foreach (string call in game.OwnDesk.Units.Select(unit => unit.Call).Distinct().Where(call => man=="Command" || !call.StartsWith("Abrams"))) clips.Append($"clip\t{man}/Name{variant}_0_{call.Replace(" ","")}\t.6\n");
                        else if (slot!=null) foreach (string value in slot=="dir" ? new[]{ "E","NE","N","NW","W","SW","S","SE" } : new[]{ "50","100","150","200","250" })
                            clips.Append($"clip\t{man}/{key}{variant}_0_{value}\t2.5\n");
                        else clips.Append($"clip\t{man}/{key}{variant}_{(called ? 1 : 0)}\t2.5\n");
                    }
                }
            }
            return new VoiceBank("Field/Voices/Nobody",list.Append(clips).ToString());
        }

        // The commander's headset without a sound device: the test sends the
        // reports and reads what goes out.
        sealed class Headset : IDisposable
        {
            const float Frame=1f/60;
            internal readonly Skirmish Game;
            internal readonly SquadVoices Voices;
            internal readonly List<(float at,SquadVoices.Turn turn)> Aired=new();
            // Talk is what was on the air. A man who falls in the middle of a sentence doesn't finish it.
            internal float Clock, Talk;

            internal Headset(Skirmish game,VoiceBank bank=null)
            {
                Game=game;
                Voices=new SquadVoices(game,null,bank ?? Cast(game));
                Voices.Aired=turn =>
                {
                    Check(Ascii(turn.Caption),"a caption the HUD cannot draw: "+turn.Caption);
                    Aired.Add((Clock,turn));
                };
            }

            internal void Listen(float seconds,bool paused=false)
            {
                for (int i=Mathf.RoundToInt(seconds/Frame);i>0;i--)
                {
                    Voices.Update(paused,Frame);
                    if (!paused) Clock+=Frame;
                    if (!paused && Voices.Caption!=null) Talk+=Frame;
                }
            }

            internal void Play(float seconds)
            {
                for (int i=Mathf.RoundToInt(seconds*Production.TicksPerSecond);i>0;i--)
                {
                    Game.Tick();
                    Listen(Skirmish.Step);
                }
            }

            // What was said since the last time somebody asked.
            internal List<SquadVoices.Turn> Heard()
            {
                var heard=Aired.ConvertAll(line => line.turn);
                Aired.Clear();
                return heard;
            }

            public void Dispose() => Voices.Dispose();
        }

        static Section Squad(Skirmish game,string call,float along,float up=0) =>
            game.StageCheck(1,Role.Line,OpenGround(game,Start(game)+new Vector2(along,up)),call);

        static string Transcript(IEnumerable<SquadVoices.Turn> turns) => string.Join(" | ",turns.Select(t => t.Speaker+": "+t.Caption));

        // An order from the player's hand is answered the moment a unit has it, on a busy net too, once for the whole
        // selection, never in the words of the answer before, and never before anybody knows whether it can be done.
        static void PromptAnswers()
        {
            var game=Flat();
            var first=game.Groups[Squad(game,"Squad 11",0).Id];
            var other=game.Groups[Squad(game,"Squad 12",0,18).Id];
            var net=game.Headquarters.Net;
            using var headset=new Headset(game);
            headset.Play(1);
            headset.Heard();
            string before=null;
            foreach (var task in new[]{Tasking.Move,Tasking.Hold,Tasking.Move,Tasking.Move,Tasking.Run,Tasking.Move,Tasking.Hold,Tasking.Hold,Tasking.Move,Tasking.Move})
            {
                game.Tick();
                headset.Voices.Ordered();
                net.Order(first,game.Ticks,task);
                net.Order(other,game.Ticks,task);
                headset.Listen(.5f);
                Check(headset.Aired.Count==0,"answered before the order had arrived");
                net.Answer(first,game.Ticks,default);
                headset.Listen(.1f);
                Check(headset.Aired.Count==1 && headset.Aired[0].turn is { Unit:var unit, Call:{ Say:Say.Ack } call } && unit==first.Id && call.Task==task,
                    "no prompt answer to "+task+": "+Transcript(headset.Aired.Select(line => line.turn)));
                string words=headset.Aired[0].turn.Wordings[^1];
                Check(words!=before,"answered twice in the same words: "+words);
                before=words;
                // The others have nothing to add.
                net.Answer(other,game.Ticks,default);
                headset.Listen(4);
                Check(headset.Heard().Count==1,"one order was answered twice");
            }
            // One who can't do it says so and nothing else, even while somebody reports a contact.
            var stuck=game.Teams(1).First(team => team.Id==first.Id);
            stuck.Respond("No way through",OrderReply.Refused);
            game.Tick();
            headset.Voices.Ordered();
            net.Order(first,game.Ticks,Tasking.Move);
            headset.Voices.Tell(new SquadVoices.News { Call=new RadioCall(game.Ticks,other.Id,9000,Say.Killed,1,1) });
            net.Answer(first,game.Ticks,new RollCall(stuck,game.Ticks));
            headset.Listen(12);
            Check(headset.Heard().Where(t => t.Unit==first.Id).Select(t => t.Call.Say).SequenceEqual(new[]{Say.Unable}),"a refusal was swallowed or answered with a yes");
            // What a unit does by itself it does without a word, setting out and arriving.
            game.Tick();
            headset.Listen(1);
            net.Order(first,game.Ticks,Tasking.Move);
            net.Answer(first,game.Ticks,default);
            headset.Listen(20);
            net.Arrived(first,game.Ticks);
            headset.Listen(20);
            Check(headset.Heard().Count==0,"answered an order the player did not give");
            game.Tick();
            headset.Voices.Ordered();
            net.Order(first,game.Ticks,Tasking.Move);
            net.Answer(first,game.Ticks,default);
            headset.Listen(20);
            net.Arrived(first,game.Ticks);
            headset.Listen(20);
            Check(headset.Heard().Select(t => t.Call.Say).SequenceEqual(new[]{Say.Ack,Say.InPosition}),"the player's own order went unanswered");
            // A drive that waited for passengers is still the player's when it leaves, long after the click.
            game.Tick();
            headset.Listen(1);
            net.Order(first,game.Ticks,Tasking.Move,waited:true);
            net.Answer(first,game.Ticks,default);
            headset.Listen(20);
            net.Arrived(first,game.Ticks);
            headset.Listen(20);
            var heard=headset.Heard();
            Check(heard.Select(t => t.Call.Say).SequenceEqual(new[]{Say.Ack,Say.InPosition}),"the drive that waited was answered with: "+Transcript(heard));
            game.Tick();
            headset.Voices.Ordered();
            net.Order(first,game.Ticks,Tasking.Move);
            net.Answer(first,game.Ticks+3*Production.TicksPerSecond,default);
            headset.Listen(4);
            Check(headset.Heard().Count==0,"a late copy played after the order was old");
        }

        static void ReplyInContact()
        {
            var game=Flat();
            var squad=Squad(game,"Squad 11",0);
            var scout=Squad(game,"Squad 12",0,18);
            var unit=game.Groups[squad.Id];
            var net=game.Headquarters.Net;
            using var headset=new Headset(game);
            headset.Play(1);
            headset.Heard();
            // Six changes of direction before the next roll call can get through.
            // The first answer has to cut into a live armour report.
            squad.FreeChannel=game.Ticks+CommandPost.FightQuiet;
            var seen=new Sighting(9000,game.Ticks,scout.Call,scout.Position+Vector2.right*60,Vector2.up,Role.Tank);
            net.Duel(game.Groups[scout.Id],game.Ticks,seen,seen.Position-scout.Position);
            headset.Listen(.1f);
            Check(headset.Aired.Count==1 && headset.Aired[0].turn.Call.Say==Say.Duel,"no contact to interrupt");
            headset.Heard();
            for (int i=0;i<6;i++)
            {
                headset.Voices.Ordered();
                Check(game.Move(unit,Start(game)+Vector2.right*(i%2==0 ? 20 : 30)),"order refused");
                Check(!net.Confirmed(unit),"the previous reply stood for a new order");
                headset.Play(.5f);
                Check(net.Confirmed(unit) && squad.LastOrder==unit.Issued && unit.Pending,
                    "the squad started but its card waited for the whole roll call");
                Check(headset.Aired.Count>0 && headset.Aired.All(line=>line.turn.Call.Say==Say.Ack),
                    "no immediate answer over contact");
                if (headset.Aired.Count>1)
                {
                    var previous=headset.Aired[^2];
                    Check(headset.Aired[^1].at>=previous.at+previous.turn.Seconds,"restarted the same answer mid-word");
                }
            }

            // A second sighting waits behind the answer and expires even if the
            // picture runs ahead of the recording.
            var later=new Sighting(9001,game.Ticks,scout.Call,scout.Position+Vector2.up*60,Vector2.up,Role.Tank);
            net.Duel(game.Groups[scout.Id],game.Ticks,later,later.Position-scout.Position);
            headset.Listen(.1f);
            game.AdvanceTicks(Sighting.ReportLife);
            headset.Listen(10);
            Check(!headset.Heard().Exists(t=>t.Call.ContactKey==later.Key),"read out a stale contact after the reply");

            scout.People[1].Health=Condition.Injured;
            scout.LocalReports[1]=new PersonReport(scout.People[1],game.Ticks);
            game.Headquarters.Receive(new RollCall(scout,game.Ticks),game.Ticks);
            headset.Listen(1);
            Check(headset.Voices.Speaker==scout.Call && headset.Aired.Exists(t=>t.turn.Call.Say==Say.ManDown),
                "no casualty report to protect");
            headset.Voices.Ordered();
            net.Order(unit,game.Ticks,Tasking.Move);
            net.Answer(unit,game.Ticks,default);
            headset.Listen(.1f);
            Check(headset.Voices.Speaker==scout.Call,"the order cut off a casualty report");
        }

        // The channel is busy with answers longer than a contact report lives.
        // The squad still under fire must give its bearing, the one in the clear must not.
        static void FireAfterReplies()
        {
            foreach (bool quiet in new[]{false,true})
            {
                var game=Flat();
                var team=Squad(game,"Squad 11",0);
                var first=game.Groups[Squad(game,"Squad 12",0,18).Id];
                var second=game.Groups[Squad(game,"Squad 13",0,-18).Id];
                var desk=game.Headquarters;
                var calls=new List<RadioCall>();
                desk.Net.Sent+=calls.Add;
                using var headset=new Headset(game);
                headset.Play(1);
                headset.Heard();
                for (int i=0;i<2*Group.FireQuietTicks/Production.TicksPerSecond;i++)
                {
                    var group=i%2==0 ? first : second;
                    headset.Voices.Ordered();
                    desk.Net.Order(group,game.Ticks,Tasking.Move);
                    desk.Net.Answer(group,game.Ticks,default);
                    if (!quiet || i==0)
                        team.Leader.Suppress(team.Leader.Position+Vector2.right*150,.3f,game.Ticks);
                    desk.Receive(new RollCall(team,game.Ticks),game.Ticks);
                    headset.Play(1);
                    if (i==0) Check(game.Groups[team.Id].UnderFire,"the first burst went unheard");
                }
                Check(game.Groups[team.Id].UnderFire!=quiet,$"expected quiet={quiet}: "+Transcript(headset.Aired.Select(a=>a.turn)));
                headset.Play(5);
                var lines=headset.Heard();
                var warnings=calls.Where(c=>c.Unit==team.Id).ToList();
                Check(warnings.Exists(c=>c.Say==Say.TakingFire && c.Toward.x>0),"no initial bearing: "+Describe(warnings));
                Check(lines.Count(t=>t.Unit==team.Id && t.Call.Say==Say.TakingFire && t.Call.Toward.x>0)==(quiet ? 0 : 1),
                    $"wrong fire report, quiet={quiet}, still under fire={game.Groups[team.Id].UnderFire}, {Describe(warnings)}: "+Transcript(lines));
            }
        }

        // In the middle of a fight with infantry a tank comes into sight. The squad says so at once, and only once.
        static void NewTank()
        {
            var game=Flat();
            var squad=Squad(game,"Squad 11",0);
            var calls=new List<RadioCall>();
            game.Headquarters.Net.Sent+=calls.Add;
            using var headset=new Headset(game);
            var enemy=game.StageCheck(-1,Role.Line,OpenGround(game,squad.Position+new Vector2(45,0)));
            headset.Play(10);
            Check(calls.Exists(ReportsFight) && !calls.Exists(c => c.Say==Say.Contact && c.Urgency==2),"no fight to interrupt, or infantry called as armour");
            headset.Heard();
            calls.Clear();
            var tank=game.StageCheck(-1,Role.Tank,OpenGround(game,squad.Position+new Vector2(60,20)));
            int seen=-1;
            for (int i=0;i<400 && seen<0;i++)
            {
                headset.Play(Skirmish.Step);
                if (game.Headquarters.Contacts.ContainsKey(tank.Leader.Key)) seen=game.Ticks;
            }
            Check(seen>=0,"the tank was never on the map");
            headset.Play(8);
            var told=calls.FindAll(c => c.Say==Say.Contact && c.Urgency==2);
            Check(told.Count==1 && told[0].ContactKey==tank.Leader.Key && told[0].Armour && told[0].At-seen<=5*Production.TicksPerSecond,
                $"the tank on the map at {seen} was called: "+Describe(told));
            Check(headset.Heard().Exists(t => t.Call.Say is Say.Contact or Say.Duel && t.Call.Armour),"nobody heard about the tank");
        }

        // A crew calls an enemy vehicle once, where it is as he speaks, and not again when it opens fire. A second one is news.
        // Fire from another side never hangs on to that as a bare bearing.
        static void SaidOnce()
        {
            var game=Flat();
            for (int i=0;i<60;i++) game.Tick();
            var ours=game.StageCheck(1,Role.AFV,OpenGround(game,Start(game)+Vector2.right*60));
            var theirs=game.StageCheck(-1,Role.IFV,OpenGround(game,ours.Position+Vector2.up*140));
            var desk=game.Headquarters;
            using var headset=new Headset(game);
            void See(Section enemy,Vector2 at)
            {
                var seen=new Sighting(enemy.Leader.Key,game.Ticks,ours.Call,at,Vector2.up,Role.IFV);
                desk.Receive(seen,game.Ticks);
                ours.Leader.Seen=seen;
            }
            desk.Receive(new RollCall(ours,game.Ticks),game.Ticks);
            game.AdvancePoseClock();
            See(theirs,theirs.Position);
            desk.Receive(new RollCall(ours,game.Ticks),game.Ticks);
            // He drives from the north to the west before anybody has the key in his hand.
            game.AdvancePoseClock();
            See(theirs,ours.Position+Vector2.left*140);
            headset.Listen(8);
            var heard=headset.Heard().FindAll(t => t.Speaker==ours.Call);
            Check(heard.Count==1 && heard[0].Call.Toward.x<-100,"the vehicle was not called once, where it is now: "+Transcript(heard));
            Fire(theirs);
            Check(!headset.Heard().Exists(t => t.Speaker==ours.Call),"a vehicle the crew had just called was called again as it fired");
            var second=game.StageCheck(-1,Role.IFV,OpenGround(game,ours.Position+Vector2.right*140));
            Fire(second);
            Check(headset.Heard().Count(t => t.Speaker==ours.Call)==1,"another vehicle opened fire and nobody called it");

            void Fire(Section enemy)
            {
                desk.Net.Duel(game.Groups[ours.Id],game.Ticks,new Sighting(enemy.Leader,game.Ticks,ours.Call),enemy.Position-ours.Position);
                headset.Listen(6);
            }
        }

        // Whoever gets his mate out of a lost truck says so once, in words his army has.
        static void MateDown()
        {
            var game=Flat();
            var hull=game.StageCheck(1,Role.Hauler,Start(game)).Leader;
            hull.WoundCrew(1,game.Ticks,default);
            using var headset=new Headset(game);
            headset.Play(3);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            headset.Play(20);
            var heard=headset.Heard();
            var driver=game.Teams(1).Select(t => t.Leader).Single(p => p.LeftHull==hull && p.CrewSeat==0);
            Check(heard.Count(t => t.Unit==driver.Team.Id && t.Wordings.Exists(line => line.StartsWith("ManDown")))==1,"the word about his mate: "+Transcript(heard));
        }

        // An enemy squad is heard shouting what just happened to it, only where one of ours could hear it, and seldom.
        // Every army with voices of its own has a shout for each.
        public static void EnemyVoices()
        {
            var game=Flat();
            var at=Start(game);
            var ours=game.StageCheck(1,Role.Line,at);
            var near=game.StageCheck(-1,Role.Line,OpenGround(game,at+Vector2.right*30));
            var far=game.StageCheck(-1,Role.Line,OpenGround(game,at+Vector2.right*90));
            var shouts=new EnemyShouts(game,null);
            float time=0;
            (EnemyShouts.News news,Section team,Person man)? Listen(Vector2 focus,float after=0)
            {
                time+=after;
                game.AdvanceTicks(5);
                return shouts.Next(focus,time);
            }
            void Fall(Section team) => team.People.First(p => p.Mobile && p.Health==Condition.Fit).Wound(false,game.Ticks,1);
            Check(Listen(near.Leader.Position)==null,"a squad shouted before anything happened to it");
            Fall(far);
            Check(Listen(far.Leader.Position)==null,"a shout was heard with none of ours in earshot of it");
            Fall(near);
            var heard=Listen(near.Leader.Position);
            Check(heard is { news:EnemyShouts.News.ManDown } call && call.team==near && call.man.Mobile,"a casualty near our squad went unheard: "+heard);
            Fall(near);
            Check(Listen(near.Leader.Position,6)==null,"one squad shouted twice within twenty seconds");
            Fall(near);
            Check(Listen(at+Vector2.right*200,30)==null,"a camera out of earshot heard the shout");
            Check(Listen(near.Leader.Position,30)==null,"an old casualty was shouted when the camera came back");
            Person Well() => near.People.First(p => p.Mobile && p.Health==Condition.Fit);
            Well().Health=Condition.Exhausted;
            Check(Listen(near.Leader.Position,30)==null,"a tired man was shouted as a casualty");
            Well().Health=Condition.Dead;
            Check(Listen(near.Leader.Position,30) is { news:EnemyShouts.News.Killed },"a man killed outright was shouted as wounded, or not at all");
            var alive=near.People.Where(p => p.Health!=Condition.Dead).ToList();
            foreach (var p in alive.Skip(1)) p.Health=Condition.Dead;
            alive[0].Health=Condition.Injured;
            Check(Listen(alive[0].Position,30) is { news:EnemyShouts.News.LastMan },"the last man of a squad did not say so");
            foreach (var faction in new[]{ Faction.Union,Faction.Frontier,Faction.FreeTowns })
            {
                var bank=VoiceBank.Load(faction);
                foreach (var news in new[]{ EnemyShouts.News.Pinned,EnemyShouts.News.Flanked,EnemyShouts.News.FallBack,
                    EnemyShouts.News.ManDown,EnemyShouts.News.Killed,EnemyShouts.News.LastMan })
                    Check(shouts.Words(bank,near,news)!=null,faction+" has no shout for "+news);
            }
        }

        // The crew says at once how a rocket ended: past them, stopped, or through. The roll call that follows adds nothing.
        static void HitCalls()
        {
            var game=Flat();
            var hull=game.StageCheck(1,Role.Tank,Start(game)).Leader;
            var desk=game.Headquarters;
            var g=desk.Units[hull.Team.Id];
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            using var headset=new Headset(game);
            headset.Play(3);
            var centre=hull.Position.World(game.Map.Elevation(hull.Position)+1);
            void Rocket(float aside,Strike strike)
            {
                var past=Vector3.right*aside;
                game.Shout(hull,new Shot(centre+past+Vector3.forward*60,centre+past-Vector3.forward*(strike==Strike.Armor ? 0 : 40),
                    -1,game.Ticks,false,true,Weapon.Launcher,strike));
            }
            SquadVoices.Turn Said(System.Action what,Say say,string outcome)
            {
                headset.Listen(20);
                headset.Heard();
                calls.Clear();
                what();
                Check(calls.Count==1 && calls[0].Say==say,$"a rocket {outcome} was called: {Describe(calls)}");
                headset.Listen(1);
                var heard=headset.Heard();
                Check(heard.Count>0 && heard[0].Call.Serial==calls[0].Serial,$"nobody spoke within a second of a rocket {outcome}: {Transcript(heard)}");
                return heard[0];
            }
            calls.Clear();
            Rocket(Laws.PassRadius+1,Strike.Ground);
            Check(calls.Count==0,"a rocket that went wide was called");
            Said(() => Rocket(1.5f,Strike.Ground),Say.TakingFire,"just past");
            for (int i=0;i<4;i++)
            {
                var words=Said(() => Rocket(0,Strike.Armor),Say.Hit,"on the armour");
                Check(int.Parse(words.Wordings[0]["VehicleHit".Length..])<6,"a hull that held sounds beaten: "+words.Caption);
            }
            hull.Wound(false,game.Ticks,1);
            Said(() => desk.Net.Struck(g,game.Ticks,hull.Injuries),Say.Hit,"through the armour");
            calls.Clear();
            headset.Play(8);
            Check(g.Reports[0].Injuries==hull.Injuries && !calls.Exists(c => c.Say is Say.Hit or Say.Burning),"the roll call told the same hit again: "+Describe(calls));
            hull.Wound(false,game.Ticks,1);
            headset.Play(8);
            Check(calls.Exists(c => c.Say is Say.Hit or Say.Burning),"damage nobody called out never reached the net");

            // The one that finishes it is called too, never as a hit she took well. Then whoever saw it, or else Command, says they are gone.
            headset.Listen(20);
            headset.Heard();
            calls.Clear();
            for (int i=0;i<hull.Team.CrewSize;i++) hull.Crew.Wound(i);
            hull.Wound(false,game.Ticks,1);
            Rocket(0,Strike.Armor);
            headset.Play(1);
            var last=headset.Heard();
            Check(calls.Count==1 && last.Count>0 && last[0].Speaker==hull.Team.Call &&
                int.Parse(last[0].Wordings[0]["VehicleHit".Length..])>=6,"the crew did not call the hit that finished it: "+Transcript(last));
            headset.Play(10);
            var missed=headset.Heard();
            Check(missed.Exists(t => t.Unit!=hull.Team.Id && t.Call.Say==Say.Gone && t.Call.Unit==hull.Team.Id),
                $"nobody missed a crew that was lost: {Describe(calls)} / {Transcript(missed)}");

            // Shot at without seeing anybody, a squad still knows the side.
            var squad=Squad(game,"Squad 12",0,60);
            headset.Play(3);
            calls.Clear();
            for (int i=0;i<16;i++)
            {
                foreach (var man in squad.People) man.Suppress(man.Position+Vector2.left*150,.3f,game.Ticks);
                headset.Play(.5f);
            }
            Check(calls.Exists(c => c.Unit==squad.Id && c.Say is Say.TakingFire or Say.Pinned) && !calls.Exists(c => c.Unit==squad.Id && c.Say==Say.TakingFire && c.Toward==Vector2.zero),
                "a squad asked where the fire comes from although it knew: "+Describe(calls)+" / "+string.Join(",",squad.People.Select(p=>p.Strain+":"+p.FireFrom(game.Ticks))));
        }

        // A squad has no tank's name on tape. Without it "they're all dead" could be the enemy,
        // so the command post names the tank and the squad speaks after it.
        static void NamedLoss()
        {
            var game=Flat();
            var tank=game.StageCheck(1,Role.Tank,Start(game),"Abrams 01");
            Squad(game,"Squad 11",0,18);
            var desk=game.Headquarters;
            using var headset=new Headset(game);
            headset.Play(1);
            headset.Heard();
            int late=2*CommandPost.Expiry;
            for (int i=0;i<tank.CrewSize;i++) tank.Leader.Crew.Wound(i);
            tank.Leader.Health=Condition.Dead;
            desk.Receive(new RollCall(tank,late),late);
            desk.Net.CheckIn(desk.Units[tank.Id],late);
            headset.Listen(14);
            var turns=headset.Heard().Where(t => t.Call.Say==Say.Gone).ToArray();
            Check(turns.Length==2 && turns[0].Unit<0 && turns[0].Named==tank.Id && turns[0].Takes.Count>1 && turns[1].Unit>=0,
                $"nobody said that {desk.Units[tank.Id].Call} was lost: {Transcript(turns)}");
        }

        // One order to a group gets one answer. A pause holds the sentence,
        // a menu over a match that runs on throws the old news away, and an
        // answer goes stale with its order.
        static void Answers()
        {
            var game=Flat();
            var first=game.Groups[Squad(game,"Squad 11",0).Id];
            var other=game.Groups[Squad(game,"Squad 12",0,18).Id];
            var net=game.Headquarters.Net;
            using var headset=new Headset(game);
            var voices=headset.Voices;

            voices.Ordered();
            net.Order(first,1,Tasking.Hold);
            net.Order(other,1,Tasking.Hold);
            net.Answer(first,1,default);
            net.Answer(other,1,default);
            headset.Listen(1.5f);
            string caption=voices.Caption;
            Check(caption!=null && voices.Speaker!="Command" && !voices.Urgent,"no answer to an order");
            headset.Listen(30,paused:true);
            Check(voices.Caption==caption,"a pause cut the sentence off");
            headset.Listen(10);
            var heard=headset.Heard();
            Check(heard.Count==1 && voices.Caption==null,"expected one answer for the group: "+Transcript(heard));

            net.Answer(first,2,default);
            net.Order(first,2,Tasking.Move);
            headset.Listen(20);
            Check(headset.Heard().Count==0,"answered an order that had been replaced");

            // Ordered about for two minutes, he answers every time and never twice running in the same words.
            for (int i=0;i<20;i++)
            {
                voices.Ordered();
                net.Order(first,10+i,Tasking.Hold);
                net.Answer(first,10+i,default);
                headset.Listen(6);
            }
            heard=headset.Heard();
            Check(heard.Count==20 && heard.Zip(heard.Skip(1),(a,b) => a.Wordings[^1]!=b.Wordings[^1]).All(fresh => fresh),"few answers to twenty orders, or the same words again: "+Transcript(heard));
            headset.Listen(20);

            net.Home(first,3);
            headset.Voices.Update(true,0);
            game.Tick();
            net.Restored(other,4);
            headset.Voices.Update(true,0);
            headset.Listen(20);
            Check(headset.Heard().Count==0,"closing the menu replayed what happened behind it");
            net.Home(first,5);
            headset.Listen(5);
            heard=headset.Heard();
            Check(heard.Count==1 && heard[0].Speaker==first.Call,"nothing heard after the menu closed: "+Transcript(heard));

            SquadVoices.Chatter=Chatter.Urgent;
            net.Home(other,6);
            net.Incoming(first,400);
            headset.Listen(5);
            heard=headset.Heard();
            SquadVoices.Chatter=Chatter.Reduced;
            Check(heard.Count>0 && heard.TrueForAll(t => t.Call.Say==Say.Incoming),"expected the warning alone: "+Transcript(heard));
        }

        // The worst news cuts in on small talk and goes before everything that
        // waits. Teams in one fight don't repeat each other.
        static void WorstFirst()
        {
            var game=Flat();
            var first=Squad(game,"Squad 11",0);
            var other=Squad(game,"Squad 12",0,18);
            var third=Squad(game,"Squad 13",0,-18);
            var digger=game.StageCheck(1,Role.Mole,OpenGround(game,Start(game)+new Vector2(-14,0)),"Digger 11");
            var desk=game.Headquarters;
            using var headset=new Headset(game);

            headset.Listen(3);
            desk.Net.Home(game.Groups[first.Id],1);
            headset.Listen(1.2f);
            Check(headset.Voices.Speaker==first.Call,"no routine report on a quiet net");
            desk.Net.Incoming(game.Groups[other.Id],2);
            headset.Listen(.7f);
            Check(headset.Voices.Speaker==other.Call && headset.Voices.Urgent,"a warning waited for small talk to end");
            headset.Listen(20);
            headset.Heard();

            // An overdue machine, a wounded man and an answer, all at once.
            desk.Net.Answer(game.Groups[first.Id],600,default);
            other.People[1].Health=Condition.Injured;
            other.LocalReports[1]=new PersonReport(other.People[1],600);
            desk.Receive(new RollCall(other,600),600);
            digger.Leader.Wound(false,600);
            desk.Net.CheckIn(game.Groups[digger.Id],CommandPost.Expiry);
            headset.Listen(1);
            var aired=headset.Aired;
            Check(aired.Count==1,"the missing crew was not called");
            headset.Listen(aired[0].turn.Seconds);
            // A receipt waiting behind the unanswered call cannot hold up a casualty.
            for (int i=0;i<60 && aired.Count==1;i++)
            {
                headset.Voices.Signal(first.Id,Say.Ack,.15f);
                headset.Listen(1f/60);
            }
            Check(aired.Count==2 && aired[1].turn.Call.Say==Say.ManDown &&
                aired[1].at-aired[0].at>=aired[0].turn.Seconds+1,
                "the crew had no time to answer or a receipt blocked the casualty");
            headset.Listen(20);
            var heard=headset.Heard();
            int lost=heard.FindIndex(t => t.Speaker=="Command" && t.Call.Say==Say.Silent), down=heard.FindIndex(t => t.Call.Say==Say.ManDown);
            Check(lost==0 && down>0 && heard[0].Caption.StartsWith(digger.Call),"a missing machine or a wounded man was not told, worst first: "+Transcript(heard));

            // Two teams shot at in one place are one piece of news. After so
            // much talk the net rests first.
            headset.Listen(30);
            foreach (var team in new[]{ first,third })
            {
                team.Leader.Strain=.5f;
                desk.Receive(new RollCall(team,1200),1200);
            }
            headset.Listen(8);
            heard=headset.Heard();
            Check(heard.Count(t => !t.Reply && t.Call.Say==Say.TakingFire && t.Wordings[0].StartsWith("TakingFire"))==1,
                "one fight reported more or less than once: "+Transcript(heard));
        }

        // The battle is decided. Whoever was talking lets go of the key, what waited is never told, and after a second of
        // the field headquarters says how it ended, once.
        static void LastWord()
        {
            foreach (int beaten in new[]{ -1,1 })
            {
                var game=Flat();
                var team=game.Groups[Squad(game,"Squad 11",0).Id];
                using var headset=new Headset(game);
                headset.Listen(3);
                game.Headquarters.Net.Home(team,1);
                headset.Listen(1.2f);
                Check(headset.Voices.Speaker==team.Call,"nobody was talking as the battle ended");
                headset.Heard();
                foreach (var site in game.Of(beaten).Sites) (site.Lost,site.Capture)=(true,1);
                for (int i=0;i<Production.TicksPerSecond && game.Winner==0;i++) game.Tick();
                Check(game.Winner==-beaten,"an army without a base fought on");
                game.Headquarters.Net.Incoming(team,game.Ticks);
                float over=headset.Clock;
                headset.Listen(.5f);
                Check(headset.Voices.Speaker==null,"a squad talked on after the battle");
                headset.Listen(60);
                var aired=headset.Aired;
                Check(aired.Count==1 && aired[0].turn.Speaker=="Command" && aired[0].turn.Wordings[0].StartsWith(beaten<0 ? "BattleWon" : "BattleLost") &&
                    aired[0].at-over is >1 and <1.5f,"the last word came wrong, late or twice: "+Transcript(headset.Heard()));
            }
            // Two against two, the town and the win of his side are told to the second seat as well.
            foreach (int seat in new[]{ 2,-2 })
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.TownControl,teamCount:4,pairs:true,aiMask:0),17) { Viewer=seat };
                int side=game.Rules.Alliance(seat);
                using var headset=new Headset(game);
                for (int block=0;block<Town.FrontBlocks;block++) game.StageCheck(seat,Role.Line,game.Towns[0].BlockCenter(block));
                headset.Play(Town.Seconds+2);
                Check(game.Towns[0].Owner==side,"nobody of his pair took the town");
                game.StageScores(side==1 ? game.Rules.TownTarget+1 : 0,side==1 ? 0 : game.Rules.TownTarget+1);
                headset.Play(12);
                var said=headset.Aired.SelectMany(line => line.turn.Wordings).ToArray();
                Check(game.Winner==side && said.Any(w => w.StartsWith("TownTaken")) && said.Any(w => w.StartsWith("BattleWon")) &&
                    !said.Any(w => w.StartsWith("BattleLost")),"seat "+seat+" heard of its win: "+Transcript(headset.Heard()));
            }
        }

        // The man of Squad 11 answers for Squad 16 too. Its small talk stays off the
        // net while he is still taken for the first, and its news comes with its name
        // every time, even when it gave that name seconds ago.
        static void OneManTwoTeams()
        {
            var game=Flat();
            var first=Squad(game,"Squad 11",0);
            var other=Squad(game,"Squad 16",0,-18);
            var desk=game.Headquarters;
            using var headset=new Headset(game);
            desk.Net.Home(game.Groups[first.Id],1);
            headset.Listen(8);
            desk.Net.Home(game.Groups[other.Id],2);
            headset.Listen(8);
            var talk=headset.Heard();
            Check(talk.Count==1 && talk[0].Speaker==first.Call,"one voice was two teams in small talk: "+Transcript(talk));
            headset.Listen(20);
            // The last report is the loss of half the team, which a busy net lets through.
            foreach (var (team,hurt,health,tick) in new[]{ (other,1,Condition.Injured,600),(first,1,Condition.Injured,800),(other,other.People.Length/2+1,Condition.Dead,1000) })
            {
                for (int slot=1;slot<=hurt;slot++)
                {
                    team.People[slot].Health=health;
                    team.LocalReports[slot]=new PersonReport(team.People[slot],tick);
                }
                desk.Receive(new RollCall(team,tick),tick);
                headset.Listen(10);
                talk=headset.Heard();
                Check(talk.Exists(t => !t.Reply && t.Speaker==team.Call && t.Caption.Contains(team.Call)),
                    $"{team.Call} was hit and nobody could tell whose voice that was: "+Transcript(talk));
            }
        }

        static void LastSpeaker()
        {
            var game=Flat();
            var squad=Squad(game,"Squad 11",0);
            var tank=game.StageCheck(1,Role.Tank,OpenGround(game,Start(game)+Vector2.right*20));
            var bank=Cast(game);
            // Only the plural wording matches the mood. A lone man must use another take.
            bank["Home"][1].State="relief";
            int tick=0;
            void Home(Section team,bool plural)
            {
                game.Headquarters.Receive(new RollCall(team,++tick),tick);
                using var headset=new Headset(game,bank);
                game.Headquarters.Net.Home(game.Groups[team.Id],tick);
                headset.Listen(6);
                var calls=headset.Heard();
                Check(calls.Count==1 && calls[0].We==plural && calls[0].Wordings.Contains("Home1")==plural,
                    team.Call+" spoke for the wrong number of men: "+Transcript(calls));
            }
            Home(squad,true);
            for (int i=1;i<squad.People.Length;i++)
            {
                squad.People[i].Health=Condition.Unable;
                squad.LocalReports[i]=new PersonReport(squad.People[i],tick+1);
            }
            Home(squad,false);
            Home(tank,true);
            for (int i=1;i<tank.CrewSize;i++) tank.Leader.Crew.Wound(i);
            Home(tank,false);
            tank.Leader.Crew.Treat();
            Home(tank,true);
        }

        static void MissingCrew()
        {
            var game=Flat();
            var tank=game.StageCheck(1,Role.Tank,Start(game));
            var desk=game.Headquarters;
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            var group=desk.Units[tank.Id];
            using var headset=new Headset(game);
            int late=CommandPost.Expiry;
            desk.Net.CheckIn(group,late);
            Check(calls.Count==1 && calls[0].Say==Say.Silent,"overdue crew was not hailed");
            headset.Listen(1f/60);
            Check(headset.Voices.NewsWaiting(),"the hail never reached the headset");
            desk.Receive(new RollCall(tank,late),late);
            headset.Listen(1f/60);
            Check(!headset.Voices.NewsWaiting(),"a fresh report left a hail queued");
            tank.Leader.Health=Condition.Dead;
            desk.Net.CheckIn(group,2*late);
            desk.Net.CheckIn(group,2*late+Production.TicksPerSecond);
            Check(calls.Count==2 && calls[1].Say==Say.Silent && RadioNet.Missing(group,calls[1].At),
                "unseen loss leaked through the radio or repeated the hail");
            headset.Listen(1f/60);
            Check(headset.Voices.NewsWaiting(),"an unseen death suppressed the queued hail");
            desk.Receive(new RollCall(tank,2*late),2*late+Production.TicksPerSecond);
            headset.Listen(1f/60);
            Check(headset.Voices.Dropped==2,"the headset kept the hail after the wreck report");
            desk.Net.CheckIn(group,4*late);
            Check(desk.Log.Any(d => d.Kind==DeskUpdate.Destroyed) && !RadioNet.Missing(group,calls[1].At) &&
                calls.Count==3 && calls[2].Say==Say.Gone,"confirmed destruction left a hail queued or sent a new one");
        }

        static void SilencedCrew()
        {
            var game=Flat();
            var squad=Squad(game,"Squad 11",0);
            var tank=game.StageCheck(1,Role.Tank,OpenGround(game,Start(game)+Vector2.right*20));
            var desk=game.Headquarters;
            desk.Receive(new RollCall(tank,1),1);
            desk.Receive(new RollCall(squad,1),1);
            using var headset=new Headset(game);
            var net=headset.Voices;
            desk.Net.Incoming(game.Groups[tank.Id],2);
            headset.Listen(1f/60); // The warning has been picked but hasn't keyed yet.
            tank.Leader.Wound(false,3,tank.Durability);
            headset.Listen(1);
            Check(game.Groups[tank.Id].LostAt<0 && net.Spoken==0,"a lost crew keyed before the loss reached Command");

            var man=squad.Leader;
            man.Seen=new Sighting(41,100,squad.Call,squad.Position+Vector2.up*90,Vector2.up,Role.Line);
            desk.Receive(new RollCall(squad,100),100);
            headset.Listen(1);
            var line=net.Caption;
            Check(line!=null && net.Speaker==squad.Call,"no contact report to interrupt");
            man.Health=Condition.Dead;
            headset.Listen(1f/60);
            Check(squad.Leader!=man && net.Caption==null && ReferenceEquals(net.CutCaption,line),
                "another man finished the fallen caller's sentence");
            headset.Listen(10);
            Check(net.Spoken==1,"a broken contact report got an answer");
            int late=1+CommandPost.Expiry;
            desk.Net.CheckIn(game.Groups[tank.Id],late);
            headset.Listen(1);
            Check(net.Speaker=="Command" && headset.Aired[^1].turn.Call.Say==Say.Silent,
                "Command did not hail an overdue crew");
            headset.Heard();
            desk.Receive(new RollCall(tank,late),late);
            headset.Listen(12);
            Check(net.Caption==null && headset.Heard().All(t => t.Call.Say!=Say.Silent),
                "Command kept hailing the crew after the destruction report");
        }

        // The recording came too late, as from a slow disk.
        static void LateLine()
        {
            var game=Flat();
            var tank=game.StageCheck(1,Role.Tank,Start(game));
            game.Headquarters.Receive(new RollCall(tank,1),1);
            using var prompt=new Headset(game);
            using var late=new Headset(game);
            game.Headquarters.Net.Incoming(game.Groups[tank.Id],2);
            foreach (var headset in new[]{ prompt,late })
            {
                headset.Listen(1f/60);
                if (headset==late) headset.Voices.Update(false,3);
                headset.Listen(1);
            }
            Check(prompt.Voices.Spoken==1 && late.Voices.Spoken==0 && late.Voices.Dropped==1,"a warning was spoken after its moment");
        }

        // The same count of one reporting and one wounded can mean either
        // one injured survivor, or one fit operator beside a fallen friend.
        static void WoundedSpeaker()
        {
            foreach (var (self,recovered) in new[]{ (true,false),(false,false),(true,true) })
            {
                var game=Flat();
                // A late reinforcement can have a number beyond the recorded names.
                var bank=self ? Cast(game) : null;
                var squad=Squad(game,self ? "Squad 91" : "Squad 11",0);
                var desk=game.Headquarters;
                for (int i=self ? 1 : 2;i<squad.People.Length;i++)
                {
                    squad.People[i].Health=Condition.Dead;
                    squad.LocalReports[i]=new PersonReport(squad.People[i],1);
                }
                desk.Receive(new RollCall(squad,1),1);
                using var headset=new Headset(game,bank);
                if (self) squad.Leader.Wound(false);
                else
                {
                    squad.People[1].Health=Condition.Unable;
                    squad.LocalReports[1]=new PersonReport(squad.People[1],100);
                }
                desk.Receive(new RollCall(squad,100),100);
                if (recovered)
                {
                    headset.Listen(1);
                    squad.Leader.Health=Condition.Fit;
                    desk.Receive(new RollCall(squad,120),120);
                }
                headset.Listen(20);
                var aired=headset.Aired;
                if (aired.Count==3)
                {
                    var question=aired[1].turn;
                    Check(aired[2].at-aired[1].at>=question.Seconds+1,"a casualty answered over the question");
                    Check(question.Speaker=="Command" && !question.Caption.Contains("[") && (self
                        ? question.Heading=="Command to "+squad.Call && !question.Caption.Contains(squad.Call)
                        : question.Heading=="Command" && question.Caption.StartsWith(squad.Call)), "wrong addressee on the casualty question");
                }
                var calls=headset.Heard();
                var expected=recovered ? new[]{ "SelfHit" } : self ? new[]{ "SelfHit","AskSelf","AnswerSelf" } : new[]{ "ManDown","AskHurt","AnswerHurt" };
                Check(calls.Count==expected.Length,"wrong number of casualty calls: "+Transcript(calls));
                for (int i=0;i<calls.Count;i++)
                    Check(calls[i].Wordings.Any(w => w.StartsWith(expected[i])),"wrong speaker for casualty: "+Transcript(calls));
            }
        }

        // A report is told as the command post knows it when the key goes
        // down: an enemy who has given up since is left out. Distances go to
        // the nearest fifty metres, and the caption reads what he says.
        static void Contacts()
        {
            // A team sees somebody in each of these places, and the first few surrender.
            static List<SquadVoices.Turn> Told(int gone,params Vector2[] places)
            {
                var game=Flat();
                var team=Squad(game,"Squad 11",0);
                var desk=game.Headquarters;
                using var headset=new Headset(game);
                var seen=places.Select((place,i) => new Sighting(41+i,100,team.Call,team.Position+place,Vector2.up,Role.Line)).ToArray();
                desk.Receive(new RollCall(team,90),90);
                team.Leader.Seen=seen[0];
                if (seen.Length>1) team.Leader.Heard=seen[1];
                desk.Receive(new RollCall(team,100),100);
                foreach (var one in seen.Take(gone)) desk.ConfirmSurrender(new(){ one.Key },one.Position,101,101);
                headset.Listen(4);
                return headset.Heard().FindAll(t => t.Speaker==team.Call);
            }
            var near=Vector2.right*60;
            var far=Vector2.up*90;
            var heard=Told(1,near,far);
            Check(heard.Count==1 && heard[0].Call.ContactKey==42 && (heard[0].Call.Toward-far).magnitude<.01f,"lost the enemy who fights on: "+Transcript(heard));
            Check((heard=Told(2,near,far)).Count==0,"reported an enemy who had surrendered: "+Transcript(heard));
            foreach (var (metres,said) in new[]{ (25f," 50 m"),(70f," 50 m"),(240f," 250 m") })
                Check((heard=Told(0,Vector2.up*metres)).Count==1 && heard[0].Caption.Contains(said),$"{metres} m was not told as{said}: "+Transcript(heard));
        }

        // The side a call names is the side the rounds come from, not that of the nearest enemy anybody knows of.
        static void FireSide()
        {
            var north=Vector2.up*150;
            foreach (var (other,said) in new[]{ (Vector2.zero,Vector2.up), (new Vector2(-90,90),new Vector2(-90,90)) })
            {
                var game=Flat();
                var team=Squad(game,"Squad 13",0);
                var desk=game.Headquarters;
                var calls=new List<RadioCall>();
                desk.Net.Sent+=calls.Add;
                desk.Receive(new RollCall(team,90),90);
                team.Leader.Seen=new Sighting(41,100,team.Call,team.Position+Vector2.right*60,Vector2.up,Role.Line);
                if (other!=Vector2.zero) team.Leader.Heard=new Sighting(42,100,team.Call,team.Position+other,Vector2.up,Role.Line);
                for (int i=0;i<12;i++) team.Leader.Suppress(team.Leader.Position+north,.5f,100);
                desk.Receive(new RollCall(team,100),100);
                var call=calls.Find(c=>c.Say is Say.TakingFire or Say.Pinned);
                var toward=other==Vector2.zero ? said : said.normalized;
                Check((call.Toward.normalized-toward.normalized).magnitude<.05f && (call.Say==Say.Pinned || (other==Vector2.zero)==(call.Range==0)),
                    $"fire from the north was told as {call.Say} {call.Toward} at {call.Range}");
            }
        }

        // The field's signals share the headset. One waits for the man who is
        // talking, the report it announces comes straight after it and before
        // worse news, and it stays silent when he has just said as much himself.
        static void Signals()
        {
            var game=Flat();
            var team=Squad(game,"Squad 11",0);
            var other=Squad(game,"Squad 12",0,18);
            var desk=game.Headquarters;
            using var headset=new Headset(game);
            var voices=headset.Voices;
            Check(voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Free,"a signal found a quiet headset taken");
            headset.Listen(3);

            desk.Net.Home(game.Groups[other.Id],1);
            headset.Listen(1.2f);
            Check(voices.Caption!=null && voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Busy,"a signal sounded over a man talking");
            Check(voices.Signal(team.Id,Say.TakingFire,.24f)==SquadVoices.Headset.Busy && voices.Caption!=null,"a mild signal cut him off");
            Check(voices.Signal(team.Id,Say.ManDown,.24f)==SquadVoices.Headset.Free && voices.Caption==null,"an urgent one didn't");
            headset.Listen(3);
            headset.Heard();

            // Somebody talks while two reports and the signal of the milder one come in.
            headset.Listen(20);
            desk.Net.Restored(game.Groups[team.Id],600);
            headset.Listen(2);
            Check(voices.Caption!=null,"no routine report on a quiet net");
            other.Leader.Strain=.5f;
            desk.Receive(new RollCall(other,600),600);
            team.Leader.Seen=new Sighting(41,600,team.Call,team.Position+Vector2.right*60,Vector2.up,Role.Line);
            desk.Receive(new RollCall(team,600),600);
            headset.Heard();
            int frames=0;
            while (voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Busy && ++frames<600) headset.Listen(1/60f);
            Check(frames is >0 and <300 && headset.Aired.Count==0,$"a signal waited {frames} frames, or a new call went before it");
            headset.Listen(1.5f);
            var heard=headset.Heard();
            Check(heard.Count==1 && heard[0].Speaker==team.Call && heard[0].Call.Say==Say.Contact,"the report didn't follow its signal: "+Transcript(heard));
            Check(voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Told,"a signal repeated what he was saying");
            headset.Listen(heard[0].Seconds);
            Check(voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Told,"a signal repeated what he had just said");
            headset.Listen(30);
            Check(voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Free,"half a minute later he still held the signal back");
            SquadVoices.Volume=0;
            Check(voices.Signal(team.Id,Say.Contact,.24f)==SquadVoices.Headset.Free,"voices turned down still held a signal back");
            SquadVoices.Volume=1;
        }

        static void FireReminder()
        {
            var game=Flat();
            var team=Squad(game,"Squad 11",0);
            using var headset=new Headset(game);
            var voices=headset.Voices;
            var caller=game.Groups[team.Id];
            caller.UnderFire=true;
            caller.LastFireReport=game.Ticks;
            Check(voices.Unheard()==null,"a fresh report got an immediate reminder");
            headset.Listen(9);
            Check(voices.Unheard()==caller,"ten seconds of fire would pass without a signal");
            voices.Signalled(caller.Id);
            Check(voices.Unheard()==null,"a squad signalled twice");
            caller.UnderFire=false;
            headset.Listen(11);
            Check(voices.Unheard()==null,"a finished fight kept asking for help");
        }

        // A plea for a medic is on the air, or still on the screen after it was said. News of armour takes its place at once,
        // and small talk doesn't.
        static void ArmourBreaksIn()
        {
            foreach (string news in new[]{ "missile","duel","hit","loss","unseen loss","kill","small talk" })
                foreach (bool spoken in new[]{ false,true })
                {
                    var game=Flat();
                    var squad=Squad(game,"Squad 11",0);
                    var near=Squad(game,"Squad 12",0,18);
                    var tank=game.StageCheck(1,Role.Tank,OpenGround(game,Start(game)+Vector2.right*(news=="unseen loss" ? 220 : 40)));
                    var enemy=game.StageCheck(-1,Role.IFV,OpenGround(game,tank.Position+Vector2.up*150));
                    var desk=game.Headquarters;
                    foreach (var team in new[]{ squad,near,tank }) desk.Receive(new RollCall(team,1),1);
                    using var headset=new Headset(game);
                    var voices=headset.Voices;
                    for (int slot=1;slot<=2;slot++)
                    {
                        squad.People[slot].Health=Condition.Unable;
                        squad.LocalReports[slot]=new PersonReport(squad.People[slot],20);
                    }
                    desk.Receive(new RollCall(squad,20),20);
                    headset.Listen(1);
                    string plea=voices.Caption;
                    Check(plea!=null && headset.Aired[^1].turn.Call.Say==Say.Wounded,"no plea for a medic to interrupt");
                    // The question and the answer that follow it are milder still.
                    if (spoken) headset.Listen(headset.Aired[^1].turn.Seconds);
                    headset.Heard();
                    var hull=game.Groups[tank.Id];
                    switch (news)
                    {
                        case "missile": desk.Net.Incoming(hull,40); break;
                        case "duel": desk.Net.Duel(hull,40,new Sighting(enemy.Leader,40,tank.Call),enemy.Position-tank.Position); break;
                        case "hit": tank.Leader.Wound(false,40); desk.Receive(new RollCall(tank,40),40); break;
                        case "loss" or "unseen loss": tank.Leader.Health=Condition.Dead; desk.Receive(new RollCall(tank,40),40); break;
                        case "kill":
                            enemy.Leader.Health=Condition.Dead;
                            game.Picture(1).Remember(enemy.Leader,game.Ticks);
                            voices.Praise(near.Id,enemy.Leader.Position);
                            break;
                        default: desk.Net.Home(game.Groups[near.Id],40); break;
                    }
                    headset.Listen(.6f);
                    var heard=headset.Heard();
                    string told=$"{news} {(spoken ? "after" : "during")} the plea: "+Transcript(heard);
                    if (news=="small talk")
                    {
                        Check(!heard.Exists(t => t.Call.Say==Say.Home) && (spoken || voices.Caption==plea && voices.CutCaption==null),"a routine report cut in, "+told);
                        continue;
                    }
                    if (news=="unseen loss")
                    {
                        // Nobody near can tell it. Its row says so, and the old plea doesn't stay in front of it.
                        Check(ReferenceEquals(voices.CutCaption,plea) || voices.CutCaption!=null && spoken,"a stale caption outlived the loss, "+told);
                        continue;
                    }
                    Check(heard.Count>0 && voices.Caption!=null && !ReferenceEquals(voices.Caption,plea) && (news switch
                    {
                        "missile" => heard[^1].Call.Say==Say.Incoming, "duel" => heard[^1].Call.Say==Say.Duel,
                        "hit" => heard[^1].Call.Say is Say.Hit or Say.Burning, "loss" => heard[^1].Call.Say==Say.Gone,
                        _ => heard[^1].Wordings[0].StartsWith("WellDone")
                    }),"armour waited, "+told);
                }
        }

        // The crew calls enemy armour as it opens fire, before the first round lands, once for the fight, with one alert and
        // one pulse at its own place. A shot it cannot see stays unannounced, and the battle is the same either way.
        static void Duels()
        {
            foreach (var role in new[]{ Role.IFV,Role.Tank })
                foreach (bool hidden in new[]{ false,true })
                {
                    var game=Flat();
                    for (int i=0;i<60;i++) game.Tick();
                    game.Headquarters.Log.Clear();
                    var ours=game.StageCheck(1,Role.IFV,OpenGround(game,Start(game)+Vector2.right*60));
                    var theirs=game.StageCheck(-1,role,OpenGround(game,ours.Position+Vector2.right*110));
                    var desk=game.Headquarters;
                    desk.Receive(new RollCall(ours,game.Ticks),game.Ticks);
                    // The enemy fires through smoke at a place it remembers.
                    if (hidden) game.Map.AddSmoke((ours.Position+Vector2.right*12).World(0),game.Ticks-50,1);
                    game.Map.AdvanceSmoke(game.Ticks);
                    Check(new Look(ours.Leader,game.Ticks,true).Sees(game.Map,theirs.Leader,retainWitness:false)!=hidden,hidden ? "the smoke hides nothing" : "open ground hides the enemy");
                    var calls=new List<RadioCall>();
                    var pulses=new List<(DeskUpdate kind,Vector2 at,int unit)>();
                    desk.Net.Sent+=calls.Add;
                    desk.Reported+=(kind,at,unit) => pulses.Add((kind,at,unit));
                    for (int i=0;i<2;i++)
                    {
                        Check(game.StageShot(theirs.Leader,ours.Leader).Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher,role+" fired no heavy round");
                        var print=game.LanFingerprint();
                        game.StepWitnesses();
                        Check(game.LanFingerprint()==print,"the call changed the battle");
                    }
                    int told=calls.Count(c => c.Say==Say.Duel), logged=desk.Log.Count(d => d.Kind is DeskUpdate.Duel or DeskUpdate.Missile);
                    int rung=pulses.Count(p => p.kind is DeskUpdate.Duel or DeskUpdate.Missile);
                    if (hidden)
                    {
                        Check(calls.Count==0 && pulses.Count==0 && desk.Log.Count==0,$"an unseen {role} was given away: "+Describe(calls));
                        continue;
                    }
                    Check(told==1 && logged==1 && rung==1,$"a fight with a {role} was called {told} times, logged {logged} and rang {rung}");
                    Check(pulses[0].unit==ours.Id && pulses[0].at==game.Groups[ours.Id].Position && desk.Log[0].Unit==ours.Id && desk.Log[0].Urgent,"the pulse is not at the crew that called");
                    Check(calls[0].Armour && calls[0].ContactKey==theirs.Leader.Key && calls[0].Toward==theirs.Position-ours.Position,"the call names another enemy or place");
                }

            // The whole exchange as it was filmed, two fighting vehicles in sight of each other. The call goes out on the tick
            // the first heavy round leaves, and the first missile has an alert of its own while it flies.
            var film=Flat();
            var bradley=film.StageCheck(1,Role.IFV,OpenGround(film,Start(film)+Vector2.right*20));
            var rival=film.StageCheck(-1,Role.IFV,OpenGround(film,bradley.Position+Vector2.right*145));
            (bradley.Leader.Facing,rival.Leader.Facing)=(Vector2.right,Vector2.left);
            using var headset=new Headset(film);
            var ticks=new List<int>();
            film.Headquarters.Net.Sent+=call => { if (call.Unit==bradley.Id && call.Say==Say.Duel) ticks.Add(film.Ticks); };
            Shot Await(Predicate<Shot> wanted)
            {
                for (int i=0;i<40*Production.TicksPerSecond;i++)
                {
                    headset.Play(Skirmish.Step);
                    foreach (var shot in film.AllShots) if (shot.Side==-1 && shot.Tick==film.Ticks && wanted(shot)) return shot;
                }
                throw new InvalidOperationException("Radio net: the enemy vehicle never fired");
            }
            var opening=Await(shot => shot.Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher);
            Check(ticks.Count==1 && ticks[0]==opening.Tick && ticks[0]<opening.LandingTick,$"fired at {opening.Tick}, called at {string.Join(", ",ticks)}");
            headset.Listen(.3f);
            Check(headset.Voices.Speaker==bradley.Call && headset.Aired[^1].turn.Call.Say==Say.Duel,"the crew was not heard as the duel began: "+Transcript(headset.Heard()));
            if (opening.Weapon==Weapon.Launcher) return;
            var missile=Await(shot => shot.Weapon==Weapon.Launcher);
            Check(film.Headquarters.Log.Exists(d => d.Kind==DeskUpdate.Missile && d.At==missile.Tick) && missile.Tick<missile.LandingTick,"the missile flew without an alert");
        }

        // A squad moves, walks into another one and takes wounds. It reports
        // the fight once and only ever gets more urgent until it is over.
        static void Encounter()
        {
            var game=Flat();
            var start=Start(game);
            var squad=Squad(game,"Squad 11",0);
            Squad(game,"Squad 12",-30,-8);
            var group=game.Groups[squad.Id];
            var net=game.Headquarters.Net;
            var calls=new List<RadioCall>();
            net.Sent+=calls.Add;
            using var headset=new Headset(game);
            Check(game.Move(group,OpenGround(game,start+new Vector2(0,24))),"move refused");
            headset.Play(30);
            var own=calls.FindAll(c => c.Unit==squad.Id);
            Check(own.Exists(c => c.Say==Say.Ack && c.Task==Tasking.Move) && own.Exists(c => c.Say==Say.InPosition),"no answer or arrival: "+Describe(own));

            int calm=net.Serial;
            var enemy=game.StageCheck(-1,Role.Line,OpenGround(game,squad.Position+new Vector2(40,0)));
            foreach (var man in enemy.People) man.Facing=Vector2.left;
            headset.Play(60);
            var fight=calls.FindAll(c => c.Unit==squad.Id && c.Serial>calm);
            Check(fight.Exists(ReportsFight),"never called the fight: "+Describe(fight));
            var last=new Dictionary<Say,int>();
            foreach (var call in fight)
            {
                if (call.Say is Say.Ack or Say.InPosition or Say.Order) continue;
                if (last.TryGetValue(call.Say,out int at))
                    Check(call.At-at>=200 || call.Say is Say.ManDown or Say.Wounded or Say.Killed,
                        $"{call.Say} repeated {call.At-at} ticks apart: "+Describe(fight));
                last[call.Say]=call.At;
            }
            Check(fight.Count(c => c.Say==Say.TakingFire)<=2,"taking fire told over and over: "+Describe(fight));

            // Wounding an already injured member doesn't increase the reported count.
            calm=net.Serial;
            var casualty=squad.People.FirstOrDefault(p => p.Mobile && p.Health==Condition.Fit);
            Check(casualty!=null,"no fit soldier left for the casualty report: "+Describe(fight));
            casualty.Wound(false,game.Ticks);
            Check(casualty.Health==Condition.Injured,"failed to inflict a fresh wound");
            headset.Play(6);
            var wounded=calls.FindAll(c => c.Unit==squad.Id && c.Serial>calm);
            Check(wounded.Exists(c => c.Say is Say.ManDown or Say.Wounded or Say.Losses or Say.Killed),
                $"no call for a new wound in slot {casualty.Slot}, reported {group.Wounded}: {Describe(wounded)}");
            var heard=headset.Heard();
            // Whoever saw them first tells it for everybody nearby.
            Check(heard.Exists(t => !t.Reply && ReportsFight(t.Call)) && heard.Exists(t => t.Reply),
                "the fight was not heard, or nobody answered: "+Transcript(heard));
            net.Sent-=calls.Add;
        }

        static (float talk,List<Dispatch> log,string summary) Busy(Chatter mode)
        {
            var game=Flat();
            var start=Start(game);
            var selection=new List<Section>();
            for (int i=0;i<8;i++) selection.Add(Squad(game,$"Squad {i+11}",-16*(i/4),(i%4-1.5f)*9));
            selection.Add(game.StageCheck(1,Role.Medic,OpenGround(game,start+Vector2.left*30),"Medic 11"));
            var net=game.Headquarters.Net;
            var sent=new List<(float at,RadioCall call)>();
            var history=new List<Dispatch>();
            SquadVoices.Chatter=mode;
            using var headset=new Headset(game);
            void Send(RadioCall call) => sent.Add((headset.Clock,call));
            net.Sent+=Send;
            void Advance(int seconds)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond;i++)
                {
                    headset.Play(Skirmish.Step);
                    // Save each dispatch before it leaves the rolling log.
                    var log=game.Headquarters.Log;
                    if (log.Count==0) continue;
                    int added=log[0].Serial-history.Count;
                    Check(added>=0 && added<=log.Count,"lost radio history between ticks");
                    for (int j=added-1;j>=0;j--) history.Add(log[j]);
                }
            }
            Advance(1);
            // One order to a selection is a move for every team on the same tick.
            foreach (var team in selection)
                Check(game.Move(game.Groups[team.Id],OpenGround(game,team.Position+Vector2.up*18)),"move refused for "+team.Call);
            Advance(59);
            var quiet=headset.Aired.ConvertAll(line => line.turn);
            Check(quiet.Count==(mode==Chatter.Urgent ? 0 : quiet.Count) && quiet.Count<=2 && quiet.TrueForAll(t => t.Call.Say is Say.Ack or Say.InPosition),
                "a quiet company said more than one answer and one arrival: "+Transcript(quiet));

            // A casualty even if the encounter is over quickly, then a fight on one side.
            selection[0].People[2].Wound(false);
            Advance(15);
            for (int i=-1;i<=1;i++) game.StageCheck(-1,Role.Line,OpenGround(game,start+new Vector2(52,18+i*12)));
            Advance(105);
            net.Sent-=Send;

            float talk=headset.Talk;
            int told=0, urgent=0;
            var used=new Dictionary<string,float>();
            foreach (var (at,turn) in headset.Aired)
            {
                foreach (string wording in turn.Wordings)
                {
                    Check(!used.TryGetValue(wording,out float before) || at-before>=120,$"{wording} came back after {at-before:F0} s in {mode}");
                    used[wording]=at;
                }
                if (mode==Chatter.Urgent) Check(turn.Reply || turn.Speaker=="Command" || turn.Call.Say==Say.Unable || SquadVoices.Priority(turn.Call.Say)>=4 || turn.Call.Say==Say.Contact && turn.Call.Armour && turn.Call.Urgency==2,"routine line in Urgent: "+turn.Caption);
                if (mode==Chatter.Urgent) foreach (int serial in turn.Serials)
                    Check(sent.Find(line => line.call.Serial==serial).call is var added && (SquadVoices.Priority(added.Say)>=4 || added.Say==Say.Unable || added.Urgency==2),"routine news on the back of an urgent call: "+turn.Caption);
            }
            // The worst of what each fight had to say is on the air within ten seconds.
            foreach (var (at,call) in sent)
            {
                int priority=SquadVoices.Priority(call.Say);
                if (priority<4 || game.Groups[call.Unit].LostAt>=0) continue;
                ++urgent;
                bool heard=headset.Aired.Exists(line => line.at>at-30 && line.at<at+10 && SquadVoices.Priority(line.turn.Call.Say)>=priority);
                if (heard) ++told;
                Check(heard || priority==4,$"{mode} never told {game.Groups[call.Unit].Call} {call.Say} at {at:F0} s: {Transcript(headset.Aired.Select(line => line.turn))}");
            }
            Check(urgent>0 && told>0,mode+" never heard an urgent call");
            Check(talk<headset.Clock/2,$"{mode} kept the net busy for {talk:F0} of {headset.Clock:F0} s");
            return (talk,history,$"{mode} {sent.Count} calls, {headset.Voices.Spoken} lines, {talk/headset.Clock:P0} of the time, {told}/{urgent} urgent told");
        }

        // Shells are announced once per bombardment and casualties as they happen,
        // even by a unit that has just called in something else.
        static void Warnings(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost { Net=new RadioNet() };
            var calls=new List<RadioCall>();
            desk.Net.Sent+=calls.Add;
            var team=new Section(0,1,Role.Line,"Squad 01",start,-1,map,1);
            desk.Register(team);
            desk.Receive(new RollCall(team,1),1);
            team.Leader.Strain=.5f;
            desk.Receive(new RollCall(team,20),20);
            int spoken=calls.Count, lines=desk.Log.Count;
            Check(spoken==1 && lines==1,"a squad under fire didn't call it in");
            desk.Incoming(team,22,54);
            Check(calls.Count==spoken+1 && calls[^1].Say==Say.Incoming && calls[^1].Urgency==2 && calls[^1].ImpactTick==54 &&
                desk.Log.Count==lines+1,"a squad that had just spoken gave no warning");
            void Hit(int slot,int at)
            {
                team.People[slot].Wound(false);
                team.LocalReports[slot]=new PersonReport(team.People[slot],at);
                desk.Receive(new RollCall(team,at+1),at+1);
            }
            Hit(1,33);
            Check(calls.Count==spoken+2 && calls[^1].Say==Say.ManDown,"the first round's casualty was never called in");
            for (int at=62;at<=502;at+=40) desk.Incoming(team,at,at+32);
            Check(calls.Count==spoken+2,"one bombardment was announced again");
            desk.Incoming(team,702,734);
            Check(calls.Count==spoken+3 && calls[^1].Say==Say.Incoming,"the next bombardment came without a warning");
            Hit(2,704);
            Check(calls.Count==spoken+4 && calls[^1].Say==Say.Wounded,"the warning swallowed the casualty it was about");
        }

        // One fight sounds once, whoever is in it, and again when it gets worse or starts anew after a lull.
        static void OneFight(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost();
            var heard=new List<DeskUpdate>();
            desk.Reported+=(kind,_,_) => heard.Add(kind);
            Section Join(int id,Vector2 at)
            {
                var team=new Section(id,1,Role.Line,"Squad 0"+(id+1),at,-1,map,1);
                desk.Register(team);
                desk.Receive(new RollCall(team,1),1);
                return team;
            }
            var near=new[]{ Join(0,start),Join(1,start+Vector2.right*20),Join(2,start+Vector2.up*20) };
            var far=Join(3,start+Vector2.right*(CommandPost.FightReach+60));
            void Fire(Section team,int at)
            {
                foreach (var p in team.People) p.Strain=.5f;
                desk.Receive(new RollCall(team,at),at);
            }
            void Hit(Section team,int slot,int at)
            {
                team.People[slot].Health=Condition.Unable;
                team.LocalReports[slot]=new PersonReport(team.People[slot],at-1);
                desk.Receive(new RollCall(team,at),at);
            }
            foreach (var team in near) Fire(team,20+team.Id);
            Check(heard.Count==1 && desk.FightAt(near[1].Leader.Position)==desk.FightAt(near[2].Leader.Position),"three squads in one fight sounded "+string.Join(", ",heard));
            Fire(far,30);
            Check(heard.Count==2,"a fight elsewhere had no alarm of its own");
            Hit(near[0],1,40);
            Check(heard.Count==3 && heard[2]==DeskUpdate.ManDown,"the first casualty made no sound");
            Hit(near[1],1,50);
            Check(heard.Count==4,"twice the casualties made no sound");
            Hit(near[2],1,60);
            Check(heard.Count==4,"every casualty of one fight sounded again");
            Hit(near[1],2,70);
            Check(heard.Count==5,"four casualties after two made no sound");

            int late=70+2*CommandPost.FightQuiet;
            foreach (var team in near)
            {
                foreach (var p in team.People) p.Strain=0;
                desk.Receive(new RollCall(team,late),late);
            }
            int before=heard.Count;
            Fire(near[0],late+20);
            Check(heard.Count==before+1 && heard[^1]==DeskUpdate.UnderFire,"a new fight after a lull was silent");
        }

        // A loss is told with the last hit the side saw on that unit, and only with one that explains it.
        static void LossCauses(Battlefield map,Vector2 start)
        {
            Dispatch Told(int hit,int gone,Condition fate)
            {
                var desk=new CommandPost();
                var tank=new Section(0,1,Role.Tank,"Tank 01",start,-1,map,1);
                desk.Register(tank);
                desk.Receive(new RollCall(tank,1),1);
                desk.Explain(tank.Id+1,new LossReport(hit,start,null,"Mortar",null,"open ground"));
                desk.Explain(tank.Id,new LossReport(hit,start,start+Vector2.right*45,"RPG-7","left flank","open ground"));
                tank.Leader.Health=fate;
                desk.Receive(new RollCall(tank,gone),gone);
                return desk.Log[0];
            }
            var lost=Told(20,40,Condition.Dead);
            Check(lost.Kind==DeskUpdate.Destroyed && lost.Critical && lost.Text.EndsWith("RPG-7, left flank, 45 m, open ground") && lost.Cause?.From!=null,
                "a lost tank gave no cause or another unit's: "+lost.Text);
            Check(Told(40,20,Condition.Dead).Cause==null,"a loss was explained by a hit that came after it");
            var bailed=Told(20,40,Condition.Unable);
            Check(bailed.Kind==DeskUpdate.Abandoned && bailed.Cause!=null,"a crew that left a hit tank gave no cause: "+bailed.Text);
            Check(Told(20,40+CommandPost.FightQuiet,Condition.Unable).Cause==null,"an old hit explained a crew that was sent out");
        }

        // After half a minute elsewhere a town's label lists at most three reported changes. It lists none while he watches,
        // after a short absence or when nothing was reported, and it reads the desk without touching the battle.
        static string Missed(Vale vale)
        {
            const float frame=.1f;
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            var desk=game.OwnDesk;
            // 160 words a minute, as Preferences.ReadingSeconds has it.
            var list=new CatchUp(text => 1+text.Split(' ').Length*60/160f);
            var town=game.Towns[2];
            var elsewhere=game.Towns.OrderByDescending(t=>(t.Center-town.Center).sqrMagnitude).First();
            var squads=Enumerable.Range(0,5).Select(i=>game.Groups[game.StageCheck(1,i==4 ? Role.Tank : Role.Line,OpenGround(game,town.BlockCenter(0)+Vector2.right*(4*i))).Id]).ToArray();
            var hidden=game.StageCheck(-1,Role.Tank,OpenGround(game,town.BlockCenter(1)));
            float now=0;
            int read=desk.Log.Count==0 ? 0 : desk.Log[0].Serial;
            // The same order as FieldHud.ReadNews.
            void Pass(float seconds,Vector2 at,bool field=true,bool listed=false)
            {
                for (int i=Mathf.RoundToInt(seconds/frame);i>0;i--)
                {
                    now+=frame;
                    list.Look(game,at,FieldCamera.Opening,field,now);
                    foreach (var item in Enumerable.Reverse(desk.Log)) if (item.Serial>read) list.Note(game,item);
                    if (desk.Log.Count>0) read=desk.Log[0].Serial;
                    if (!listed) Check(!list.Fronts.Any(front=>front.Open),$"a list opened after {now:F0} s: {string.Join(", ",list.Fronts.SelectMany(front=>front.Lines))}");
                }
            }
            void Tell(DeskUpdate kind,Group g,string text,Vector2? at=null) => desk.LogAt(game.Ticks,kind,g.Call+" / "+text,true,at ?? town.Center+Vector2.right*20,unit:g.Id);
            void Trouble()
            {
                Tell(DeskUpdate.EnemyVehicle,squads[0],"Enemy vehicle");
                Tell(DeskUpdate.Incoming,squads[1],"Incoming");
                Tell(DeskUpdate.Pinned,squads[2],"Pinned down");
                Tell(DeskUpdate.ManDown,squads[3],"1 needs assistance");
                Tell(DeskUpdate.Killed,squads[3],"2 killed");
                Tell(DeskUpdate.Destroyed,squads[4],"destroyed");
            }
            string Listed() => string.Join(", ",list.At(2).Lines);
            var print=game.LanFingerprint();

            Pass(5,town.Center);
            Trouble();
            Pass(CatchUp.Away*2,town.Center);
            Pass(CatchUp.Away-2,elsewhere.Center);
            Trouble();
            Pass(1,elsewhere.Center);
            Pass(5,town.Center);
            // An unseen tank stands in the town, and other places have news of their own.
            Tell(DeskUpdate.Destroyed,squads[4],"destroyed",elsewhere.Center);
            Pass(CatchUp.Away+5,elsewhere.Center);
            Pass(5,town.Center);
            // The map over the field counts as looking away. Pinned men who fight again are no news.
            squads[2].PinnedDown=true;
            Pass(1,town.Center,field:false);
            Trouble();
            Pass(CatchUp.Away+1,town.Center,field:false);
            Pass(frame,town.Center,listed:true);
            Check(list.At(2).Open && Listed()==$"{squads[4].Call} · Destroyed, {squads[3].Call} · 2 killed, {squads[2].Call} · Pinned down","the return listed "+Listed());
            var spots=list.At(2).Missed.ToArray();
            Check(spots.All(item=>list.Find(item.Serial)?.Position==item.Position),"a line leads nowhere");
            // Called away before he had read it, he gets it again, the latest news included.
            squads[2].PinnedDown=false;
            Pass(1,elsewhere.Center);
            Tell(DeskUpdate.SquadLost,squads[1],"3 killed");
            Pass(2,elsewhere.Center);
            Pass(frame,town.Center,listed:true);
            Check(Listed()==$"{squads[1].Call} · Squad lost, {squads[4].Call} · Destroyed, {squads[3].Call} · 2 killed","the second return listed "+Listed());
            // A visited line goes, the rest goes when it has been read, and nothing comes back while he stays.
            list.Visited(list.At(2).Missed[0].Serial,now);
            Check(list.At(2).Open && list.At(2).Lines.Count==2,"a visited line stayed");
            float left=list.At(2).Left;
            Check(left is >2 and <15,$"three lines stay for {left:F1} s");
            Pass(left+2*frame,town.Center,listed:true);
            Trouble();
            Pass(CatchUp.Away*2,town.Center);
            Check(game.LanFingerprint()==print,"the list changed the battle");

            // The flag is public. It counts as one change, however often it went back and forth, and as none if it is as it was.
            Pass(1,elsewhere.Center);
            // The tank would hold its street.
            hidden.Leader.Put(game.Rival.Yard);
            Check(town.Owner==0 && game.AdvanceUntil(180*Production.TicksPerSecond,()=>town.Owner==1),"nobody took the town");
            desk.Log.Clear();
            Pass(CatchUp.Away,elsewhere.Center);
            Pass(frame,town.Center,listed:true);
            Check(list.At(2).Lines.FirstOrDefault()=="Town taken" && list.Find(FieldHud.FlagSerial(2))?.Position==town.Center,"the flag was listed as "+Listed());
            return $"three lines for {left:F1} s after {CatchUp.Away:F0} s away";
        }

        // From a wide view the three fights that threaten our people most keep their level and the rest steps back by 6 dB,
        // without a jump on the way out. A gun counts with the fight its rounds land in, seen or not.
        static string Endangered(Vale vale)
        {
            var game=new Skirmish(vale);
            var desk=new CommandPost();
            var at=new[]{ new Vector2(100,100),new Vector2(500,100),new Vector2(900,100),new Vector2(100,600),new Vector2(700,600) };
            const int Peace=4;
            int next=0;
            Section Join(Vector2 near,Role role=Role.Line)
            {
                var team=new Section(next++,1,role,"Unit "+next,OpenGround(game,near),-1,game.Map,1);
                desk.Register(team);
                desk.Receive(new RollCall(team,1),1);
                return team;
            }
            void Strain(Section team,float strain,int now)
            {
                for (int i=0;i<team.People.Length;i++)
                {
                    team.People[i].Strain=strain;
                    team.LocalReports[i]=new PersonReport(team.People[i],now-1);
                }
                desk.Receive(new RollCall(team,now),now);
            }
            Section lone=Join(at[0]),second=Join(at[1]),third=Join(at[2]);
            var pair=new[]{ Join(at[3]),Join(at[3]+Vector2.right*20) };
            Join(at[Peace]);
            var mix=new WideMix();
            float wide=FieldAudio.FarSpan, back=Mathf.Pow(10,-WideMix.BackgroundDb/20);
            mix.Read(desk,2,wide);
            Check(at.All(p=>mix.Share(p,null)==1) && mix.Share(null,null)==1,"something stepped back with nobody in danger");
            Strain(lone,.5f,10);
            foreach (var team in new[]{ second,third,pair[0],pair[1] }) Strain(team,1,10);
            Check(desk.Units[lone.Id].UnderFire && !desk.Units[lone.Id].PinnedDown && desk.Units[second.Id].PinnedDown,"the staged fire was reported as "+string.Join(", ",desk.Units.Select(g=>g.PinnedDown ? "pinned" : g.UnderFire ? "fire" : "quiet")));
            mix.Read(desk,11,wide);
            Check(mix.Fights.Count==WideMix.Kept && (mix.Fights[0]-at[3]).magnitude<40,"two pinned squads together were not the worst fight");
            for (int i=1;i<=3;i++) Check(mix.Share(at[i],null)==1,"a pinned squad's fight stepped back");
            foreach (float share in new[]{ mix.Share(at[0],null),mix.Share(at[Peace],null),mix.Share(null,null),mix.Share(at[Peace],at[0]) })
                Check(Mathf.Approximately(share,back),$"what threatens nobody much kept {share:F2} of its level");
            var gun=at[1]+Vector2.right*(CommandPost.FightReach+60);
            Check(Mathf.Approximately(mix.Share(gun,null),back) && mix.Share(gun,at[1])==1 && mix.Share(null,at[1])==1,"a distant or hidden gun was not heard with the fight it fires into");
            // A tank hit once outranks men who are merely shot at, for as long as a fire report counts.
            var tank=Join(at[0],Role.Tank);
            desk.LogAt(20,DeskUpdate.Disabled,"Tank / hull 3/9",true,tank.Leader.Position,unit:tank.Id,damage:1);
            mix.Read(desk,21,wide);
            Check(mix.Share(at[0],null)==1,"a vehicle that was hit stepped back");
            mix.Read(desk,20+Group.FireQuietTicks,wide);
            Check(mix.Share(at[0],null)<1,"an old hit still held the mix");
            float last=1,step=0;
            for (float span=FieldCamera.Closest;span<=300;span++)
            {
                mix.Read(desk,30+Group.FireQuietTicks,span);
                float share=mix.Share(at[Peace],null);
                Check(share<=last && (span>FieldCamera.Opening || share==1) && (span<wide || Mathf.Approximately(share,back)),$"{share:F2} of the level at {span:F0} m");
                step=Mathf.Max(step,20*Mathf.Log10(last/share));
                last=share;
            }
            Check(step<.25f,$"the level falls {step:F2} dB for one metre of zoom");
            return $"6 dB between {FieldCamera.Opening:F0} and {wide:F0} m, at most {step:F2} dB a metre";
        }

        static void ShellWarning()
        {
            var game=Flat();
            var team=Squad(game,"Squad 11",0);
            var desk=game.Headquarters;
            using var headset=new Headset(game);
            desk.Receive(new RollCall(team,0),0);
            team.Leader.Strain=.5f;
            game.AdvancePoseClock();
            desk.Receive(new RollCall(team,game.Ticks),game.Ticks);
            headset.Listen(1);
            Check(headset.Voices.Urgent,"the team was not reporting fire");
            int impact=game.Ticks+32;
            desk.Incoming(team,game.Ticks,impact);
            headset.Listen(.05f);
            var heard=headset.Heard();
            Check(heard.Count==2 && heard[1].Call.Say==Say.Incoming,"a shell warning waited behind a fight");
            while (game.Ticks<impact)
            {
                game.AdvancePoseClock();
                headset.Listen(Skirmish.Step);
            }
            team.People[2].Wound(false);
            team.LocalReports[2]=new PersonReport(team.People[2],impact);
            desk.Receive(new RollCall(team,impact),impact);
            headset.Listen(8);
            heard=headset.Heard();
            Check(heard.Count>0 && heard[0].Call.Say==Say.ManDown,"the warning buried the casualty: "+Transcript(heard));

            // One comes due while the handset loads the clip, one before it can even ask.
            headset.Listen(20);
            headset.Heard();
            desk.Net.Incoming(game.Groups[team.Id],game.Ticks,game.Ticks+1);
            headset.Listen(1f/60);
            game.AdvancePoseClock();
            headset.Listen(1);
            desk.Net.Incoming(game.Groups[team.Id],game.Ticks-1,game.Ticks);
            headset.Listen(2);
            Check(headset.Heard().Count==0,"a warning started after impact");
        }

        static void Arrivals(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost { Net=new RadioNet() };
            var team=new Section(0,1,Role.Line,"Squad 01",start,-1,map,1);
            desk.Register(team);
            int spoken=0;
            desk.Net.Sent+=call => { if (call.Say==Say.InPosition) ++spoken; };
            void Stop(int order,int at)
            {
                desk.Units[0].Issued=team.LastReceived=order;
                team.Leader.Duty=Duty.Moving;
                desk.Receive(new RollCall(team,at),at);
                team.Leader.Duty=Duty.Waiting;
                desk.Receive(new RollCall(team,at+200),at+200);
            }
            int Logged() => desk.Log.Count(d=>d.Text.EndsWith(" / In position",StringComparison.Ordinal));
            Stop(1,10);
            Stop(1,410);
            Check(spoken==1 && Logged()==1,"a second stop repeated the same arrival");
            Stop(2,810);
            Check(spoken==2 && Logged()==2,"the next order lost its arrival");
            // Outside the house they were sent into, or beside the vehicle they are to board, they haven't arrived.
            team.Accepted=new OrderDetails { Kind=Intent.Garrison, Building=3 };
            Stop(3,1210);
            team.Accepted=new OrderDetails { Kind=Intent.Garrison };
            Stop(4,1610);
            team.Accepted=default;
            desk.Register(new Section(1,1,Role.Hauler,"Truck 01",start+Vector2.right*9,-1,map,2));
            desk.Units[0].Boarding=desk.Units[1];
            Stop(5,2010);
            Check(spoken==2 && Logged()==2,"in position outside the house or the vehicle");
            desk.Units[0].Boarding=null;
            Stop(6,2410);
            Check(spoken==3 && Logged()==3,"nobody arrived after the boarding was over");
        }

        // A squad with everybody down has nothing to say about the fight. It is quiet when one of them says so.
        static void QuietSquad(Battlefield map,Vector2 start)
        {
            var desk=new CommandPost { Net=new RadioNet() };
            var team=new Section(0,1,Role.Line,"Squad 01",start,-1,map,1);
            desk.Register(team);
            int quiet=0;
            desk.Net.Sent+=call => { if (call.Say==Say.Quiet) ++quiet; };
            void Report(int at,float strain,Condition health)
            {
                for (int i=0;i<team.People.Length;i++)
                {
                    (team.People[i].Strain,team.People[i].Health)=(strain,health);
                    team.LocalReports[i]=new PersonReport(team.People[i],at);
                }
                desk.Receive(new RollCall(team,at),at);
            }
            Report(10,0,Condition.Fit);
            for (int at=100;at<=500;at+=100) Report(at,.9f,Condition.Fit);
            for (int at=900;at<=2100;at+=400) Report(at,0,Condition.Unable);
            Check(quiet==0,"all quiet from a squad with nobody up");
            for (int at=2500;at<=3300;at+=400) Report(at,0,Condition.Injured);
            Check(quiet==1,"nobody told that the fight was over");
        }

        static void Dispatches(Battlefield map,Vector2 start)
        {
            var rescue=new CommandPost();
            int returns=0;
            rescue.Reported+=(kind,at,id)=>{ if (kind==DeskUpdate.CrewHome) ++returns; };
            var survivor=new Section(0,1,Profile.Crewman,"Tank 01 driver",start,-1,map,1);
            rescue.Register(survivor);
            rescue.Receive(new RollCall(survivor,1),1);
            Check(returns==0,"stranded crew reported home");
            survivor.Safe=true;
            rescue.Receive(new RollCall(survivor,2),2);
            rescue.Receive(new RollCall(survivor,3),3);
            Check(returns==1,"missing or repeated crew return signal");

            var desk=new CommandPost();
            var team=new Section(0,1,Role.Hauler,"Truck 01",start,-1,map,1);
            desk.Register(team);
            desk.Incoming(team,0);
            Check(desk.Log.Count==1 && desk.Log[0].Kind==DeskUpdate.Incoming && desk.Log[0].Unit==team.Id && !desk.Log[0].Position.HasValue,"unreported unit revealed its position");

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
            Check(reports.Log.Count==1 && reports.Log[0].Kind==DeskUpdate.EnemyInfantry && reports.Log[0].Serial>0 && reports.Log[0].Position==start &&
                reports.Log[0].ObservedAt==3 && reports.Log[0].At==8,"missing first sighting or its original fix");
            int serial=reports.Log[0].Serial;
            var later=new Sighting(1,305,"Observer",start+Vector2.right,Vector2.up,Role.Line);
            reports.Receive(later,307);
            reports.Receive(first,308);
            reports.Receive(later,308);
            Check(reports.Log.Count==1 && reports.Contacts[1].Position==later.Position,
                "a fresh fix was missed or a stale packet announced it");
            reports.Receive(new Sighting(1,306,"Observer",later.Position,Vector2.up,Role.Line),308);
            Check(reports.Log.Count==1 && reports.Contacts[1].At==306,"a steady contact restarted its call");
            var next=start+Vector2.right*(Skirmish.ContestRadius+2);
            reports.Receive(new Sighting(1,309,"Observer",next,Vector2.up,Role.Line),309);
            reports.Receive(new Sighting(3,309,"Observer",next,Vector2.up,Role.Line),309);
            Check(reports.Log.Count==2 && reports.Log[0].Position==next && reports.Log[1].Position==start &&
                reports.Contacts.ContainsKey(3),"a change of place was missed or one squad made duplicate calls");
            reports.Receive(new Sighting(4,310,"Observer",next,Vector2.up,Role.Tank),310);
            Check(reports.Log.Count==3 && reports.Log[0].Kind==DeskUpdate.EnemyVehicle,"an infantry call hid a tank");
            var sky=new CommandPost();
            sky.Receive(new Sighting(7,310,"Observer",next,Vector2.up,Profile.Roster[(int)Role.Apache],flightHeight:Laws.LowHeight),310);
            Check(sky.Log.Count==1 && sky.Log[0].Kind==DeskUpdate.EnemyAircraft && sky.Log[0].Position==next &&
                sky.Log[0].Text.EndsWith("Enemy helicopter"),"an enemy gunship was reported as just another vehicle, or without its place");
            var pad=new CommandPost();
            Sighting Apache(int at,float height) => new(8,at,"Observer",next,Vector2.up,Profile.Roster[(int)Role.Apache],flightHeight:height);
            var ear=new CommandPost();
            int warnings=0;
            ear.Reported+=(kind,at,id)=>{ if (kind==DeskUpdate.EnemyAircraft) ++warnings; };
            ear.HearEngine(Apache(308,Laws.LowHeight),start,0,true);
            ear.HearEngine(Apache(309,Laws.LowHeight),start,1,true);
            Check(warnings==1 && ear.Log.Count==1 && ear.Log[0].Heard && ear.Log[0].Text.EndsWith("Rotors to the east") &&
                !ear.Log[0].Position.HasValue && ear.Contacts.Count==0,"a rotor bearing was silent, repeated or placed on the map");
            ear.Receive(Apache(310,Laws.LowHeight),310);
            Check(warnings==1 && ear.Contacts.Count==1,"the first sight repeated the rotor alert or lost the fix");
            pad.Receive(Apache(310,0),310);
            pad.Receive(Apache(311,Laws.LowHeight),311);
            Check(pad.Log.Count==2 && pad.Log[0].Kind==DeskUpdate.EnemyAircraft && pad.Log[1].Kind==DeskUpdate.EnemyVehicle,"a helicopter took off unannounced");
            pad.Receive(Apache(312,0),312);
            pad.Receive(Apache(313,Laws.LowHeight),313);
            Check(pad.Log.Count==2,"a hop on the same spot was called again");
            var launchers=new CommandPost();
            launchers.Receive(new Sighting(1,310,"Observer",next,Vector2.up,Role.Line),310);
            launchers.Receive(new Sighting(5,311,"Observer",next,Vector2.up,Role.AirDefense),311);
            launchers.Receive(new Sighting(6,311,"Observer",next,Vector2.up,Role.AirDefense),311);
            Check(launchers.Log.Count==2 && launchers.Log[0].Kind==DeskUpdate.EnemyAirDefence && launchers.Log[0].Text.EndsWith("Enemy air defence") &&
                launchers.Log[0].Position==next,"an infantry call hid an air defence team, or it was called twice");
            reports.Receive(new Sighting(2,0,"Observer",start,Vector2.up,Role.Line),CommandPost.Expiry);
            Check(reports.Log.Count==3 && !reports.Contacts.ContainsKey(2),"expired sighting reached the log");
            int back=310+CommandPost.FightQuiet;
            reports.Receive(new Sighting(1,back,"Observer",next,Vector2.up,Role.Line),back);
            Check(reports.Log.Count==4 && reports.Log[0].Kind==DeskUpdate.EnemyInfantry,"returning infantry stayed silent");
            int last=reports.Log[0].Serial;
            for (int i=0;i<24;i++)
            {
                reports.LogAt(back,DeskUpdate.Info,"Update");
                var item=reports.Log[0];
                Check(item.Serial>last && !item.Position.HasValue && item.ObservedAt==back,
                    "a same-tick dispatch reused an identity or inherited a position");
                last=item.Serial;
            }
            Check(!reports.Log.Exists(item=>item.Serial==serial),"the first dispatch survived log eviction");
            Check(reports.History.Count==reports.Log[0].Serial && reports.History[serial-1].Serial==serial,"a line that left the net was lost to the log");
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
            var destroyed=new CommandPost();
            destroyed.ConfirmLoss(fresh.Key,194,194);
            Check(calls[0].AtPlayback(destroyed)==null,"a confirmed kill still got a contact call");
            var held=group.People;
            desk.ConfirmSurrender(new(){fresh.Key},fresh.Position,194,193);
            Check(!group.Contact && held[0].Shared?.Key==fresh.Key && calls.Count==1,
                "late confirmation left contact active or rewrote the report");
        }

        // The set is silent until somebody keys it, shuts again behind him and
        // never leaves the range of a sample, however hard he shouts.
        static void Receiver()
        {
            const int rate=48000;
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var set=new RadioSet(army);
                var block=new float[960];
                float Loudest()
                {
                    Array.Clear(block,0,block.Length);
                    set.Mix(block,2,rate,1,null);
                    float peak=0;
                    foreach (float x in block) { Check(!float.IsNaN(x),army+" radio lost its signal"); peak=Mathf.Max(peak,Mathf.Abs(x)); }
                    return peak;
                }
                Check(Loudest()==0 && !set.Open,army+" radio hissed with nobody on it");
                // Half a second of a shout, rough and far too loud.
                var shout=new float[RadioSet.SpeechRate/2];
                for (int i=0;i<shout.Length;i++) shout[i]=Mathf.Sin(i*.17f)+.6f*Mathf.Sin(i*.61f);
                RadioSet.Station Man(uint seed) => new(shout,shout.Length,army,RadioSet.Mount.Handset,20,.2f,1,seed);
                set.Key(Man(1));
                set.Key(null);
                Check(!set.Busy && Loudest()==0,army+" radio kept a key that was taken back");
                var first=Man(2);
                set.Key(first);
                float loudest=0;
                int blocks=0;
                for (;set.Open && blocks<400;blocks++)
                {
                    // A second man cuts in and the first lets go.
                    if (blocks==30) { set.Key(Man(3)); first.Release(); }
                    loudest=Mathf.Max(loudest,Loudest());
                }
                Check(loudest>.2f && loudest<=1 && blocks>60 && blocks<200 && Loudest()==0,
                    $"{army} radio peaked at {loudest:F2} and shut after {blocks} blocks");
            }
        }

        static void AfterLoss()
        {
            var game=Flat();
            var at=Start(game);
            var squad=game.StageCheck(1,Role.Line,at);
            var near=game.StageCheck(1,Role.Line,at-Vector2.right*8);
            var far=game.StageCheck(1,Role.Line,at-Vector2.right*60);
            var man=squad.People[1];
            man.Position=at;
            near.Leader.Position=at-Vector2.right*6;
            man.Die(game.Map,game.Ticks);
            const int second=Production.TicksPerSecond;
            Check(man.Health==Condition.Dead && FieldBanter.Fits(far,10*second,Scene.Cards),
                "a loss silenced a distant squad");
            foreach (var team in new[]{squad,near})
            {
                foreach (var line in new[]{Scene.USMail,Scene.Flavour,Scene.Cards,Scene.Lost})
                    Check(!FieldBanter.Fits(team,10*second,line),team.Id+" said "+line+" after a death");
                Check(FieldBanter.Fits(team,10*second,Scene.Close) && FieldBanter.Fits(team,10*second,Scene.Water) &&
                    !FieldBanter.Fits(team,90*second,Scene.Sit) && FieldBanter.Fits(team,121*second,Scene.Sit),
                    "the squad could not check on a mate or resume ordinary talk after a loss");
            }
        }

        static void Conversations()
        {
            var book=new FieldBanter.Stories();
            var men=(31,32);
            var here=Vector2.zero;
            var away=Vector2.right*20;
            foreach (var (first,answer) in new[] { (Scene.Sit,Scene.Again), (Scene.Boots,Scene.Clean),
                (Scene.Hair,Scene.Cut), (Scene.Tick,Scene.QuietSpoon) })
            {
                book.Begin(first);
                Check(book.Priority(first,men,2,away)==0 && book.Priority(answer,men,2,away)==0,
                    $"interrupted {first} repeated or prompted a reply");
                book.Finish(first,men,1,here);
                Check(book.Priority(answer,(31,33),2,away)==0 && book.Priority(answer,(32,31),2,away)==0 &&
                    book.Priority(answer,men,2,away)>book.Priority(Scene.Way,men,2,away),
                    $"{answer} forgot its speakers");
            }
            Check(book.Priority(Scene.Again,men,2,here)==0 && book.Priority(Scene.Clean,men,1,away)==0 &&
                book.Priority(Scene.Cut,men,1,away)==0,"an answer came before the next halt, ride or return");
            for (int i=0;i<3;i++)
            {
                var next=new FieldBanter.Stories();
                next.Follow(book);
                Check(!next.Available(Scene.Sit) && next.Priority(Scene.Clean,men,3,away)==0,
                    "a recent exchange repeated or carried over its answer");
                book=next;
            }
            var later=new FieldBanter.Stories();
            later.Follow(book);
            Check(later.Available(Scene.Sit) && later.Available(Scene.Boots),"old conversations never came back");

            // End the first man's turn halfway through a mixer block. The reply has its own position.
            // A made-up one: the recordings are read in the background, which a check can't wait for.
            const int rate=24000;
            var hum=AudioClip.Create("Exchange",rate*2,1,rate,false);
            var wave=new float[hum.samples];
            for (int i=0;i<wave.Length;i++) wave[i]=.1f*Mathf.Sin(2*Mathf.PI*i/100);
            Check(hum.SetData(wave,0),"exchange fixture");
            var exchange=new BattleBus.Sound(hum);
            UnityEngine.Object.DestroyImmediate(hum);
            int boundary=rate/2;
            var turn=new BattleBus.Voice { Sound=exchange, Gain=1, Playing=true, TurnEnd=boundary };
            var block=new float[boundary*2];
            turn.Mix(block,1,rate);
            Check(turn.Started && !turn.Playing && block.Take(boundary).Any(x=>x!=0) &&
                  block.Skip(boundary).All(x=>x==0),"a nearby voice kept speaking across the handoff");

            var noise=new FieldBanter.Noise { Listen=true };
            var tone=new float[4800];
            for (int i=0;i<tone.Length;i++) tone[i]=.008f*Mathf.Sin(i*Mathf.PI/24);
            for (int i=0;i<10;i++) noise.Measure(tone,1,48000);
            Check(FieldBanter.Effort(noise.Power,1)>FieldBanter.Effort(0,1) &&
                FieldBanter.Effort(noise.Power,.1f)==0 && FieldBanter.Effort(1,1)==0,
                "nearby voices failed to rise over an engine or talked through a roar");
            // The yard at -46 dBFS, and a pair eight metres off.
            Check(FieldBanter.Effort(2.5e-5f,.4f)>0,"idling trucks silenced the yard");
            var heard=new HashSet<Scene>();
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                string folder="Field/Banter/"+army+"/";
                var list=Resources.Load<TextAsset>(folder+"Words");
                Check(list,army+" has no nearby captions");
                var scripts=FieldBanter.Read(list.text);
                Check(scripts!=null && scripts.Count==83,army+" has incomplete nearby conversations");
                foreach (var (scene,script) in scripts)
                {
                    heard.Add(scene);
                    var clip=Resources.Load<AudioClip>(folder+scene);
                    Check(clip && clip.channels==1 && clip.length>0,$"missing nearby exchange {army}/{scene}");
                    Check(script.Cues[^1].ms<1000*clip.length && script.Cues.All(c=>Ascii(c.words)) &&
                        script.Cues.Select(c=>c.actor).Distinct().Count()==script.Count &&
                        (script.Count>1 || script.Cues.Count==1),$"bad nearby cue or speaker {army}/{scene}");
                    for (int i=0;i<script.Cues.Count;i++)
                    {
                        int other=script.Partner(i);
                        Check(script.Count==1 ? other==-1 : (uint)other<script.Count && other!=script.Cues[i].actor,
                            $"nearby speaker has no partner or faces himself {army}/{scene} line {i+1}");
                    }
                }
            }
            foreach (Scene scene in Enum.GetValues(typeof(Scene)))
                Check(scene==Scene.None || heard.Contains(scene),"unrecorded nearby conversation "+scene);
        }

        static void SpeechMix()
        {
            const int rate=48000;
            var host=new GameObject("Speech mix");
            var clip=AudioClip.Create("Signal",rate*6/5,1,rate,false);
            try
            {
                var bus=host.AddComponent<BattleBus>();
                bus.Configure(rate,480);
                bus.Tune(Faction.Union);
                bus.Stem=new float[480];
                var signal=new float[clip.samples];
                // 2 kHz in the speech band. The left channel is the field, the right a close pass.
                for (int i=0;i<signal.Length;i++) signal[i]=.1f*Mathf.Sin(2*Mathf.PI*(i%24)/24);
                Check(clip.SetData(signal,0),"speech fixture");
                var sound=new BattleBus.Sound(clip);
                var combat=bus.Create();
                var warning=bus.Create();
                combat.Pan=-1;
                warning.Pan=1;
                combat.Gain=warning.Gain=.05f;
                bus.StartVoice(combat,sound,0,0,false,route:BattleBus.Route.Battle);
                bus.StartVoice(warning,sound,0,0,false);
                var block=new float[960];
                float Level(int side)
                {
                    float power=0;
                    for (int i=0;i<bus.Stem.Length;i++)
                    {
                        float x=block[2*i+side]-bus.Stem[i];
                        power+=x*x;
                    }
                    return Mathf.Sqrt(power);
                }
                bus.Mix(block,2);
                bus.Mix(block,2); // Fill the output delay before measuring a whole block.
                float reference=Level(0);
                Check(reference>0 && Level(1)==reference,"unbalanced speech fixture");
                float After(int blocks)
                {
                    for (int i=0;i<blocks;i++) bus.Mix(block,2);
                    return Level(0)/reference;
                }
                var station=new RadioSet.Station(Array.Empty<float>(),0,Faction.Union,RadioSet.Mount.Handset,22,0,0,1);
                bus.Net.Key(station);
                float attack=After(4), held=After(5), close=Level(1)/reference;
                station.Release();
                for (int i=0;i<10 && bus.Net.Busy;i++) bus.Mix(block,2);
                float release=After(15), recovered=After(16);
                Check(attack>.65f && attack<.76f && held>.29f && held<.36f && close>.99f &&
                    release>.60f && release<.70f && recovered>.99f,"combat speech fade, close pass or recovery");

                // The same sustained note now competes with a call. It may
                // give up five more dB, and must not swell between syllables.
                combat.Gain=warning.Gain=.5f;
                After(4);
                reference=Level(0);
                station=new RadioSet.Station(new float[16000],16000,Faction.Union,RadioSet.Mount.Handset,22,0,0,1);
                bus.Net.Key(station);
                float masked=After(32), sustained=After(18);
                Check(masked>held*.54f && masked<held*.60f && Mathf.Abs(masked-sustained)<.005f,
                    "loud fire either buried speech or pumped under a held call");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(host);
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

        // What the net can send for a team, in every shape that changes the words.
        static IEnumerable<RadioCall> Reports(Group team,Sighting[] seen)
        {
            bool human=team.Stats.Human;
            RadioCall Call(Say say,int count=0,Tasking task=default,Vector2 toward=default) =>
                new(1,team.Id,1,say,1,count,task,toward,toward.magnitude);
            foreach (Tasking task in Enum.GetValues(typeof(Tasking)))
                if (task==Tasking.Fire ? Profile.Indirect(team.Role) : human || task is Tasking.Move or Tasking.Hold or Tasking.Work)
                    yield return Call(Say.Ack,task:task);
            foreach (var say in new[]{ Say.Unable,Say.Paused,Say.InPosition,Say.Incoming }) yield return Call(say);
            foreach (var say in new[]{ Say.AmmoLow,Say.AmmoOut }) if (team.Stats.StoresFor(team.Equipment)>0) yield return Call(say);
            foreach (var say in human ? new[]{ Say.TakingFire,Say.ManDown,Say.Losses,Say.Spent,Say.FallBack,Say.Quiet,Say.Home,Say.Back } : new[]{ Say.Hit,Say.Burning })
                yield return Call(say,say==Say.Burning ? 1 : 0); // Nothing burns before something came through.
            for (int count=1;human && count<=team.Reports.Length;count++)
            {
                if (count>1) yield return Call(Say.Wounded,count);
                yield return Call(Say.Killed,count);
            }
            foreach (float range in new[]{ 10,60,110,160,210,259 }) for (int wind=0;wind<8;wind++)
            {
                var toward=new Vector2(Mathf.Cos(wind*Mathf.PI/4),Mathf.Sin(wind*Mathf.PI/4))*range;
                foreach (var enemy in seen)
                {
                    yield return new RadioCall(Call(Say.Contact),new RadioContact(enemy,toward),null);
                    if (team.Vehicle?.Armored==true && enemy.Armored) yield return new RadioCall(Call(Say.Duel),new RadioContact(enemy,toward),null);
                }
                if (human) foreach (var say in new[]{ Say.TakingFire,Say.Pinned,Say.Flanked,Say.Surrounded,Say.Swarmed }) yield return Call(say,toward:toward);
            }
        }

        // What he says to a neighbour, a casualty and the command post.
        static IEnumerable<string> Replies(Group team)
        {
            if (team.Role==Role.Medic) yield return "MedicHere";
            foreach (string key in new[]{ "Gone","AgainContact","AgainArmour" }) yield return key;
            if (team.Stats.Human) foreach (string key in new[]{ "JointFire","JointStuck","Near","Distant","Engaged","AnswerWhere","AnswerNoIdea",
                "AnswerHurt","AnswerCant","AnswerSelf","AgainPinned","AgainFire","AgainManDown" }) yield return key;
        }

        // Nobody is left without words. Every man of every army makes each report and
        // reply his kind of team can make, on a quiet net, under a number nobody recorded.
        // Alone, he still answers an order and shouts the worst.
        static void Spoken((Faction,VoiceBank)[] casts)
        {
            var game=Flat();
            var desk=game.Headquarters;
            var seen=new[]{ Role.Line,Role.Tank,Role.IFV,Role.Hauler }.Select((role,i) => desk.Contacts[900+i]=new Sighting(900+i,1,"",default,Vector2.up,role)).ToArray();
            var teams=new List<Section>();
            foreach (Role role in Enum.GetValues(typeof(Role)))
                for (int serial=91;serial<=97 && !Profile.Retired(role);serial++) teams.Add(game.StageCheck(1,role,Start(game),"Nobody "+serial));
            var maps=new[]{ District.RedSalt,District.Foundry }.Select(map => new Skirmish(Vale.Load(map),new MatchRules(BattleMode.TownControl))).ToArray();
            var silent=new SortedSet<string>();
            foreach (bool alone in new[]{ false,true })
            {
                foreach (var team in teams)
                {
                    for (int i=1;alone && i<(team.Stats.Human ? team.People.Length : team.CrewSize);i++)
                    {
                        if (!team.Stats.Human) { team.Leader.Crew.Wound(i); continue; }
                        team.People[i].Health=Condition.Unable;
                        team.LocalReports[i]=new PersonReport(team.People[i],2);
                    }
                    desk.Receive(new RollCall(team,alone ? 2 : 1),alone ? 2 : 1);
                }
                foreach (var (army,bank) in casts)
                {
                    // The voices everybody shared never asked back and knew no town.
                    bool Unknown(string key) => bank.Interim && bank[key].Count==0;
                    var driving=new[]{ "VehicleAckMove","VehicleInPosition","VehicleHit","VehicleBurning" }
                        .SelectMany(key => bank[key]).Where(line => line.Drives).Select(line => line.Wording).ToHashSet();
                    void Voice(Skirmish on,string who,string what,Func<SquadVoices,SquadVoices.Turn> say)
                    {
                        var voices=new SquadVoices(on,null,bank);
                        var turn=say(voices);
                        if (turn==null) silent.Add($"{army} {who}{(alone ? " alone" : "")}: {what}");
                        else if (turn.Unit>=0 && on.Groups[turn.Unit].Stats.Helicopter)
                            Check(!turn.Wordings.Exists(driving.Contains),$"{army} {who} drives a helicopter: {turn.Words}");
                        voices.Dispose();
                    }
                    foreach (var group in teams.Select(team => game.Groups[team.Id]))
                    {
                        string who=group.Role+" "+group.Call[^1];
                        foreach (var call in Reports(group,seen))
                            if (!alone || call.Say is Say.Ack or Say.Unable or Say.Incoming or Say.ManDown or Say.Pinned or Say.Surrounded or Say.Swarmed or Say.Losses or Say.Hit)
                                Voice(game,who,call.Say==Say.Ack ? "Ack"+call.Task : call.Say.ToString(),voices => voices.Tell(new SquadVoices.News { Call=call }));
                        var hit=new RadioCall(1,group.Id,1,Say.ManDown,1,1,toward:Vector2.one*60,range:85);
                        if (group.Stats.Human) Voice(game,who,"SelfHit",voices => voices.Tell(new SquadVoices.News { Call=hit,WoundedSpeaker=1 }));
                        foreach (string key in Replies(group))
                            if ((!alone || key is "AnswerCant" or "AnswerSelf") && !Unknown(key)) Voice(game,who,key,voices => voices.Reply(group.Id,key,hit));
                    }
                    // News of a town, and the rest far from every one as well.
                    foreach (var map in maps) foreach (var town in map.Towns) foreach (string key in Desk)
                    {
                        if (Unknown(key)) continue;
                        Voice(map,"Command",key+" at "+town.Name,voices => voices.Command(key,-1,default,town.Center));
                        if (!ToAll(key)) Voice(map,"Command",key,voices => voices.Command(key,-1,default,Vector2.one*-1000));
                    }
                }
            }
            Check(silent.Count==0,"nobody recorded "+string.Join(", ",silent));
        }

        // Everybody who may say a line has said it, clean and at the radio's own
        // rate, and every team answers to its name.
        static string Library((Faction,VoiceBank)[] casts)
        {
            var report=new StringBuilder();
            foreach (var (army,bank) in casts)
            {
                Check(bank.Ready,army+" has no cast");
                float seconds=0;
                int clips=0;
                foreach (var take in bank.Recordings)
                {
                    var clip=Resources.Load<AudioClip>(take.Path);
                    Check(clip && clip.channels==1 && clip.frequency==RadioSet.SpeechRate && clip.length>.2f && clip.length<12,$"bad recording {army}/{take.Name}");
                    seconds+=clip.length;
                    ++clips;
                }
                foreach (string key in Wanted())
                {
                    Check(bank[key].Count>0 || bank.Interim,$"{army} never recorded {key}");
                    foreach (var line in bank[key]) foreach (string words in line.English) Check(Ascii(words),"caption the HUD cannot draw: "+words);
                }
                report.Append($"{army} {clips} recordings, {seconds/60:F0} min. ");
            }
            return report.ToString();
        }

        static bool Ascii(string text)
        {
            foreach (char c in text) if (c<' ' || c>'~') return false;
            return text.Length>0;
        }

        static string Describe(List<RadioCall> calls) =>
            string.Join(", ",calls.ConvertAll(c => $"{c.Unit}/{c.Say}@{c.At}"));
    }
}
