using System.Collections.Generic;
using System.Text;
using System.IO;
using UnityEngine;

namespace Siltline
{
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
        static readonly string[] Bearings = { "East","NorthEast","North","NorthWest","West","SouthWest","South","SouthEast" };

        readonly Skirmish game;
        readonly AudioSource source;
        readonly AudioClip output;
        readonly float[] mix = new float[(int)(Rate*Longest)];
        readonly Dictionary<string,List<string>> captions = new();
        readonly Dictionary<string,(string key,int slot,string text)> signs = new();
        readonly List<int> slots = new();
        readonly Dictionary<(int slot,string line,int variant),AudioClip> clips = new();
        readonly Dictionary<string,int> lastVariant = new();
        readonly List<Exchange> queue = new();
        readonly (BattleBus.Sound sound,float[] samples)[] fight;
        readonly StringBuilder words = new(160);
        int lastUnit = -1;
        readonly System.Random dice = new(7193);
        readonly List<RadioCall> pending = new();
        int playingLength;
        int mixUsed;
        float appliedVolume = -1;
        Exchange current;
        Handset prepared;
        int next;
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
            public string Caption, Speaker, Direction, Range;
            public byte Urgency;
            public bool Fight;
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
            public Conversation Recent;
            public float Expires;
        }

        // The company net and its captions can run without a playback device.
        internal SquadVoices(Skirmish game,string text)
        {
            this.game = game;
            game.OwnDesk.Net.Sent += pending.Add;
            if (text == null) return;
            foreach (var row in text.Split('\n'))
            {
                var cells = row.Split('|');
                if (cells.Length == 4 && int.TryParse(cells[1],out int slot))
                {
                    signs.Add(cells[3].Trim(),(cells[0],slot,cells[2]));
                    if (!slots.Contains(slot)) slots.Add(slot);
                }
                if (cells.Length != 3) continue;
                if (!captions.TryGetValue(cells[0],out var list)) captions.Add(cells[0],list = new());
                list.Add(cells[2].Trim());
            }
        }

        public SquadVoices(Skirmish game,Transform parent)
            : this(game,Resources.Load<TextAsset>("Field/Voices/Lines")?.text)
        {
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
        }

        internal bool Ready => signs.Count > 0 && captions.Count > 0;

        // Each rendered line as it goes out: speaker, caption, samples, length.
        internal System.Action<string,string,float[],int> Heard;
        internal (RadioCall call,bool first) Transmission => (current.Call,next==1);

        // Once a drawn frame: take new calls, then keep the net talking.
        public void Update(bool paused) => Update(paused,Time.deltaTime);

        internal void Update(bool paused,float elapsed)
        {
            // A paused game holds current speech and the expiry of queued replies.
            // Match speed scales simulation ticks separately. Frame time also
            // follows the mixer when rendering a recording faster than real time.
            if (!paused) clock += elapsed;
            float now = clock;
            if (Volume!=appliedVolume && source != null)
            {
                source.volume = .8f*Volume;
                appliedVolume = Volume;
            }
            discipline.Mode = Chatter;
            // Release withdrawn calls before the next admission, including
            // during a pause and between Prepare and Play.
            if (current!=null && next<current.Lines.Count && current.Call.ContactKey.HasValue)
            {
                var updated=RefreshContact(current,next>0);
                if (updated!=current) prepared=default;
                if (next==0) current=updated;
                else if (updated==null) next=current.Lines.Count;
            }
            for (int i=queue.Count-1;i>=0;i--)
            {
                if (!queue[i].Call.ContactKey.HasValue) continue;
                var updated=RefreshContact(queue[i],false);
                if (updated==null) queue.RemoveAt(i);
                else queue[i]=updated;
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
                if (playingLength > 0) source.Stop();
                Speaker = Caption = null;
            }
            if (now < resumeAt) return;
            if (current == null || next >= current.Lines.Count)
            {
                current = Pick(now);
                next = 0;
                if (current == null) return;
            }
            else if (queue.Count > 0)
            {
                // Worse news cuts in between the lines of a lesser exchange.
                var urgent = Peek(now);
                if (urgent != null && discipline.CutsIn(urgent.Priority,current.Priority))
                {
                    current = Pick(now);
                    next = 0;
                }
            }
            var line = current.Lines[next];
            // A queued caller or responder can have gone off the net while
            // the previous voice was talking. Only use reported losses.
            if (line.Unit>=0 && game.OwnGroups[line.Unit].LostAt>=0)
            {
                if (next==0 && current.Say!=Say.Silent) current=null;
                else ++next;
                return;
            }
            // The answer's pause replaces the channel gap. Recheck priority
            // every frame, including during a long wait for a missing unit.
            if (next > 0 && now < lineEnd + line.Before) return;
            // Only this line owns mix. Recheck pause, priority and losses
            // before each block and keep the caption off air until playback.
            if (line.Parts.Count == 0) { ++next; return; }
            if (prepared.Line != line)
            {
                Prepare(line);
                return;
            }
            if (!FilterBlock()) return;
            ++next;
            Play();
        }

        // ---- choosing what to say ----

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

        bool OtherContactWaiting(int unit,float now)
        {
            if (next==0 && current?.Say==Say.Contact && current.Unit!=unit) return true;
            foreach (var x in queue)
                if (x.Say==Say.Contact && x.Unit!=unit && x.Expires>=now) return true;
            return false;
        }

        bool WithdrawOrder(int unit)
        {
            // Pick removes the order from the queue before filtering begins.
            if (next==0 && current?.Say==Say.Order && current.Unit==unit)
            {
                current=null;
                prepared=default;
                ++Dropped;
                return true;
            }
            for (int i=queue.Count-1;i>=0;i--)
            {
                if (queue[i].Say!=Say.Order || queue[i].Unit!=unit) continue;
                queue.RemoveAt(i);
                ++Dropped;
                return true;
            }
            return false;
        }

        void Take(in RadioCall call,float now)
        {
            if (call.Unit < 0 || call.Unit >= game.OwnDesk.Units.Count) return;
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
            bool replacingOrder = call.Say==Say.Order && WithdrawOrder(call.Unit);
            if (!discipline.Admit(call.Say,call.Unit,call.At,priority,now,
                call.Say==Say.Contact && OtherContactWaiting(call.Unit,now),replacingOrder)) return;
            if (recent==null) conversations.Add(call.Unit,recent=new Conversation());
            var g = game.OwnDesk.Units[call.Unit];
            var x = Build(call,g,recent,priority);
            if (x == null) return;
            // One order per unit waits; the newer order replaces it. One
            // situation per unit waits; the worse of the two stays.
            for (int i=queue.Count-1;i>=0;i--)
            {
                var other = queue[i];
                if (other.Expires < now) { queue.RemoveAt(i); ++Dropped; continue; }
                if (other.Unit != x.Unit) continue;
                bool sameOrder = x.Say == Say.Order && other.Say is Say.Ack or Say.Unable or Say.InPosition;
                bool sameAck = other.Say is Say.Ack or Say.Unable && x.Say is Say.Ack or Say.Unable;
                if (x.Say==Say.Silent || sameOrder || sameAck || other.Say==x.Say ||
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

        Exchange Peek(float now)
        {
            Exchange best = null;
            foreach (var x in queue)
                if (x.Expires >= now && (best == null || x.Priority > best.Priority)) best = x;
            return best;
        }

        Exchange Pick(float now)
        {
            for (int i=queue.Count-1;i>=0;i--)
                if (queue[i].Expires < now) { queue.RemoveAt(i); ++Dropped; }
            var best = Peek(now);
            if (best != null) queue.Remove(best);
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
            switch (call.Say)
            {
                case Say.Order:
                    Command("Order"+call.Task,address:true);
                    break;
                case Say.Ack:
                    Word(Unit(0),"Ack"+call.Task);
                    break;
                case Say.Unable:
                    Word(Unit(0),"Unable");
                    Command("Copy");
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
                    Word(line,call.Say.ToString());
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
                    if (discipline.Extras(clock) && Chance(.35f)) Command("CopyIncoming",.3f,1);
                    break;
                case Say.ManDown:
                case Say.Wounded:
                {
                    Word(Unit(call.Urgency),call.Say.ToString());
                    int medic = Nearest(g,call.Unit,Role.Medic);
                    if (medic >= 0 && !game.OwnGroups[medic].PinnedDown)
                    {
                        var answer = New(medic,1,false);
                        answer.Before = .16f;
                        Word(answer,"MedicHere");
                        x.Lines.Add(answer);
                    }
                    else Command("CopyWounded",.35f);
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
                    Command("CopyUrgent",.25f,1);
                    break;
                case Say.AmmoLow:
                case Say.AmmoOut:
                case Say.Spent:
                    Word(Unit(call.Urgency),call.Say.ToString());
                    break;
                case Say.FallBack:
                    Word(Unit(2,shouted:Chance(.5f)),"FallBack");
                    break;
                case Say.Quiet:
                    Word(Unit(0),"Quiet");
                    if (discipline.Extras(clock)) Command("WellDone",.45f);
                    break;
                case Say.Silent:
                {
                    // Someone who saw it says so; then the command post calls
                    // twice into silence before it accepts the unit is gone.
                    int witness = Nearest(g,call.Unit,null,160);
                    if (witness >= 0)
                    {
                        var seenIt = New(witness,2,true);
                        Word(seenIt,"Gone");
                        x.Lines.Add(seenIt);
                    }
                    Command("Check",.8f,address:true);
                    Command("Check",2.2f,address:true);
                    Command("Lost",2.4f);
                    break;
                }
            }
            return x.Lines.Count > 0 && x.Lines[0].Parts.Count > 0 ? x : null;
        }

        static Line New(int unit,byte urgency,bool fight) => new() { Unit = unit, NamedUnit = unit, Urgency = urgency, Fight = fight };

        bool Chance(float p) => dice.NextDouble() < p;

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
            float distance = Vector2.Distance(f.Position,caller.Position);
            string say;
            if (f.UnderFire || f.PinnedDown) say = contactOnly ? null : "Engaged";
            else if (f.Contact && distance < 160 && SeesSameContact(caller,f,call.ContactKey)) say = "SeeThem";
            else say = !contactOnly && distance < 90 ? "Near" : null;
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
            int now=game.Ticks;
            foreach (ref readonly var witness in other.Reports)
            {
                if (witness.Direct is not Sighting seen || !game.OwnDesk.IsContact(seen,now)) continue;
                if (key.HasValue)
                {
                    if (seen.Key==key.Value) return true;
                    continue;
                }
                foreach (ref readonly var member in caller.Reports)
                    if ((member.Direct?.Key==seen.Key && Sighting.Recent(member.SawAt,-1,now)) ||
                        (member.Shared?.Key==seen.Key && Sighting.Recent(-1,member.HeardAt,now))) return true;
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

        // A variant of the line, never the one this net used last for it.
        void Word(Line line,string key)
        {
            if (!captions.TryGetValue(key,out var variants)) return;
            int n = variants.Count;
            int last = lastVariant.TryGetValue(key,out int was) ? was : -1;
            int pick = n == 1 ? 0 : dice.Next(last < 0 ? n : n-1);
            if (n > 1 && last >= 0 && pick >= last) ++pick;
            lastVariant[key] = pick;
            line.Parts.Add(new Part { Line = key, Variant = pick });
        }

        // Longer serials keep the connected first take and its speaker:
        // "Squad Two" + "Zero", never "Squad" + "Two" + "Zero".
        (string key,int slot,string text) Sign(string name,out string digits)
        {
            digits = "";
            if (name == null) return default;
            if (signs.TryGetValue(name,out var sign)) return sign;
            int space = name.LastIndexOf(' ');
            if (space <= 0 || !int.TryParse(name.Substring(space+1),out int serial) || serial <= 0) return default;
            string role = name.Substring(0,space);
            if (signs.TryGetValue($"{role} {serial:00}",out sign)) return sign;
            string number = serial.ToString();
            if (!signs.TryGetValue($"{role} 0{number[0]}",out sign)) return default;
            digits = number.Substring(1);
            return sign;
        }

        // Decide at playback, since another speaker can cut in or an order
        // can expire. A direct answer needn't repeat the name just heard.
        int Introduce(Line line,string recipient)
        {
            var sign = Sign(line.Unit < 0 ? recipient : line.Speaker,out string digits);
            bool reply = line.Unit >= 0 && lastUnit == line.Unit && clock-lineEnd < 6;
            words.Clear();
            int prefix = 0;
            if (line.NamedUnit >= 0 && !reply && sign.key != null)
            {
                int variant = line.Unit >= 0 && line.Urgency > 0 ? 1 : 0;
                line.Parts.Insert(prefix++,new Part { Line = sign.key, Variant = variant });
                words.Append(sign.text);
                foreach (char digit in digits)
                {
                    string key = "Number"+digit;
                    line.Parts.Insert(prefix++,new Part { Line = key });
                    words.Append(' ').Append(captions.TryGetValue(key,out var number) ? number[0] : digit.ToString());
                }
            }
            for (int i=prefix;i<line.Parts.Count;i++)
            {
                var part = line.Parts[i];
                string text = captions[part.Line][part.Variant];
                if (i > prefix) words.Append(' ');
                else if (prefix > 0) words.Append(char.IsLower(text[0]) ? ", " : ". ");
                words.Append(text);
            }
            line.SetCaption(words,prefix == 0 ? recipient : null);
            if (line.Unit < 0) return -1;
            // A recorded name fixes its speaker. Otherwise spread the
            // roster across the available voices, independent of spelling.
            return sign.key == null && slots.Count > 0 ? slots[line.Unit % slots.Count] : sign.slot;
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
                    var choices = takes[(speaker,part.Line)];
                    var take = choices.Dequeue();
                    choices.Enqueue(take);
                    if (words.Length>0) words.Append(' ');
                    words.Append(take.text);
                    for (int i=0,p=take.offset;i<take.samples;i++,p+=2)
                        mix[at++] = (short)(pcm[p] | pcm[p+1]<<8)/32768f;
                    at += Rate/14;
                }
                line.SetCaption(words,recipient);
                return end;
            }
        }

        // ---- the handset ----

        AudioClip Clip(int slot,in Part part)
        {
            var key = (slot,part.Line,part.Variant);
            if (clips.TryGetValue(key,out var clip) && clip != null) return clip;
            string folder = slot < 0 ? "Command" : "Field"+slot;
            string path = $"Field/Voices/{folder}/{part.Line}{part.Variant}";
            clip = Resources.Load<AudioClip>(path);
            if (clip != null) clips[key] = clip;
            return clip;
        }

        void Prepare(Line line)
        {
            long started = Timings.Now;
            line.Speaker = line.Unit < 0 ? "Command" : game.OwnDesk.Units[line.Unit].Call;
            // A finished line leaves silence beyond its filtered tail. Keep
            // the full clear for interrupted reads and optional recordings.
            System.Array.Clear(mix,0,mixUsed);
            mixUsed = mix.Length;
            int start = (int)(Rate*(line.Unit < 0 ? .04f : .09f));
            string recipient = line.Unit < 0 && line.NamedUnit >= 0 ? game.OwnDesk.Units[line.NamedUnit].Call : null;
            int end = 0;
            if (performances != null)
            {
                if (recipient != null) end = performances.Mix("Command@"+recipient,line,mix,start,words);
                if (end == 0) end = performances.Mix(line.Speaker,line,mix,start,words,recipient);
            }
            bool recorded = end > 0;
            if (!recorded) end = Stitch(line,Introduce(line,recipient),start);
            prepared = new Handset { Line = line, Start = start, End = end, Recorded = recorded };
            Timings.Lap(Timings.Part.VoiceClips,started);
        }

        void Play()
        {
            var line = prepared.Line;
            int length = prepared.Length;
            bool recorded = prepared.Recorded;
            float jitter = prepared.Jitter;
            prepared = default;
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
                // Its own clock ends a line, so a missing audio device never stalls the net.
                output.SetData(mix,0);
                if (!recorded) mixUsed = length;
                // Keep repeated voices slightly apart, consistently for each unit.
                float pitch = line.Unit < 0 ? 1 : 1 + (line.Unit%3-1)*.035f;
                source.pitch = recorded ? 1 : line.Urgency >= 2 ? pitch*1.03f : pitch;
                source.Play();
                Timings.Lap(Timings.Part.VoiceUpload,started);
                playingLength = length;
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
            resumeAt = lineEnd + (Urgent ? .055f : .12f) + jitter;
        }

        int Stitch(Line line,int slot,int at)
        {
            int gap = 0;
            foreach (var part in line.Parts)
            {
                // The source takes already include a short fade at either
                // end. Don't put a phrase break inside a long serial number.
                bool digit = part.Line.StartsWith("Number");
                if (!digit) at += gap;
                var clip = Clip(slot,part);
                if (clip == null || clip.channels != 1) return 0;
                int n = clip.samples;
                if (n <= 0 || n >= mix.Length-Rate-at) return 0;
                // Parts never overlap. Read straight into the cleared line.
                if (!clip.GetData(new System.Span<float>(mix,at,n),0)) return 0;
                at += n;
                bool call = digit || part.Line.StartsWith("Call");
                gap = (int)(Rate*(call ? (line.Urgency > 0 ? .015f : .045f) : .065f));
            }
            return at + gap;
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
                    for (float t = (float)dice.NextDouble()*.4f; t*Rate < end; t += .25f+(float)dice.NextDouble()*.7f)
                    {
                        ref var take = ref fight[dice.Next(fight.Length)];
                        take.samples ??= RadioSamples(take.sound);
                        float gain = .06f+(float)dice.NextDouble()*.1f;
                        int offset = (int)(t*Rate);
                        MixFight(take.samples,new System.Span<float>(mix,offset,end-offset),gain);
                    }
                // Draw the gap after the effects, before new calls can draw variants.
                prepared.Jitter = (float)dice.NextDouble()*.11f;
                if (!audio) return true;
                started = Timings.Lap(Timings.Part.VoiceEffects,started);
                prepared.Begin(game,mix.Length);
            }
            bool ready = prepared.Filter(mix);
            Timings.Lap(Timings.Part.VoiceFilter,started);
            return ready;
        }

        // One continuous signal across frames, including the noise sequence,
        // filter history and the peak used to set gain for the entire line.
        struct Handset
        {
            const int Block = 16384;
            public Line Line;
            public bool Recorded;
            public float Jitter;
            public int Start, End, Length;
            int at, scaled, tail;
            float drive, norm, hiss, click, release, peak;
            uint noise;
            Biquad high, high2, low, low2;

            public void Begin(Skirmish game,int capacity)
            {
                bool command = Line.Unit < 0;
                var g = command ? null : game.OwnDesk.Units[Line.Unit];
                drive = command ? (Line.Urgency > 0 ? 2f : 1.65f)
                                : Line.Urgency >= 2 ? 2.6f : Line.Urgency == 1 ? 2.2f : 1.9f;
                // A weak link hisses more. Command still keys the radio.
                hiss = command ? .002f : .004f + (2-g.Radio)*.003f + Mathf.Min(.009f,g.LinkSeconds*.002f);
                click = command ? .08f : .25f;
                release = command ? .05f : .11f;
                tail = (int)(Rate*(command ? .025f : .048f));
                Length = Mathf.Min(capacity,End+tail+(int)(Rate*.03f));
                high2 = high = new Biquad(command ? 235 : 290,Rate,true);
                low2 = low = new Biquad(command ? 3950 : 3550,Rate,false);
                norm = Tanh(drive);
                noise = (uint)(Line.Caption.Length*2654435761u) | 1;
            }

            public bool Filter(float[] mix)
            {
                int stop = Mathf.Min(Length,at+Block);
                for (int i=at;i<stop;i++)
                {
                    noise ^= noise<<13; noise ^= noise>>17; noise ^= noise<<5;
                    float white = (noise&0xffff)/32768f-1;
                    float x = mix[i];
                    float keyed = i < Start ? Mathf.Clamp01(i/(Rate*.015f)) : 1;
                    // Squelch: the carrier opens with a click and closes with a burst.
                    if (i < (int)(Rate*.012f)) x += white*click*(1-i/(Rate*.012f));
                    if (i >= End) x = i < End+tail ? white*release*(1-(i-End)/(float)tail) : 0;
                    else x += white*hiss*keyed;
                    x = Tanh(x*drive)/norm;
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
            if (source) source.Stop();
            if (!output) return;
            if (Application.isPlaying) Object.Destroy(output);
            else Object.DestroyImmediate(output);
        }
    }
}
