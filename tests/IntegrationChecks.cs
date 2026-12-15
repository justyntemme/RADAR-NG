using System;
using System.Collections.Generic;
using System.Linq;
using RDA;
using RDA.Integration;

internal static class IntegrationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var caps=new RadarCapabilities(true,true,true,true);
        check(NgRangeSteps.Next(400,1)==400,"Range increase cannot reduce a custom maximum display range");
        check(NgRangeSteps.Next(2,-1)==2,"Range decrease cannot increase the minimum display range");
        check(NgRangeSteps.Next(96,1)==160 && NgRangeSteps.Next(96,-1)==80,"Range steps bracket a non-preset range monotonically");
        var state=new RadarSnapshot(1,1,true,"on","air","search","PULSE",80,60,60,0,0,"AUTO",true,1,10,10,true,true,true,false,true,false,caps);
        CommandResult Available(string id)=>new CommandResult(CommandStatus.Applied);
        var left=new RadarPageModel("left");var right=new RadarPageModel("right");
        left.Refresh(state,Available);right.Refresh(state,Available);
        check(left.Snapshot.Functions.Count==7,"Main page is a curated set, not the command catalog");
        check(left.Snapshot.Functions.Any(f=>f.Argument==RadarPages.Scan && f.Kind==ControlKind.Navigation),"Main page exposes explicit scan navigation");
        left.Navigate(RadarPages.Modes);left.Refresh(state,Available);
        check(right.Snapshot.PageId==RadarPages.Main,"One presentation's submenu does not change another's page");
        long revision=left.Snapshot.FunctionRevision;
        RadarPageSnapshot saved=left.Snapshot;
        left.Refresh(state with {Revision=2,RangeKm=40,ElevationDeg=12,PrimaryId=11},Available);
        check(left.Snapshot.FunctionRevision==revision,"Routine telemetry does not invalidate bezel clicks");
        check(left.Resolve(RadarCommands.Acm,revision,out _).Succeeded,"A held mode button remains valid across telemetry updates");
        var surface=state with {Domain="surface",Mode="search"};
        left.Refresh(surface,Available);
        check(left.Snapshot.FunctionRevision!=revision,"Removing air-only functions invalidates old assignments");
        check(left.Resolve(RadarCommands.Acm,revision,out _).Status==CommandStatus.StaleContext,"A stale ACM gesture cannot fire after an A/G page reassignment");
        check(!left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.Acm || f.CommandId==RadarCommands.Tws),"A/G mode page omits unsupported air modes");
        check(saved.Functions.Any(f=>f.CommandId==RadarCommands.Acm),"Published page snapshots remain unchanged after refresh");
        bool immutable=false;
        try{((IList<PageFunction>)saved.Functions).Clear();}catch(NotSupportedException){immutable=true;}
        check(immutable,"Published functions cannot mutate provider storage");
        left.Navigate(RadarPages.Targets);left.Refresh(state,Available);revision=left.Snapshot.FunctionRevision;
        left.Refresh(state with {CanDesignatePreview=false},id=>id==RadarCommands.Designate?new CommandResult(CommandStatus.Unavailable,"No fresh return"):Available(id));
        PageFunction desig=left.Snapshot.Functions.Single(f=>f.CommandId==RadarCommands.Designate);
        check(!desig.Enabled && desig.DisabledReason=="No fresh return","Current eligibility is exposed without a new button assignment");
        check(left.Snapshot.FunctionRevision==revision,"Eligibility-only changes do not invalidate gestures; dispatcher must recheck them");
        left.Refresh(state with {AircraftGeneration=2},Available);
        check(left.Resolve(RadarCommands.Designate,revision,out _).Status==CommandStatus.StaleContext,"A gesture from a previous aircraft cannot select on the new aircraft");
        revision=left.Snapshot.FunctionRevision;
        check(!left.Navigate("not-a-page") && left.Snapshot.FunctionRevision==revision,"Unknown page navigation is non-mutating");
        left.Navigate(RadarPages.Scan);left.Refresh(state,Available);
        check(left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.WidthCycle) &&
            left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.WidthIncrease) &&
            left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.WidthDecrease),"Scan page supports cycling and independent width stepping");
        check(left.Snapshot.Functions.Where(f=>f.Role==FunctionRole.ScanWidth).All(f=>f.CommandId!=RadarCommands.ScanLeft && f.CommandId!=RadarCommands.ScanRight),"Width functions are separate from scan steering");
        left.Navigate(RadarPages.Main);left.Refresh(state,Available);
        check(left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.RangeIncrease) && left.Snapshot.Functions.Any(f=>f.CommandId==RadarCommands.RangeDecrease),"Range has separate increase/decrease actions");
        check(!caps.NativeAntennaSteering && !caps.NativeScanWidthControl && !caps.SyntheticApertureMapping && !caps.GroundMovingTargetRadar,"Capabilities do not advertise unimplemented sensor physics");
        check(RadarInputGate.AllowHotas(true,true,false,true,true),"Cockpit pointer can coexist with the HOTAS radar cursor");
        check(!RadarInputGate.AllowHotas(true,true,false,true,false),"Unclaimed mouse/menu cursor retains standalone input blocking");
        check(!RadarInputGate.AllowHotas(true,true,true,true,true),"Modal capture overrides a cockpit pointer claim");
        check(!RadarInputGate.AllowHotas(false,true,false,false,true) && !RadarInputGate.AllowHotas(true,false,false,false,true),"Pointer claims cannot bypass focus or pause");
        var modes=new NgRadarModes();
        modes.StepWidth(-1);check(modes.WidthFraction==.5f,"Search width steps narrower independently of mode");
        modes.StepWidth(-1);modes.StepWidth(-1);check(modes.WidthFraction==.25f,"Width clamps at its minimum");
        modes.StepWidth(1,true);modes.StepWidth(1,true);modes.StepWidth(1,true);check(modes.WidthFraction==.25f,"Width cycles through supported display fractions");
        modes.SetMode(RadarMode.Acm);modes.StepWidth(1);check(modes.WidthFraction==.25f,"ACM rejects width changes");
        modes.Reset();check(modes.WidthFraction==1,"New aircraft resets display search width");
    }
}
