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
    public sealed class FieldAudio
    {
        const int Voices = 24, PerFrame = 10;
        readonly Skirmish game;
        readonly GameObject host;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly float[] startedAt = new float[Voices], endsAt = new float[Voices], loudness = new float[Voices];
        // Takes of each sound by name, and the far takes of those that have them.
        readonly Dictionary<string,AudioClip[]> takes = new Dictionary<string,AudioClip[]>(), far = new Dictionary<string,AudioClip[]>();
        readonly List<(string sound,bool distant,float gain,float pan,float distance)> heard = new List<(string,bool,float,float,float)>(64);
        static readonly System.Comparison<(string sound,bool distant,float gain,float pan,float distance)> louder = (a,b) => b.gain.CompareTo(a.gain);
        uint dice = 0x9e3779b9;
        int heardTo;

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
            }
            foreach (var pair in groups)
            {
                bool distant = pair.Key.EndsWith("Far");
                (distant ? far : takes).Add(distant ? pair.Key.Substring(0,pair.Key.Length-3) : pair.Key,pair.Value.ToArray());
            }
            for (int i = 0; i < Voices; ++i) voices[i] = Voice();
            heardTo = game.Ticks;
        }

        AudioSource Voice()
        {
            var voice = host.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.dopplerLevel = 0;
            return voice;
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

        // Gain, side and effective distance of a sound at `at`. The ear sits
        // above the middle of the view, higher the further out the view is.
        (float gain,float pan,float distance) Place(FieldCamera rig,Vector2 at)
        {
            var offset = at-rig.Focus;
            float height = rig.Span*.9f;
            float distance = Mathf.Sqrt(offset.sqrMagnitude+height*height);
            float pan = Mathf.Clamp(Vector2.Dot(offset,rig.Right)/Mathf.Max(18,rig.Span*.75f),-1,1)*.7f;
            return (Mathf.Clamp01(30/distance),pan,distance);
        }

        // `distant`: only the far take, from no particular side.
        void Hear(FieldCamera rig,Vector2 at,string sound,float strength,bool distant = false)
        {
            var (gain,pan,distance) = Place(rig,at);
            if (gain*strength < .02f) return;
            heard.Add((sound,distant,gain*strength,distant ? 0 : pan,distance));
        }

        // Called once a frame after the field is drawn.
        public void Listen(FieldCamera rig)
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
            if (heard.Count == 0) return;
            heard.Sort(louder);
            float time = Time.unscaledTime;
            for (int i = 0; i < heard.Count && i < PerFrame; ++i) Play(heard[i],time);
        }

        void Play((string sound,bool distant,float gain,float pan,float distance) item,float time)
        {
            // A near take keeps the snap of the muzzle; far off it is mostly echo.
            bool remote = far.TryGetValue(item.sound,out var clips) &&
                (item.distant || Roll() < Mathf.InverseLerp(50,95,item.distance));
            if (!remote && !takes.TryGetValue(item.sound,out clips)) return;
            int slot = -1;
            float weakest = item.gain;
            for (int v = 0; v < Voices; ++v)
            {
                if (time >= endsAt[v]) { slot = v; break; }
                // Steal the voice whose sound is quietest by now.
                float left = loudness[v]*Mathf.Clamp01((endsAt[v]-time)/Mathf.Max(.01f,voices[v].clip ? voices[v].clip.length : 1));
                if (left < weakest) { weakest = left; slot = v; }
            }
            if (slot < 0) return;
            // Reports that start together add their peaks: share the headroom
            // between them, so a volley close by is loud but never clips.
            int together = 1;
            for (int v = 0; v < Voices; ++v)
                if (v != slot && time-startedAt[v] < .05f && time < endsAt[v]) ++together;
            var voice = voices[slot];
            var clip = clips[Mathf.Min(clips.Length-1,(int)(Roll()*clips.Length))];
            voice.Stop();
            voice.clip = clip;
            voice.volume = item.gain*.8f/Mathf.Sqrt(together);
            voice.panStereo = item.pan;
            voice.pitch = .93f+Roll()*.14f;
            voice.Play();
            startedAt[slot] = time;
            endsAt[slot] = time+clip.length/voice.pitch;
            loudness[slot] = item.gain;
        }
    }
}
