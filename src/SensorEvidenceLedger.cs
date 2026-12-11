using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RDA
{
    // Local observations only; selection and range-scale changes never enter this ledger.
    internal sealed class SensorEvidenceLedger
    {
        private readonly Dictionary<object, double> _seen = new Dictionary<object, double>(Identity.Instance);
        private readonly List<object> _expired = new List<object>();
        private readonly int _capacity;
        internal SensorEvidenceLedger(int capacity = 1024) { _capacity = capacity; }
        internal int Count => _seen.Count;
        internal void Remember(object unit, double now, double hold)
        {
            if (double.IsNaN(now) || double.IsInfinity(now)) return;
            if (!_seen.ContainsKey(unit) && _seen.Count >= _capacity) Prune(now, hold);
            if (_seen.ContainsKey(unit) || _seen.Count < _capacity) _seen[unit] = now;
        }
        internal bool Contains(object unit, double now, double hold) =>
            _seen.TryGetValue(unit, out double observed) && Fresh(now, observed, hold);
        internal void CopyFresh(List<object> into, double now, double hold)
        {
            into.Clear();
            foreach (var entry in _seen) if (Fresh(now, entry.Value, hold)) into.Add(entry.Key);
        }
        internal void Prune(double now, double hold)
        {
            _expired.Clear();
            foreach (var entry in _seen) if (!Fresh(now, entry.Value, hold)) _expired.Add(entry.Key);
            foreach (object unit in _expired) _seen.Remove(unit);
            _expired.Clear();
        }
        internal void Clear() { _seen.Clear(); _expired.Clear(); }
        internal static bool Fresh(double now, double observed, double hold) =>
            !double.IsNaN(now) && !double.IsInfinity(now) &&
            !double.IsNaN(observed) && !double.IsInfinity(observed) &&
            hold >= 0 && now >= observed && now - observed <= hold;

        private sealed class Identity : IEqualityComparer<object>
        {
            internal static readonly Identity Instance = new Identity();
            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }
    }
}
