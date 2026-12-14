using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Siltline
{
    // The company net, heard. Each call RadioNet puts out becomes an exchange:
    // the unit calls the command post, the command post answers for the
    // player, and a nearby squad may cut in with what it can see from where
    // it is. Only one voice is on the net at a time, the worst news goes
    // first, and a call that has waited too long is dropped rather than
    // told late. Squads keep one voice all battle.
    //
    // A line is stitched from clips Art/voices.py renders (call signs, then
    // the message), then put through the handset: driven harder the more
    // frightened the speaker, band-limited, with the hiss of a weak link and,
    // for a unit under fire, its own fight behind the voice. The caption is
    // the text of exactly the clips that play.
    public sealed class SquadVoices
    {
        // Player's "Radio voices" level, 0 to 1.
        public static float Volume = 1;
        const int Rate = 22050;
        const float Longest = 14;
        static readonly string[] Bearings = { "East","NorthEast","North","NorthWest","West","SouthWest","South","SouthEast" };

        readonly Skirmish game;
        readonly AudioSource source;
        readonly AudioClip output;
        readonly float[] mix = new float[(int)(Rate*Longest)], take = new float[(int)(Rate*6)];
        readonly Dictionary<string,string[]> captions = new();
        readonly Dictionary<string,AudioClip> clips = new();
        readonly Dictionary<int,int> voices = new();
        readonly Dictionary<string,int> lastVariant = new();
        readonly List<Exchange> queue = new();
        readonly StringBuilder words = new(160);
        readonly AudioClip[] fight;
        readonly int fieldVoices;
        readonly System.Random dice = new(7193);
        int seen, playingLength = -1;
        Exchange current;
        int next;
        float resumeAt, clock, lineEnd;
        bool waited;

        // What is being said now, for the HUD: who, to whom, and the words.
        public string Speaker { get; private set; }
        public string Caption { get; private set; }
        public bool Urgent { get; private set; }
        internal int Spoken { get; private set; }
        internal int Dropped { get; private set; }

        struct Part
        {
            public string Line;
            public int Variant;
        }

        sealed class Line
        {
            public int Unit;            // -1 the command post
            public readonly List<Part> Parts = new();
            public string Caption, Speaker;
            public byte Urgency;
            public bool Fight;
            public float Before;        // silence on the net before it, seconds
        }

        sealed class Exchange
        {
            public readonly List<Line> Lines = new();
            public int Priority, Unit;
            public Say Say;
            public float Expires;
        }

        public SquadVoices(Skirmish game,Transform parent)
        {
            this.game = game;
            var holder = new GameObject("Company net");
            holder.transform.SetParent(parent,false);
            source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.priority = 16;
            output = AudioClip.Create("Transmission",mix.Length,1,Rate,false);
            source.clip = output;
            var table = Resources.Load<TextAsset>("Field/Voices/Lines");
            if (table != null)
            {
                var grouped = new Dictionary<string,List<string>>();
                foreach (var row in table.text.Split('\n'))
                {
                    var cells = row.Split('|');
                    if (cells.Length != 3) continue;
                    if (!grouped.TryGetValue(cells[0],out var list)) grouped.Add(cells[0],list = new List<string>());
                    list.Add(cells[2].Trim());
                }
                foreach (var pair in grouped) captions.Add(pair.Key,pair.Value.ToArray());
            }
            while (Resources.Load<AudioClip>($"Field/Voices/Field{fieldVoices}/CallCommand0") != null) ++fieldVoices;
            var noise = new List<AudioClip>();
            foreach (var name in new[]{ "Rifle0","Rifle1","Machinegun0","Burst0","Burst1" })
            {
                var clip = Resources.Load<AudioClip>("Field/Sounds/"+name);
                if (clip != null && clip.loadType == AudioClipLoadType.DecompressOnLoad) noise.Add(clip);
            }
            fight = noise.ToArray();
            seen = game.Headquarters.Net?.Serial ?? 0;
        }

        internal bool Ready => fieldVoices > 0 && captions.Count > 0;
        internal int Queued => queue.Count + (current != null ? 1 : 0);
        internal bool Has(string line) => captions.ContainsKey(line);

        // Each rendered line as it goes out: speaker, caption, samples, length.
        internal System.Action<string,string,float[],int> Heard;

        // Once a drawn frame: take new calls, then keep the net talking.
        public void Update(bool paused) => Update(paused,Time.unscaledTime);

        internal void Update(bool paused,float now)
        {
            var net = game.Headquarters.Net;
            if (net == null) return;
            if (net.Serial != seen)
            {
                var calls = net.Calls;
                int first = calls.Count;
                while (first > 0 && calls[first-1].Serial > seen) --first;
                for (int i=first;i<calls.Count;i++) Take(calls[i],now);
                seen = net.Serial;
            }
            // A paused field holds the net where it is: the line resumes and
            // the next waits the same time again.
            float since = now-clock;
            clock = now;
            if (paused)
            {
                resumeAt += since;
                lineEnd += since;
                return;
            }
            if (playingLength >= 0)
            {
                // Its own clock ends a line, so a missing audio device never stalls the net.
                if (now < lineEnd && (!source.isPlaying || source.timeSamples < playingLength)) return;
                source.Stop();
                playingLength = -1;
                Speaker = Caption = null;
            }
            if (now < resumeAt) return;
            if (current == null || next >= current.Lines.Count)
            {
                current = Pick(now);
                next = 0;
                waited = false;
                if (current == null) return;
            }
            else if (queue.Count > 0)
            {
                // Worse news cuts in between the lines of a lesser exchange.
                var urgent = Peek(now);
                if (urgent != null && urgent.Priority >= current.Priority+2)
                {
                    current = Pick(now);
                    next = 0;
                    waited = false;
                }
            }
            var line = current.Lines[next];
            if (next > 0 && !waited && line.Before > 0)
            {
                resumeAt = now + line.Before;
                waited = true;
                return;
            }
            waited = false;
            ++next;
            Play(line);
        }

        // ---- choosing what to say ----

        void Take(in RadioCall call,float now)
        {
            if (call.Unit < 0 || call.Unit >= game.Headquarters.Units.Count) return;
            var g = game.Headquarters.Units[call.Unit];
            var x = Build(call,g);
            if (x == null) return;
            // One order per unit waits; the newer order replaces it. One
            // situation per unit waits; the worse of the two stays.
            for (int i=queue.Count-1;i>=0;i--)
            {
                var other = queue[i];
                if (other.Unit != x.Unit) continue;
                bool sameOrder = other.Say == Say.Order && x.Say == Say.Order;
                bool sameAck = other.Say is Say.Ack or Say.Unable && x.Say is Say.Ack or Say.Unable;
                if (sameOrder || sameAck || (other.Say == x.Say) || (other.Priority >= 3 && x.Priority >= 3))
                {
                    if (other.Priority > x.Priority) { ++Dropped; return; }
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
            Say.Ack or Say.Unable or Say.Back => 2,
            _ => 1
        };

        Exchange Build(RadioCall call,Group g)
        {
            var x = new Exchange { Unit = call.Unit, Say = call.Say, Priority = Priority(call.Say) };
            bool fight = g.UnderFire || g.PinnedDown || call.Urgency >= 2;
            // Full: "Command, Squad Two." Short: "Squad Two." Shouted: no call sign.
            Line Unit(byte urgency,bool full = true,bool shouted = false)
            {
                var line = New(call.Unit,urgency,fight && call.Say != global::Siltline.Say.Quiet);
                if (full) Call(line,-1);
                if (!shouted) Call(line,call.Unit);
                x.Lines.Add(line);
                return line;
            }
            // The command post, to a unit by name or (-2) answering the last caller.
            void Command(int to,string say,float before = .35f,byte urgency = 0)
            {
                var line = New(-1,urgency,false);
                line.Before = before;
                if (to >= 0) { Call(line,to); Call(line,-1); }
                Word(line,say);
                x.Lines.Add(line);
            }
            switch (call.Say)
            {
                case global::Siltline.Say.Order:
                {
                    var line = New(-1,0,false);
                    Call(line,call.Unit);
                    Call(line,-1);
                    Word(line,"Order"+call.Task);
                    x.Lines.Add(line);
                    break;
                }
                case global::Siltline.Say.Ack:
                    Word(Unit(0,Chance(.55f)),"Ack"+call.Task);
                    break;
                case global::Siltline.Say.Unable:
                    Word(Unit(0),"Unable");
                    Command(-2,"Copy");
                    break;
                case global::Siltline.Say.InPosition:
                    Word(Unit(0,Chance(.7f)),"InPosition");
                    if (Chance(.4f)) Command(-2,"Copy");
                    break;
                case global::Siltline.Say.Paused:
                    Word(Unit(0),"Paused");
                    break;
                case global::Siltline.Say.Home:
                    Word(Unit(0),"Home");
                    Command(-2,"Copy");
                    break;
                case global::Siltline.Say.Back:
                    Word(Unit(0),"Back");
                    Command(call.Unit,"Copy");
                    break;
                case global::Siltline.Say.Contact:
                {
                    var line = Unit(1);
                    Word(line,call.Armour ? "ContactArmour" : "ContactMen");
                    Where(line,call);
                    if (!Neighbour(x,call,g,true) && Chance(.6f)) Command(-2,"CopyContact");
                    break;
                }
                case global::Siltline.Say.TakingFire:
                {
                    var line = Unit(1);
                    Word(line,"TakingFire");
                    if (call.Range > 0 && Chance(.5f)) Where(line,call);
                    if (Chance(.5f)) Command(-2,"CopyUrgent",.3f,1);
                    break;
                }
                case global::Siltline.Say.Pinned:
                case global::Siltline.Say.Flanked:
                case global::Siltline.Say.Surrounded:
                case global::Siltline.Say.Swarmed:
                case global::Siltline.Say.Losses:
                {
                    var line = Unit(2);
                    Word(line,call.Say.ToString());
                    if (call.Say == global::Siltline.Say.Flanked && call.Range > 0) Bearing(line,call.Toward);
                    if (call.Say != global::Siltline.Say.Pinned || g.Wounded > 0 || Chance(.4f)) Word(line,"NeedHelp");
                    Command(call.Unit,"CopyUrgent",.25f,1);
                    if (Chance(call.Say == global::Siltline.Say.Pinned ? .45f : .75f)) Neighbour(x,call,g,false);
                    break;
                }
                case global::Siltline.Say.Incoming:
                    Word(Unit(2,false,true),"Incoming");
                    if (Chance(.35f)) Command(-2,"CopyIncoming",.3f,1);
                    break;
                case global::Siltline.Say.ManDown:
                case global::Siltline.Say.Wounded:
                {
                    Word(Unit(call.Urgency),call.Say.ToString());
                    int medic = Nearest(g,call.Unit,Role.Medic);
                    if (medic >= 0 && Chance(.7f))
                    {
                        var answer = New(medic,1,false);
                        answer.Before = .4f;
                        Call(answer,call.Unit);
                        Call(answer,medic);
                        Word(answer,"MedicHere");
                        x.Lines.Add(answer);
                    }
                    else Command(call.Unit,"CopyWounded",.35f);
                    break;
                }
                case global::Siltline.Say.Killed:
                    Word(Unit(1),"Killed");
                    Command(-2,"Copy",.7f);
                    break;
                case global::Siltline.Say.Hit:
                    Word(Unit(1),"Hit");
                    Command(-2,"Copy",.3f);
                    break;
                case global::Siltline.Say.Burning:
                    Word(Unit(2),"Burning");
                    Command(call.Unit,"CopyUrgent",.25f,1);
                    break;
                case global::Siltline.Say.AmmoLow:
                case global::Siltline.Say.AmmoOut:
                case global::Siltline.Say.Spent:
                    Word(Unit(call.Urgency),call.Say.ToString());
                    Command(-2,"Copy");
                    break;
                case global::Siltline.Say.FallBack:
                    Word(Unit(2,false,Chance(.5f)),"FallBack");
                    break;
                case global::Siltline.Say.Quiet:
                    Word(Unit(0),"Quiet");
                    Command(-2,"WellDone",.45f);
                    break;
                case global::Siltline.Say.Silent:
                {
                    // Someone who saw it says so; then the command post calls
                    // twice into silence before it accepts the unit is gone.
                    int witness = Nearest(g,call.Unit,null,160);
                    if (witness >= 0)
                    {
                        var seenIt = New(witness,2,true);
                        Call(seenIt,-1);
                        Call(seenIt,witness);
                        Word(seenIt,"Gone");
                        x.Lines.Add(seenIt);
                    }
                    Command(call.Unit,"Check",.8f);
                    Command(call.Unit,"Check",2.2f);
                    Command(-2,"Lost",2.4f);
                    break;
                }
            }
            foreach (var line in x.Lines) Finish(line);
            return x.Lines.Count > 0 && x.Lines[0].Parts.Count > 0 ? x : null;
        }

        static Line New(int unit,byte urgency,bool fight) => new() { Unit = unit, Urgency = urgency, Fight = fight };

        bool Chance(float p) => dice.NextDouble() < p;

        // A spoken call sign: "Command", or "Squad" then "Two".
        void Call(Line line,int unit)
        {
            if (unit == -1) { Word(line,"CallCommand"); return; }
            var call = game.Headquarters.Units[unit].Call;
            int space = call.LastIndexOf(' ');
            string word = space > 0 ? call.Substring(0,space) : call;
            if (!captions.ContainsKey("Call"+word)) return;
            Word(line,"Call"+word);
            if (space > 0 && int.TryParse(call.Substring(space+1),out int number) && captions.ContainsKey("Number"+number))
                Word(line,"Number"+number);
        }

        void Where(Line line,RadioCall call)
        {
            if (call.Toward == Vector2.zero) return;
            Bearing(line,call.Toward);
            Word(line,call.Range < 25 ? "Close" : call.Range < 75 ? "Fifty" : call.Range < 150 ? "Hundred" : "Far");
        }

        // World +y is north on the map; bearings are told in eight points.
        void Bearing(Line line,Vector2 toward)
        {
            float angle = Mathf.Atan2(toward.y,toward.x)*Mathf.Rad2Deg;
            int sector = Mathf.RoundToInt((angle+360)%360/45)%8;
            Word(line,Bearings[sector]);
        }

        // Another squad answers with what it can tell from its own position.
        bool Neighbour(Exchange x,RadioCall call,Group caller,bool contactOnly)
        {
            int friend = Nearest(caller,call.Unit,null,contactOnly ? 160 : 1000);
            if (friend < 0) return false;
            var f = game.Headquarters.Units[friend];
            float distance = Vector2.Distance(f.Position,caller.Position);
            string say;
            if (f.UnderFire || f.PinnedDown) say = contactOnly ? null : "Engaged";
            else if (f.Contact && distance < 160) say = "SeeThem";
            else if (contactOnly) say = null;
            else say = distance < 90 ? "Near" : distance < 300 ? "Steady" : "Distant";
            if (say == null) return false;
            var line = New(friend,(byte)(say is "SeeThem" ? 0 : 1),f.UnderFire);
            line.Before = .3f;
            Call(line,call.Unit);
            Call(line,friend);
            Word(line,say);
            x.Lines.Add(line);
            return true;
        }

        int Nearest(Group from,int self,Role? role,float within = 1000)
        {
            int best = -1;
            float closest = within*within;
            var units = game.Headquarters.Units;
            for (int i=0;i<units.Count;i++)
            {
                var u = units[i];
                if (i == self || !u.Ready || u.People == null || u.Party >= 0 || u.Role == Role.Drone) continue;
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
            int n = variants.Length;
            int last = lastVariant.TryGetValue(key,out int was) ? was : -1;
            int pick = n == 1 ? 0 : dice.Next(n-1);
            if (n > 1 && pick >= last && last >= 0) ++pick;
            if (pick >= n) pick = 0;
            lastVariant[key] = pick;
            line.Parts.Add(new Part { Line = key, Variant = pick });
        }

        // Call signs joined by commas, then the message as its own sentence
        // ("Command, Squad Two. Taking fire!"), or run on when the command
        // post gives an order ("Squad Two, Command, move to the marker.").
        void Finish(Line line)
        {
            words.Clear();
            bool named = false;
            foreach (var part in line.Parts)
            {
                string text = captions[part.Line][part.Variant];
                if (part.Line.StartsWith("Number")) { words.Append(' ').Append(text); continue; }
                if (part.Line.StartsWith("Call"))
                {
                    if (words.Length > 0) words.Append(", ");
                    words.Append(text);
                    named = true;
                    continue;
                }
                if (words.Length > 0) words.Append(named ? (char.IsLower(text[0]) ? ", " : ". ") : " ");
                named = false;
                words.Append(text);
            }
            if (named) words.Append('.');
            line.Caption = words.ToString();
            line.Speaker = line.Unit < 0 ? "Command" : game.Headquarters.Units[line.Unit].Call;
        }

        // ---- the handset ----

        int VoiceOf(int unit)
        {
            if (unit < 0) return -1;
            if (!voices.TryGetValue(unit,out int slot)) voices.Add(unit,slot = voices.Count);
            return slot;
        }

        AudioClip Clip(int slot,in Part part)
        {
            string folder = slot < 0 ? "Command" : "Field"+slot%fieldVoices;
            string path = $"Field/Voices/{folder}/{part.Line}{part.Variant}";
            if (!clips.TryGetValue(path,out var clip))
                clips.Add(path,clip = Resources.Load<AudioClip>(path));
            return clip;
        }

        void Play(Line line)
        {
            int slot = VoiceOf(line.Unit);
            int length = Render(line,slot);
            if (length <= 0) return;
            output.SetData(mix,0);
            source.volume = .8f*Volume;
            // A voice used again by a later squad is pitched apart.
            int round = slot < 0 ? 0 : slot/Mathf.Max(1,fieldVoices);
            source.pitch = (round%3 == 1 ? .95f : round%3 == 2 ? 1.05f : 1) * (line.Urgency >= 2 ? 1.03f : 1);
            source.Play();
            playingLength = length;
            Speaker = line.Speaker;
            Caption = line.Caption;
            Urgent = line.Urgency > 0;
            ++Spoken;
            Heard?.Invoke(Speaker,Caption,mix,length);
            lineEnd = clock + length/(float)Rate/source.pitch;
            resumeAt = lineEnd + .12f + (float)dice.NextDouble()*.2f;
        }

        // Stitch the clips, then the handset: key click, the speaker's fight,
        // drive, band limits, hiss and the squelch tail. Returns samples.
        int Render(Line line,int slot)
        {
            System.Array.Clear(mix,0,mix.Length);
            bool command = slot < 0;
            int at = (int)(Rate*(command ? .04f : .09f)), start = at;
            foreach (var part in line.Parts)
            {
                var clip = Clip(slot,part);
                if (clip == null || clip.channels != 1) continue;
                int n = Mathf.Min(clip.samples,take.Length);
                if (at+n >= mix.Length-Rate) break;
                if (!clip.GetData(take,0)) continue;
                bool call = part.Line.StartsWith("Call");
                for (int i=0;i<n;i++) mix[at+i] += take[i];
                at += n + (int)(Rate*(call ? .07f : part.Line.StartsWith("Number") ? .14f : .1f));
            }
            if (at == start) return 0;
            int end = at;
            if (line.Fight && fight.Length > 0)
                for (float t = (float)dice.NextDouble()*.4f; t*Rate < end; t += .25f+(float)dice.NextDouble()*.7f)
                {
                    var clip = fight[dice.Next(fight.Length)];
                    int n = Mathf.Min(clip.samples/clip.channels,take.Length/clip.channels);
                    if (!clip.GetData(take,0)) break;
                    float gain = .12f+(float)dice.NextDouble()*.18f;
                    int offset = (int)(t*Rate);
                    for (int i=0;i<n && offset+i<end;i++) mix[offset+i] += take[i*clip.channels]*gain;
                }
            var g = line.Unit >= 0 ? game.Headquarters.Units[line.Unit] : null;
            float drive = command ? 1.4f : line.Urgency >= 2 ? 4.2f : line.Urgency == 1 ? 2.8f : 1.9f;
            // A weak link hisses: voice radios more than data links, and far,
            // slow links more than near ones.
            float hiss = command ? .002f : .01f + (g == null ? 0 : (2-g.Radio)*.006f + Mathf.Min(.02f,g.LinkSeconds*.004f));
            int tail = command ? 0 : (int)(Rate*.11f);
            int total = Mathf.Min(mix.Length,end+tail+(int)(Rate*.03f));
            var high = new Biquad(command ? 180 : 420,Rate,true);
            var high2 = new Biquad(command ? 180 : 420,Rate,true);
            var low = new Biquad(command ? 5200 : 2800,Rate,false);
            var low2 = new Biquad(command ? 5200 : 2800,Rate,false);
            float norm = Tanh(drive);
            uint noise = (uint)(line.Caption.Length*2654435761u) | 1;
            for (int i=0;i<total;i++)
            {
                noise ^= noise<<13; noise ^= noise>>17; noise ^= noise<<5;
                float white = (noise&0xffff)/32768f-1;
                float x = mix[i];
                float keyed = i < start ? Mathf.Clamp01(i/(Rate*.015f)) : 1;
                // Squelch: the carrier opens with a click and closes with a burst.
                if (!command && i < (int)(Rate*.012f)) x += white*.5f*(1-i/(Rate*.012f));
                // Then silence: nothing after the squelch.
                if (i >= end) x = i < end+tail ? white*.35f*(1-(i-end)/(float)tail) : 0;
                else x += white*hiss*keyed;
                x = Tanh(x*drive)/norm;
                x = low2.Run(low.Run(high2.Run(high.Run(x))));
                mix[i] = x*.85f;
            }
            return total;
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
            source.Stop();
            Object.Destroy(output);
        }
    }
}
