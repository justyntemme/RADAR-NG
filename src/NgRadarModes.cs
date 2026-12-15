using System;

namespace RDA
{
    internal enum RadarDomain { Air, Surface }
    // Keep legacy numeric values: digit/HOTAS bindings continue to address the same modes.
    internal enum RadarMode { Standby, SrcRws, Tws, Acm, Trk }
    internal enum ContactKind { Unknown, Air, Ground, Naval, Missile }

    // NG display/acquisition policy only. Never controls native emissions or detection.
    internal sealed class NgRadarModes
    {
        private static readonly RadarMode[] AirModes = { RadarMode.Standby, RadarMode.SrcRws, RadarMode.Tws, RadarMode.Acm, RadarMode.Trk };
        private static readonly RadarMode[] SurfaceModes = { RadarMode.Standby, RadarMode.SrcRws, RadarMode.Trk };
        private RadarMode _air = RadarMode.SrcRws, _surface = RadarMode.SrcRws;
        internal RadarDomain Domain { get; private set; }
        internal RadarMode Mode => Domain == RadarDomain.Air ? _air : _surface;
        internal int Revision { get; private set; }
        internal int WidthStep { get; private set; } = 2;
        internal float WidthFraction => WidthStep == 0 ? .25f : WidthStep == 1 ? .5f : 1f;
        internal void StepWidth(int direction, bool cycle = false)
        {
            if (Mode == RadarMode.Standby || Mode == RadarMode.Acm || Mode == RadarMode.Trk || direction == 0) return;
            int next=WidthStep+Math.Sign(direction);
            WidthStep=cycle ? (next+3)%3 : Math.Max(0,Math.Min(2,next));
        }
        internal string DomainLabel => Domain == RadarDomain.Air ? "A/A" : "A/G";
        internal bool SetDomain(RadarDomain domain)
        {
            if ((domain != RadarDomain.Air && domain != RadarDomain.Surface) || domain == Domain) return false;
            Domain = domain; Revision++; return true;
        }
        internal bool Supports(RadarMode mode) => Array.IndexOf(Domain == RadarDomain.Air ? AirModes : SurfaceModes, mode) >= 0;
        internal bool SetMode(RadarMode mode)
        {
            if (!Supports(mode) || mode == Mode) return false;
            if (Domain == RadarDomain.Air) _air = mode; else _surface = mode;
            Revision++; return true;
        }
        internal void Cycle(int direction)
        {
            if (direction == 0) return;
            RadarMode[] modes = Domain == RadarDomain.Air ? AirModes : SurfaceModes;
            SetMode(modes[(Array.IndexOf(modes, Mode) + Math.Sign(direction) + modes.Length) % modes.Length]);
        }
        internal void Reset()
        {
            Domain = RadarDomain.Air; _air = _surface = RadarMode.SrcRws; WidthStep=2; Revision++;
        }
        internal bool AcceptsKind(ContactKind kind) => Domain == RadarDomain.Air
            ? kind == ContactKind.Air || kind == ContactKind.Missile
            : kind == ContactKind.Ground || kind == ContactKind.Naval;

        // ACM is a close-range nose-centred display gate, not an automatic native lock.
        // Air profile ACM overrides are legacy surface values; deliberately do not reuse them.
        internal bool Accepts(ContactKind kind, float rangeMeters, float azimuthDeg, float elevationDeg,
            float maxRangeKm, float halfAngleDeg)
        {
            if (!AcceptsKind(kind)) return false;
            if (Domain != RadarDomain.Air || Mode != RadarMode.Acm) return true;
            return rangeMeters >= 0 && rangeMeters <= maxRangeKm * 1000 &&
                Math.Abs(azimuthDeg) <= halfAngleDeg && Math.Abs(elevationDeg) <= halfAngleDeg;
        }
    }
}
