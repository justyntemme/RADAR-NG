using System;

namespace RDA
{
    internal static class CockpitScopeMath
    {
        internal static bool Ppi(float rangeMeters, float displayRangeMeters, float bearingDegrees,
            out float x, out float y)
        {
            x = y = 0f;
            if (!Finite(rangeMeters) || !Finite(displayRangeMeters) || !Finite(bearingDegrees) ||
                displayRangeMeters <= 0f || rangeMeters < 0f || rangeMeters > displayRangeMeters) return false;
            double angle = bearingDegrees * Math.PI / 180.0;
            float fraction = rangeMeters / displayRangeMeters;
            x = (float)Math.Sin(angle) * fraction;
            y = (float)Math.Cos(angle) * fraction;
            return true;
        }

        internal static bool AirWithinFilter(float rangeMeters, float optionalCapKm) =>
            optionalCapKm <= 0f || rangeMeters <= optionalCapKm * 1000f;

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
