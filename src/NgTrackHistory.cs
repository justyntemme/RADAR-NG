using System;
using System.Collections.Generic;

namespace RDA
{
    internal enum TrackFreshness { Fresh, Coast, Lost }

    // Measurements, not screen refreshes, advance the clock. No Unity object access here.
    internal sealed class NgTrackHistory<T> where T : class
    {
        internal sealed class Entry
        {
            internal int Id;
            internal double Time;
            internal T Value = null!;
        }
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<int> _expired = new List<int>();
        private readonly int _capacity;
        internal NgTrackHistory(int capacity = 1024) { _capacity = capacity; }
        internal int Count => _entries.Count;
        internal IEnumerable<Entry> Entries => _entries.Values;
        internal bool Observe(int id, double time, T value)
        {
            if (id == 0 || double.IsNaN(time) || double.IsInfinity(time)) return false;
            if (_entries.TryGetValue(id, out Entry? entry))
            {
                if (time <= entry.Time) return false;
            }
            else
            {
                if (_entries.Count >= _capacity) return false;
                entry = new Entry { Id = id };
                _entries.Add(id, entry);
            }
            entry.Time = time; entry.Value = value;
            return true;
        }
        internal bool NeedsUpdate(int id, double time) =>
            !_entries.TryGetValue(id, out Entry? entry) || time > entry.Time + .02;
        internal int Prune(double now, double lifetime)
        {
            _expired.Clear();
            foreach (Entry e in _entries.Values)
                if (State(now, e.Time, 0, lifetime) == TrackFreshness.Lost) _expired.Add(e.Id);
            foreach (int id in _expired) _entries.Remove(id);
            return _expired.Count;
        }
        internal void Clear() { _entries.Clear(); _expired.Clear(); }
        internal static TrackFreshness State(double now, double measured, double fresh, double lifetime)
        {
            double age = now - measured;
            if (double.IsNaN(age) || double.IsInfinity(age) || age < 0 || age > lifetime) return TrackFreshness.Lost;
            return age <= fresh ? TrackFreshness.Fresh : TrackFreshness.Coast;
        }
    }
}
