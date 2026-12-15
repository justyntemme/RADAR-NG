using System;
using System.Collections.Generic;
using UnityEngine;

namespace RDA.Integration
{
    // Shared by NG's own controls and the public session. No external-plugin dependency.
    internal sealed class RadarControls
    {
        internal static RadarControls? Current;
        internal static bool ModalInputBlocked => Current?._modal() == true;
        internal static bool HotasInputAllowed => RadarInputGate.AllowHotas(Application.isFocused,Time.timeScale>0,
            ModalInputBlocked,UnityEngine.Cursor.visible,RadarApi.Provider?.AllowsCockpitPointer == true);
        private readonly ModeState _m;
        private readonly ContactProvider _c;
        private readonly NgTargeting _t;
        private readonly Action _settings, _bindings;
        private readonly Func<bool> _modal;
        internal bool? PopoutOverride;
        internal bool PopoutVisible;
        internal int AircraftGeneration => _t.Session;
        internal RadarControls(ModeState modes,ContactProvider contacts,NgTargeting targeting,
            Action settings,Action bindings,Func<bool> modal)
        { _m=modes;_c=contacts;_t=targeting;_settings=settings;_bindings=bindings;_modal=modal; }

        internal static readonly IReadOnlyList<CommandSpec> Catalog=BuildCatalog();
        private static IReadOnlyList<CommandSpec> BuildCatalog()
        {
            var specs=new List<CommandSpec>();
            void Add(string id,FunctionRole role,ControlKind kind=ControlKind.Action) => specs.Add(new CommandSpec(id,id,role,kind));
            Add(RadarCommands.DomainToggle,FunctionRole.Domain,ControlKind.Toggle);
            Add(RadarCommands.DomainAir,FunctionRole.Domain,ControlKind.Choice); Add(RadarCommands.DomainSurface,FunctionRole.Domain,ControlKind.Choice);
            foreach(string id in new[]{RadarCommands.ModeCycle,RadarCommands.Standby,RadarCommands.Search,RadarCommands.Tws,RadarCommands.Acm,RadarCommands.Track,RadarCommands.Waveform}) Add(id,FunctionRole.SearchMode,ControlKind.Choice);
            Add(RadarCommands.RangeIncrease,FunctionRole.Range,ControlKind.Increment);Add(RadarCommands.RangeDecrease,FunctionRole.Range,ControlKind.Decrement);Add(RadarCommands.RangeSet,FunctionRole.Range,ControlKind.Choice);
            Add(RadarCommands.WidthCycle,FunctionRole.ScanWidth,ControlKind.Choice);Add(RadarCommands.WidthIncrease,FunctionRole.ScanWidth,ControlKind.Increment);Add(RadarCommands.WidthDecrease,FunctionRole.ScanWidth,ControlKind.Decrement);
            foreach(string id in new[]{RadarCommands.ScanLeft,RadarCommands.ScanRight,RadarCommands.ScanCenter}) Add(id,FunctionRole.ScanCenter);
            foreach(string id in new[]{RadarCommands.ElevUp,RadarCommands.ElevDown,RadarCommands.ElevAuto,RadarCommands.AntennaCenter}) Add(id,FunctionRole.Elevation);
            foreach(string id in new[]{RadarCommands.CursorFocus,RadarCommands.CursorMove,RadarCommands.CursorPoint,RadarCommands.Designate,RadarCommands.Nearby,RadarCommands.Next,RadarCommands.Remove,RadarCommands.Clear}) Add(id,FunctionRole.Targeting);
            foreach(string id in new[]{RadarCommands.PointContact,RadarCommands.PointCursor,RadarCommands.PointAssign,RadarCommands.PointUnassign,RadarCommands.PointClear}) Add(id,FunctionRole.Targeting);
            foreach(string id in new[]{RadarCommands.NorthUp,RadarCommands.Settings,RadarCommands.Bindings,RadarCommands.PopoutOpen,RadarCommands.PopoutClose,RadarCommands.DisplayToggle}) Add(id,FunctionRole.Presentation);
            return specs.AsReadOnly();
        }
        internal CommandResult Availability(string id)
        {
            bool found=false; foreach(CommandSpec s in Catalog) if(s.Id==id){found=true;break;}
            if(!found) return new CommandResult(CommandStatus.Unsupported,"Unknown command");
            if(id==RadarCommands.Settings || id==RadarCommands.Bindings || id==RadarCommands.PopoutOpen || id==RadarCommands.PopoutClose || id==RadarCommands.DisplayToggle)
                return new CommandResult(CommandStatus.Applied);
            if(!NgConfig.Manual.Value) return new CommandResult(CommandStatus.Unavailable,"NG manual targeting is disabled");
            if(!_c.InAircraft || !Application.isFocused || Time.timeScale<=0 || ModalInputBlocked)
                return new CommandResult(CommandStatus.Unavailable,"Flight controls are unavailable or a modal UI is active");
            if(id.StartsWith("radar.point.",StringComparison.Ordinal))
                return RDA.GroundAttack.Current?.Availability(id) ?? new CommandResult(CommandStatus.Unavailable,"Ground targeting is unavailable");
            if((id==RadarCommands.Tws || id==RadarCommands.Acm) && _m.NgModes.Domain!=RadarDomain.Air)
                return new CommandResult(CommandStatus.Unavailable,"This mode is available in A/A only");
            if((id==RadarCommands.WidthCycle || id==RadarCommands.WidthIncrease || id==RadarCommands.WidthDecrease) &&
                (_m.NgBoresight || _m.Mode==RadarMode.Standby || _m.Mode==RadarMode.Trk))
                return new CommandResult(CommandStatus.Unavailable,"Search width is fixed in this mode");
            if((id==RadarCommands.ScanLeft || id==RadarCommands.ScanRight || id==RadarCommands.ScanCenter ||
                id==RadarCommands.ElevUp || id==RadarCommands.ElevDown || id==RadarCommands.ElevAuto || id==RadarCommands.AntennaCenter) && _m.NgBoresight)
                return new CommandResult(CommandStatus.Unavailable,"ACM is nose-centred");
            if((id==RadarCommands.ScanLeft || id==RadarCommands.ScanRight) && _m.Mode==RadarMode.Trk)
                return new CommandResult(CommandStatus.Unavailable,"Track display is nose-centred");
            if(id.StartsWith("radar.target.",StringComparison.Ordinal) || id==RadarCommands.CursorMove || id==RadarCommands.CursorPoint)
            {
                if(!_t.CanInput) return new CommandResult(CommandStatus.Unavailable,"Radar targeting cursor is not focused");
                if(id==RadarCommands.Designate && !_t.CanDesignatePreview) return new CommandResult(CommandStatus.Unavailable,"No eligible fresh contact under the radar cursor");
                if(id==RadarCommands.Nearby && _t.Cursor.NearbyCount<2) return new CommandResult(CommandStatus.Unavailable,"No overlapping returns");
                if((id==RadarCommands.Next || id==RadarCommands.Remove || id==RadarCommands.Clear) && _t.SelectedCount==0)
                    return new CommandResult(CommandStatus.Unavailable,"No selected targets");
            }
            return new CommandResult(CommandStatus.Applied);
        }
        internal static CommandResult Run(string id,float value=0,float second=0) => Current?.Execute(id,value,second) ?? new CommandResult(CommandStatus.Unavailable,"RADAR is not ready");
        internal CommandResult Execute(string id,float value=0,float second=0)
        {
            CommandResult eligibility=Availability(id);
            if(!eligibility.Succeeded) return eligibility;
            if(float.IsNaN(value)||float.IsInfinity(value)||float.IsNaN(second)||float.IsInfinity(second)) return new CommandResult(CommandStatus.InvalidArgument,"Non-finite command value");
            if(id.StartsWith("radar.point.",StringComparison.Ordinal))
            {
                CommandResult result=RDA.GroundAttack.Current!.Execute(id);
                if(!result.Succeeded) RDA.GroundAttack.Current.Message(result.Reason);
                return result;
            }
            switch(id)
            {
                case RadarCommands.DomainToggle: _t.ToggleDomain();break;
                case RadarCommands.DomainAir: _m.SetDomain(RadarDomain.Air);break;
                case RadarCommands.DomainSurface: _m.SetDomain(RadarDomain.Surface);break;
                case RadarCommands.ModeCycle: _m.Cycle(1);break;
                case RadarCommands.Standby: _m.SetMode(RadarMode.Standby);break;
                case RadarCommands.Search: _m.SetMode(RadarMode.SrcRws);break;
                case RadarCommands.Tws: _m.SetMode(RadarMode.Tws);break;
                case RadarCommands.Acm: _m.SetMode(RadarMode.Acm);break;
                case RadarCommands.Track: _m.SetMode(RadarMode.Trk);break;
                case RadarCommands.RangeIncrease: _m.StepRange(1);break;
                case RadarCommands.RangeDecrease: _m.StepRange(-1);break;
                case RadarCommands.RangeSet:
                    if(value<2 || value>400) return new CommandResult(CommandStatus.InvalidArgument,"Display range must be 2–400 km");
                    _m.SetRangeKm(value);break;
                case RadarCommands.WidthCycle: _m.NgModes.StepWidth(1,true);break;
                case RadarCommands.WidthIncrease: _m.NgModes.StepWidth(1);break;
                case RadarCommands.WidthDecrease: _m.NgModes.StepWidth(-1);break;
                case RadarCommands.ScanLeft: _m.SlewScan(-1);break;
                case RadarCommands.ScanRight: _m.SlewScan(1);break;
                case RadarCommands.ScanCenter: _m.ResetScanCenter();break;
                case RadarCommands.ElevUp: _m.ElevUp();Config.ElevAuto.Value=_m.ElevAuto;break;
                case RadarCommands.ElevDown: _m.ElevDown();Config.ElevAuto.Value=_m.ElevAuto;break;
                case RadarCommands.ElevAuto: _m.ToggleElevAuto();Config.ElevAuto.Value=_m.ElevAuto;break;
                case RadarCommands.AntennaCenter: _m.ResetScanCenter();_m.CenterAntenna();Config.ElevAuto.Value=_m.ElevAuto;break;
                case RadarCommands.Waveform: _m.CycleWaveform();break;
                case RadarCommands.NorthUp: Config.NorthUp.Value=!Config.NorthUp.Value;break;
                case RadarCommands.CursorFocus: _t.Focused=!_t.Focused;break;
                case RadarCommands.CursorMove:
                case RadarCommands.CursorPoint:
                    if(Math.Abs(value)>1 || Math.Abs(second)>1) return new CommandResult(CommandStatus.InvalidArgument,"Cursor coordinates must be normalized to [-1,1]");
                    if(id==RadarCommands.CursorPoint && value*value+second*second>1.00001f)
                        return new CommandResult(CommandStatus.InvalidArgument,"Cursor point must lie inside the radar plot");
                    if(id==RadarCommands.CursorMove) _t.Move(value,second,Mathf.Min(.1f,Time.unscaledDeltaTime));else _t.Point(value,second);
                    break;
                case RadarCommands.Designate: return Target(_t.SelectPreview);
                case RadarCommands.Nearby: return Target(_t.Nearby);
                case RadarCommands.Next: return Target(_t.NextPrimary);
                case RadarCommands.Remove: return Target(_t.RemovePrimary);
                case RadarCommands.Clear: return Target(_t.ClearSelections);
                case RadarCommands.Settings: _settings();break;
                case RadarCommands.Bindings: _bindings();break;
                case RadarCommands.PopoutOpen: PopoutOverride=true;break;
                case RadarCommands.PopoutClose: PopoutOverride=false;break;
                case RadarCommands.DisplayToggle: Config.ShowWindow.Value=!Config.ShowWindow.Value;break;
            }
            return new CommandResult(CommandStatus.Applied);
        }
        private CommandResult Target(Action action)
        { action();return new CommandResult(_t.LastOperationSucceeded?CommandStatus.Applied:CommandStatus.Unavailable,_t.LastOperationMessage); }
        private static readonly RadarCapabilities EnabledCapabilities=new RadarCapabilities(true,true,true,true) { GroundPointDesignation=true };
        private static readonly RadarCapabilities DisabledCapabilities=new RadarCapabilities(false,false,false,false);
        internal RadarSnapshot Capture() => new RadarSnapshot(0,_t.Session,NgConfig.Manual.Value && _c.InAircraft,
            _c.RadarState.ToString().ToLowerInvariant(),_m.NgModes.Domain==RadarDomain.Air?"air":"surface",
            _m.Mode switch {RadarMode.Standby=>"standby",RadarMode.SrcRws=>"search",RadarMode.Tws=>"tws",RadarMode.Acm=>"acm",_=>"track"},
            _m.WaveformLabel,_m.DisplayRangeKm(),_c.EffectiveHalfFovDeg()*2,
            Mathf.Min(_m.Limits.HalfFovDeg,_c.HardwareHalfFovDeg)*2,_m.EffectiveScanCenterAzimuthDeg(),
            _m.AntennaElevationDeg,_m.ElevationLabel,_t.Focused,_t.SelectedCount,_t.PrimaryId,_t.Cursor.Preview,
            _t.CanDesignatePreview,_c.InAircraft && Application.isFocused && Time.timeScale>0 && !ModalInputBlocked,
            HotasInputAllowed,Config.NorthUp.Value,Config.ShowWindow.Value,PopoutVisible,NgConfig.Manual.Value?
                EnabledCapabilities with {CoordinateBombAdapter=CoordinateBombBridge.Ready && GameManager.gameState==GameState.SinglePlayer}:DisabledCapabilities)
            { GroundAttack=RDA.GroundAttack.Current?.Snapshot() };
    }
}
