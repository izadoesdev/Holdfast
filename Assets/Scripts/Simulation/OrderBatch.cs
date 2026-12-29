namespace Siltline
{
    // A single gesture can submit several orders. A refusal can arrive
    // before a previous order reaches its tick, even while paused.
    internal sealed class OrderBatch
    {
        internal int Remaining,Accepted;
        internal bool Pending => Remaining>0;
        internal System.Action<Receipt> Resolved;
        Receipt failure;

        internal void Resolve(Receipt answer)
        {
            if (answer.Ok) ++Accepted;
            else if (failure.Ok) failure=answer;
            if (--Remaining!=0) return;
            var callback=Resolved;
            Resolved=null;
            callback?.Invoke(failure.Ok ? answer : failure);
        }

        internal void Clear() { Remaining=0; Resolved=null; }
    }
}
