using System;

namespace RDA
{
    internal enum SurfaceResult { Detected, Invalid, Range, Azimuth, Elevation, WaitingBeam, Budget, TerrainUnknown, Occluded, Weak, Capacity, Count }
    internal sealed class SurfaceSweepClock
    {
        internal double Previous { get; private set; }
        internal double Current { get; private set; }
        internal void Reset() { Previous=Current=0; }
        internal void CompletePass(double elapsed)
        {
            Previous=Current;
            if (SurfaceSearchMath.Finite(elapsed)) Current+=Math.Max(0,Math.Min(.1,elapsed));
        }
    }
    internal static class SurfaceSearchMath
    {
        internal static double Beam(double time,double half,double speed)
        {
            if(!Finite(time) || !Finite(half) || !Finite(speed) || half<=0 || speed<=0) return 0;
            double width=2*half,phase=(time*speed)%(2*width);
            if(phase<0) phase+=2*width;
            return phase<=width ? -half+phase : 3*half-phase;
        }
        // Search for either visit of a triangular sweep during the sampled interval.
        internal static bool Crossed(double before,double now,double bearing,double half,double speed,double beamHalf)
        {
            if(!Finite(before) || !Finite(now) || !Finite(bearing) || !Finite(half) || !Finite(speed) || !Finite(beamHalf) ||
                now<before || half<=0 || speed<=0 || beamHalf<0 || Math.Abs(bearing)>half+beamHalf) return false;
            double period=4*half/speed;
            if(now-before>=period) return true;
            double first=(Math.Max(-half,Math.Min(half,bearing))+half)/speed;
            double second=(3*half-Math.Max(-half,Math.Min(half,bearing)))/speed;
            return Visit(before,now,first,period,beamHalf/speed) || Visit(before,now,second,period,beamHalf/speed);
        }
        private static bool Visit(double before,double now,double phase,double period,double tolerance)
        {
            double visit=phase+Math.Floor((now+tolerance-phase)/period)*period;
            return visit>=before-tolerance && visit<=now+tolerance;
        }
        internal static double Signal(double range,double radius,double depression,double referenceRange)
        {
            if(!Finite(range) || !Finite(radius) || !Finite(depression) || !Finite(referenceRange) || range<=0 || referenceRange<=0 || radius<=0) return 0;
            double area=Math.Max(.15,Math.Min(64,radius*radius/16));
            double grazing=Math.Max(.2,Math.Min(1,Math.Sin(Math.Max(0,depression)*Math.PI/180)*3+.2));
            return area*Math.Pow(referenceRange/Math.Max(100,range),4)*grazing;
        }
        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        internal static float Quantize(float position,float resolution) => !Finite(position) || !Finite(resolution) ? float.NaN :
            (float)(Math.Round(position/Math.Max(1,resolution))*Math.Max(1,resolution));
    }
}
