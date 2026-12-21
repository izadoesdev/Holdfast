using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.IO;
using UnityEngine;

namespace Siltline
{
    internal sealed class RadioCatalog
    {
        internal readonly Dictionary<string,List<string>> Captions = new();
        internal readonly Dictionary<string,(string key,int slot,string text)> Signs = new();
        internal readonly List<int> Slots = new();

        internal RadioCatalog(string text)
        {
            if (text == null) return;
            foreach (var row in text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(row)) continue;
                var cells = row.Split('|');
                if (cells.Length is not (3 or 4) || string.IsNullOrWhiteSpace(cells[0]) ||
                    !int.TryParse(cells[1],out int number) || number<0 || string.IsNullOrWhiteSpace(cells[2]))
                    throw new InvalidDataException("Invalid radio line: "+row);
                string key = cells[0], caption = cells[2].Trim();
                if (cells.Length == 4)
                {
                    string name = cells[3].Trim();
                    if (name.Length==0 || !Signs.TryAdd(name,(key,number,caption)))
                        throw new InvalidDataException("Invalid radio call sign: "+row);
                    if (!Slots.Contains(number)) Slots.Add(number);
                    continue;
                }
                // Art/voices.py numbers each phrase from zero in playback order.
                if (!Captions.TryGetValue(key,out var variants)) Captions.Add(key,variants = new());
                if (number != variants.Count)
                    throw new InvalidDataException($"Expected variant {variants.Count} for {key}, got {number}");
                variants.Add(caption);
            }
        }
    }

    // The company net, heard. Each call admitted becomes an exchange:
    // the unit calls the command post, the command post answers for the
    // player, and a nearby squad may cut in with what it can see from where
    // it is. Only one voice is on the net at a time, the worst news goes
    // first, and a call that has waited too long is dropped rather than
    // told late. Squads keep one voice all battle.
    //
    // A line is stitched from clips Art/voices.py renders (one whole name, then
    // the message), then put through the handset: driven harder the more
    // frightened the speaker, band-limited, with the hiss of a weak link and,
    // for a unit under fire, its own fight behind the voice. The caption is
    // the spoken words, with a bracketed recipient for unnamed orders.
    public sealed class SquadVoices
    {
        // Player's "Radio voices" level, 0 to 1.
        public static float Volume = 1;
        public static Chatter Chatter = Chatter.Reduced;
        internal readonly RadioDiscipline discipline = new();
        const int Rate = 22050;
        const float Longest = 14;
        static readonly string[] Phrases=System.Enum.GetNames(typeof(Say));
        static readonly (string order,string ack)[] TaskKeys=System.Array.ConvertAll(
            System.Enum.GetNames(typeof(Tasking)),task=>("Order"+task,"Ack"+task));
        static readonly string[] DigitKeys={"Number0","Number1","Number2","Number3","Number4","Number5","Number6","Number7","Number8","Number9"};
        static readonly string[] Bearings = { "East","NorthEast","North","NorthWest","West","SouthWest","South","SouthEast" };

        readonly Skirmish game;
        readonly AudioSource source;
        readonly AudioClip output;
        readonly BattleBus combat;
        readonly RadioWorker worker;
        Buffer buffer=new();
        float[] mix => buffer.Samples;
        internal bool Filtering => buffer.Busy;
        readonly RadioCatalog catalog;
        readonly bool asyncClips;
        readonly Dictionary<(int slot,string line,int variant),(AudioClip clip,int samples,ResourceRequest request)> clips = new(64);
        readonly Dictionary<string,((string key,int slot,string text) sign,string digits)> extendedSigns = new();
        readonly List<Part> sequence = new(8);
        readonly Dictionary<string,int> lastVariant = new();
        readonly List<Exchange> queue = new();
        readonly (BattleBus.Sound sound,float[] samples)[] fight;
        readonly StringBuilder words = new(160);
        int lastUnit = -1;
        readonly System.Random dice = new(7193);
        readonly List<double> draws = new();
        readonly List<RadioCall> pending = new();
        int playingLength, uploadedLength;
        float appliedVolume = -1;
        Exchange current;
        Handset prepared;
        int next, heardTo;
        bool pausedLastFrame;
        float resumeAt, clock, lineEnd;
        // What each unit has actually said on this channel. A queued call
        // that expires must never suppress the next update.
        const float ConversationSeconds = 30;
        sealed class Conversation
        {
            public Say Injury;
            public float InjuryAt = float.NegativeInfinity, DistressAt = float.NegativeInfinity;
            public string Direction, Range;
            public float LocationAt = float.NegativeInfinity;
        }
        readonly Dictionary<int,Conversation> conversations = new();

        // What is being said now, for the HUD: who, to whom, and the words.
        public string Speaker { get; private set; }
        public string Caption { get; private set; }
        public bool Urgent { get; private set; }
        internal int Recorded { get; private set; }
        internal int Spoken { get; private set; }
        internal int Dropped { get; private set; }
        internal int Held => discipline.Held;

        struct Part
        {
            public string Line;
            public int Variant;
        }

        sealed class Line
        {
            public int Unit, NamedUnit;      // speaker and the unit named on air, -1 for none/Command
            public readonly List<Part> Parts = new();
            public string Caption, Speaker, Direction, Range, Recording;
            public byte Urgency;
            public bool Fight, Brief;
            public float Before;        // silence on the net before it, seconds

            public void SetCaption(StringBuilder words,string unspokenRecipient) =>
                Caption = unspokenRecipient == null ? words.ToString() : $"[{unspokenRecipient}] {words}";
        }

        sealed class Exchange
        {
            public readonly List<Line> Lines = new();
            public int Priority;
            public RadioCall Call;
            public int Unit => Call.Unit;
            public Say Say => Call.Say;
            public bool Essential => RadioDiscipline.Essential(Say,Priority);
            public Conversation Recent;
            public float Expires;
        }

        // The company net and its captions can run without a playback device.
        internal SquadVoices(Skirmish game,string text)
        {
            this.game = game;
            heardTo = game.Ticks;
            catalog = new RadioCatalog(text);
            game.OwnDesk.Net.Sent += pending.Add;
        }

        public SquadVoices(Skirmish game,Transform parent)
            : this(game,parent,Application.isPlaying && !Application.isBatchMode && AudioSettings.outputSampleRate>0) { }

        internal SquadVoices(Skirmish game,Transform parent,bool threaded)
            : this(game,Resources.Load<TextAsset>("Field/Voices/Lines")?.text)
        {
            // Offline rendering can advance the handset without a Unity player loop.
            asyncClips = Application.isPlaying;
            performances = Performances.Load();
            var holder = new GameObject("Company net");
            holder.transform.SetParent(parent,false);
            source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.priority = 16;
            output = AudioClip.Create("Transmission",mix.Length,1,Rate,false);
            source.clip = output;
            var noise = new List<(BattleBus.Sound,float[])>();
            foreach (var name in new[]{ "Rifle0","Rifle1","Machinegun0","Burst0","Burst1" })
            {
                var clip = Resources.Load<AudioClip>("Field/Sounds/"+name);
                if (clip == null || clip.loadType != AudioClipLoadType.DecompressOnLoad) continue;
                var sound = BattleBus.Decode(clip);
                noise.Add((sound,RadioSamples(sound)));
            }
            fight = noise.ToArray();
            combat=parent.GetComponentInChildren<BattleBus>();
#if !UNITY_WEBGL || UNITY_EDITOR
            if (threaded) worker=new RadioWorker(buffer);
#endif
        }

        internal bool Ready => catalog.Signs.Count > 0 && catalog.Captions.Count > 0;

        // Each rendered line as it goes out: speaker, caption, samples, length.
        internal System.Action<string,string,float[],int> Heard;
        internal (RadioCall call,bool first) Transmission => (current.Call,next==1);
        internal bool PreparingRecording => prepared.Line?.Recording!=null;
        internal bool PreparingClips => prepared.End>0 && prepared.NextPart<sequence.Count;

        // Once a drawn frame: take new calls, then keep the net talking.
        public void Update(bool paused) => Update(paused,Time.deltaTime);

        internal void Update(bool paused,float elapsed)
        {
            // A paused game holds current speech and the expiry of queued replies.
            // Match speed scales simulation ticks separately. Frame time also
            // follows the mixer when rendering a recording faster than real time.
            if (!paused && !pausedLastFrame) clock += elapsed;
            pausedLastFrame = paused;
            float now = clock;
            if (Volume!=appliedVolume && source != null)
            {
                source.volume = .8f*Volume;
                appliedVolume = Volume;
            }
            if (playingLength>0) UpdateSpeech();
            // The player can narrow the channel while an order and its
            // answer are both held by the options menu.
            if (discipline.Mode!=Chatter && Chatter==Chatter.Urgent)
            {
                if (current is { Essential:false }) StopExchange();
                Dropped+=queue.RemoveAll(x=>!x.Essential);
            }
            discipline.Mode = Chatter;
            // A local menu can leave the LAN match running. Don't play the
            // old sentence or a backlog of reports when the menu closes.
            bool skipped = paused && heardTo!=game.Ticks;
            heardTo = game.Ticks;
            if (skipped)
            {
                StopExchange();
                Dropped += queue.Count + pending.Count;
                discipline.Skip(pending);
                queue.Clear();
                pending.Clear();
                conversations.Clear();
                return;
            }
            // Release withdrawn calls before the next admission, including
            // during a pause and between Prepare and Play.
            if (current!=null && next>0 && next<current.Lines.Count && current.Call.ContactKey.HasValue &&
                RefreshContact(current,true)==null)
            {
                prepared=default;
                next=current.Lines.Count;
            }
            for (int i=queue.Count-1;i>=0;i--)
            {
                var waiting=queue[i];
                if (waiting.Expires<now || Lost(waiting.Call))
                {
                    queue.RemoveAt(i);
                    ++Dropped;
                    continue;
                }
                if (!waiting.Call.ContactKey.HasValue) continue;
                var updated=RefreshContact(waiting,false);
                if (updated==null) queue.RemoveAt(i);
                else if (updated!=waiting) queue[i]=updated;
            }
            foreach (var waiting in pending)
                if (waiting.AtPlayback(game.OwnDesk) is { } call) Take(call,now);
                else ++Dropped;
            pending.Clear();
            if (paused) return;
            if (Caption != null)
            {
                // The handset clock also holds a caption when there is no audio.
                if (now < lineEnd && (playingLength == 0 || !source.isPlaying || source.timeSamples < playingLength)) return;
                EndLine();
            }
            if (now < resumeAt) return;
            // Always finish the sentence. On a busy net, another first-hand
            // emergency takes the next slot ahead of an optional reply.
            // Missing-unit exchanges need their follow-up to identify the loss.
            var waitingCall = Peek();
            if (next == 0 || next >= current.Lines.Count || Lost(current.Call) ||
                waitingCall != null && (discipline.CutsIn(waitingCall.Priority,current.Priority) ||
                    waitingCall.Priority>=4 && current.Say!=Say.Silent && Chatter!=Chatter.Full))
            {
                if (current != waitingCall) prepared = default;
                current = waitingCall;
                next = 0;
                if (current == null) return;
            }
            // An exchange can become crowded while another speaker is on air.
            // Shorten only unprepared lines, never the recording in progress.
            if (Chatter!=Chatter.Full && current.Priority>=4 && prepared.Line!=current.Lines[next])
                foreach (var other in queue)
                    if (other!=current && other.Priority>=4)
                    {
                        BriefReport();
                        break;
                    }
            var line = current.Lines[next];
            // The answer's pause replaces the channel gap. Recheck priority
            // every frame, including during a long wait for a missing unit.
            if (next > 0 && now < lineEnd + line.Before) return;
            // Recheck pause, priority and losses before accepting a finished take.
            bool speak = CanSpeak(line);
            if (speak && (prepared.Line != line || PreparingClips))
            {
                long started = Timings.Now;
                bool resuming = asyncClips && prepared.Line == line;
                if (prepared.Line != line)
                {
                    // A superseded take may still be filtering in the other slot.
                    if (worker!=null)
                    {
                        if (worker.Next.Busy) return;
                        buffer=worker.Next;
                    }
                    Prepare(line);
                }
                if (PreparingClips) prepared.End = Stitch();
                Timings.Lap(Timings.Part.VoiceClips,started);
                // Starting the last request already spent this take's preparation frame.
                if (!resuming || PreparingClips) return;
            }
            if (speak && !FilterBlock()) return;
            if (next==0) queue.Remove(current);
            ++next;
            if (speak) Play();
            else prepared = default;
        }

        void UpdateSpeech()
        {
            if (combat) combat.Speaking=playingLength>0 && source && source.isPlaying && !source.mute && source.volume>0;
        }

        void EndLine()
        {
            if (playingLength > 0 && source) source.Stop();
            playingLength = 0;
            if (combat) combat.Speaking=false;
            Speaker = Caption = null;
            Urgent = false;
        }

        void StopExchange()
        {
            EndLine();
            current = null;
            next = 0;
            prepared = default;
            lastUnit = -1;
            lineEnd = resumeAt = clock;
        }

        bool Lost(in RadioCall call) => call.Say!=Say.Silent && game.OwnGroups[call.Unit].LostAt>=0;

        // A witness or their sighting may be gone by the time they can answer.
        bool CanSpeak(Line line)
        {
            if (line.Parts.Count==0) return false;
            if (line.Unit<0) return true;
            var speaker=game.OwnGroups[line.Unit];
            return speaker.LostAt<0 && (line.Parts[0].Line!="SeeThem" ||
                SeesSameContact(game.OwnGroups[current.Unit],speaker,current.Call.ContactKey));
        }

        // ---- choosing what to say ----

        void BriefReport()
        {
            var lines=current.Lines;
            if (current.Say==Say.Silent && next<lines.Count-1)
            {
                // A witness saying "they're gone" doesn't name the missing unit.
                // Have Command name it and report the loss in a single turn.
                lines.RemoveRange(next,lines.Count-next-1);
                lines[next].NamedUnit=current.Unit;
                lines[next].Urgency=1;
                lines[next].Before=.18f;
            }
            var line=lines[next];
            line.Brief=true;
            if (line.Parts.Count>1 && line.Parts[^1].Line=="NeedHelp") line.Parts.RemoveAt(line.Parts.Count-1);
        }

        Exchange RefreshContact(Exchange x,bool started)
        {
            var call=x.Call.AtPlayback(game.OwnDesk);
            if (call?.ContactKey==x.Call.ContactKey) return x;
            // Never restart speech. An answer to a withdrawn call must not follow it.
            if (!started && call.HasValue)
            {
                var replacement=Build(call.Value,game.OwnGroups[x.Unit],x.Recent,x.Priority);
                if (replacement!=null)
                {
                    replacement.Expires=x.Expires;
                    return replacement;
                }
            }
            ++Dropped;
            return null;
        }

        static bool Answer(Say say) => say is Say.Ack or Say.Unable or Say.Paused;

        bool WithdrawOrder(int unit,Say say)
        {
            if (say is not (Say.Order or Say.Unable)) return false;
            // A late refusal replaces the earlier answer, but keeps its order.
            bool Obsolete(Exchange x) => x.Unit==unit && (say==Say.Order && x.Say==Say.Order ||
                Answer(x.Say) || x.Say==Say.InPosition);
            bool replacing = false;
            // The first line left the queue at Play. Its caption or Command's
            // follow-up can still be on the channel, even during a shared pause.
            if (next>0 && Obsolete(current) && (Caption!=null || next<current.Lines.Count))
            {
                replacing = current.Say==Say.Order;
                if (next<current.Lines.Count) ++Dropped;
                StopExchange();
            }
            for (int i=queue.Count-1;i>=0;i--)
            {
                var other = queue[i];
                if (!Obsolete(other)) continue;
                replacing |= other.Say==Say.Order;
                queue.RemoveAt(i);
                ++Dropped;
            }
            return replacing;
        }

        void Take(in RadioCall call,float now)
        {
            if (call.Unit < 0 || call.Unit >= game.OwnDesk.Units.Count) return;
            if (Lost(call)) { ++Dropped; return; }
            if (call.Say is Say.Quiet or Say.Home or Say.Back) conversations.Remove(call.Unit);
            conversations.TryGetValue(call.Unit,out var recent);
            // Report the first casualty and the escalation to multiple wounded.
            // Avoid repeating the same exchange while that conversation is fresh.
            if ((call.Say is Say.ManDown or Say.Wounded) && recent!=null && now-recent.InjuryAt < ConversationSeconds
                && (recent.Injury==Say.Wounded || call.Say==Say.ManDown))
            {
                ++Dropped;
                return;
            }
            int priority = Priority(call.Say);
            // Even a batch order held by Reduced replaces the old replies.
            bool replacingOrder = WithdrawOrder(call.Unit,call.Say);
            bool reserved = false;
            foreach (var other in queue)
                if (discipline.Reserved(call,other.Call)) { reserved=true; break; }
            if (!discipline.Admit(call.Say,call.Unit,call.At,priority,now,reserved,replacingOrder)) return;
            if (recent==null) conversations.Add(call.Unit,recent=new Conversation());
            var g = game.OwnDesk.Units[call.Unit];
            var x = Build(call,g,recent,priority);
            if (x == null) return;
            // One order per unit waits; the newer order replaces it. One
            // situation per unit waits; the worse of the two stays.
            for (int i=queue.Count-1;i>=0;i--)
            {
                var other = queue[i];
                if (other.Unit != x.Unit) continue;
                bool sameAck = Answer(other.Say) && Answer(x.Say);
                if (x.Say==Say.Silent || sameAck || other.Say==x.Say ||
                    (other.Priority >= 3 && x.Priority >= 3))
                {
                    if (other.Priority > x.Priority || other.Say==Say.Wounded && x.Say==Say.ManDown)
                    { ++Dropped; return; }
                    queue.RemoveAt(i);
                    ++Dropped;
                }
            }
            x.Expires = now + (x.Priority >= 4 ? 12 : x.Priority >= 2 ? 9 : 6);
            queue.Add(x);
        }

        Exchange Peek()
        {
            Exchange best = null;
            foreach (var x in queue)
                if (best == null || x.Priority > best.Priority) best = x;
            return best;
        }

        internal static int Priority(Say say) => say switch
        {
            Say.Swarmed or Say.Surrounded or Say.Losses or Say.Silent => 5,
            Say.Pinned or Say.Flanked or Say.ManDown or Say.Wounded or Say.Incoming or Say.Burning or Say.FallBack => 4,
            Say.Contact or Say.TakingFire or Say.Killed or Say.Hit or Say.AmmoOut => 3,
            // Equal priority keeps a pending instruction before its own answer.
            Say.Order or Say.Ack or Say.Unable or Say.Back => 2,
            _ => 1
        };

        Exchange Build(RadioCall call,Group g,Conversation recent,int priority)
        {
            var x = new Exchange { Recent = recent, Call = call, Priority = priority };
            bool fight = g.UnderFire || g.PinnedDown || call.Say is Say.Swarmed or Say.Surrounded or Say.Flanked or Say.Pinned;
            Line Unit(byte urgency,bool shouted = false)
            {
                var line = New(call.Unit,urgency,fight && call.Say != Say.Quiet);
                if (shouted) line.NamedUnit = -1;
                x.Lines.Add(line);
                return line;
            }
            void Command(string say,float before = .35f,byte urgency = 0,bool address = false)
            {
                var line = New(-1,urgency,false);
                line.Before = before;
                if (address) line.NamedUnit = call.Unit;
                Word(line,say);
                x.Lines.Add(line);
            }
            bool full=discipline.Mode==Chatter.Full;
            switch (call.Say)
            {
                case Say.Order when (int)call.Task<TaskKeys.Length:
                    Command(TaskKeys[(int)call.Task].order,address:true);
                    break;
                case Say.Ack when (int)call.Task<TaskKeys.Length:
                    Word(Unit(0),TaskKeys[(int)call.Task].ack);
                    break;
                case Say.Unable:
                    Word(Unit(0),"Unable");
                    if (full) Command("Copy");
                    break;
                case Say.InPosition:
                    Word(Unit(0),"InPosition");
                    break;
                case Say.Paused:
                    Word(Unit(0),"Paused");
                    break;
                case Say.Home:
                    Word(Unit(0),"Home");
                    break;
                case Say.Back:
                    Word(Unit(0),"Back");
                    Command("Copy");
                    break;
                case Say.Contact:
                {
                    var line = Unit(1);
                    Word(line,call.Armour ? "ContactArmour" : "ContactMen");
                    Where(line,call);
                    if (discipline.Extras(clock)) Neighbour(x,call,g,true);
                    break;
                }
                case Say.TakingFire:
                {
                    var line = Unit(1);
                    Word(line,"TakingFire");
                    if (call.Range > 0) Where(line,call,recent);
                    break;
                }
                case Say.Pinned:
                case Say.Flanked:
                case Say.Surrounded:
                case Say.Swarmed:
                case Say.Losses:
                {
                    var line = Unit(2);
                    Word(line,Phrases[(int)call.Say]);
                    if (call.Say == Say.Flanked && call.Range > 0) Word(line,Bearing(call.Toward));
                    // Give one person the reply. On escalation Command takes
                    // over and the caller can skip the repeated plea.
                    bool followUp = clock-recent.DistressAt < ConversationSeconds;
                    if (!followUp && (call.Say != Say.Pinned || g.Wounded > 0)) Word(line,"NeedHelp");
                    if (followUp || !Neighbour(x,call,g,false)) Command("CopyUrgent",.18f,1);
                    break;
                }
                case Say.Incoming:
                    Word(Unit(2,shouted:true),"Incoming");
                    if (full) Command("CopyIncoming",.3f,1);
                    break;
                case Say.ManDown:
                case Say.Wounded:
                {
                    Word(Unit(call.Urgency),Phrases[(int)call.Say]);
                    int medic = Nearest(g,call.Unit,Role.Medic);
                    if (medic >= 0 && !game.OwnGroups[medic].PinnedDown)
                    {
                        var answer = New(medic,1,false);
                        answer.Before = .16f;
                        Word(answer,"MedicHere");
                        x.Lines.Add(answer);
                    }
                    else if (full) Command("CopyWounded",.35f);
                    break;
                }
                case Say.Killed:
                    Word(Unit(1),"Killed");
                    break;
                case Say.Hit:
                    Word(Unit(1),"Hit");
                    break;
                case Say.Burning:
                    Word(Unit(2),"Burning");
                    if (full) Command("CopyUrgent",.25f,1);
                    break;
                case Say.AmmoLow:
                case Say.AmmoOut:
                case Say.Spent:
                    Word(Unit(call.Urgency),Phrases[(int)call.Say]);
                    break;
                case Say.FallBack:
                    Word(Unit(2),"FallBack");
                    break;
                case Say.Quiet:
                    Word(Unit(0),"Quiet");
                    if (full) Command("WellDone",.45f);
                    break;
                case Say.Silent:
                {
                    // Command names the missing unit even if the witness goes silent.
                    int witness = Nearest(g,call.Unit,null,160);
                    if (witness >= 0)
                    {
                        var seenIt = New(witness,2,true);
                        Word(seenIt,"Gone");
                        x.Lines.Add(seenIt);
                    }
                    Command("Check",.8f,address:true);
                    if (full) Command("Check",2.2f,address:true);
                    Command("Lost",full ? 2.4f : .85f);
                    break;
                }
            }
            return x.Lines.Count > 0 && x.Lines[0].Parts.Count > 0 ? x : null;
        }

        static Line New(int unit,byte urgency,bool fight) => new() { Unit = unit, NamedUnit = unit, Urgency = urgency, Fight = fight };

        // Preview the seeded sequence. If a take is abandoned the next
        // handset starts at draw zero, including any unused background draws.
        double Draw()
        {
            if (prepared.Draws==draws.Count) draws.Add(dice.NextDouble());
            return draws[prepared.Draws++];
        }

        int Pick(int count) => (int)(Draw()*count);

        void Where(Line line,RadioCall call,Conversation previous=null)
        {
            if (call.Toward == Vector2.zero) return;
            string direction = Bearing(call.Toward);
            string range = call.Range < 25 ? "Close" : call.Range < 75 ? "Fifty" : call.Range < 150 ? "Hundred" : "Far";
            if (previous != null && clock-previous.LocationAt < ConversationSeconds &&
                previous.Direction==direction && previous.Range==range) return;
            line.Direction = direction;
            line.Range = range;
            Word(line,direction);
            Word(line,range);
        }

        // World +y is north on the map; bearings are told in eight points.
        static string Bearing(Vector2 toward)
        {
            float angle = Mathf.Atan2(toward.y,toward.x)*Mathf.Rad2Deg;
            int sector = Mathf.RoundToInt((angle+360)%360/45)%8;
            return Bearings[sector];
        }

        // Another squad answers with what it can tell from its own position.
        bool Neighbour(Exchange x,RadioCall call,Group caller,bool contactOnly)
        {
            int friend = Nearest(caller,call.Unit,null,contactOnly ? 160 : 1000);
            if (friend < 0) return false;
            var f = game.OwnDesk.Units[friend];
            float squared=(f.Position-caller.Position).sqrMagnitude;
            string say;
            if (f.UnderFire || f.PinnedDown) say = contactOnly ? null : "Engaged";
            else if (f.Contact && squared < 160*160 && SeesSameContact(caller,f,call.ContactKey)) say = "SeeThem";
            else say = !contactOnly && squared < 90*90 ? "Near" : null;
            if (say == null) return false;
            var line = New(friend,(byte)(say is "SeeThem" ? 0 : 1),f.UnderFire);
            line.Before = .18f;
            Word(line,say);
            x.Lines.Add(line);
            return true;
        }

        // Two squads may be reporting unrelated fights. An eyewitness
        // confirmation needs a recent sighting of the same person or vehicle.
        internal bool SeesSameContact(Group caller,Group other,int? key=null)
        {
            if (!caller.Ready || !other.Ready) return false;
            int now=game.Ticks;
            foreach (ref readonly var witness in other.Reports)
            {
                if (!witness.CanReport || witness.Direct is not Sighting seen || !game.OwnDesk.IsContact(seen,now)) continue;
                if (key.HasValue)
                {
                    if (seen.Key==key.Value) return true;
                    continue;
                }
                foreach (ref readonly var member in caller.Reports)
                {
                    if (!member.CanReport) continue;
                    if ((member.Direct?.Key==seen.Key && Sighting.Recent(member.SawAt,-1,now)) ||
                        (member.Shared?.Key==seen.Key && Sighting.Recent(-1,member.HeardAt,now))) return true;
                }
            }
            return false;
        }

        int Nearest(Group from,int self,Role? role,float within = 1000)
        {
            int best = -1;
            float closest = within*within;
            var units = game.OwnDesk.Units;
            for (int i=0;i<units.Count;i++)
            {
                var u = units[i];
                if (i == self || !u.Ready || !u.HasReports || u.Party >= 0 || u.Role == Role.Drone) continue;
                if (role != null && u.Role != role) continue;
                float d = (u.Position-from.Position).sqrMagnitude;
                if (d < closest) { closest = d; best = i; }
            }
            return best;
        }

        void Word(Line line,string key)
        {
            if (catalog.Captions.ContainsKey(key)) line.Parts.Add(new Part { Line = key });
        }

        // Longer serials keep the connected first take and its speaker:
        // "Squad Two" + "Zero", never "Squad" + "Two" + "Zero".
        (string key,int slot,string text) Sign(string name,out string digits)
        {
            digits = "";
            if (name == null) return default;
            if (catalog.Signs.TryGetValue(name,out var sign)) return sign;
            if (extendedSigns.TryGetValue(name,out var cached))
            {
                digits=cached.digits;
                return cached.sign;
            }
            int space = name.LastIndexOf(' ');
            if (space <= 0 || !int.TryParse(System.MemoryExtensions.AsSpan(name,space+1),out int serial) || serial <= 0) return default;
            string role = name.Substring(0,space);
            if (!catalog.Signs.TryGetValue($"{role} {serial:00}",out sign))
            {
                string number = serial.ToString();
                if (!catalog.Signs.TryGetValue($"{role} 0{number[0]}",out sign)) return default;
                digits = number.Substring(1);
            }
            extendedSigns.Add(name,(sign,digits));
            return sign;
        }

        // Decide at playback, since another speaker can cut in or an order
        // can expire. A direct answer needn't repeat the name just heard.
        int Introduce(Line line,string recipient)
        {
            var sign = Sign(line.Unit < 0 ? recipient : line.Speaker,out string digits);
            bool reply = line.Unit >= 0 && lastUnit == line.Unit && clock-lineEnd < 6;
            words.Clear();
            bool named = line.NamedUnit >= 0 && !reply && sign.key != null;
            if (named)
            {
                int variant = line.Unit >= 0 && line.Urgency > 0 ? 1 : 0;
                sequence.Add(new Part { Line = sign.key, Variant = variant });
                words.Append(sign.text);
                foreach (char digit in digits)
                {
                    string key = DigitKeys[digit-'0'];
                    sequence.Add(new Part { Line = key });
                    words.Append(' ').Append(catalog.Captions.TryGetValue(key,out var number) ? number[0] : digit.ToString());
                }
            }
            for (int i=0;i<line.Parts.Count;i++)
            {
                var part = line.Parts[i];
                // Only a phrase that actually went on air counts as a repeat.
                var variants = catalog.Captions[part.Line];
                if (variants.Count>1)
                {
                    int last = lastVariant.TryGetValue(part.Line,out int was) ? was : -1;
                    part.Variant = Pick(last<0 ? variants.Count : variants.Count-1);
                    if (last>=0 && part.Variant>=last) ++part.Variant;
                    // Prefer a concise complete take, without reusing the last one.
                    if (line.Brief)
                        for (int v=0;v<variants.Count;v++)
                            if (v!=last && variants[v].Length<variants[part.Variant].Length) part.Variant=v;
                    line.Parts[i] = part;
                }
                sequence.Add(part);
                string text = variants[part.Variant];
                if (i > 0) words.Append(' ');
                else if (named) words.Append(char.IsLower(text[0]) ? ", " : ". ");
                words.Append(text);
            }
            line.SetCaption(words,named ? null : recipient);
            if (line.Unit < 0) return -1;
            // A recorded name fixes its speaker. Otherwise spread the
            // roster across the available voices, independent of spelling.
            return sign.key == null && catalog.Slots.Count > 0 ? catalog.Slots[line.Unit % catalog.Slots.Count] : sign.slot;
        }

        // Optional personal recordings stay outside the player and Resources.
        // Index the pack once. No file access or decoding on the audio thread.
        readonly Performances performances;
        sealed class Performances
        {
            readonly Dictionary<(string,string),Queue<(string text,int offset,int samples)>> takes = new();
            readonly byte[] pcm;

            Performances(byte[] data)
            {
                pcm = data;
                using var file = new MemoryStream(data);
                using var reader = new BinaryReader(file);
                if (reader.ReadUInt32()!=0x31524c53) throw new InvalidDataException(); // SLR1
                while (file.Position<file.Length)
                {
                    int length = reader.ReadUInt16(), samples = reader.ReadInt32();
                    if (length>512 || samples<Rate/10 || samples>Rate*6 ||
                        file.Length-file.Position<length+samples*2) throw new InvalidDataException();
                    var row = Encoding.ASCII.GetString(reader.ReadBytes(length)).Split('\t');
                    if (row.Length!=3 || row[2].Length==0) throw new InvalidDataException();
                    var key = (row[0],row[1]);
                    if (!takes.TryGetValue(key,out var choices)) takes.Add(key,choices=new());
                    choices.Enqueue((row[2],(int)file.Position,samples));
                    file.Position += samples*2;
                }
            }

            public static Performances Load()
            {
                if (Application.platform==RuntimePlatform.WebGLPlayer) return null;
                var path = System.Environment.GetEnvironmentVariable("SILTLINE_RADIO_PACK");
                if (string.IsNullOrEmpty(path))
                {
                    if (Application.isBatchMode) return null;
                    path = Path.Combine(Application.persistentDataPath,"LocalRadio.silt");
                }
                if (!File.Exists(path)) return null;
                try { return new Performances(File.ReadAllBytes(path)); }
                catch (System.Exception e) when (e is IOException or InvalidDataException or System.UnauthorizedAccessException)
                {
                    Debug.LogWarning("Unreadable local radio recordings. Using built-in voices.");
                    return null;
                }
            }

            // All or nothing per transmission, including any direction and range.
            // A missing take must never change the speaker halfway through.
            public int Mix(string speaker,Line line,float[] mix,int at,StringBuilder words,string recipient = null)
            {
                int end = at;
                foreach (var part in line.Parts)
                {
                    if (!takes.TryGetValue((speaker,part.Line),out var choices)) return 0;
                    end += choices.Peek().samples + Rate/14;
                    if (end>=mix.Length-Rate) return 0;
                }
                words.Clear();
                foreach (var part in line.Parts)
                {
                    var take = takes[(speaker,part.Line)].Peek();
                    if (words.Length>0) words.Append(' ');
                    words.Append(take.text);
                    for (int i=0,p=take.offset;i<take.samples;i++,p+=2)
                        mix[at++] = (short)(pcm[p] | pcm[p+1]<<8)/32768f;
                    at += Rate/14;
                }
                line.Recording = speaker;
                line.SetCaption(words,recipient);
                return end;
            }

            public void Aired(string speaker,string key)
            {
                var choices = takes[(speaker,key)];
                choices.Enqueue(choices.Dequeue());
            }
        }

        // ---- the handset ----

        void Prepare(Line line)
        {
            prepared = new Handset { Line = line };
            // A cut-in can change the name on retry. Keep it off the queued line.
            sequence.Clear();
            if (current.Say==Say.FallBack) line.NamedUnit = Draw()<.5 ? -1 : line.Unit;
            if (current.Say==Say.Incoming && next==0 && current.Lines.Count>1)
                prepared.SkipReply = Draw()>=.35f;
            line.Speaker = line.Unit < 0 ? "Command" : game.OwnDesk.Units[line.Unit].Call;
            // Each slot tracks what it wrote, even if another speaker interrupted the take.
            buffer.Fight.Clear();
            int start = (int)(Rate*(line.Unit < 0 ? .04f : .09f));
            string recipient = line.Unit < 0 && line.NamedUnit >= 0 ? game.OwnDesk.Units[line.NamedUnit].Call : null;
            int end = 0;
            if (performances != null)
            {
                System.Array.Clear(mix,0,buffer.Used);
                if (recipient != null) end = performances.Mix("Command@"+recipient,line,mix,start,words);
                if (end == 0) end = performances.Mix(line.Speaker,line,mix,start,words,recipient);
                buffer.Used = end;
            }
            if (end == 0)
            {
                line.Recording = null;
                prepared.Slot = Introduce(line,recipient);
                end = start;
            }
            prepared.Start = start;
            prepared.End = end;
        }

        void Play()
        {
            var line = prepared.Line;
            int length = prepared.Length;
            bool recorded = PreparingRecording;
            if (prepared.SkipReply) current.Lines.RemoveAt(1);
            float gap = (float)Draw()*.11f;
            draws.RemoveRange(0,prepared.Draws);
            prepared = default;
            foreach (var part in line.Parts)
                if (recorded) performances.Aired(line.Recording,part.Line);
                else lastVariant[part.Line] = part.Variant;
            Speaker = line.Speaker;
            Caption = line.Caption;
            Urgent = line.Urgency > 0;
            lastUnit = line.NamedUnit;
            if (next==1)
            {
                discipline.Aired(current.Say,current.Unit,clock);
                var recent = current.Recent;
                if (line.Direction!=null)
                {
                    recent.Direction = line.Direction;
                    recent.Range = line.Range;
                    recent.LocationAt = clock;
                }
                if (current.Say is Say.ManDown or Say.Wounded)
                {
                    recent.Injury = current.Say;
                    recent.InjuryAt = clock;
                }
                if (current.Say is Say.Pinned or Say.Flanked or Say.Surrounded or Say.Swarmed or Say.Losses)
                    recent.DistressAt = clock;
            }
            long started = Timings.Now;
            if (length > 0)
            {
                // Overwrite the previous tail with silence. An uninitialized or failed clip needs a full write.
                int count=uploadedLength==0 ? mix.Length : Mathf.Max(length,uploadedLength);
                uploadedLength=0;
                if (output.SetData(new System.ReadOnlySpan<float>(mix,0,count),0) ||
                    count<mix.Length && output.SetData(mix,0)) uploadedLength=length;
                // Urgent takes already have a faster performance. Keep their natural pitch.
                source.pitch = 1;
                if (uploadedLength>0) source.Play();
                Timings.Lap(Timings.Part.VoiceUpload,started);
                // Its own clock ends a line, so a missing audio device never stalls the net.
                playingLength = uploadedLength;
                UpdateSpeech();
                lineEnd = clock + length/(float)Rate/source.pitch;
                if (recorded) ++Recorded;
                ++Spoken;
                Heard?.Invoke(Speaker,Caption,mix,length);
            }
            else
            {
                Debug.LogWarning("Radio missing: "+Caption);
                playingLength = 0;
                // The bank averages 16 characters/s. Give short calls two seconds.
                lineEnd = clock + System.Math.Max(2,Caption.Length/16f);
            }
            resumeAt = lineEnd + (Urgent ? .055f : .12f) + gap;
        }

        int Stitch()
        {
            int slot = prepared.Slot, at = prepared.End;
            bool loaded = false;
            for (int i=prepared.NextPart;i<sequence.Count;i++)
            {
                var part = sequence[i];
                var key = (slot,part.Line,part.Variant);
                bool ahead = i!=prepared.NextPart;
                if (!clips.TryGetValue(key,out var take) || take.clip == null)
                {
                    AudioClip clip;
                    if (take.request!=null)
                    {
                        // Keep issuing one cold request per frame even on slow storage.
                        // Never copy a later word before the preceding one has arrived.
                        if (ahead || !take.request.isDone) continue;
                        clip = take.request.asset as AudioClip;
                        if (clip!=null && clip.loadState==AudioDataLoadState.Loading) continue;
                    }
                    else
                    {
                        if (loaded) return at;
                        words.Clear().Append("Field/Voices/");
                        if (slot<0) words.Append("Command");
                        else words.Append("Field").Append(slot);
                        string path = words.Append('/').Append(part.Line).Append(part.Variant).ToString();
                        // Key the request by take, not transmission. A cut-in can reuse
                        // the name without ever writing into the interrupted PCM buffer.
                        if (asyncClips)
                        {
                            clips[key] = (null,0,Resources.LoadAsync<AudioClip>(path));
                            return at;
                        }
                        clip = Resources.Load<AudioClip>(path);
                        loaded = true;
                    }
                    int samples = clip!=null && clip.channels==1 ? clip.samples : 0;
                    if (samples<=0)
                    {
                        clips.Remove(key);
                        return 0;
                    }
                    clips[key] = take = (clip,samples,null);
                }
                if (ahead) continue;
                // The source takes already include a short fade at either
                // end. Don't put a phrase break inside a long serial number.
                bool digit = part.Line.StartsWith("Number",System.StringComparison.Ordinal);
                int silence=prepared.NextPart==0 ? 0 : at;
                if (!digit) at += prepared.Gap;
                int n = take.samples;
                if (n >= mix.Length-Rate-at) return 0;
                // GetData overwrites the speech. Clear only pauses and the old tail,
                // keeping the high water mark across failed reads and interruptions.
                if (at>silence) System.Array.Clear(mix,silence,at-silence);
                buffer.Used = Mathf.Max(buffer.Used,at+n);
                if (!take.clip.GetData(new System.Span<float>(mix,at,n),0)) return 0;
                at += n;
                bool call = digit || part.Line.StartsWith("Call",System.StringComparison.Ordinal);
                // Leave a beat after the address. Keep a bearing and its distance together.
                float pause=call ? (prepared.Line.Urgency>0 ? .075f : .12f) :
                    part.Line==prepared.Line.Direction ? .025f : .065f;
                prepared.Gap = (int)(Rate*pause);
                ++prepared.NextPart;
            }
            if (prepared.NextPart<sequence.Count) return at;
            Debug.Assert(at<=buffer.Used && buffer.Used<=mix.Length);
            if (buffer.Used>at) System.Array.Clear(mix,at,buffer.Used-at);
            buffer.Used=at;
            return at + prepared.Gap;
        }

        // Filter each field take once, before reducing the rate so the sharp
        // attack cannot fold back into speech. Gain still varies per play.
        internal static float[] RadioSamples(BattleBus.Sound sound)
        {
            if (sound.Samples==null) sound.Read(); // Web audio may still be loading.
            if (sound.Samples==null) return null;
            int frames = sound.Samples.Length/sound.Channels;
            var samples = new float[(int)((long)frames*Rate/sound.Rate)];
            var low = new Biquad(5200,sound.Rate,false);
            int at = 0, phase = 0;
            for (int i=0;i<sound.Samples.Length;)
            {
                float mono = 0;
                for (int c=0;c<sound.Channels;c++) mono += sound.Samples[i++];
                float sample = low.Run(mono/sound.Channels);
                phase += Rate;
                while (phase>=sound.Rate)
                {
                    samples[at++] = sample;
                    phase -= sound.Rate;
                }
            }
            return samples;
        }

        internal static void MixFight(System.ReadOnlySpan<float> samples,System.Span<float> line,float gain)
        {
            int n = Mathf.Min(samples.Length,line.Length);
            for (int i=0;i<n;i++) line[i] += samples[i]*gain;
        }

        // Both sources use the same radio, background sounds and peak control.
        bool FilterBlock()
        {
            long started = Timings.Now;
            if (prepared.Length == 0)
            {
                int end = prepared.End;
                bool audio = end > prepared.Start && output != null;
                if (audio && prepared.Line.Fight && fight.Length > 0)
                    for (float t = (float)Draw()*.4f; t*Rate < end; t += .25f+(float)Draw()*.7f)
                    {
                        ref var take = ref fight[Pick(fight.Length)];
                        take.samples ??= RadioSamples(take.sound);
                        float gain = .025f+(float)Draw()*.045f;
                        int offset = (int)(t*Rate);
                        buffer.Fight.Add((take.samples,offset,gain));
                    }
                if (!audio) return true;
                started = Timings.Lap(Timings.Part.VoiceEffects,started);
                prepared.Begin(game,mix.Length);
                Debug.Assert(buffer.Used<=prepared.End && prepared.End<=prepared.Length);
                buffer.Used=prepared.Length;
                buffer.Signal=prepared;
                buffer.Signal.Line=null;
                if (worker!=null)
                {
                    worker.Submit();
                    return false;
                }
            }
            if (worker!=null)
            {
                if (buffer.Busy) return false;
                if (buffer.Error!=null)
                {
                    Debug.LogException(buffer.Error);
                    prepared.Length=0; // Use the same caption-only playback as an unreadable take.
                }
                return true;
            }
            bool ready=buffer.Process();
            Timings.Lap(Timings.Part.VoiceFilter,started);
            return ready;
        }

        // The producer chooses every take and random draw. The consumer owns
        // only PCM and a copy of the filter state until it publishes completion.
        sealed class Buffer
        {
            public readonly float[] Samples=new float[(int)(Rate*Longest)];
            public readonly List<(float[] samples,int offset,float gain)> Fight=new();
            public Handset Signal;
            public int Used;
            public System.Exception Error;
            int busy;
            public bool Busy
            {
                get => Volatile.Read(ref busy)!=0;
                set => Volatile.Write(ref busy,value ? 1 : 0);
            }

            public bool Process()
            {
                if (Fight.Count>0)
                {
                    foreach (var (take,offset,gain) in Fight)
                        MixFight(take,new System.Span<float>(Samples,offset,Signal.End-offset),gain);
                    Fight.Clear();
                }
                return Signal.Filter(Samples);
            }
        }

        sealed class RadioWorker : System.IDisposable
        {
            readonly Buffer[] slots;
            readonly AutoResetEvent wake=new(false);
            readonly Thread thread;
            volatile bool stopping;
            int write;
            public Buffer Next => slots[write];

            public RadioWorker(Buffer first)
            {
                slots=new[]{ first,new Buffer() };
                thread=new Thread(Run) { IsBackground=true, Name="Holdfast radio" };
                thread.Start();
            }

            public void Submit()
            {
                Next.Error=null;
                Next.Busy=true;
                write^=1;
                wake.Set();
            }

            void Run()
            {
                int read=0;
                while (!stopping)
                {
                    wake.WaitOne();
                    while (!stopping && slots[read].Busy)
                    {
                        var job=slots[read];
                        try
                        {
                            while (!stopping && !job.Process()) { }
                        }
                        catch (System.Exception error) { job.Error=error; }
                        job.Busy=false;
                        read^=1;
                    }
                }
            }

            public void Dispose()
            {
                if (stopping) return;
                stopping=true;
                wake.Set();
                thread.Join();
                wake.Dispose();
            }
        }

        // One continuous signal across frames, including the noise sequence,
        // filter history and the peak used to set gain for the entire line.
        struct Handset
        {
            const int Block = 16384;
            public Line Line;
            public int Start, End, Length, Draws;
            public int Slot, NextPart, Gap;
            public bool SkipReply;
            int at, scaled, tail;
            float drive, norm, hiss, click, release, peak;
            uint noise;
            Biquad high, high2, low, low2;

            public void Begin(Skirmish game,int capacity)
            {
                bool command = Line.Unit < 0;
                var g = command ? null : game.OwnDesk.Units[Line.Unit];
                // Keep vowels and consonants on good links. Distance takes away clarity
                // progressively, without clipping a shout or burying a short acknowledgement.
                float weak=command ? 0 : Mathf.Clamp01((2-g.Radio)*.24f+g.LinkSeconds*.1f);
                drive = (command ? 1.22f : 1.45f)+.28f*weak;
                hiss = (command ? .0006f : .0012f)+.006f*weak;
                click = (command ? .018f : .033f)+.037f*weak;
                release = (command ? .009f : .02f)+.03f*weak;
                tail = (int)(Rate*(.021f+.016f*weak));
                Length = Mathf.Min(capacity,End+tail+(int)(Rate*.03f));
                high2 = high = new Biquad(command ? 145 : 170+115*weak,Rate,true);
                low2 = low = new Biquad(command ? 5100 : 4700-1280*weak,Rate,false);
                norm = Tanh(drive);
                noise = (uint)(Line.Caption.Length*2654435761u) | 1;
            }

            public bool Filter(float[] mix)
            {
                int stop = Mathf.Min(Length,at+Block);
                int releaseEnd = End+tail;
                for (int i=at;i<stop;i++)
                {
                    // After the release, only the filter history rings out.
                    float x = 0;
                    if (i < releaseEnd)
                    {
                        noise ^= noise<<13; noise ^= noise>>17; noise ^= noise<<5;
                        float white = (noise&0xffff)/32768f-1;
                        if (i < Start)
                        {
                            x = mix[i];
                            if (i < (int)(Rate*.012f)) x += white*click*(1-i/(Rate*.012f));
                            x += white*hiss*Mathf.Clamp01(i/(Rate*.015f));
                        }
                        else if (i < End) x = mix[i]+white*hiss;
                        else x = white*release*(1-(i-End)/(float)tail);
                        x = Tanh(x*drive)/norm;
                    }
                    x = low2.Run(low.Run(high2.Run(high.Run(x))));
                    mix[i] = x*.85f;
                    peak = Mathf.Max(peak,Mathf.Abs(mix[i]));
                }
                at = stop;
                if (at < Length) return false;
                if (peak <= .9f) return true;

                // The gain pass only multiplies, so it can cover a larger block.
                float gain = .9f/peak;
                stop = Mathf.Min(Length,scaled+4*Block);
                for (int i=scaled;i<stop;i++) mix[i] *= gain;
                scaled = stop;
                return scaled == Length;
            }
        }

        static float Tanh(float x)
        {
            if (x > 4) return 1;
            if (x < -4) return -1;
            float e = Mathf.Exp(2*x);
            return (e-1)/(e+1);
        }

        // A second-order Butterworth section.
        struct Biquad
        {
            readonly float b0,b1,b2,a1,a2;
            float x1,x2,y1,y2;

            public Biquad(float cutoff,float rate,bool high)
            {
                float w = 2*Mathf.PI*cutoff/rate, cos = Mathf.Cos(w), alpha = Mathf.Sin(w)/(2*.7071f);
                float a0 = 1+alpha;
                b1 = (high ? -(1+cos) : 1-cos)/a0;
                b0 = b2 = (high ? (1+cos)*.5f : (1-cos)*.5f)/a0;
                a1 = -2*cos/a0;
                a2 = (1-alpha)/a0;
                x1 = x2 = y1 = y2 = 0;
            }

            public float Run(float x)
            {
                float y = b0*x+b1*x1+b2*x2-a1*y1-a2*y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        public void Dispose()
        {
            game.OwnDesk.Net.Sent -= pending.Add;
            worker?.Dispose();
            clips.Clear();
            EndLine();
            if (!output) return;
            if (Application.isPlaying) Object.Destroy(output);
            else Object.DestroyImmediate(output);
        }
    }
}
