using System;

namespace RDA
{
    // Coordinates are NO global map metres, never Unity floating-origin coordinates.
    internal sealed record GroundPoint(long Id, float East, float Elevation, float North, string Source);
    internal sealed record GroundAssignment(GroundPoint Point, int Station);
    internal sealed class GroundPointState
    {
        private long _serial;
        internal GroundPoint? Current { get; private set; }
        internal GroundAssignment? Assignment { get; private set; }
        internal bool Set(float east, float elevation, float north, string source)
        {
            if (!Finite(east) || !Finite(elevation) || !Finite(north)) return false;
            Current = new GroundPoint(++_serial, east, elevation, north, source);
            // Creating another point never retargets an already assigned weapon.
            return true;
        }
        internal bool Assign(int station)
        { if (Current == null) return false; Assignment = new GroundAssignment(Current, station); return true; }
        internal void Unassign() => Assignment = null;
        internal void Clear() { Current = null; Assignment = null; }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // PPI radial distance is slant range. Solve horizontal distance at a sampled height.
        internal static bool Offset(float x, float y, float range, float headingDeg, float height,
            out float east, out float north)
        {
            east = north = 0;
            if (!Finite(x) || !Finite(y) || !Finite(range) || !Finite(headingDeg) || !Finite(height) || range <= 0) return false;
            double norm = Math.Sqrt(x*x+y*y), slant = norm*range;
            if (norm > 1.00001 || norm < .00001 || slant <= Math.Abs(height)) return false;
            double horizontal = Math.Sqrt(slant*slant-height*height);
            double angle = headingDeg*Math.PI/180, sine = Math.Sin(angle), cosine = Math.Cos(angle);
            east = (float)((x*cosine+y*sine)/norm*horizontal);
            north = (float)((y*cosine-x*sine)/norm*horizontal);
            return Finite(east) && Finite(north);
        }
    }
}
