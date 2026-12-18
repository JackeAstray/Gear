using System.Collections.Generic;

namespace Gear.Framework.Modules
{
    /// <summary>按实际接收顺序记录最近的可靠消息序号。</summary>
    internal sealed class ReliableSequenceWindow
    {
        private const int Capacity = 4096;
        private readonly HashSet<int> received = new HashSet<int>();
        private readonly Queue<int> arrivalOrder = new Queue<int>();

        internal bool TryMark(int sequence)
        {
            if (!received.Add(sequence)) return false;
            arrivalOrder.Enqueue(sequence);
            if (arrivalOrder.Count > Capacity) received.Remove(arrivalOrder.Dequeue());
            return true;
        }
    }
}
