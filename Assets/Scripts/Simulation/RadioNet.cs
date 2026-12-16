using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What a call on the company net is about.
    public enum Say : byte
    {
        Order, Ack, Unable, InPosition, Paused, Contact, TakingFire, Pinned, Flanked, Surrounded, Swarmed,
        Incoming, ManDown, Wounded, Killed, Losses, Hit, Burning, AmmoLow, AmmoOut, Spent, FallBack, Quiet,
        Home, Back, Silent
    }

    // The order a call answers, or gives.
    public enum Tasking : byte { Move, Run, Hold, Building, Work, Trench, Fire }

    // A contact call can outlive its roll call's recyclable member array.
    internal readonly struct RadioContact
    {
        internal readonly int Key;
        internal readonly Vector2 Toward;
        internal readonly bool Armour;

        internal RadioContact(in Sighting seen,Vector2 toward)
        {
            Key=seen.Key;
            Toward=toward;
            Armour=!Profile.Roster[(int)seen.Shape].Human;
        }
    }

    // One call a unit, or the command post for the player, puts on the net.
    // Everything in it is what the command post was told by the unit's own
    // delayed roll call, never the live simulation.
    public readonly struct RadioCall
    {
        public readonly int At, Unit, Serial, Count;
        public readonly Say Say;
        public readonly Tasking Task;
        // 0 routine, 1 urgent, 2 desperate.
        public readonly byte Urgency;
        // From the unit toward the threat it reports, and how far, in metres.
        public readonly Vector2 Toward;
        public readonly float Range;
        public readonly bool Armour;
        internal readonly int? ContactKey;
        readonly RadioContact[] alternatives;

        public RadioCall(int at,int unit,int serial,Say say,byte urgency,int count=0,Tasking task=Tasking.Move,
            Vector2 toward=default,float range=0,bool armour=false)
        {
            At=at; Unit=unit; Serial=serial; Say=say; Urgency=urgency; Count=count; Task=task;
            Toward=toward; Range=range; Armour=armour;
            ContactKey=null;
            alternatives=null;
        }

        internal RadioCall(in RadioCall call,RadioContact contact,RadioContact[] alternatives)
        {
            this=call;
            this.alternatives=alternatives;
            ContactKey=contact.Key;
            Toward=contact.Toward;
            Range=Toward.magnitude;
            Armour=contact.Armour;
        }

        // Freshness was checked at receipt. If a surrender withdraws the
        // named contact, keep the nearest survivor from that same report.
        internal RadioCall? AtPlayback(CommandPost desk)
        {
            if (ContactKey is not int key || !desk.Surrendered(key)) return this;
            if (alternatives==null) return null;
            RadioContact? nearest=null;
            foreach (var contact in alternatives)
            {
                if (desk.Surrendered(contact.Key)) continue;
                if (!nearest.HasValue || contact.Toward.sqrMagnitude<nearest.Value.Toward.sqrMagnitude)
                    nearest=contact;
            }
            return nearest.HasValue ? new RadioCall(this,nearest.Value,alternatives) : null;
        }
    }

    // The player's company net. The command post's roll calls decide what
    // each unit says: the fight it reports, how bad it has got, its wounded,
    // its dead and its ammunition. Each fight is told once and escalates
    // (fire, pinned, flanked, surrounded, overrun) rather than repeating, and
    // a unit that has just spoken waits unless things got worse.
    public sealed class RadioNet
    {
        internal event System.Action<RadioCall> Sent;
        public int Serial { get; private set; }

        sealed class Track
        {
            public readonly int[] Said = new int[(int)Say.Silent+1];
            public int Spoke = -100000, Wounded, Dead, Injuries, LastThreat = -100000, Fight = -1;
            public byte Worst;
            public bool Low, Out, Spent, Gone;
            public Tasking Order;
            public Track() { for (int i=0;i<Said.Length;i++) Said[i]=-100000; }
        }

        readonly Dictionary<int,Track> tracks = new();
        // Threats in one report: reused, never allocated per roll call.
        readonly List<RadioContact> threats = new(32);
        readonly List<Vector2> offsets = new(32);
        readonly HashSet<int> keys = new();

        Track Of(int unit)
        {
            if (!tracks.TryGetValue(unit,out var t)) tracks.Add(unit,t=new Track());
            return t;
        }

        void Add(in RadioCall call) => Sent?.Invoke(call);

        bool Speak(Group g,Track t,int now,Say say,byte urgency,int cooldown,int count=0,Tasking task=Tasking.Move,
            Vector2 toward=default,float range=0,int contact=-1,bool answer=false)
        {
            if (now-t.Said[(int)say]<cooldown) return false;
            // A unit that has just spoken waits, unless this is worse news.
            // Answers to an order and arrivals always go out.
            if (!answer && now-t.Spoke<(urgency>=2 ? 30 : urgency==1 ? 80 : 120) && urgency<=t.Worst) return false;
            t.Said[(int)say]=now;
            t.Spoke=now;
            t.Worst=urgency;
            var call=new RadioCall(now,g.Id,++Serial,say,urgency,count,task,toward,range);
            if (contact>=0) call=new RadioCall(call,threats[contact],threats.Count>1 ? threats.ToArray() : null);
            Add(call);
            return true;
        }

        // The command post sends the player's order.
        internal void Order(Group g,int now,Tasking task)
        {
            Of(g.Id).Order=task;
            Add(new RadioCall(now,g.Id,++Serial,Say.Order,0,task:task));
        }

        // Mortar rounds coming in close; CommandPost already limits it to one a bombardment.
        internal void Incoming(Group g,int now) => Speak(g,Of(g.Id),now,Say.Incoming,1,200);

        // A unit's answer to the latest order.
        internal void Answer(Group g,int now,in RollCall report)
        {
            var t=Of(g.Id);
            if (report.Unable) Speak(g,t,now,Say.Unable,0,0,answer:true);
            else if (report.Paused) Speak(g,t,now,Say.Paused,0,0,answer:true);
            else Speak(g,t,now,Say.Ack,0,0,task:t.Order,answer:true);
        }

        // The lines CommandPost already captions, voiced.
        internal void Arrived(Group g,int now) => Speak(g,Of(g.Id),now,Say.InPosition,0,60,answer:true);
        internal void Home(Group g,int now) => Speak(g,Of(g.Id),now,Say.Home,0,0,answer:true);
        internal void Restored(Group g,int now) => Speak(g,Of(g.Id),now,Say.Back,0,0,answer:true);

        // Read a roll call the moment the command post receives it. `g` still
        // holds the previous report.
        internal void Observe(CommandPost desk,Group g,RollCall report,int now,bool first)
        {
            var t=Of(g.Id);
            if (first || report.People==null || report.People.Length==0)
            {
                Remember(t,report);
                return;
            }
            int members=report.People.Length;
            bool human=g.Stats.Human;
            if (report.Dead==members || !human && report.Dead>0)
            {
                if (!t.Gone) Add(new RadioCall(now,g.Id,++Serial,Say.Silent,2,members));
                t.Gone=true;
                Remember(t,report);
                return;
            }
            if (report.Safe) { Remember(t,report); return; }

            int present=0,pinned=0,shelter=0,injuries=0;
            float worst=0,fatigue=0;
            bool incoming=false;
            int closestIndex=-1;
            threats.Clear();
            keys.Clear();
            Vector2 nearest=default;
            float closest=float.MaxValue;
            foreach (var p in report.People)
            {
                injuries+=p.Injuries;
                if (p.Condition is Condition.Dead or Condition.Unable || p.Recovered) continue;
                ++present;
                incoming|=p.UnderFire;
                worst=Mathf.Max(worst,p.Strain);
                fatigue+=p.Fatigue;
                if (p.Pinned) ++pinned;
                if (p.Duty==Duty.SeekingShelter) ++shelter;
                Threat(p.Direct);
                Threat(p.Shared);
            }
            void Threat(Sighting? seen)
            {
                if (seen is not { } s || !desk.IsContact(s,now) || !keys.Add(s.Key)) return;
                var offset=s.Position-report.AtPoint;
                if (offset.sqrMagnitude>260*260) return;
                threats.Add(new RadioContact(s,offset));
                float d=offset.magnitude;
                if (d<closest) { closest=d; nearest=offset; closestIndex=threats.Count-1; }
            }
            // Contact is news when the unit had seen nobody for twenty seconds.
            bool fresh=now-t.LastThreat>=400;
            if (threats.Count>0) t.LastThreat=now;
            bool fighting=incoming || worst>=.3f;
            if (fighting && t.Fight<0) t.Fight=now;

            int wounded=report.Wounded, dead=report.Dead;
            // Losses before anything else: what changed for the worse.
            if (human && dead>t.Dead)
            {
                if (dead*2>=members && Speak(g,t,now,Say.Losses,2,0,dead)) { Remember(t,report); return; }
                if (Speak(g,t,now,Say.Killed,1,0,dead-t.Dead)) { Remember(t,report); return; }
            }
            if (!human && injuries>t.Injuries)
            {
                int strength=Profile.Durability(g.Role);
                bool bad=(strength-injuries)*3<=strength;
                if (Speak(g,t,now,bad ? Say.Burning : Say.Hit,(byte)(bad ? 2 : 1),bad ? 0 : 60,injuries))
                { Remember(t,report); return; }
            }
            if (human && wounded>t.Wounded &&
                Speak(g,t,now,wounded>=2 ? Say.Wounded : Say.ManDown,
                    (byte)(wounded>=2 ? 2 : 1),wounded>=2 && t.Wounded>=2 ? 400 : 40,wounded))
            { Remember(t,report); return; }

            if (threats.Count>0 && fighting)
            {
                int close=0;
                offsets.Clear();
                foreach (var threat in threats)
                {
                    offsets.Add(threat.Toward);
                    if (threat.Toward.sqrMagnitude<38*38) ++close;
                }
                float gap=LargestGap(offsets,80);
                if (human && close>=Mathf.Max(4,present+1) && Speak(g,t,now,Say.Swarmed,2,500,close,toward:nearest,range:closest))
                { Remember(t,report); return; }
                if (gap<130 && Speak(g,t,now,Say.Surrounded,2,600,threats.Count,toward:nearest,range:closest))
                { Remember(t,report); return; }
                if (gap<270 && Speak(g,t,now,Say.Flanked,2,500,threats.Count,toward:nearest,range:closest))
                { Remember(t,report); return; }
            }
            if (present>0 && pinned*2>=present && Speak(g,t,now,Say.Pinned,2,400,pinned,toward:nearest,range:closest))
            { Remember(t,report); return; }
            // Coming under fire is news once a fight; worse is told as it comes.
            if (fighting && t.Said[(int)Say.TakingFire]<t.Fight && Speak(g,t,now,Say.TakingFire,1,400,0,toward:nearest,range:threats.Count>0 ? closest : 0))
            { Remember(t,report); return; }
            if (threats.Count>0 && fresh && t.Fight<0 &&
                Speak(g,t,now,Say.Contact,1,300,threats.Count,contact:closestIndex))
            { Remember(t,report); return; }
            if (fighting && present>1 && shelter*2>present && report.Moving &&
                Speak(g,t,now,Say.FallBack,2,600))
            { Remember(t,report); return; }

            // These calls have no other entry in the command post's log.
            bool Announce(Say say,byte urgency,int cooldown,string text)
            {
                if (!Speak(g,t,now,say,urgency,cooldown)) return false;
                desk.LogAt(now,$"{g.Call} / {text}",urgency>0,report.AtPoint,report.At);
                return true;
            }
            if (present>0 && g.Stats.PersonalStores>0)
            {
                var (stock,capacity)=g.AmmoIn(report.People);
                bool low=Group.LowSupply(stock,capacity);
                bool empty=low && (human && g.Role!=Role.AntiArmor ? stock*20<capacity : stock==0);
                if (empty && !t.Out && Announce(Say.AmmoOut,1,600,stock==0 ? "Out of ammo" : "Nearly out of ammo")) t.Out=t.Low=true;
                else if (low && !empty && !t.Low && Announce(Say.AmmoLow,0,1200,"Low ammo")) t.Low=true;
                if (!low) t.Low=t.Out=false;
            }
            if (human && present>0)
            {
                bool spent=fatigue/present>.78f;
                if (spent && !t.Spent && Announce(Say.Spent,0,2400,"Exhausted")) t.Spent=true;
                else if (fatigue/present<.5f) t.Spent=false;
            }
            // A fight is over when nothing has been seen or fired for twelve seconds.
            if (t.Fight>=0 && !fighting && now-t.LastThreat>=240 && now-t.Said[(int)Say.TakingFire]>=240)
            {
                if (now-t.Fight>=200) Announce(Say.Quiet,0,600,"All quiet");
                t.Fight=-1;
                t.Worst=0;
            }
            Remember(t,report);
        }

        static void Remember(Track t,in RollCall report)
        {
            t.Wounded=report.Wounded;
            t.Dead=report.Dead;
            int injuries=0;
            if (report.People!=null) foreach (var p in report.People) injuries+=p.Injuries;
            t.Injuries=injuries;
        }

        // The widest arc, in degrees, with no threat in it within `reach` metres:
        // under 130 they are all round, under 270 one is on a flank.
        internal static float LargestGap(List<Vector2> offsets,float reach)
        {
            int n=0;
            System.Span<float> angles=stackalloc float[32];
            foreach (var v in offsets)
                if (v.sqrMagnitude<reach*reach && v.sqrMagnitude>1 && n<angles.Length)
                    angles[n++]=Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg;
            if (n<2) return 360;
            for (int i=1;i<n;i++)
                for (int j=i;j>0 && angles[j]<angles[j-1];j--) (angles[j],angles[j-1])=(angles[j-1],angles[j]);
            float gap=360-(angles[n-1]-angles[0]);
            for (int i=1;i<n;i++) gap=Mathf.Max(gap,angles[i]-angles[i-1]);
            return gap;
        }
    }
}
