using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What the camera hears: the report of every shot and grenade the field
    // draws, and rounds from out of sight cracking past our people. It reads the
    // same records as the tracers and dust, so a sound never tells more than the
    // picture: an unseen rifle is heard only where its rounds land, and its
    // report comes from no particular side. Loudness and side follow the view:
    // near the middle of the screen and zoomed in is loud, the far side of the
    // district a murmur. Sounds are made by Art/sounds.py.
    //
    // A firefight should be heard, not endured. Every combat sound shares ten
    // voices on one bus that sits well under the ambience and the interface,
    // with a -6 dBFS ceiling. Only fire close to the middle of a close view
    // keeps the crack of the muzzle; further off it is the dull far take,
    // filtered and late, as air and distance make it. A squad's burst is one
    // voice that each round restarts, not a stack of full reports and tails.
    public sealed class FieldAudio
    {
        const int Voices = 10, PerFrame = 4;
        // The bus level, the peak ceiling (-6 dBFS) and the envelope step.
        const float Bus = .36f, Ceiling = .5f, Block = .01f;
        // Combat level the player chose, 0 to 1. The settings screen puts a
        // "Combat volume" slider next to master volume and writes it here.
        public static float CombatVolume = 1;
        readonly Skirmish game;
        readonly GameObject host;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly AudioLowPassFilter[] air = new AudioLowPassFilter[Voices];
        readonly float[] startedAt = new float[Voices], endsAt = new float[Voices], level = new float[Voices];
        readonly float[][] shapes = new float[Voices][];
        readonly Vector2[] origin = new Vector2[Voices];
        readonly string[] playing = new string[Voices];
        // Takes of each sound by name, and the far takes of those that have them.
        readonly Dictionary<string,AudioClip[]> takes = new Dictionary<string,AudioClip[]>(), far = new Dictionary<string,AudioClip[]>();
        // Each clip's peak every 10 ms, for the ceiling. Clips outlive a battle.
        static readonly Dictionary<AudioClip,float[]> envelopes = new Dictionary<AudioClip,float[]>();
        static float[] samples;
        readonly List<Heard> heard = new List<Heard>(64);
        static readonly System.Comparison<Heard> louder = (a,b) => b.Gain.CompareTo(a.Gain);
        uint dice = 0x9e3779b9;
        int heardTo;
        float bus = 1, lastTime;

        struct Heard
        {
            public string Sound;
            public bool Distant;
            public float Gain, Pan, Distance, Ground;
            public Vector2 At;
        }

        public FieldAudio(Skirmish game,Transform parent)
        {
            this.game = game;
            host = new GameObject("Field sounds");
            host.transform.SetParent(parent,false);
            var groups = new Dictionary<string,List<AudioClip>>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
            {
                string sound = clip.name.TrimEnd('0','1','2','3','4','5','6','7','8','9');
                if (!groups.TryGetValue(sound,out var list)) groups.Add(sound,list = new List<AudioClip>());
                list.Add(clip);
                if (!envelopes.ContainsKey(clip)) envelopes.Add(clip,Envelope(clip));
            }
            foreach (var pair in groups)
            {
                bool distant = pair.Key.EndsWith("Far");
                (distant ? far : takes).Add(distant ? pair.Key.Substring(0,pair.Key.Length-3) : pair.Key,pair.Value.ToArray());
            }
            for (int i = 0; i < Voices; ++i) voices[i] = Voice(i);
            heardTo = game.Ticks;
        }

        // Each voice has its own filter, so it needs its own object.
        AudioSource Voice(int index)
        {
            var holder = new GameObject("Voice");
            holder.transform.SetParent(host.transform,false);
            var voice = holder.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.dopplerLevel = 0;
            air[index] = holder.AddComponent<AudioLowPassFilter>();
            air[index].cutoffFrequency = 22000;
            return voice;
        }

        static float[] Envelope(AudioClip clip)
        {
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int count = clip.samples*clip.channels;
            if (samples == null || samples.Length < count) samples = new float[count];
            if (count == 0 || !clip.GetData(samples,0)) return null;
            int step = Mathf.Max(1,Mathf.RoundToInt(clip.frequency*Block))*clip.channels;
            var shape = new float[(count+step-1)/step];
            for (int i = 0; i < count; ++i)
            {
                float v = Mathf.Abs(samples[i]);
                if (v > shape[i/step]) shape[i/step] = v;
            }
            return shape;
        }

        float Roll()
        {
            dice ^= dice<<13; dice ^= dice>>17; dice ^= dice<<5;
            return (dice&0xffffff)/16777216f;
        }

        static string Report(Weapon weapon) => weapon switch
        {
            Weapon.Marksman => "Marksman", Weapon.Machinegun => "Machinegun", Weapon.Cannon => "Cannon", _ => "Rifle"
        };

        static float Strength(Weapon weapon) => weapon switch
        {
            Weapon.Marksman => .75f, Weapon.Machinegun => .58f, Weapon.Cannon => .95f, _ => .52f
        };

        // Gain, side and distance of a sound at `at`. The ear sits above the
        // middle of the view, higher the further out the view is, and zoomed far
        // out the battle drops to a murmur under the map.
        // `distant`: only the far take, from no particular side.
        void Hear(FieldCamera rig,Vector2 at,string sound,float strength,bool distant = false)
        {
            var offset = at-rig.Focus;
            float ground = offset.magnitude, height = rig.Span*.9f;
            float distance = Mathf.Sqrt(ground*ground+height*height);
            float gain = Mathf.Clamp01(30/distance)*Mathf.Lerp(1,.5f,Mathf.InverseLerp(60,160,rig.Span))*strength;
            if (gain < .02f) return;
            float pan = distant ? 0 : Mathf.Clamp(Vector2.Dot(offset,rig.Right)/Mathf.Max(18,rig.Span*.75f),-1,1)*.7f;
            heard.Add(new Heard { Sound = sound, Distant = distant, Gain = gain, Pan = pan, Distance = distance, Ground = ground, At = at });
        }

        // Called once a frame after the field is drawn. `fast`: the game runs at 4x.
        public void Listen(FieldCamera rig,bool fast)
        {
            int now = game.Ticks;
            if (now < heardTo) heardTo = now;
            heard.Clear();
            var shots = game.Shots;
            for (int i = 0; i < shots.Count; ++i)
            {
                var shot = shots[i];
                if (shot.Tick <= heardTo) continue;
                if (shot.Seen)
                {
                    Hear(rig,shot.Muzzle.Ground(),Report(shot.Weapon),Strength(shot.Weapon));
                    continue;
                }
                // Fired from out of sight: the crack of the round going by, and
                // the report from somewhere out there.
                Hear(rig,shot.Impact.Ground(),"Snap",.5f);
                if (!shot.Hit) Hear(rig,shot.Impact.Ground(),"Thud",.22f);
                Hear(rig,shot.Impact.Ground(),Report(shot.Weapon),Strength(shot.Weapon)*.42f,true);
            }
            foreach (var round in game.Grenades)
                if (round.Explosion > heardTo && round.Explosion <= now) Hear(rig,round.Landing.Ground(),"Grenade",1);
            heardTo = now;
            float time = Time.unscaledTime;
            if (heard.Count > 0)
            {
                heard.Sort(louder);
                for (int i = 0; i < heard.Count && i < PerFrame; ++i) Play(heard[i],time,fast,rig.Span);
            }
            Limit(time);
        }

        void Play(in Heard item,float time,bool fast,float span)
        {
            // The muzzle's crack only close to the middle of a close view.
            float crack = item.Distant ? 0 : Mathf.InverseLerp(26,10,item.Ground)*Mathf.InverseLerp(70,40,span);
            bool remote = far.TryGetValue(item.Sound,out var clips) && Roll() >= crack;
            if (!remote && !takes.TryGetValue(item.Sound,out clips)) return;
            // Sound takes time to arrive: fire 200 m off is seen before it is heard.
            float delay = Mathf.Min(.6f,Mathf.Max(0,item.Ground-25)/343);
            float start = time+delay;
            float gain = item.Gain*Bus*(fast ? .8f : 1)*(.84f+Roll()*.16f);
            int slot = -1;
            // A squad's burst close by: each round restarts the squad's voice
            // rather than stacking another full report and tail. Distant fire
            // is quiet and late already, and a voice still on its way is left be.
            if (delay == 0)
                for (int v = 0; v < Voices; ++v)
                    if (playing[v] == item.Sound && time >= startedAt[v] && time < endsAt[v] && time-startedAt[v] < .6f &&
                        (origin[v]-item.At).sqrMagnitude < 64)
                    {
                        if (time-startedAt[v] < .06f) return;
                        slot = v;
                        break;
                    }
            if (slot < 0)
            {
                float weakest = gain;
                for (int v = 0; v < Voices; ++v)
                {
                    if (time >= endsAt[v]) { slot = v; break; }
                    // Steal the voice whose sound is quietest by now.
                    float left = level[v]*Mathf.Clamp01((endsAt[v]-time)/Mathf.Max(.01f,voices[v].clip ? voices[v].clip.length : 1));
                    if (left < weakest) { weakest = left; slot = v; }
                }
            }
            if (slot < 0) return;
            // Reports that start together add their peaks: share the headroom.
            int together = 1;
            for (int v = 0; v < Voices; ++v)
                if (v != slot && Mathf.Abs(start-startedAt[v]) < .05f && time < endsAt[v]) ++together;
            var voice = voices[slot];
            var clip = clips[Mathf.Min(clips.Length-1,(int)(Roll()*clips.Length))];
            voice.Stop();
            voice.clip = clip;
            voice.pitch = .94f+Roll()*.12f;
            voice.panStereo = item.Pan;
            // Air takes the top off distant fire.
            air[slot].cutoffFrequency = 22000*Mathf.Pow(1500/22000f,Mathf.InverseLerp(30,230,item.Distance));
            level[slot] = gain/Mathf.Sqrt(together);
            voice.volume = level[slot]*bus*CombatVolume;
            if (delay > 0) voice.PlayDelayed(delay);
            else voice.Play();
            startedAt[slot] = start;
            endsAt[slot] = start+clip.length/voice.pitch;
            playing[slot] = item.Sound;
            origin[slot] = item.At;
            envelopes.TryGetValue(clip,out shapes[slot]);
        }

        // The bus ceiling: add up how loud each voice gets over the next 60 ms
        // and turn the whole bus down at once if that would pass -6 dBFS,
        // letting it back up over a third of a second.
        void Limit(float time)
        {
            float dt = Mathf.Clamp(time-lastTime,0,.1f);
            lastTime = time;
            float peak = 0;
            for (int v = 0; v < Voices; ++v)
                if (time < endsAt[v]) peak += level[v]*Ahead(v,time);
            peak *= CombatVolume;
            float target = peak > Ceiling ? Ceiling/peak : 1;
            bus = target < bus ? target : Mathf.MoveTowards(bus,target,dt*3);
            for (int v = 0; v < Voices; ++v)
                if (time < endsAt[v]) voices[v].volume = level[v]*bus*CombatVolume;
        }

        float Ahead(int v,float time)
        {
            var shape = shapes[v];
            if (shape == null) return 1;
            float pitch = voices[v].pitch;
            int from = Mathf.Max(0,(int)((time-startedAt[v])*pitch/Block));
            int to = Mathf.Min(shape.Length-1,(int)((time+.06f-startedAt[v])*pitch/Block));
            float most = 0;
            for (int b = from; b <= to; ++b) most = Mathf.Max(most,shape[b]);
            return most;
        }
    }
}
