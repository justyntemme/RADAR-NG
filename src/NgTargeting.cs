using System;
using System.Collections.Generic;
using UnityEngine;

namespace RDA
{
    // All weapon-list writes originate in explicit pilot actions; Tick only reconciles.
    internal sealed class NgTargeting
    {
        internal static NgTargeting? Current { get; private set; }
        internal readonly NgCursor Cursor = new NgCursor();
        private readonly ContactProvider _contacts;
        private readonly ModeState _modes;
        private readonly List<CursorReturn> _returns = new List<CursorReturn>(256);
        private readonly List<Unit> _selected = new List<Unit>(32);
        private object? _owner;
        private readonly NgSelectionCycle _cycle = new NgSelectionCycle();
        private readonly List<int> _selectedIds = new List<int>(32);
        private string _message = "";
        private float _messageUntil;
        private int _modeRevision = -1;
        internal bool Focused { get; set; } = true;
        internal bool LastOperationSucceeded { get; private set; }
        internal string LastOperationMessage => _message;
        internal bool CanDesignatePreview
        {
            get
            {
                RadarContact? c=Find(Cursor.Preview);
                return c!=null && _modes.AcceptsNgContact(c) && c.PositionQuality==PositionQuality.Fresh &&
                    c.Iff!=IffRelation.Friend && SensorVisibility.Allowed(c.Raw);
            }
        }
        internal int Session { get; private set; }
        internal int ModeRevision => _modes.NgModes.Revision;
        internal int? PrimaryId => _selected.Count == 0 ? (int?)null : GameReflect.IdOf(_selected[0]);
        internal int SelectedCount => _selected.Count;
        internal int Limit => Mathf.Clamp(Mathf.Min(NgConfig.MaxSelections.Value,
            _modes.ActiveProfile.Source == RadarProfileSource.Capacity ? 4 : _modes.ActiveProfile.MaxTracks), 1, 32);
        internal bool Active => NgConfig.Manual.Value && _contacts.InAircraft;
        internal bool CanInput => Active && Focused && Config.ShowWindow.Value && Application.isFocused && Time.timeScale > 0 && !Integration.RadarControls.ModalInputBlocked;
        internal bool Surface => false; // One shared PPI projection for all NG pages.
        internal NgTargeting(ContactProvider contacts, ModeState modes)
        { _contacts = contacts; _modes = modes; Current = this; }

        internal void Tick()
        {
            if (!ReferenceEquals(_owner, _contacts.Player))
            {
                Session++;
                _owner = _contacts.Player; _cycle.Clear(); Cursor.Reset(); _selected.Clear(); _message = "";
                _modes.NgModes.Reset();
            }
            ClearStalePreview();
            Reconcile();
            _returns.Clear();
            if (!Active) { Cursor.Reset(); return; }
            foreach (RadarContact c in _contacts.Contacts)
                if (Project(c, out float x, out float y))
                { _returns.Add(new CursorReturn(c.Id, x, y)); if (_returns.Count >= 256) break; }
            Cursor.Resolve(_returns, .09f);
        }
        private void ClearStalePreview()
        {
            if (_modeRevision == _modes.NgModes.Revision) return;
            _modeRevision = _modes.NgModes.Revision;
            _returns.Clear(); Cursor.Resolve(_returns, .09f);
        }
        internal void ToggleDomain()
        {
            if (!Active || !Application.isFocused || Time.timeScale <= 0) return;
            _modes.ToggleDomain(); ClearStalePreview();
        }
        private void Reconcile()
        {
            _selected.Clear();
            _selectedIds.Clear();
            foreach (object raw in WeaponReflect.EnumerateTargetList(_contacts.Player))
                if (raw is Unit unit && unit != null && !_selected.Contains(unit))
                { _selected.Add(unit); _selectedIds.Add(GameReflect.IdOf(unit)); if (_selected.Count >= 128) break; }
            _cycle.Reconcile(_selectedIds);
        }
        internal RadarContact? Find(int? id)
        {
            if (!id.HasValue) return null;
            foreach (RadarContact c in _contacts.Contacts) if (c.Id == id.Value) return c;
            return _contacts.FindMeasured(id.Value);
        }
        internal bool IsSelected(int id)
        {
            foreach (Unit u in _selected) if (GameReflect.IdOf(u) == id) return true;
            return false;
        }
        internal bool Project(RadarContact c, out float x, out float y)
        {
            x = y = 0;
            if (!_modes.AcceptsNgContact(c)) return false;
            if (_contacts.IsOwnshipOrCrewContact(c) || (c.PdAspectDimmed && !c.Locked)) return false;
            if (_modes.Mode == RadarMode.Standby && !c.FromDatalink) return false;
            float range = Mathf.Max(100, _modes.DisplayRangeKm() * 1000);
            if (Surface)
            {
                if (c.Kind == ContactKind.Air || c.Kind == ContactKind.Missile || !_contacts.PassesAcmAltitudeGate(c)) return false;
                float half = Mathf.Max(1, _contacts.EffectiveHalfFovDeg());
                float bearing = ContactProvider.Normalize180(c.AzimuthDeg - _modes.EffectiveScanCenterAzimuthDeg());
                if (Mathf.Abs(bearing) > half || c.RangeMeters > range) return false;
                x = bearing / half; y = 2 * c.RangeMeters / range - 1; return true;
            }
            return CockpitScopeMath.Ppi(c.RangeMeters, range,
                Config.NorthUp.Value ? c.AbsoluteBearingDeg : c.AzimuthDeg, out x, out y);
        }
        internal void Move(float x, float y, float dt)
        {
            if (!CanInput) return;
            Cursor.Move(x, y, dt, NgConfig.CursorSpeed.Value, !Surface);
            Cursor.Resolve(_returns, .09f);
        }
        internal void Point(float x, float y)
        {
            if (!CanInput) return;
            if (Mathf.Abs(Cursor.X-x) > .002f || Mathf.Abs(Cursor.Y-y) > .002f) Cursor.Set(x, y);
            Cursor.Resolve(_returns, .09f);
        }
        internal void Nearby() { LastOperationSucceeded=CanInput && Cursor.NearbyCount>0; if (LastOperationSucceeded) Cursor.CycleNearby(); }
        internal void SelectPreview() { LastOperationSucceeded=false; ClearStalePreview(); if (CanInput) Designate(Cursor.Preview); }
        internal void Designate(int? id)
        {
            LastOperationSucceeded=false;
            if (!CanInput) return;
            PerformanceStats.Count(PerfCount.DesignationAttempt);
            RadarContact? c = Find(id);
            if (c != null && !_modes.AcceptsNgContact(c)) { Message("TARGET OUTSIDE " + _modes.DomainLabel + " MODE"); return; }
            if (c == null || c.PositionQuality != PositionQuality.Fresh || !SensorVisibility.Allowed(c.Raw))
            { Message("NO FRESH CONTACT"); return; }
            if (c.Iff == IffRelation.Friend || c.Raw is not Unit unit || unit == null)
            { Message("FRIEND / INVALID"); return; }
            if (_contacts.Player is not Aircraft aircraft || aircraft.weaponManager == null)
            { Message("NO WEAPON MANAGER"); return; }
            Reconcile();
            DesignationResult result = NgSelection.Promote(unit, Limit,
                () => aircraft.weaponManager.GetTargetList(),
                value => aircraft.weaponManager.RemoveTargetList(value),
                value => aircraft.weaponManager.AddTargetList(value));
            Reconcile();
            LastOperationSucceeded=result==DesignationResult.Accepted || result==DesignationResult.AlreadyPrimary;
            if (result == DesignationResult.Accepted)
            {
                PerformanceStats.Count(PerfCount.DesignationAccepted);
                Message("PRIMARY SET  " + _selected.Count + "/" + Limit);
            }
            else Message(result == DesignationResult.Limit ? "SELECTION LIMIT " + Limit :
                result == DesignationResult.AlreadyPrimary ? "ALREADY PRIMARY" : "SELECTION REJECTED");
        }
        internal void RemovePrimary()
        {
            LastOperationSucceeded=false;
            if (!CanInput || _contacts.Player is not Aircraft a || a.weaponManager == null) return;
            Reconcile();
            if (_selected.Count == 0) { Message("NO SELECTION"); return; }
            Unit unit = _selected[0];
            a.weaponManager.RemoveTargetList(unit);
            Reconcile();
            LastOperationSucceeded=!_selected.Contains(unit);
            Message(_selected.Contains(unit) ? "REMOVE REJECTED" : "PRIMARY REMOVED");
        }
        internal void ClearSelections()
        {
            LastOperationSucceeded=false;
            if (!CanInput || _contacts.Player is not Aircraft a || a.weaponManager == null) return;
            Reconcile();
            var selected = _selected.ToArray();
            foreach (Unit u in selected) a.weaponManager.RemoveTargetList(u);
            Reconcile(); LastOperationSucceeded=_selected.Count==0; Message(_selected.Count == 0 ? "SELECTIONS CLEARED" : "CLEAR INCOMPLETE");
        }
        internal void NextPrimary()
        {
            LastOperationSucceeded=false;
            if (!CanInput) return;
            Reconcile();
            int? next = _cycle.Next(PrimaryId, id =>
            {
                RadarContact? c = Find(id);
                return c != null && _modes.AcceptsNgContact(c) && c.PositionQuality == PositionQuality.Fresh && SensorVisibility.Allowed(c.Raw);
            });
            if (next.HasValue) { Designate(next); return; }
            Message("NO OTHER FRESH SELECTION");
        }
        private void Message(string value) { _message = value; _messageUntil = Time.unscaledTime + 3; }
        internal string Readout
        {
            get
            {
                if (Time.unscaledTime < _messageUntil) return _message;
                if(GroundAttack.Current?.HasReadout==true) return GroundAttack.Current.Readout;
                RadarContact? c = Find(Cursor.Preview) ?? Find(PrimaryId);
                string title = Cursor.Preview.HasValue ? "CUR " : "PRI ";
                if (c == null) return PrimaryId.HasValue ? "SELECTED / TRACK LOST" : "CURSOR: NO RETURN";
                if (!_modes.NgModes.AcceptsKind(c.Kind)) return "PRIMARY IN OTHER DOMAIN\nSELECTION RETAINED";
                string label = c.Label.Length > 12 ? c.Label.Substring(0,12) : c.Label;
                return title + label + " " + (c.RangeMeters / 1000).ToString("0.0") + "km\n" +
                    c.Source + " " + (c.PositionQuality == PositionQuality.Fresh ? "FRESH" : "COAST") +
                    " " + c.TrackAgeSec.ToString("0.0") + "s ALT " + c.AltitudeMeters.ToString("0") + "m";
            }
        }
        internal string Status => (Focused ? "CUR" : "CUR OFF") + " SEL " + SelectedCount + "/" + Limit +
            (Cursor.NearbyCount > 1 ? " NEAR " + Cursor.NearbyCount : "");
    }
}
