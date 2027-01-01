using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What a call on the company net is about.
    public enum Say : byte
    {
        Order, Ack, Unable, InPosition, Paused, Contact, TakingFire, Pinned, Flanked, Surrounded, Swarmed,
        Incoming, ManDown, Wounded, Killed, Losses, Hit, Burning, AmmoLow, AmmoOut, Spent, FallBack, Quiet,
        Home, Back, Gone, Silent, Duel, Overhead
    }

    // The order a call answers, or gives.
    public enum Tasking : byte { Move, Run, Hold, Building, Work, Trench, Fire }

    // A contact call can outlive its roll call's recyclable member array.
    internal readonly struct RadioContact
    {
        internal readonly int Key;
        internal readonly Vector2 Toward;
        internal readonly bool Armour;

        internal RadioContact(in Sighting seen,Vector2 toward) =>
            (Key,Toward,Armour)=(seen.Key,toward,!seen.Stats.Human);
    }

    // A call records what the command post heard in the delayed roll call.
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
        // When the round lands that a warning is about. Zero for every other call.
        public readonly int ImpactTick;
        internal readonly int? ContactKey;
        readonly RadioContact? backup;
        readonly RadioContact[] alternatives;

        public RadioCall(int at,int unit,int serial,Say say,byte urgency,int count=0,Tasking task=Tasking.Move,
            Vector2 toward=default,float range=0,int impact=0)
        {
            At=at; Unit=unit; Serial=serial; Say=say; Urgency=urgency; Count=count; Task=task;
            Toward=toward; Range=range; Armour=false; ImpactTick=impact;
            ContactKey=null;
            backup=null;
            alternatives=null;
        }

        internal RadioCall(in RadioCall call,RadioContact contact,RadioContact[] alternatives)
        {
            this=call;
            backup=null;
            this.alternatives=alternatives;
            ContactKey=contact.Key;
            Toward=contact.Toward;
            Range=Toward.magnitude;
            Armour=contact.Armour;
        }

        // The same news, with the enemy where he has got to since.
        RadioCall(in RadioCall call,Vector2 toward)
        {
            this=call;
            Toward=toward;
            Range=toward.magnitude;
        }

        internal RadioCall(in RadioCall call,List<RadioContact> threats,int primary)
            : this(call,threats[primary],null)
        {
            // The original contact has already surrendered when a fallback is needed.
            if (threats.Count==2)
            {
                backup=threats[1-primary];
                Debug.Assert(backup.Value.Key!=ContactKey);
            }
            else if (threats.Count>2)
            {
                alternatives=new RadioContact[threats.Count-1];
                threats.CopyTo(0,alternatives,0,primary);
                threats.CopyTo(primary+1,alternatives,primary,alternatives.Length-primary);
            }
        }

        // Freshness was checked at receipt. If a confirmed loss removes the
        // named contact, keep the nearest survivor from that same report.
        internal RadioCall? AtPlayback(CommandPost desk)
        {
            if (ContactKey is not int key) return this;
            if (!desk.Lost(key))
                return desk.Contacts.TryGetValue(key,out var seen) && seen.At>At ? new RadioCall(this,seen.Position-desk.Units[Unit].Position) : this;
            if (backup is RadioContact other)
                return desk.Lost(other.Key) ? null : new RadioCall(this,other,null);
            if (alternatives==null) return null;
            RadioContact? nearest=null;
            foreach (var contact in alternatives)
            {
                if (desk.Lost(contact.Key)) continue;
                if (!nearest.HasValue || contact.Toward.sqrMagnitude<nearest.Value.Toward.sqrMagnitude)
                    nearest=contact;
            }
            return nearest.HasValue ? new RadioCall(this,nearest.Value,alternatives) : null;
        }
    }

    // The player's voice channel. Only worse news can interrupt a recent call.
    public sealed class RadioNet
    {
        internal event Action<RadioCall> Sent;
        public int Serial { get; private set; }

        sealed class Track
        {
            public readonly int[] Said = new int[(int)Say.Silent+1];
            public int Spoke = -100000, LastThreat = -100000, Fight = -1;
            // The damage the crew has already called out itself, and when.
            public int Hurt, HurtAt;
            public byte Worst;
            public bool Low, Out, Spent, Gone, Hailed;
            public Tasking Order;
            public int Confirmed;
            public Track() => Array.Fill(Said,-100000);
        }

        readonly Dictionary<int,Track> tracks = new();
        // Threats in one report: reused, never allocated per roll call.
        readonly List<RadioContact> threats = new(32);
        readonly List<Vector2> offsets = new(32);
        readonly HashSet<int> keys = new();
        // Enemy armour the company has been told of, and when somebody last had it in sight.
        readonly Dictionary<int,int> armour = new();
        bool Told(int key,int now) => armour.TryGetValue(key,out int at) && now-at<CommandPost.FightQuiet;

        Track Of(int unit)
        {
            if (!tracks.TryGetValue(unit,out var t)) tracks.Add(unit,t=new Track());
            return t;
        }

        void Add(in RadioCall call) => Sent?.Invoke(call);

        static bool CanInterrupt(Track t,int now,byte urgency) =>
            urgency>t.Worst || now-t.Spoke>=(urgency>=2 ? 30 : urgency==1 ? 80 : 120);

        bool Speak(Group g,Track t,int now,Say say,byte urgency,int cooldown,int count=0,Tasking task=Tasking.Move,
            Vector2 toward=default,float range=0,int contact=-1,bool always=false)
        {
            if (now-t.Said[(int)say]<cooldown) return false;
            // A unit that has just spoken waits, unless this is worse news.
            // Answers to an order, arrivals and casualties always go out.
            if (!always && !CanInterrupt(t,now,urgency)) return false;
            t.Said[(int)say]=now;
            t.Spoke=now;
            t.Worst=urgency;
            ++Serial;
            if (Sent==null) return true;
            var call=new RadioCall(now,g.Id,Serial,say,urgency,count,task,toward,range);
            if (contact>=0) call=new RadioCall(call,threats,contact);
            Add(call);
            return true;
        }

        // The command post sends the player's order. One that waited for passengers leaves long after it was given, so it says
        // itself that it is his (a count of one).
        internal void Order(Group g,int now,Tasking task,bool waited=false)
        {
            Of(g.Id).Order=task;
            Add(new RadioCall(now,g.Id,++Serial,Say.Order,0,waited ? 1 : 0,task));
        }

        // Rounds coming in close. CommandPost limits it to one a bombardment, and nothing else holds it back.
        internal void Incoming(Group g,int now,int impact=0) =>
            Add(new RadioCall(now,g.Id,++Serial,Say.Incoming,2,impact:impact));

        internal void Overhead(Section watch,int now) =>
            Add(new RadioCall(now,watch.Id,++Serial,Say.Overhead,1));

        // A shell or a rocket has struck the hull. Count is the damage it stands at now, zero when nothing came through.
        // The next roll call has nothing to add to it.
        // `lost`: it will not go on, and the crew is on its way out. That is a hit without a word about how she holds.
        internal void Struck(Group g,int now,int injuries,bool lost=false)
        {
            var t=Of(g.Id);
            bool bad=!lost && injuries>0 && g.Vehicle.Burning(injuries);
            if (injuries>0) (t.Hurt,t.HurtAt)=(injuries,now);
            Speak(g,t,now,bad ? Say.Burning : Say.Hit,(byte)(bad || lost ? 2 : 1),0,injuries,always:true);
        }

        // A man out of a lost vehicle has got hold of his wounded mate. The mate's own report comes later and says nothing new.
        internal void Fetched(Group g,int now) => Speak(g,Of(g.Id),now,Say.ManDown,1,0,1,always:true);

        // One has just gone past. `toward` leads back along its flight.
        internal void Passed(Group g,int now,Vector2 toward) =>
            Speak(g,Of(g.Id),now,Say.TakingFire,2,0,0,toward:toward,always:true);

        // Enemy armour has opened fire on this hull and its crew sees it. The next roll call has nothing to add to that contact.
        internal void Duel(Group g,int now,in Sighting seen,Vector2 toward)
        {
            Of(g.Id).LastThreat=now;
            if (seen.Armored && !seen.Airborne) armour[seen.Key]=now;
            Add(new RadioCall(new RadioCall(now,g.Id,++Serial,Say.Duel,2),new RadioContact(seen,toward),null));
        }

        // A drone's operator calls the armour and air defence it finds, once. While it watches, nobody has more to say.
        internal void Found(Group g,int now,in Sighting seen,bool news)
        {
            if (!Told(seen.Key,now))
            {
                if (!news) return;
                Add(new RadioCall(new RadioCall(now,g.Id,++Serial,Say.Contact,2,1),new RadioContact(seen,seen.Position-g.Position),null));
            }
            armour[seen.Key]=now;
        }

        // The receipt belongs to the order. The roll call carrying the rest of the
        // squad's news may still be waiting for the channel.
        internal bool Confirmed(Group g) => g.Issued>0 && tracks.TryGetValue(g.Id,out var t) && t.Confirmed==g.Issued;

        // A unit's answer to the latest order.
        internal void Answer(Group g,int now,in RollCall report)
        {
            var t=Of(g.Id);
            var answer=report.Unable ? Say.Unable : report.Paused ? Say.Paused : Say.Ack;
            if (answer==Say.Ack && report.Number>0)
            {
                if (t.Confirmed==report.Number) return;
                t.Confirmed=report.Number;
            }
            Speak(g,t,now,answer,0,0,task:answer==Say.Ack ? t.Order : Tasking.Move,always:true);
        }

        // The lines CommandPost already captions, voiced.
        internal void Arrived(Group g,int now) => Speak(g,Of(g.Id),now,Say.InPosition,0,0,always:true);
        internal void Home(Group g,int now) => Speak(g,Of(g.Id),now,Say.Home,0,0,always:true);
        internal void Restored(Group g,int now) => Speak(g,Of(g.Id),now,Say.Back,0,0,always:true);

        // Silence is a gap in delivered reports, never a casualty notification.
        internal static bool Missing(Group g,int now) => g.HasReports && g.Ready && g.LostAt<0 &&
            !g.Surrendered && g.Riding==null && now-g.ReceivedAt>=CommandPost.Expiry;

        internal void CheckIn(Group g,int now)
        {
            if (!Missing(g,now)) return;
            var t=Of(g.Id);
            if (t.Hailed) return;
            t.Hailed=true;
            Add(new RadioCall(now,g.Id,++Serial,Say.Silent,2));
        }

        // Read a roll call the moment the command post receives it. `g` still
        // holds the previous report.
        internal void Observe(CommandPost desk,Group g,in RollCall report,int now,bool contact)
        {
            int members=report.People.Length;
            var t=Of(g.Id);
            bool human=g.Stats.Human;
            if (report.Dead==members)
            {
                // A hull whose whole crew is hit is as lost as one that is destroyed.
                if (!t.Gone)
                    Add(new RadioCall(now,g.Id,++Serial,Say.Gone,2,members));
                t.Gone=true;
                return;
            }
            t.Hailed=false;
            if (report.Safe) return;

            var point=report.AtPoint;
            int reportedAt=report.At;
            RollCall.Pressure pressure=default;
            int shelter=0;
            float fatigue=0;
            int closestIndex=-1, tank=-1;
            threats.Clear();
            keys.Clear();
            Vector2 nearest=default;
            float closest=float.MaxValue;
            foreach (ref readonly var p in report.People.AsSpan())
            {
                if (!p.CanReport) continue;
                pressure.Add(p);
                fatigue+=p.Fatigue;
                if (p.Duty==Duty.SeekingShelter) ++shelter;
                if (!contact) continue;
                Threat(p.Direct);
                Threat(p.Shared);
            }
            void Threat(Sighting? seen)
            {
                if (!desk.IsContact(seen,now,out var s) || !keys.Add(s.Key)) return;
                var offset=s.Position-point;
                if (offset.sqrMagnitude>260*260) return;
                threats.Add(new RadioContact(s,offset));
                float d=offset.magnitude;
                if (s.Armored && !s.Airborne)
                    if (Told(s.Key,now)) armour[s.Key]=now;
                    else if (tank<0 || offset.sqrMagnitude<threats[tank].Toward.sqrMagnitude) tank=threats.Count-1;
                if (d<closest) { closest=d; nearest=offset; closestIndex=threats.Count-1; }
            }
            // Contact is news when the unit had seen nobody for twenty seconds.
            bool fresh=now-t.LastThreat>=400;
            if (threats.Count>0) t.LastThreat=now;
            int present=pressure.Present;
            bool fighting=pressure.Fighting;
            if (fighting && t.Fight<0) t.Fight=now;

            // Armour nobody has told of is news in the middle of a fight too, next to whatever else this report brings.
            if (tank>=0)
            {
                Speak(g,t,now,Say.Contact,2,0,threats.Count,contact:tank,always:true);
                armour[threats[tank].Key]=now;
            }

            int wounded=report.Wounded, dead=report.Dead;
            // Losses before anything else: what changed for the worse.
            if (human && dead>g.Dead)
            {
                if (dead*2>=members && Speak(g,t,now,Say.Losses,2,0,dead,always:true)) return;
                if (Speak(g,t,now,Say.Killed,1,0,dead-g.Dead,always:true)) return;
            }
            int injuries=human ? 0 : report.People[0].Injuries;
            // Mended since.
            if (reportedAt>=t.HurtAt) t.Hurt=Mathf.Min(t.Hurt,injuries);
            if (!human && injuries>Mathf.Max(g.Reports[0].Injuries,t.Hurt))
            {
                bool bad=g.Vehicle.Burning(injuries);
                if (Speak(g,t,now,bad ? Say.Burning : Say.Hit,(byte)(bad ? 2 : 1),bad ? 0 : 60,injuries,always:true)) return;
            }
            if (human && wounded>g.Wounded &&
                Speak(g,t,now,wounded>=2 ? Say.Wounded : Say.ManDown,
                    (byte)(wounded>=2 ? 2 : 1),wounded>=2 && g.Wounded>=2 ? 400 : 40,wounded,always:true)) return;

            // All three encirclement calls have the same urgency.
            if (threats.Count>1 && fighting && CanInterrupt(t,now,2))
            {
                int close=0;
                offsets.Clear();
                foreach (var threat in threats)
                {
                    offsets.Add(threat.Toward);
                    if (threat.Toward.sqrMagnitude<38*38) ++close;
                }
                if (human && close>=Mathf.Max(4,present+1) && Speak(g,t,now,Say.Swarmed,2,500,close,toward:nearest,range:closest)) return;
                float gap=LargestGap(offsets,80);
                if (gap<130 && Speak(g,t,now,Say.Surrounded,2,600,threats.Count,toward:nearest,range:closest)) return;
                if (gap<270 && Speak(g,t,now,Say.Flanked,2,500,threats.Count,toward:nearest,range:closest)) return;
            }
            const int fireCooldown=20*Production.TicksPerSecond;
            // The call names the side the fire comes from, as the card does. An enemy on that side, or an eighth either way,
            // lends it his bearing and range. Only a squad that doesn't know the side points at the nearest it sees.
            // Pinned keeps the nearest man's distance, which is never said: it only decides whether he calls for shells.
            var fireAt=nearest;
            float fireRange=closest;
            int sides=report.FireFrom;
            if (sides!=0)
            {
                int wide=sides | sides<<1 | sides>>Group.Octants-1 | sides>>1 | sides<<Group.Octants-1;
                float best=float.MaxValue;
                foreach (var threat in threats)
                    if ((wide&1<<Group.Octant(threat.Toward))!=0 && threat.Toward.sqrMagnitude<best)
                        (fireAt,best)=(threat.Toward,threat.Toward.sqrMagnitude);
                if (best<float.MaxValue) fireRange=fireAt.magnitude;
                else
                {
                    RollCall.Sides(report.People,out int main);
                    (fireAt,fireRange)=(Group.Bearing(main),0);
                }
            }
            else if (!human || threats.Count==0) (fireAt,fireRange)=(default,0);
            if (pressure.PinnedDown && Speak(g,t,now,Say.Pinned,2,fireCooldown,pressure.Pinned,toward:fireAt,range:closest)) return;
            // Coming under fire is news once a fight; worse is told as it comes.
            // A squad that sees nobody still knows which side it is shot at from. It asks only when it doesn't.
            if (fighting && t.Said[(int)Say.TakingFire]<t.Fight &&
                Speak(g,t,now,Say.TakingFire,1,fireCooldown,0,toward:fireAt,range:fireRange)) return;
            if (threats.Count>0 && fresh && t.Fight<0 &&
                Speak(g,t,now,Say.Contact,1,300,threats.Count,contact:closestIndex)) return;
            if (fighting && present>1 && shelter*2>present && report.Moving &&
                Speak(g,t,now,Say.FallBack,2,600)) return;

            // These calls have no other entry in the command post's log.
            bool Announce(Say say,byte urgency,int cooldown,string text,DeskUpdate kind=DeskUpdate.Info)
            {
                if (!Speak(g,t,now,say,urgency,cooldown)) return false;
                desk.LogAt(now,kind,$"{g.Call} / {text}",urgency>0,point,reportedAt,unit:g.Id);
                return true;
            }
            if (present>0 && g.AmmoCapacity>0)
            {
                var (stock,capacity)=g.AmmoIn(report.People);
                bool low=Group.LowSupply(stock,capacity);
                bool empty=low && (g.UsesSquadAmmo ? stock*20<capacity : stock==0);
                if (empty && !t.Out && Announce(Say.AmmoOut,1,600,stock==0 ? "Out of ammo" : "Nearly out of ammo",stock==0 ? DeskUpdate.EmptyAmmo : DeskUpdate.LowAmmo)) t.Out=t.Low=true;
                else if (low && !empty && !t.Low && Announce(Say.AmmoLow,0,1200,"Low ammo",DeskUpdate.LowAmmo)) t.Low=true;
                if (!low) t.Low=t.Out=false;
            }
            if (human && present>0)
            {
                float average=fatigue/present;
                if (average>.78f && !t.Spent && Announce(Say.Spent,0,2400,"Exhausted")) t.Spent=true;
                else if (average<.5f) t.Spent=false;
            }
            // Silence from people who are down isn't quiet. The fight stays open until one of them can speak.
            if (present>0 && t.Fight>=0 && !fighting &&
                now-Mathf.Max(t.LastThreat,t.Said[(int)Say.TakingFire])>=12*Production.TicksPerSecond)
            {
                if (!g.UnderFire && now-t.Fight>=200) Announce(Say.Quiet,0,600,"All quiet");
                t.Fight=-1;
                t.Worst=0;
            }
        }

        // The widest arc, in degrees, with no threat in it within `reach` metres:
        // under 130 they are all round, under 270 one is on a flank.
        internal static float LargestGap(List<Vector2> offsets,float reach)
        {
            int n=0;
            Span<float> angles=stackalloc float[32];
            float reachSquared=reach*reach;
            foreach (var v in offsets)
            {
                float distance=v.sqrMagnitude;
                if (distance<reachSquared && distance>1)
                    angles[n++]=BattleMath.Atan2(v.y,v.x)*Mathf.Rad2Deg;
                if (n==angles.Length) break;
            }
            if (n<2) return 360;
            for (int i=1;i<n;i++)
                for (int j=i;j>0 && angles[j]<angles[j-1];j--) (angles[j],angles[j-1])=(angles[j-1],angles[j]);
            float gap=360-(angles[n-1]-angles[0]);
            for (int i=1;i<n;i++) gap=Mathf.Max(gap,angles[i]-angles[i-1]);
            return gap;
        }
    }
}
