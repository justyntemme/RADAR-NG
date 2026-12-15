using System;
using System.Collections.Generic;
using RDA;

internal static class Program
{
    private static int _checks;
    private static void CheckRadarDomains()
    {
        var modes = new NgRadarModes();
        Check(modes.Domain == RadarDomain.Air && modes.Mode == RadarMode.SrcRws, "New aircraft starts in A/A search");
        Check(modes.AcceptsKind(ContactKind.Air) && modes.AcceptsKind(ContactKind.Missile), "Air search includes aircraft and missiles");
        Check(!modes.AcceptsKind(ContactKind.Ground) && !modes.AcceptsKind(ContactKind.Naval) && !modes.AcceptsKind(ContactKind.Unknown), "Air page excludes surface and unclassified types");
        modes.SetMode(RadarMode.Tws);
        modes.SetDomain(RadarDomain.Surface);
        Check(modes.Mode == RadarMode.SrcRws, "First A/G visit uses surface search, not inherited air TWS");
        Check(modes.AcceptsKind(ContactKind.Ground) && modes.AcceptsKind(ContactKind.Naval), "Surface search includes ground and ships");
        Check(!modes.AcceptsKind(ContactKind.Air) && !modes.AcceptsKind(ContactKind.Missile) && !modes.AcceptsKind(ContactKind.Unknown), "A/G cannot include selected aircraft or unknown types");
        int revision = modes.Revision;
        Check(!modes.SetMode(RadarMode.Acm) && !modes.SetMode(RadarMode.Tws) && modes.Revision == revision, "Air-only shortcuts cannot switch A/G into ACM or TWS");
        Check(!modes.SetMode((RadarMode)99) && !modes.SetDomain((RadarDomain)99), "Invalid mode/domain rejected without a state change");
        modes.Cycle(1); Check(modes.Mode == RadarMode.Trk, "A/G cycle skips unavailable air modes");
        modes.Cycle(1); Check(modes.Mode == RadarMode.Standby, "A/G cycle includes standby");
        modes.Cycle(-1); Check(modes.Mode == RadarMode.Trk, "Reverse A/G cycle is supported");
        modes.SetDomain(RadarDomain.Air); Check(modes.Mode == RadarMode.Tws, "Returning to A/A restores its search mode");
        modes.Cycle(1); Check(modes.Mode == RadarMode.Acm, "ACM remains an air-mode choice");
        Check(modes.Accepts(ContactKind.Air, 10000, 10, -10, 10, 10), "ACM includes close boresight boundary");
        Check(!modes.Accepts(ContactKind.Air, 10001, 0, 0, 10, 10), "ACM rejects distant air returns even if selected");
        Check(!modes.Accepts(ContactKind.Air, 5000, 10.1f, 0, 10, 10) &&
            !modes.Accepts(ContactKind.Air, 5000, 0, -10.1f, 10, 10), "ACM enforces both azimuth and elevation gates");
        Check(!modes.Accepts(ContactKind.Air, 9000, 0, 0, 8, 10), "ACM gate honours shorter aircraft envelope");
        Check(!modes.Accepts(ContactKind.Ground, 1000, 0, 0, 10, 10), "ACM cannot designate a surface target");
        Check(!modes.Accepts(ContactKind.Air, float.NaN, 0, 0, 10, 10) &&
            !modes.Accepts(ContactKind.Air, 1000, float.NaN, 0, 10, 10), "Invalid ACM coordinates rejected");
        modes.SetMode(RadarMode.SrcRws);
        Check(modes.Accepts(ContactKind.Air, 96000, 35, 15, 10, 10), "Air search does not impose an artificial BVR cutoff on confirmed tracks");
        modes.SetDomain(RadarDomain.Surface);
        Check(modes.Mode == RadarMode.Trk, "A/G retains its own mode on return");
        Check(modes.Accepts(ContactKind.Ground, 35000, 25, -45, 10, 10), "Surface search does not apply the old altitude-band exclusion");

        var selected = new List<int> { 11, 22 };
        var cycle = new NgSelectionCycle(); cycle.Reconcile(selected);
        Check(cycle.Next(11, id => modes.AcceptsKind(id == 11 ? ContactKind.Air : ContactKind.Ground)) == 22,
            "A/G primary cycling chooses a retained surface selection");
        modes.SetDomain(RadarDomain.Air);
        Check(cycle.Next(22, id => modes.AcceptsKind(id == 11 ? ContactKind.Air : ContactKind.Ground)) == 11,
            "Returning to A/A allows the original selected aircraft");
        revision = modes.Revision;
        Check(!modes.SetDomain(RadarDomain.Air) && !modes.SetMode(modes.Mode) && modes.Revision == revision,
            "Repeated mode/domain commands do not invalidate input");
        modes.SetMode(RadarMode.Acm); modes.Reset();
        Check(modes.Domain == RadarDomain.Air && modes.Mode == RadarMode.SrcRws && modes.Revision > revision,
            "Aircraft lifecycle resets domain, mode memory and stale-input revision");
        modes.SetDomain(RadarDomain.Surface); Check(modes.Mode == RadarMode.SrcRws, "Aircraft reset also clears remembered surface mode");
    }
    private static void Check(bool result, string name)
    {
        if (!result) throw new Exception(name);
        _checks++;
    }

    // A conservative point-sampling model of a reduced cockpit texture. This is
    // not a Unity/GPU test; it catches thin-stroke coverage loss at subpixel phases.
    private static int CursorPixels(bool legacy, double scale, double phaseX, double phaseY)
    {
        int pixels = 0;
        for (int y=-10; y<=10; y++) for (int x=-10; x<=10; x++)
        {
            double px=(x+.5-phaseX)/scale, py=(y+.5-phaseY)/scale;
            int count=legacy ? 2 : NgCursorGlyph.StrokeCount;
            for (int i=0; i<count; i++)
            {
                CursorStroke r=legacy ? new CursorStroke(i==0 ? -5.5f : 4.5f,-4,1,8) : NgCursorGlyph.Stroke(i);
                if (px>=r.X && px<r.X+r.Width && py>=r.Y && py<r.Y+r.Height)
                { pixels++; break; }
            }
        }
        return pixels;
    }

    private static void CheckCursorDrawing()
    {
        Check(CursorPixels(true,.5,.5,0)==0,
            "Legacy cockpit hairlines can disappear between samples at half resolution");
        Check(CursorPixels(false,.5,.5,0)>0,
            "Thicker capped cursor retains coverage at the legacy disappearing position");
        foreach (double scale in new[]{.4,.5,.75,1.0,1.5})
        {
            bool visible=true;
            for (int y=0; y<16; y++) for (int x=0; x<16; x++)
                visible &= CursorPixels(false,scale,x/16.0,y/16.0)>0;
            Check(visible,"Cursor visible across 256 subpixel phases at scale " + scale);
        }
        bool centerClear=true, outlinesCover=true;
        for (int i=0; i<NgCursorGlyph.StrokeCount; i++)
        {
            CursorStroke r=NgCursorGlyph.Stroke(i), o=r.Expand(NgCursorGlyph.Outline);
            centerClear &= !(o.X<=0 && o.X+o.Width>=0 && o.Y<=0 && o.Y+o.Height>=0);
            outlinesCover &= o.X<r.X && o.Y<r.Y && o.X+o.Width>r.X+r.Width && o.Y+o.Height>r.Y+r.Height;
        }
        Check(centerClear,"Reticle and outline leave the actual selection point visible");
        Check(outlinesCover,"Dark outline fully surrounds every bright cursor stroke");
        foreach (float radius in new[]{24f,60f,83f,180f})
        {
            bool visible=true;
            float extent=radius/.92f;
            for (int degrees=0; degrees<360; degrees++)
            {
                float cx=(float)Math.Sin(degrees*Math.PI/180)*radius;
                float cy=(float)Math.Cos(degrees*Math.PI/180)*radius;
                int strokes=0;
                for (int i=0;i<NgCursorGlyph.StrokeCount;i++)
                {
                    CursorStroke r=NgCursorGlyph.Stroke(i);
                    if (Math.Min(extent,cx+r.X+r.Width)>Math.Max(-extent,cx+r.X) &&
                        Math.Min(extent,cy+r.Y+r.Height)>Math.Max(-extent,cy+r.Y)) strokes++;
                }
                visible &= strokes>=2;
            }
            Check(visible,"Cursor retains visible strokes around all scope edges at radius " + radius);
        }
        var stationary=new NgCursor(); stationary.Set(.98f,.1f);
        for(int i=0;i<1000;i++) { stationary.Move(0,0,.016f,.55f,true);stationary.Resolve(Array.Empty<CursorReturn>(),.09f); }
        Check(stationary.X==.98f && stationary.Y==.1f && stationary.Preview==null,
            "Stationary cursor remains at outer scope without requiring a return or continued movement");
    }

    private static void CheckNg()
    {
        var history = new NgTrackHistory<string>(2);
        Check(history.Observe(1, 10, "measured at x=1"), "First measurement stored");
        Check(!history.Observe(1, 10, "selected elsewhere"), "Repeated timestamp cannot manufacture a measurement");
        Check(!history.Observe(1, 9, "old report"), "Older datalink cannot overwrite newer own measurement");
        Check(history.Count == 1 && !history.NeedsUpdate(1, 10.01), "Duplicate callbacks deduplicate within sampling interval");
        Check(NgTrackHistory<string>.State(14,10,4.5,12)==TrackFreshness.Fresh, "Native four-second scan remains fresh");
        Check(NgTrackHistory<string>.State(15,10,4.5,12)==TrackFreshness.Coast, "Missed update transitions to coast");
        Check(NgTrackHistory<string>.State(23,10,4.5,12)==TrackFreshness.Lost, "Lost tracks expire");
        Check(NgTrackHistory<string>.State(9,10,4.5,12)==TrackFreshness.Lost, "Level-clock reset cannot resurrect tracks");
        Check(NgTrackHistory<string>.State(double.NaN,10,4.5,12)==TrackFreshness.Lost, "Invalid clocks rejected");
        Check(history.Observe(2,11,"second") && !history.Observe(3,12,"overflow"), "Track storage bounded");
        Check(history.Prune(22.5,12)==1 && history.Count==1, "Only expired identities pruned");
        Check(history.Observe(3,22.5,"new"), "Expiry frees capacity");
        history.Clear(); Check(history.Count==0, "Respawn clears measured history");
        var cursor = new NgCursor();
        var returns = new List<CursorReturn> { new CursorReturn(10,0,.5f), new CursorReturn(11,.01f,.5f), new CursorReturn(12,.8f,.1f) };
        cursor.Resolve(returns,.09f);
        Check(cursor.Preview==10 && cursor.NearbyCount==2, "Cursor finds only nearby rendered returns");
        cursor.CycleNearby(); Check(cursor.Preview==11,"Overlap cycle can choose second formation member");
        returns.Reverse(); cursor.Resolve(returns,.09f);
        Check(cursor.Preview==11, "Refresh/reordering cannot silently steal the preview");
        cursor.Move(0,0,.1f,.5f,true); cursor.Resolve(returns,.09f);
        Check(cursor.Preview==11,"Idle frame retains overlapping preview identity");
        returns.RemoveAll(r=>r.Id==11);cursor.Resolve(returns,.09f);
        Check(cursor.Preview==10,"Disappearing preview resolves to nearby remaining contact");
        cursor.Set(.8f,.1f);cursor.Resolve(returns,.09f);
        Check(cursor.Preview==12,"Deliberate movement picks a different target");
        cursor.Set(-.8f,-.1f);cursor.Resolve(returns,.09f);
        Check(cursor.Preview==null,"Empty scope cannot select a battlefield target");
        for(int i=0;i<100;i++)cursor.Move(1,1,.1f,2,true);
        Check(cursor.X*cursor.X+cursor.Y*cursor.Y<=1.00001f,"Cursor stays inside circular scope");
        float oldX=cursor.X;cursor.Set(float.NaN,0);Check(cursor.X==oldX,"Invalid pointer input ignored");
        cursor.Reset();Check(cursor.Preview==null&&cursor.Y==.5f,"Respawn resets cursor");
        object a=new object(),b=new object(),c=new object();
        var selected=new List<object>{a,b};
        int writes=0;
        Action<object> remove=u=>{writes++;selected.Remove(u);};
        Action<object> add=u=>{writes++;selected.Insert(0,u);};
        Check(NgSelection.Promote(b,2,()=>selected,remove,add)==DesignationResult.Accepted&&selected.Count==2&&selected[1]==a,
            "Promoting an existing secondary preserves every other selection at capacity");
        int saved=writes;
        Check(NgSelection.Promote(b,2,()=>selected,remove,add)==DesignationResult.AlreadyPrimary&&writes==saved,"Repeated designation is idempotent");
        Check(NgSelection.Promote(c,2,()=>selected,remove,add)==DesignationResult.Limit&&writes==saved,"Capacity rejection does not mutate native list");
        Check(NgSelection.Promote(c,3,()=>selected,remove,add)==DesignationResult.Accepted&&selected.Count==3,"New designation adds without clearing old contacts");
        Check(NgSelection.Promote(a,3,()=>selected,u=>{},add)==DesignationResult.Rejected&&selected.Count==3,"Rejected native removal cannot create duplicate target");
        selected.Remove(c);
        Check(NgSelection.Promote(c,3,()=>selected,remove,u=>{})==DesignationResult.Rejected,"Rejected native add is reported honestly");
        var cycle = new NgSelectionCycle();cycle.Reconcile(new[]{1,2,3});
        Check(cycle.Next(1,id=>true)==2,"Cycle chooses second selected track");
        cycle.Reconcile(new[]{2,1,3});
        Check(cycle.Next(2,id=>true)==3,"Primary reorder does not cause two-target ping-pong");
        Check(cycle.Next(3,id=>true)==1,"Cycle wraps through all selected tracks");
        Check(cycle.Next(1,id=>id!=2)==3,"Cycle skips stale or unavailable track");
        cycle.Reconcile(new[]{3,4});
        Check(cycle.Next(3,id=>true)==4,"External native list changes reconciled without writes");
        cycle.Clear();Check(cycle.Next(null,id=>true)==null,"Cycle resets on aircraft switch");
    }

    private static void Main()
    {
        IntegrationChecks.Run(Check);
        GroundPointChecks.Run(Check);
        SurfaceChecks.Run(Check);
        CheckRadarDomains();
        CheckNg();
        CheckCursorDrawing();
        var detections = new List<object>();
        var warnings = new List<object>();
        var failures = new List<string>();
        var a = new FakeAircraft();
        var b = new FakeAircraft();
        var target = new object();
        using var feed = new LocalRadarFeed(typeof(FakeDetector), typeof(FakeRadar), typeof(FakeAircraft),
            detections.Add, warnings.Add, failures.Add);
        var local = new FakeRadar(a);
        var foreign = new FakeRadar(b);
        feed.Detect(local, target, true);
        Check(detections.Count == 0, "No owner: reject detection");
        feed.SetOwner(a);
        feed.Detect(foreign, target, true);
        feed.Detect(new FakeDetector(a), target, true);
        feed.Detect(local, null, true);
        feed.Detect(local, a, true);
        feed.Detect(local, target, false);
        Check(detections.Count == 0, "Reject foreign, visual, null, ownship and skipped-original callbacks");
        feed.Detect(local, target, true);
        Check(detections.Count == 1 && ReferenceEquals(detections[0], target), "Accept confirmed local radar detection");
        Check(feed.OwnsRadar(new FakeRadar(a)), "Accept another radar attached to same local aircraft");
        Check(!feed.OwnsRadar(foreign), "Never infer ownership from scene hierarchy");
        Check(feed.OwnsDetector(new FakeDetector(a)) && !feed.OwnsDetector(new FakeDetector(b)),
            "Visibility accepts own visual sensor ownership without accepting a foreign sensor");
        Check(!feed.OwnsDetector(new object()), "Unrelated objects are not local detectors");

        feed.SetOwner(a);
        Check(a.Subscribers == 1, "Repeated sync does not duplicate event subscription");
        a.KnownRadarWarning();
        b.Emit(new Warning { emitter = target, detected = true });
        Check(warnings.Count == 0, "Queries and other aircraft warnings do not emit RWR events");
        a.Emit(new Warning { emitter = target, detected = true, isTarget = false });
        var received = (Warning)warnings[0];
        Check(ReferenceEquals(received.emitter, target) && received.detected && !received.isTarget,
            "Value-type warning payload preserves emitter and search flags");
        a.Emit(new Warning { emitter = target, detected = false, isTarget = true });
        Check(((Warning)warnings[1]).isTarget, "Preserve actual lock flag without manufacturing it");
        var stale = a.Capture();
        feed.SetOwner(b);
        Check(a.Subscribers == 0 && b.Subscribers == 1, "Aircraft switch detaches old and attaches new event");
        stale?.Invoke(new Warning { detected = true });
        a.Emit(new Warning { detected = true });
        Check(warnings.Count == 2, "Captured old invocation and old aircraft are ignored");
        feed.Detect(local, target, true);
        feed.Detect(foreign, target, true);
        Check(detections.Count == 2, "Ownership follows aircraft switch");
        feed.SetOwner(null);
        b.Emit(new Warning { detected = true });
        Check(b.Subscribers == 0 && warnings.Count == 2, "Leave mission detaches warnings");
        feed.SetOwner(a);
        feed.Dispose();
        Check(a.Subscribers == 0, "Plugin shutdown detaches warnings");
        Check(failures.Count == 0, "Native-shaped event contract attaches without reflection errors");

        var batch = new DetectionBatch(2);
        var first = new EqualObjects();
        var second = new EqualObjects();
        Check(batch.Add(first) == EnqueueResult.Added, "First callback queued");
        for (int i = 0; i < 10000; i++)
            if (batch.Add(first) != EnqueueResult.Duplicate) throw new Exception("Duplicate callback admitted");
        Check(batch.Count == 1, "Ten thousand repeats produce one queued identity");
        Check(batch.Add(second) == EnqueueResult.Added, "Use object identity, not overloaded equality");
        Check(batch.Add(new object()) == EnqueueResult.Full, "Pending memory is bounded");
        var drained = new List<object>();
        batch.DrainTo(drained);
        Check(drained.Count == 2 && batch.Count == 0, "Refresh drains each unique contact once");
        Check(batch.Add(first) == EnqueueResult.Added, "Same target can refresh next cycle");
        batch.Clear();
        batch.DrainTo(drained);
        Check(drained.Count == 0, "Standby/leave clears pending contacts");

        var lines = new List<string>();
        PerformanceStats.Tick(false, 0, 10, .01, "test", lines.Add);
        Check(PerformanceStats.Begin() == 0, "Diagnostics disabled: no timing");
        PerformanceStats.Tick(true, 0, 10, .01, "test", lines.Add);
        PerformanceStats.Count(PerfCount.LocalDetections);
        long start = PerformanceStats.Begin();
        PerformanceStats.End(PerfPhase.Ingestion, start);
        for (int i = 1; i < 10; i++) PerformanceStats.Tick(true, i, 10, .01, "test", lines.Add);
        Check(lines.Count == 0, "No per-frame diagnostic output");
        PerformanceStats.Tick(true, 10, 10, .01, "test", lines.Add);
        Check(lines.Count == 1 && lines[0].Contains("LocalDetections=1") && lines[0].Contains("Ingestion[n=1"),
            "One aggregate reports callback counts and phase samples");
        PerformanceStats.Tick(true, 20, 10, .01, "test", lines.Add);
        Check(lines[1].Contains("LocalDetections=0") && lines[1].Contains("Ingestion[n=0"), "Counters reset between windows");
        PerformanceStats.Tick(false, 21, 10, .01, "test", lines.Add);
        PerformanceStats.Tick(false, 99, 10, .01, "test", lines.Add);
        Check(lines.Count == 2 && PerformanceStats.Begin() == 0, "Disabling diagnostics stops logging and timing");
        Check(CockpitScopeMath.AirWithinFilter(75000, 0), "Default air filter has no hidden 20km cap");
        Check(!CockpitScopeMath.AirWithinFilter(21000, 20), "Explicit shorter air filter still works");
        Check(CockpitScopeMath.AirWithinFilter(20000, 20), "Explicit filter includes its boundary");
        Check(CockpitScopeMath.Ppi(40000, 80000, 0, out float x, out float y) && Math.Abs(x) < .0001 && Math.Abs(y - .5) < .0001,
            "Forward target plots upward at half range");
        Check(CockpitScopeMath.Ppi(40000, 80000, 90, out x, out y) && Math.Abs(x - .5) < .0001 && Math.Abs(y) < .0001,
            "Right target plots right at half range");
        Check(CockpitScopeMath.Ppi(80000, 80000, -90, out x, out y) && Math.Abs(x + 1) < .0001,
            "Left target at maximum range reaches outer ring");
        Check(!CockpitScopeMath.Ppi(81000, 80000, 0, out x, out y), "Out-of-range target is not moved onto the edge");
        Check(!CockpitScopeMath.Ppi(float.NaN, 80000, 0, out x, out y) &&
            !CockpitScopeMath.Ppi(10, 0, 0, out x, out y) &&
            !CockpitScopeMath.Ppi(10, 100, float.PositiveInfinity, out x, out y), "Invalid geometry cannot enter cockpit mesh");
        var native = new NativeRadarAccess(typeof(FakeManager), typeof(FakeAircraft), typeof(FakeRadar), typeof(FakeDetector));
        FakeManager.Current = a;
        Check(ReferenceEquals(native.GetLocalAircraft(), a), "Resolve native out-parameter aircraft, not prefabs");
        a.radar = local;
        Check(ReferenceEquals(native.GetSelectedRadar(a), local), "Use aircraft selected radar");
        local.activated = true;
        local.enabled = false;
        Check(native.ReadState(local) == NativeRadarState.On, "Radar activated despite disabled Unity behaviour");
        local.activated = false;
        local.enabled = true;
        Check(native.ReadState(local) == NativeRadarState.Off, "Radar disarmed despite enabled Unity behaviour");
        a.radar = foreign;
        Check(ReferenceEquals(native.GetSelectedRadar(a), foreign), "Follow native radar replacement");
        local.damaged = true;
        Check(native.ReadState(local) == NativeRadarState.Damaged, "Damaged radar is distinct from switch off");
        a.radar = new FakeDetector(a);
        Check(native.GetSelectedRadar(a) == null && native.ReadState(null) == NativeRadarState.Unavailable,
            "Optical detector is not reported as radar");
        FakeManager.Current = null;
        Check(native.GetLocalAircraft() == null, "Leaving aircraft does not retain an out-parameter reference");
        var evidence = new SensorEvidenceLedger(2);
        var seen = new object();
        var unobserved = new object();
        Check(!evidence.Contains(unobserved, 10, 6), "An arbitrary selection has no sensor evidence");
        evidence.Remember(seen, 10, 6);
        Check(evidence.Contains(seen, 15.9, 6), "Local observation survives between four-second radar scans");
        Check(!evidence.Contains(seen, 16.1, 6), "Unrefreshed evidence expires");
        evidence.Remember(seen, 17, 6);
        Check(evidence.Contains(seen, 22, 6), "A new confirmed observation renews evidence");
        var visible = new List<object>();
        evidence.CopyFresh(visible, 24, 6);
        Check(visible.Count == 0, "Expired evidence cannot be copied into the MFD feed");
        evidence.Remember(unobserved, 24, 6);
        evidence.Remember(target, 25, 6);
        Check(evidence.Count == 2 && evidence.Contains(target, 25, 6), "Full ledger prunes expired entries before admitting a new contact");
        evidence.Remember(new object(), 25, 6);
        Check(evidence.Count == 2, "Evidence history has a fixed bound");
        evidence.Clear();
        Check(!evidence.Contains(target, 25, 6), "Aircraft/faction switch clears old evidence");
        Check(!SensorEvidenceLedger.Fresh(10, 11, 6) && !SensorEvidenceLedger.Fresh(10, double.NaN, 6),
            "Future or invalid timestamps cannot authorize a marker");
        var identityEvidence = new SensorEvidenceLedger();
        var equalA = new EqualObjects(); var equalB = new EqualObjects();
        identityEvidence.Remember(equalA, 10, 6);
        Check(!identityEvidence.Contains(equalB, 11, 6), "Equal-valued objects cannot inherit another unit's detection");
        Check(CockpitScopeMath.Ppi(96000, 160000, 0, out x, out y) && Math.Abs(y - .6f) < .0001f,
            "A valid 96km report fits on a 160km display without changing sensor range");
        Console.WriteLine($"PASS: {_checks} regression checks (including 10,000 repeated callbacks).");
    }
}

internal class FakeDetector
{
    protected object attachedUnit;
    public bool activated;
    public bool enabled;
    public bool damaged;
    public bool IsOperational() => !damaged;
    public FakeDetector(object owner) { attachedUnit = owner; }
}
internal sealed class FakeRadar : FakeDetector { public FakeRadar(object owner) : base(owner) { } }
internal struct Warning { public object? emitter; public bool detected; public bool isTarget; }
internal sealed class FakeAircraft
{
    public FakeDetector? radar;
    public event Action<Warning>? onRadarWarning;
    public int Subscribers => onRadarWarning?.GetInvocationList().Length ?? 0;
    public bool KnownRadarWarning() => false;
    public void Emit(Warning warning) => onRadarWarning?.Invoke(warning);
    public Action<Warning>? Capture() => onRadarWarning;
}
internal sealed class EqualObjects
{
    public override bool Equals(object? obj) => true;
    public override int GetHashCode() => 1;
}
namespace RDA { internal static class Log { internal static void Debug(string message) { } } }

internal static class FakeManager
{
    internal static FakeAircraft? Current;
    public static bool GetLocalAircraft(out FakeAircraft? aircraft) { aircraft = Current; return aircraft != null; }
}
