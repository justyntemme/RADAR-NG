using System;
using System.Collections.Generic;

namespace RDA
{
    internal enum DesignationResult { Accepted, AlreadyPrimary, Limit, Rejected }
    internal static class NgSelection
    {
        // Re-read after native calls: a peer mod may reject or change the operation.
        internal static DesignationResult Promote<T>(T target, int limit,
            Func<IReadOnlyList<T>> read, Action<T> remove, Action<T> add) where T : class
        {
            IReadOnlyList<T> before = read();
            bool present = false;
            foreach (T value in before) if (ReferenceEquals(value, target)) present = true;
            if (before.Count > 0 && ReferenceEquals(before[0], target)) return DesignationResult.AlreadyPrimary;
            if (!present && before.Count >= limit) return DesignationResult.Limit;
            if (present) remove(target);
            // If a hook rejected removal, adding would duplicate the target.
            if (present) foreach (T value in read())
                if (ReferenceEquals(value,target)) return DesignationResult.Rejected;
            add(target);
            IReadOnlyList<T> after = read();
            if (after.Count == 0 || !ReferenceEquals(after[0], target)) return DesignationResult.Rejected;
            return DesignationResult.Accepted;
        }
    }

    internal sealed class NgSelectionCycle
    {
        private readonly List<int> _order = new List<int>();
        internal void Reconcile(IReadOnlyList<int> ids)
        {
            for (int i=_order.Count-1; i>=0; i--)
            {
                bool found = false;
                foreach (int id in ids) if (id == _order[i]) { found = true; break; }
                if (!found) _order.RemoveAt(i);
            }
            foreach (int id in ids) if (!_order.Contains(id)) _order.Add(id);
        }
        internal int? Next(int? primary, Func<int,bool> eligible)
        {
            if (_order.Count == 0) return null;
            int start = primary.HasValue ? _order.IndexOf(primary.Value) : -1;
            for (int n=1; n<=_order.Count; n++)
            {
                int id = _order[(start+n)%_order.Count];
                if (id != primary && eligible(id)) return id;
            }
            return null;
        }
        internal void Clear() => _order.Clear();
    }
}
