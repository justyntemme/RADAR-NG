using System;
using System.Collections.Generic;

namespace RDA.Integration
{
    public enum CommandStatus { Applied, NoChange, Unavailable, Unsupported, InvalidArgument, StaleContext, Disconnected, WrongThread, Busy, Failed }
    public enum FunctionRole { Navigation, Domain, SearchMode, Range, ScanWidth, ScanCenter, Elevation, Targeting, Presentation }
    public enum ControlKind { Action, Toggle, Choice, Increment, Decrement, Navigation }
    public enum RadarInputContext { Normal, CockpitPointer, Modal }
    [Flags] public enum RadarChangeKind { None=0, State=1, Capabilities=2, Pages=4, Display=8, Disconnected=16 }
    public sealed record CommandResult(CommandStatus Status, string Reason = "")
    { public bool Succeeded => Status == CommandStatus.Applied || Status == CommandStatus.NoChange; }
    public sealed record CommandSpec(string Id, string Description, FunctionRole Role, ControlKind Kind);
    public sealed record RadarCapabilities(bool AirSurfaceDomains, bool ManualDesignation, bool UnityUiMount,
        bool DisplayScanWidth, bool NativeAntennaSteering = false, bool NativeScanWidthControl = false,
        bool SyntheticApertureMapping = false, bool GroundMovingTargetRadar = false)
    {
        public bool GroundPointDesignation { get; init; }
        public bool CoordinateBombAdapter { get; init; }
    }
    public sealed record GroundAttackSnapshot(long? PointId, float EastMeters, float ElevationMeters, float NorthMeters,
        string Source, long? AssignedPointId, float AssignedEastMeters, float AssignedElevationMeters,
        float AssignedNorthMeters, string Weapon, bool CompatibleWeapon, string WeaponStatus);
    public sealed record RadarSnapshot(long Revision, int AircraftGeneration, bool Available, string RadarPower,
        string Domain, string Mode, string Waveform, float RangeKm, float ScanWidthDeg, float MaxScanWidthDeg,
        float ScanCenterDeg, float ElevationDeg, string ElevationControl, bool CursorFocused,
        int SelectedCount, int? PrimaryId, int? PreviewId, bool CanDesignatePreview,
        bool FlightInputAllowed, bool HotasInputAllowed, bool NorthUp, bool DisplayEnabled, bool PopoutVisible, RadarCapabilities Capabilities)
    {
        public GroundAttackSnapshot? GroundAttack { get; init; }
    }
    public sealed record PageFunction(string Id, string CommandId, string Argument, string Label,
        string Description, FunctionRole Role, ControlKind Kind, string Value, bool Enabled,
        bool Selected, string DisabledReason, string Group, int Order);
    public sealed class RadarPageSnapshot
    {
        public string PresentationId { get; }
        public string PageId { get; }
        public string Title { get; }
        public long FunctionRevision { get; }
        public IReadOnlyList<PageFunction> Functions { get; }
        internal RadarPageSnapshot(string presentation, string page, string title, long revision, PageFunction[] functions)
        { PresentationId=presentation; PageId=page; Title=title; FunctionRevision=revision; Functions=Array.AsReadOnly((PageFunction[])functions.Clone()); }
    }
    public sealed record RadarChange(RadarChangeKind Kind, RadarSnapshot Snapshot);

    public static class RadarPages
    {
        public const string Main="radar.main", Modes="radar.modes", Scan="radar.scan", Targets="radar.targets", Display="radar.display";
        public const string Ground="radar.ground";
    }
    public static class RadarCommands
    {
        public const string DomainToggle="radar.domain.toggle", DomainAir="radar.domain.air", DomainSurface="radar.domain.surface";
        public const string ModeCycle="radar.mode.cycle", Standby="radar.mode.standby", Search="radar.mode.search", Tws="radar.mode.tws", Acm="radar.mode.acm", Track="radar.mode.track";
        public const string RangeIncrease="radar.range.increase", RangeDecrease="radar.range.decrease", RangeSet="radar.range.set";
        public const string WidthCycle="radar.scan-width.cycle", WidthIncrease="radar.scan-width.increase", WidthDecrease="radar.scan-width.decrease";
        public const string ScanLeft="radar.scan-center.left", ScanRight="radar.scan-center.right", ScanCenter="radar.scan-center.reset";
        public const string ElevUp="radar.elevation.up", ElevDown="radar.elevation.down", ElevAuto="radar.elevation.auto", AntennaCenter="radar.antenna.center";
        public const string Waveform="radar.waveform.cycle", NorthUp="radar.orientation.toggle", CursorFocus="radar.cursor.focus", CursorMove="radar.cursor.move", CursorPoint="radar.cursor.point";
        public const string Designate="radar.target.designate-preview", Nearby="radar.target.nearby", Next="radar.target.next-primary", Remove="radar.target.remove-primary", Clear="radar.target.clear";
        public const string Settings="radar.ui.settings.open", Bindings="radar.ui.bindings.open", PopoutOpen="radar.ui.popout.open", PopoutClose="radar.ui.popout.close", DisplayToggle="radar.ui.display.toggle";
        public const string Navigate="radar.page.open";
        public const string PointContact="radar.point.from-contact", PointCursor="radar.point.from-cursor",
            PointAssign="radar.point.assign-weapon", PointUnassign="radar.point.unassign-weapon", PointClear="radar.point.clear";
    }
}
