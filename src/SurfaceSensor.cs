using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;

namespace RDA
{
    // M1 is an approximate, local surface search sensor, not an addition to the native
    // faction database. No scene discovery, native DetectTarget calls or live-track updates.
    internal sealed class SurfaceSensor
    {
        private sealed class Measurement
        {
            internal Unit Unit = null!;
            internal GlobalPosition Position;
        }
        internal static SurfaceSensor? Current;
        private static readonly FieldInfo? Power = typeof(Radar).GetField("powerRatio", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly ContactProvider _contacts;
        private readonly ModeState _modes;
        private readonly NgTrackHistory<Measurement> _tracks = new NgTrackHistory<Measurement>(256);
        private readonly Dictionary<int,int> _reported = new Dictionary<int,int>();
        private readonly SurfaceWorkBudget _work = new SurfaceWorkBudget();
        private readonly SurfaceSweepClock _sweep = new SurfaceSweepClock();
        private readonly SurfaceDiagnostics _diag = new SurfaceDiagnostics();
        private Aircraft? _owner;
        private Radar? _radar;
        private float _nextPower, _power, _nextPrune, _lastPass;
        private int _index, _session;
        private bool _failed;
        private long _started;
        internal bool Scanning { get; private set; }
        internal float BeamAzimuth { get; private set; }
        internal float Elevation { get; private set; }
        internal float Range { get; private set; }
        internal string State { get; private set; } = "IDLE";
        internal SurfaceSensor(ContactProvider contacts, ModeState modes)
        { _contacts=contacts; _modes=modes; Current=this; }

        internal void Tick()
        {
            Aircraft? owner=_contacts.Player as Aircraft;
            if (!ReferenceEquals(owner,_owner))
            {
                _owner=owner; _radar=null; _tracks.Clear(); _index=0; _session++;
                _sweep.Reset(); _lastPass=Time.timeSinceLevelLoad; _nextPrune=_nextPower=0; _failed=false;
            }
            Scanning=false;
            if (owner==null || !_contacts.InAircraft) { State="NO_AIRCRAFT"; return; }
            if (_modes.NgModes.Domain!=RadarDomain.Surface) { State="AIR_PAGE"; _lastPass=Time.timeSinceLevelLoad; return; }
            _started=Stopwatch.GetTimestamp();
            _work.Begin(SurfaceConfig.BudgetMs.Value,SurfaceConfig.RayBudget.Value);
            _diag.Queries=0;
            bool yielded=false;
            float now=Time.timeSinceLevelLoad;
            try
            {
                if (_failed) { State="FAULT_DISABLED"; return; }
                if (!SurfaceConfig.Enabled.Value || !NgConfig.Manual.Value) { State="DISABLED"; _tracks.Clear(); return; }
                if (GameManager.gameState!=GameState.SinglePlayer || !owner.LocalSim) { State="SINGLEPLAYER_ONLY"; return; }
                if (Time.timeScale<=0) { State="PAUSED"; return; }
                if (_modes.Mode!=RadarMode.SrcRws) { State="SEARCH_REQUIRED"; return; }
                Radar? radar=_contacts.Radar as Radar;
                if (radar==null || radar.GetAttachedUnit()!=owner || !radar.IsOperational() || !radar.activated || owner.disabled)
                { State="RADAR_OFF"; return; }
                if (!ReferenceEquals(radar,_radar)) { _radar=radar; _nextPower=0; }
                if (now>=_nextPower)
                {
                    _nextPower=now+.25f;
                    _power=Power?.GetValue(radar) is float power ? power : 0;
                }
                if (!(_power>=.95f)) { State=Power==null?"POWER_UNKNOWN":"NO_POWER"; return; }
                if (radar.IsJammed()) { State="JAMMED"; return; }
                Transform scanner=radar.GetScanPoint();
                if (scanner==null) { State="NO_SCANNER"; return; }
                Range=Mathf.Min(SurfaceConfig.MaxRangeKm.Value*1000,radar.GetRadarRange());
                float half=_contacts.EffectiveHalfFovDeg();
                if (!(Range>0 && half>0)) { State="NO_ENVELOPE"; return; }
                float speed=SurfaceConfig.SweepSpeed.Value;
                BeamAzimuth=(float)SurfaceSearchMath.Beam(_sweep.Current,half,speed);
                // Broad vertical search fan; AUTO uses the native height-above-ground reading
                // at a representative search distance, not hidden target positions.
                Elevation=_modes.ElevAuto ? -Mathf.Clamp(Mathf.Atan2(Mathf.Max(0,owner.radarAlt),
                    Mathf.Max(1000,Mathf.Min(Range,_modes.DisplayRangeKm()*1000)*.65f))*Mathf.Rad2Deg,2,60)
                    : _modes.AntennaElevationDeg;
                Scanning=true; State="SEARCH";
                if (now>=_nextPrune) { _tracks.Prune(now,NgConfig.CoastSeconds.Value); _nextPrune=now+.5f; }
                var registry=UnitRegistry.allUnits;
                int count=registry.Count, limit=Math.Min(count,64);
                for (int visited=0;visited<limit;visited++)
                {
                    if (!_work.TryEntry(Elapsed())) { yielded=true; break; }
                    if (_index>=count)
                    {
                        _index=0; _diag.Pass(now-_lastPass);
                        // Keep the beam stationary until all registry entries had their turn.
                        // Busy scenes slow the actual displayed scan, without skipping targets
                        // or accumulating debt for a later frame.
                        _sweep.CompletePass(now-_lastPass); _lastPass=now;
                        BeamAzimuth=(float)SurfaceSearchMath.Beam(_sweep.Current,half,speed);
                    }
                    Unit unit=registry[_index++];
                    _diag.Visited++;
                    if (unit==null || unit.disabled || unit==owner || (unit is not GroundVehicle && unit is not Building)) continue;
                    Examine(unit,scanner,now,half,speed);
                }
            }
            catch (Exception ex)
            {
                _failed=true; Scanning=false; State="FAULT_DISABLED";
                Log.Warn("Surface M1 disabled for this aircraft after error: "+ex.Message);
            }
            finally
            {
                if (!Scanning) _lastPass=now;
                _diag.Queries=_work.Queries;
                _diag.Frame(Elapsed(),yielded || _work.Yielded,Time.unscaledDeltaTime);
                _diag.Tick(Time.unscaledTime,State,_session,UnitRegistry.allUnits.Count,_tracks.Count,
                    _contacts.EffectiveHalfFovDeg(),Range,Elevation,owner);
            }
        }

        private double Elapsed() => (Stopwatch.GetTimestamp()-_started)*1000.0/Stopwatch.Frequency;
        private void Examine(Unit unit,Transform scanner,float now,float half,float speed)
        {
            Vector3 target=unit.transform.position;
            if (unit.definition!=null) target+=Vector3.up*Mathf.Max(0,unit.definition.height*.4f);
            Vector3 delta=target-scanner.position;
            float range=delta.magnitude;
            if (!(range>=100 && range<=Range)) { _diag.Count(SurfaceResult.Range); return; }
            float bearing=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            float az=ContactProvider.Normalize180(bearing-_contacts.OwnshipHeadingDeg-_modes.EffectiveScanCenterAzimuthDeg());
            if (Mathf.Abs(az)>half || Vector3.Angle(scanner.forward,delta)>_contacts.HardwareHalfFovDeg)
            { _diag.Count(SurfaceResult.Azimuth); return; }
            float el=Mathf.Asin(Mathf.Clamp(delta.y/range,-1,1))*Mathf.Rad2Deg;
            if (Mathf.Abs(el-Elevation)>10) { _diag.Count(SurfaceResult.Elevation); return; }
            if (!SurfaceSearchMath.Crossed(_sweep.Previous,_sweep.Current,az,half,speed,1.5))
            { _diag.Count(SurfaceResult.WaitingBeam); return; }
            double signal=SurfaceSearchMath.Signal(range,unit.maxRadius,-el,SurfaceConfig.ReferenceRangeKm.Value*1000);
            if (signal<1) { Result(SurfaceResult.Weak,unit,range,az,el,signal,"generic_signal"); return; }
            // Evidence that geometry exists along this path. These sparse probes are a
            // conservative M1 guard, not proof that every intervening terrain tile is loaded.
            for (int sample=1;sample<=3;sample++)
            {
                if (!_work.TryQuery(Elapsed())) { _diag.Count(SurfaceResult.Budget); return; }
                float fraction=sample==3?1:sample*.33f;
                Vector3 probe=Vector3.Lerp(scanner.position,target,fraction)+Vector3.up*3000;
                if (!Physics.Raycast(probe,Vector3.down,out _,Mathf.Max(6000,probe.ToGlobalPosition().y+1000),
                    PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                { Result(SurfaceResult.TerrainUnknown,unit,range,az,el,signal,"coverage_missing"); return; }
            }
            if (!_work.TryQuery(Elapsed())) { _diag.Count(SurfaceResult.Budget); return; }
            if (Physics.Raycast(scanner.position,delta/range,out RaycastHit obstruction,range,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore) &&
                obstruction.distance<range-Mathf.Max(2,unit.maxRadius*1.5f))
            { Result(SurfaceResult.Occluded,unit,range,az,el,signal,"static_obstruction"); return; }
            // Position stays at the last measurement between sweeps. No omniscient velocity,
            // identity or faction; the point is suitable for explicit coordinate designation.
            GlobalPosition global=unit.GlobalPosition();
            float resolution=Mathf.Clamp(range*.001f,5,50);
            global=new GlobalPosition(SurfaceSearchMath.Quantize(global.x,resolution),global.y,
                SurfaceSearchMath.Quantize(global.z,resolution));
            int id=GameReflect.IdOf(unit);
            if (!_tracks.NeedsUpdate(id,now)) return;
            bool accepted=_tracks.Observe(id,now,new Measurement { Unit=unit,Position=global });
            Result(accepted?SurfaceResult.Detected:SurfaceResult.Capacity,unit,range,az,el,signal,"GENERIC_M1");
        }
        private void Result(SurfaceResult result,Unit unit,float range,float az,float el,double signal,string evidence) =>
            _diag.Result(result,unit.GetInstanceID(),unit is Building?"building":"vehicle",range,az,el,signal,evidence);

        internal void Append(List<RadarContact> output)
        {
            if (!SurfaceConfig.Enabled.Value || _modes.NgModes.Domain!=RadarDomain.Surface || _owner==null ||
                !ReferenceEquals(_contacts.Player,_owner)) return;
            if (SurfaceConfig.OwnOnly.Value) output.Clear(); // this presentation only, never native datalink
            _reported.Clear();
            for (int i=0;i<output.Count;i++) _reported[output[i].Id]=i;
            float now=Time.timeSinceLevelLoad;
            foreach (var entry in _tracks.Entries)
            {
                var freshness=NgTrackHistory<Measurement>.State(now,entry.Time,NgConfig.FreshSeconds.Value,NgConfig.CoastSeconds.Value);
                if (freshness==TrackFreshness.Lost) continue;
                bool existing=_reported.TryGetValue(entry.Id,out int index);
                if (existing && (output[index].PositionQuality==PositionQuality.Fresh || freshness!=TrackFreshness.Fresh)) continue;
                Measurement m=entry.Value;
                if (m.Unit==null) continue;
                Vector3 world=m.Position.ToLocalPosition(), delta=world-_contacts.OwnshipPosition;
                float range=delta.magnitude;
                if (range<1) continue;
                float bearing=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                var contact=new RadarContact { Id=entry.Id,Raw=m.Unit,Label="SURFACE",Source="SURF",
                    Kind=ContactKind.Ground,Iff=IffRelation.Unknown,MapPosition=m.Position,WorldPosition=world,
                    RangeMeters=range,AbsoluteBearingDeg=bearing,
                    AzimuthDeg=ContactProvider.Normalize180(bearing-_contacts.OwnshipHeadingDeg),
                    ElevationDeg=Mathf.Asin(Mathf.Clamp(delta.y/range,-1,1))*Mathf.Rad2Deg,
                    AltitudeMeters=m.Position.y,TrackAgeSec=now-(float)entry.Time,
                    PositionQuality=freshness==TrackFreshness.Fresh?PositionQuality.Fresh:PositionQuality.Coast };
                if (existing) output[index]=contact; else output.Add(contact);
            }
        }
        internal static bool CanPoint(RadarContact? contact) => contact!=null && contact.Source=="SURF" &&
            contact.PositionQuality==PositionQuality.Fresh && contact.MapPosition.HasValue;
        internal void Dispose() { _tracks.Clear(); if (Current==this) Current=null; }
    }
}
