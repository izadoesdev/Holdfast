using System.Collections.Generic;

namespace Siltline
{
    // The player's "Radio chatter" choice.
    public enum Chatter : byte { Full, Reduced, Urgent }

    // Which company-net calls are voiced, and when worse news may cut in.
    // Times are seconds on the handset clock. Held calls stay in the log.
    public sealed class RadioDiscipline
    {
        public Chatter Mode = Chatter.Reduced;
        public int Held { get; private set; }

        struct Batch
        {
            public int Units;
            public bool Replied, Arrived;
        }

        readonly Dictionary<int,int> orders = new(64);
        readonly Dictionary<int,Batch> batches = new(64);
        readonly (int unit,float until)[] recent = new (int,float)[(int)Say.Silent+1];
        float lastAired = float.NegativeInfinity;

        // Keep a tick only while some unit still answers to that order.
        bool Order(int unit,int at,bool replacing)
        {
            if (orders.TryGetValue(unit,out int previous))
            {
                // Only the unit whose line was still waiting can take its place.
                if (previous==at) return replacing;
                var old = batches[previous];
                if (--old.Units==0) batches.Remove(previous);
                else batches[previous] = old;
            }
            orders[unit] = at;
            batches.TryGetValue(at,out var batch);
            ++batch.Units;
            batches[at] = batch;
            return batch.Units==1;
        }

        bool Reply(int unit,bool arrival)
        {
            if (!orders.TryGetValue(unit,out int at)) return true;
            var batch = batches[at];
            if (arrival ? batch.Arrived : batch.Replied) return false;
            if (arrival) batch.Arrived = true;
            else batch.Replied = true;
            batches[at] = batch;
            return true;
        }

        public bool Admit(Say say,int unit,int at,int priority,float now,bool otherContactWaiting=false,bool replacingOrder=false)
        {
            if (priority>=4 || say is Say.Silent or Say.Unable) return true;
            var last = recent[(int)say];
            bool update = unit==last.unit && say is Say.Contact or Say.TakingFire or Say.Hit;
            bool audible = Mode==Chatter.Full || Mode==Chatter.Reduced && !otherContactWaiting && (update || now>=last.until);
            // Track orders across mode changes, but a muted answer doesn't
            // spend the selection's one reply or arrival.
            bool first = say switch
            {
                Say.Order => Order(unit,at,replacingOrder),
                Say.Ack or Say.Paused or Say.InPosition when audible => Reply(unit,say==Say.InPosition),
                _ => true
            };
            if (audible && (first || Mode==Chatter.Full))
            {
                // A waiting contact reserves its place in the queue itself.
                // Only playback can start or extend its cooldown.
                if (say!=Say.Contact) Remember(say,unit,now);
                return true;
            }
            ++Held;
            return false;
        }

        // Reserve the gap while queued, then count it from actual playback.
        void Remember(Say say,int unit,float now)
        {
            int gap = say switch
            {
                Say.InPosition => 15,
                Say.Contact or Say.Home or Say.Back or Say.AmmoLow or Say.Spent or Say.Quiet => 20,
                Say.TakingFire => 12,
                Say.Hit => 8,
                _ => 0
            };
            recent[(int)say] = (unit,now+gap);
        }

        public void Aired(Say say,int unit,float now)
        {
            lastAired = now;
            Remember(say,unit,now);
        }

        public bool Extras(float now) => Mode==Chatter.Full || Mode==Chatter.Reduced && now-lastAired>=8;

        public bool CutsIn(int waiting,int current) => waiting>=current+2 && (Mode==Chatter.Full || waiting>=4);
    }
}
