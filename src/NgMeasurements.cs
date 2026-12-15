using System.Collections.Generic;
using UnityEngine;

namespace RDA
{
    internal static class NgMeasurements
    {
        private sealed class Sample
        {
            internal object Raw = null!;
            internal GlobalPosition Position;
            internal Vector3 Velocity;
            internal string Label = "?", Source = "OWN";
            internal IffRelation Iff;
            internal ContactKind Kind;
            internal float Heading;
        }
        private static readonly NgTrackHistory<Sample> History = new NgTrackHistory<Sample>();
        private static object? _owner;
        private static float _nextLink;
        internal static void SetOwner(object? owner)
        {
            if (ReferenceEquals(_owner, owner)) return;
            _owner = owner; History.Clear(); _nextLink = 0;
        }
        internal static void Observe(object raw)
        {
            if (_owner == null || ReferenceEquals(raw, _owner) || raw is not Unit u || u == null) return;
            float now = Time.timeSinceLevelLoad;
            int id = GameReflect.IdOf(raw);
            if (!History.NeedsUpdate(id, now)) { PerformanceStats.Count(PerfCount.DuplicateMeasurement); return; }
            Record(raw, id, u.GlobalPosition(), WeaponReflect.ReadVelocity(raw), now, "OWN");
        }
        private static void Record(object raw, int id, GlobalPosition position, Vector3 velocity, float time, string source)
        {
            var sample = new Sample { Raw = raw, Position = position, Velocity = velocity,
                Label = GameReflect.LabelOf(raw), Source = source, Iff = GameReflect.CompareIff(_owner, raw),
                Kind = GameReflect.KindOf(raw), Heading = source == "DL" ? 0 : GameReflect.HeadingDeg(raw) };
            if (History.Observe(id, time, sample)) PerformanceStats.Count(PerfCount.Measurements);
        }
        internal static void Snapshot(ContactProvider own, List<RadarContact> into)
        {
            float now = Time.timeSinceLevelLoad;
            int expired = History.Prune(now, NgConfig.CoastSeconds.Value);
            for (int i = 0; i < expired; i++) PerformanceStats.Count(PerfCount.TrackExpired);
            if (now >= _nextLink)
            {
                _nextLink = now + .25f;
                // Exact native faction reports. Their time, position and identity are authoritative;
                // never call Observe or refresh lastSpottedTime from selection or display refresh.
                if (Config.UseVanillaDatalink.Value && _owner is Aircraft aircraft && aircraft.NetworkHQ != null)
                {
                    int visited = 0;
                    foreach (TrackingInfo info in aircraft.NetworkHQ.trackingDatabase.Values)
                    {
                        if (++visited > 4096) break;
                        float age = now - info.lastSpottedTime;
                        if (age < 0 || age >= Mathf.Min(4f, Config.DatalinkFreshSec.Value) || !info.TryGetUnit(out Unit unit) || unit == null) continue;
                        if (unit.NetworkHQ == aircraft.NetworkHQ) continue;
                        int id = GameReflect.IdOf(unit);
                        if (!History.NeedsUpdate(id, info.lastSpottedTime)) continue;
                        // Native reports contain position, not measured velocity. Do not read a
                        // remotely linked unit's live velocity/position to manufacture telemetry.
                        Record(unit, id, info.lastKnownPosition, Vector3.zero, info.lastSpottedTime, "DL");
                    }
                }
            }
            foreach (var entry in History.Entries)
            {
                Sample s = entry.Value;
                if (s.Raw is UnityEngine.Object obj && obj == null) continue;
                float age = Mathf.Max(0, now - (float)entry.Time);
                float freshness = s.Source == "DL" ? Mathf.Min(4, Config.DatalinkFreshSec.Value) : Config.SensorMemorySeconds.Value;
                TrackFreshness state = NgTrackHistory<Sample>.State(now, entry.Time,
                    Mathf.Min(freshness, NgConfig.FreshSeconds.Value), NgConfig.CoastSeconds.Value);
                if (state == TrackFreshness.Lost) continue;
                // Stored global coordinates survive floating-origin moves. Extrapolate only
                // the last observed velocity; never consult the live transform while coasting.
                GlobalPosition global = s.Position + s.Velocity * age;
                Vector3 world = global.ToLocalPosition();
                Vector3 delta = world - own.OwnshipPosition;
                float range = delta.magnitude;
                if (range < 1) continue;
                float bearing = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                into.Add(new RadarContact { Id = entry.Id, Raw = s.Raw, Label = s.Label, Source = s.Source,
                    WorldPosition = world, MapPosition = global, MeasuredVelocity = s.Velocity, RangeMeters = range, AbsoluteBearingDeg = bearing,
                    AzimuthDeg = ContactProvider.Normalize180(bearing - own.OwnshipHeadingDeg),
                    ElevationDeg = Mathf.Asin(Mathf.Clamp(delta.y / range, -1, 1)) * Mathf.Rad2Deg,
                    AltitudeMeters = global.y, HeadingDeg = s.Heading, SpeedMps = s.Velocity.magnitude,
                    ClosingSpeedMps = Vector3.Dot(own.OwnshipVelocity - s.Velocity, delta / range),
                    AspectDeg = Mathf.Abs(ContactProvider.Normalize180(bearing + 180 - s.Heading)),
                    Iff = s.Iff, Kind = s.Kind, FromDatalink = s.Source == "DL", TrackAgeSec = age,
                    PositionQuality = state == TrackFreshness.Fresh ? PositionQuality.Fresh : PositionQuality.Coast });
            }
        }
    }
}
