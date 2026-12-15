using System;
using RDA;

internal static class SurfaceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        check(SurfaceSearchMath.Beam(0,60,30)==-60 && SurfaceSearchMath.Beam(2,60,30)==0 &&
            SurfaceSearchMath.Beam(4,60,30)==60 && SurfaceSearchMath.Beam(6,60,30)==0,
            "Surface beam traverses and returns without wrap teleportation");
        check(SurfaceSearchMath.Crossed(1.99,2.01,0,60,30,1.5) && SurfaceSearchMath.Crossed(5.99,6.01,0,60,30,1.5),
            "A target can be measured on both directions of a sweep");
        check(!SurfaceSearchMath.Crossed(0,.1,0,60,30,1.5),"Surface measurements cannot precede beam arrival");
        check(!SurfaceSearchMath.Crossed(0,20,70,60,30,1.5),"Long stalls cannot invent out-of-sector hits");
        check(SurfaceSearchMath.Crossed(.99,1.01,0,30,30,1.5),"Narrowing sector improves actual scan revisit");
        check(!SurfaceSearchMath.Crossed(2,1,0,60,30,1.5) &&
            !SurfaceSearchMath.Crossed(0,1,double.NaN,60,30,1.5) &&
            !SurfaceSearchMath.Crossed(0,1,0,60,double.PositiveInfinity,1.5),"Invalid scan intervals and coordinates fail closed");
        double near=SurfaceSearchMath.Signal(10000,4,20,20000),far=SurfaceSearchMath.Signal(20000,4,20,20000);
        check(Math.Abs(near/far-16)<.001,"Surface power falls as range to the fourth power");
        check(SurfaceSearchMath.Signal(20000,8,20,20000)>far,"Generic model distinguishes larger reflectors");
        check(SurfaceSearchMath.Signal(20000,4,1,20000)<far,"Low grazing angle degrades generic return power");
        check(SurfaceSearchMath.Signal(double.NaN,4,20,20000)==0,"Nonfinite geometry cannot pass the signal gate");
        check(SurfaceSearchMath.Quantize(-1234,20)==-1240,"Measurement quantization supports negative world coordinates");
        var sweep=new SurfaceSweepClock(); sweep.CompletePass(.02); sweep.CompletePass(3);
        check(Math.Abs(sweep.Current-.12)<.0001 && Math.Abs(sweep.Previous-.02)<.0001,
            "A dense registry or stalled frame slows beam progression without catch-up work");
        sweep.CompletePass(double.NaN);
        check(Math.Abs(sweep.Current-.12)<.0001,"Invalid sweep timing cannot poison the beam clock");
        var work=new SurfaceWorkBudget(); work.Begin(.75,16);
        int entries=0; while(work.TryEntry(.1)) entries++;
        check(entries==64 && work.Yielded,"Huge registries cannot exceed 64 entries in one frame");
        work.Begin(.75,16); int rays=0; while(work.TryQuery(.1)) rays++;
        check(rays==16 && work.Yielded,"Physics queries have a hard per-frame limit independent of CPU timing");
        work.Begin(.75,16);
        check(work.TryQuery(.7) && !work.TryQuery(1.1) && !work.TryEntry(1.1),
            "One slow physics call stops further work even before count limits");
        work.Begin(.75,16);
        check(work.TryEntry(0) && work.Entries==1 && work.Queries==0 && !work.Yielded,
            "Next frame starts with a fresh budget rather than repaying scan debt");
        work.Begin(double.NaN,16); check(!work.TryEntry(0),"Invalid budget cannot create an unbounded workload");
        work.Begin(.75,4); work.TryQuery(.1);
        check(!work.TryEntry(.1),"New candidate does not start without enough queries for terrain and LOS");
        var history=new NgTrackHistory<object>(2); var p=new object();
        history.Observe(1,1,p); history.Observe(2,1,p);
        check(!history.Observe(3,1,p) && history.Observe(1,2,p),"Full surface history accepts refreshes but bounds new track memory");
        check(NgTrackHistory<object>.State(7,2,4.5,12)==TrackFreshness.Coast &&
            history.Prune(15,12)==2,"Missed beam visits coast and expire without live-position refresh");
    }
}
