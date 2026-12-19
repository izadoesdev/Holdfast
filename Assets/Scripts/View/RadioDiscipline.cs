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

        internal void Skip(List<RadioCall> pending)
        {
            // Orders still reach their units with the local menu open.
            // Preserve one reply per selection when those units answer.
            foreach (var call in pending)
                if (call.Say==Say.Order) Order(call.Unit,call.At,false);
            System.Array.Clear(recent,0,recent.Length);
            lastAired = float.NegativeInfinity;
        }

        static bool CanUpdate(Say say) => say is Say.Contact or Say.TakingFire or Say.Hit;
        static bool Reply(Say say) => say is Say.Ack or Say.Paused;

        // Unheard calls reserve a place only while they're still in the queue.
        internal bool Reserved(in RadioCall call,in RadioCall waiting)
        {
            if (call.Say==waiting.Say && Gap(call.Say)>0) return call.Unit!=waiting.Unit || !CanUpdate(call.Say);
            return Reply(call.Say) && Reply(waiting.Say) &&
                orders.TryGetValue(call.Unit,out int at) && orders.TryGetValue(waiting.Unit,out int batch) && at==batch;
        }

        internal static bool Essential(Say say,int priority) => priority>=4 || say is Say.Silent or Say.Unable;

        public bool Admit(Say say,int unit,int at,int priority,float now,bool reserved=false,bool replacingOrder=false)
        {
            if (Essential(say,priority)) return true;
            // Track orders even when the player has muted routine calls.
            bool first = say!=Say.Order || Order(unit,at,replacingOrder);
            if (Mode==Chatter.Full) return true;
            if (Mode==Chatter.Reduced && first && !reserved)
            {
                if ((Reply(say) || say==Say.InPosition) && orders.TryGetValue(unit,out int tick))
                    first = say==Say.InPosition ? !batches[tick].Arrived : !batches[tick].Replied;
                var last = recent[(int)say];
                if (first && (now>=last.until || unit==last.unit && CanUpdate(say))) return true;
            }
            ++Held;
            return false;
        }

        static int Gap(Say say) => say switch
        {
            Say.InPosition => 15,
            Say.Contact or Say.Home or Say.Back or Say.AmmoLow or Say.Spent or Say.Quiet => 20,
            Say.TakingFire => 12,
            Say.Hit => 8,
            _ => 0
        };

        public void Aired(Say say,int unit,float now)
        {
            lastAired = now;
            recent[(int)say] = (unit,now+Gap(say));
            if ((Reply(say) || say==Say.InPosition) && orders.TryGetValue(unit,out int tick))
            {
                var batch = batches[tick];
                if (say==Say.InPosition) batch.Arrived = true;
                else batch.Replied = true;
                batches[tick] = batch;
            }
        }

        public bool Extras(float now) => Mode==Chatter.Full || Mode==Chatter.Reduced && now-lastAired>=8;

        public bool CutsIn(int waiting,int current) => waiting>=current+2 && (Mode==Chatter.Full || waiting>=4);
    }
}
