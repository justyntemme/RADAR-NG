using System;
using System.Collections.Generic;

namespace RDA
{
    internal readonly struct CursorReturn
    {
        internal readonly int Id;
        internal readonly float X, Y;
        internal CursorReturn(int id, float x, float y) { Id = id; X = x; Y = y; }
    }
    internal sealed class NgCursor
    {
        internal float X { get; private set; }
        internal float Y { get; private set; } = .5f;
        internal int? Preview { get; private set; }
        internal int NearbyCount => _near.Count;
        private readonly List<CursorReturn> _near = new List<CursorReturn>();
        private double _held;
        internal void Reset() { X = 0; Y = .5f; Preview = null; _held = 0; _near.Clear(); }
        internal void Set(float x, float y)
        {
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y)) return;
            X = Math.Max(-1, Math.Min(1, x)); Y = Math.Max(-1, Math.Min(1, y)); Preview = null;
        }
        internal void Move(float dx, float dy, float dt, float speed, bool circular)
        {
            if (dx == 0 && dy == 0) { _held = 0; return; }
            dt = Math.Max(0, Math.Min(.1f, dt));
            _held += dt;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length > 1) { dx /= length; dy /= length; }
            float rate = speed * (float)Math.Min(2, 1 + _held);
            Set(X + dx * dt * rate, Y + dy * dt * rate);
            float r = (float)Math.Sqrt(X * X + Y * Y);
            if (circular && r > 1) { X /= r; Y /= r; }
        }
        internal void Resolve(IReadOnlyList<CursorReturn> returns, float radius)
        {
            _near.Clear();
            foreach (CursorReturn r in returns)
                if (Distance(r) <= radius * radius) _near.Add(r);
            _near.Sort((a,b) => { int d = Distance(a).CompareTo(Distance(b)); return d != 0 ? d : a.Id.CompareTo(b.Id); });
            if (Preview.HasValue && _near.Exists(r => r.Id == Preview.Value)) return;
            Preview = _near.Count == 0 ? (int?)null : _near[0].Id;
        }
        internal void CycleNearby()
        {
            if (_near.Count == 0) { Preview = null; return; }
            int index = _near.FindIndex(r => r.Id == Preview);
            Preview = _near[(index + 1) % _near.Count].Id;
        }
        private float Distance(CursorReturn r) => (r.X-X)*(r.X-X)+(r.Y-Y)*(r.Y-Y);
    }
}
