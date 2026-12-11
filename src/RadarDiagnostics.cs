using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

namespace RDA
{
    // Opt-in aggregate observations only. Never creates contacts or changes native results.
    internal static class RadarDiagnostics
    {
        private static object? _owner;
        private static float _nextReport;
        private static int _checks, _passed, _bypassed;
        private static float _nearestCheck = float.PositiveInfinity, _farthestCheck;
        private static float _nearestPass = float.PositiveInfinity, _farthestPass;
        private static float _maxClutter, _farthestContact;
        private static float _minRcs = float.PositiveInfinity, _maxRcs, _maxEcm;
        private static bool _failed;

        internal static void ObserveCheck(float distance, float clutter, bool passed, bool originalRan,
            float rcs, float ecm)
        {
            _checks++;
            if (!originalRan) _bypassed++;
            _nearestCheck = Mathf.Min(_nearestCheck, distance);
            _farthestCheck = Mathf.Max(_farthestCheck, distance);
            _maxClutter = Mathf.Max(_maxClutter, clutter);
            if (!float.IsNaN(rcs)) { _minRcs = Mathf.Min(_minRcs, rcs); _maxRcs = Mathf.Max(_maxRcs, rcs); }
            if (!float.IsNaN(ecm)) _maxEcm = Mathf.Max(_maxEcm, ecm);
            if (!passed) return;
            _passed++;
            _nearestPass = Mathf.Min(_nearestPass, distance);
            _farthestPass = Mathf.Max(_farthestPass, distance);
        }

        internal static void ObserveContact(float distance)
        {
            if (Config.PerformanceDiagnostics.Value) _farthestContact = Mathf.Max(_farthestContact, distance);
        }

        internal static void Tick(ContactProvider? contacts, ModeState? modes)
        {
            object? owner = contacts?.InMission == true ? contacts.Player : null;
            if (!Config.PerformanceDiagnostics.Value || owner == null || modes == null)
            {
                _owner = null;
                Reset();
                return;
            }
            if (!ReferenceEquals(owner, _owner))
            {
                _owner = owner;
                _failed = false;
                Reset();
                _nextReport = Time.unscaledTime + Interval();
            }
            if (_failed || Time.unscaledTime < _nextReport) return;
            _nextReport = Time.unscaledTime + Interval();
            try
            {
                object? radar = contacts!.Radar;
                object? parameters = GameReflect.FindMember(radar?.GetType(), "RadarParameters")?.Get(radar);
                var scanner = GameReflect.FindMember(radar?.GetType(), "scanner")?.Get(radar) as Transform;
                var aircraft = GameReflect.AsComponent(owner);
                float boreOffset = scanner != null && aircraft != null
                    ? Vector3.Angle(scanner.forward, aircraft.transform.forward) : float.NaN;
                var native = GameReflect.FindMember(radar?.GetType(), "detectedTargets")?.Get(radar) as ICollection;
                int mirrored = 0;
                foreach (RadarContact contact in contacts.Contacts)
                    if (contact.Source == "vanilla-targetList") mirrored++;
                Log.Info(string.Format(CultureInfo.InvariantCulture,
                    "[radar-diag] mode={0}/{1} state={2} scaleKm={3:F1} antennaEl={4:F1} scanAz={5:F1} halfFov={6:F1} " +
                    "nativeRangeKm={7:F1} nativeVisualKm={8:F1} scannerBodyOffsetDeg={9:F1} nativeList={10} " +
                    "checks={11} passed={12} bypassed={13} checkKm={14}..{15} passKm={16}..{17} " +
                    "maxClutter={18:F3} preFilterFarKm={19:F1} displayed={20} selectedOnly={21} " +
                    "minSignal={22:F3} maxSignal={23:F3} targetRcs={24:G4}..{25:G4} maxEcm={26:F3} jammed={27}",
                    modes.Mode, modes.Waveform, contacts.RadarState, modes.DisplayRangeKm(), modes.AntennaElevationDeg,
                    modes.EffectiveScanCenterAzimuthDeg(), contacts.EffectiveHalfFovDeg(),
                    GameReflect.ReadFloat(parameters, "maxRange") / 1000f,
                    GameReflect.ReadFloat(radar, "visualRange") / 1000f, boreOffset, native?.Count ?? -1,
                    _checks, _passed, _bypassed, Km(_nearestCheck), Km(_farthestCheck), Km(_nearestPass), Km(_farthestPass),
                    _maxClutter, _farthestContact / 1000f, contacts.Contacts.Count, mirrored,
                    GameReflect.ReadFloat(parameters, "minSignal"), GameReflect.ReadFloat(parameters, "maxSignal"),
                    _minRcs, _maxRcs, _maxEcm,
                    GameReflect.FindMember(radar?.GetType(), "IsJammed")?.Get(radar) ?? "unknown"));
            }
            catch (Exception ex)
            {
                _failed = true;
                Log.Warn("Radar diagnostics unavailable for this aircraft: " + ex.Message);
            }
            finally { Reset(); }
        }

        private static float Interval() => Mathf.Clamp(Config.PerformanceLogIntervalSec.Value, 5f, 60f);
        private static string Km(float value) => float.IsInfinity(value) || float.IsNaN(value) || value <= 0
            ? "n/a" : (value / 1000f).ToString("F1", CultureInfo.InvariantCulture);
        private static void Reset()
        {
            _checks = _passed = _bypassed = 0;
            _nearestCheck = _nearestPass = float.PositiveInfinity;
            _minRcs = float.PositiveInfinity;
            _maxRcs = _maxEcm = 0;
            _farthestCheck = _farthestPass = _maxClutter = _farthestContact = 0;
        }
    }
}
