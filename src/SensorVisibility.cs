using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace RDA
{
    // One eligibility policy for the native HUD/selector and the RADAR presentation.
    // Reads the native faction database; never marks a target as spotted itself.
    internal static class SensorVisibility
    {
        private static readonly SensorEvidenceLedger Local = new SensorEvidenceLedger();
        private static object? _owner, _hq;
        private static MemberHandle? _unitHq, _unitId, _database, _lastSpotted;
        private static bool _ready;
        private static bool _markerStyleFailed;
        private static float _nextPrune;
        internal static bool Active => _ready && _owner != null && Config.SensorBasedMarkers.Value;

        internal static void Apply(Harmony harmony)
        {
            try
            {
                _unitHq = GameReflect.FindMember(GameReflect.Unit, "NetworkHQ");
                _unitId = GameReflect.FindMember(GameReflect.Unit, "persistentID");
                _database = GameReflect.FindMember(GameReflect.FindType("FactionHQ"), "trackingDatabase");
                _lastSpotted = GameReflect.FindMember(GameReflect.FindType("TrackingInfo"), "lastSpottedTime");
                if (_unitHq == null || _unitId == null || _database == null || _lastSpotted == null)
                    throw new MissingMemberException("Native sensor eligibility fields");
                Patch(harmony, "HUDUnitMarker", "UpdatePosition", nameof(MarkerPrefix), nameof(MarkerPostfix));
                Patch(harmony, "TargetListSelector", "CheckExclusions", null, nameof(ExclusionsPostfix));
                Patch(harmony, "CombatHUD", "SelectUnit", nameof(SelectPrefix), null);
                Patch(harmony, "WeaponManager", "AddTargetList", nameof(SelectPrefix), null);
                Patch(harmony, "CombatHUD", "ShowTargetInfo", nameof(TargetInfoPrefix), null);
                Patch(harmony, "CombatHUD", "SetTargetArrow", nameof(TargetArrowPrefix), null);
                _ready = true;
                Log.Info("Sensor-based markers ready: local radar/visual observations or fresh faction datalink; selection is not detection.");
            }
            catch (Exception ex)
            {
                _ready = false; // Any partial hooks are inert, including outside a local cockpit.
                Log.Warn("Sensor-based marker policy unavailable; native behavior retained: " + ex.Message);
            }
        }

        private static void Patch(Harmony h, string typeName, string methodName, string? prefix, string? postfix)
        {
            Type type = GameReflect.FindType(typeName) ?? throw new MissingMemberException(typeName);
            MethodInfo method = AccessTools.DeclaredMethod(type, methodName)
                ?? throw new MissingMethodException(typeName, methodName);
            HarmonyMethod? before = prefix == null ? null : new HarmonyMethod(typeof(SensorVisibility), prefix);
            HarmonyMethod? after = postfix == null ? null : new HarmonyMethod(typeof(SensorVisibility), postfix);
            if (after != null) after.priority = Priority.Last;
            h.Patch(method, prefix: before, postfix: after);
        }

        internal static void SetOwner(object? owner)
        {
            object? hq = owner == null ? null : _unitHq?.Get(owner);
            if (ReferenceEquals(owner, _owner) && ReferenceEquals(hq, _hq)) return;
            _owner = owner; _hq = hq;
            Local.Clear();
            NgMeasurements.SetOwner(owner);
            _nextPrune = 0f;
        }

        internal static void Observe(object detector, object target, bool originalRan)
        {
            if (!originalRan || target == null || !HarmonyHooks.IsLocalDetector(detector)) return;
            if (_ready) Local.Remember(target, Time.timeSinceLevelLoad, Config.SensorMemorySeconds.Value);
            if (NgConfig.Manual.Value)
            {
                long started = PerformanceStats.Begin();
                try { NgMeasurements.Observe(target); }
                finally { PerformanceStats.End(PerfPhase.MeasurementRecord, started); }
            }
        }

        internal static void CopyLocalContacts(List<object> into)
        {
            float now = Time.timeSinceLevelLoad;
            if (now >= _nextPrune) { Local.Prune(now, Config.SensorMemorySeconds.Value); _nextPrune = now + 1f; }
            Local.CopyFresh(into, now, Config.SensorMemorySeconds.Value);
        }

        internal static bool LocallyDetected(object unit) =>
            Local.Contains(unit, Time.timeSinceLevelLoad, Config.SensorMemorySeconds.Value);

        internal static bool Allowed(object? unit)
        {
            if (!Active) return true;
            if (unit == null || (unit is UnityEngine.Object obj && obj == null)) return false;
            if (ReferenceEquals(unit, _owner)) return true;
            object? faction = _unitHq?.Get(unit);
            if (faction != null && ReferenceEquals(faction, _hq)) return true; // Friendly icons are unchanged.
            float now = Time.timeSinceLevelLoad;
            if (Local.Contains(unit, now, Config.SensorMemorySeconds.Value)) return true;
            if (!Config.UseVanillaDatalink.Value || _hq == null) return false;
            if (_database?.Get(_hq) is not IDictionary db) return false;
            object? id = _unitId?.Get(unit);
            if (id == null || !db.Contains(id)) return false;
            object? info = db[id];
            if (info == null || _lastSpotted?.Get(info) is not float spotted) return false;
            // Native TrackingInfo.Observed uses a four-second freshness window.
            return SensorEvidenceLedger.Fresh(now, spotted, Mathf.Min(4f, Config.DatalinkFreshSec.Value));
        }

        private static bool MarkerPrefix(object ___unit, Behaviour ___image)
        {
            if (Allowed(___unit)) return true;
            if (___image != null) ___image.enabled = false;
            return false;
        }
        private static void MarkerPostfix(HUDUnitMarker __instance, object ___unit, Behaviour ___image)
        {
            if (!Allowed(___unit) && ___image != null) ___image.enabled = false;
            if (!_markerStyleFailed && NgConfig.Manual.Value && NgTargeting.Current?.Active == true && Allowed(___unit))
            {
                try
                {
                    bool selected = NgTargeting.Current.IsSelected(GameReflect.IdOf(___unit));
                    if (__instance.selected != selected)
                    {
                        if (selected) __instance.SelectMarker();
                        else __instance.DeselectMarker();
                    }
                }
                catch (Exception ex) { _markerStyleFailed = true; Log.Warn("Native selection styling unavailable: " + ex.Message); }
            }
        }
        private static void ExclusionsPostfix(object __0, ref bool __result)
        { if (!Allowed(__0)) __result = true; }
        private static bool SelectPrefix(object __0, object ___aircraft) =>
            !ReferenceEquals(___aircraft, _owner) || Allowed(__0);
        private static bool TargetInfoPrefix(IList ___targetList, Behaviour ___targetArrow, Behaviour ___targetText, ref bool __result)
        {
            if (!Active || ___targetList.Count == 0 || Allowed(___targetList[0])) return true;
            if (___targetArrow != null) ___targetArrow.enabled = false;
            if (___targetText != null) ___targetText.enabled = false;
            __result = false;
            return false;
        }
        private static void TargetArrowPrefix(IList ___targetList, ref bool __0)
        {
            if (__0 && Active && ___targetList.Count > 0 && !Allowed(___targetList[0])) __0 = false;
        }
    }
}
