using System;
using System.Collections.Generic;

namespace RDA.Integration
{
    // No aircraft/button geometry: each presentation owns one of these navigation models.
    internal sealed class RadarPageModel
    {
        private readonly string _id;
        private string _page=RadarPages.Main;
        private int _aircraft=-1;
        private long _revision;
        internal RadarPageSnapshot Snapshot { get; private set; }
        internal RadarPageModel(string id)
        { _id=id; Snapshot=new RadarPageSnapshot(id,_page,"RADAR",0,Array.Empty<PageFunction>()); }
        internal bool Navigate(string page)
        {
            if (page!=RadarPages.Main && page!=RadarPages.Modes && page!=RadarPages.Scan && page!=RadarPages.Targets && page!=RadarPages.Display && page!=RadarPages.Ground) return false;
            _page=page; return true;
        }
        internal bool Refresh(RadarSnapshot state, Func<string, CommandResult> availability)
        {
            var f=new List<PageFunction>(12);
            void Nav(string id,string label,string page) => f.Add(new PageFunction(id,RadarCommands.Navigate,page,label,
                "Open "+label,FunctionRole.Navigation,ControlKind.Navigation,"",true,false,"","navigation",f.Count));
            void Add(string command,string label,FunctionRole role,ControlKind kind=ControlKind.Action,string value="",bool selected=false)
            {
                CommandResult a=availability(command);
                f.Add(new PageFunction(command,command,"",label,label,role,kind,value,a.Succeeded,selected,a.Reason,role.ToString(),f.Count));
            }
            if (_page!=RadarPages.Main) Nav("back","BACK",RadarPages.Main);
            string title;
            switch(_page)
            {
                case RadarPages.Modes:
                    title="RADAR MODES";
                    Add(RadarCommands.DomainAir,"A/A",FunctionRole.Domain,ControlKind.Choice,"",state.Domain=="air");
                    Add(RadarCommands.DomainSurface,"A/G",FunctionRole.Domain,ControlKind.Choice,"",state.Domain=="surface");
                    Add(RadarCommands.Search,state.Domain=="air"?"RWS":"SURF",FunctionRole.SearchMode,ControlKind.Choice,"",state.Mode=="search");
                    if (state.Domain=="air")
                    {
                        Add(RadarCommands.Tws,"TWS",FunctionRole.SearchMode,ControlKind.Choice,"",state.Mode=="tws");
                        Add(RadarCommands.Acm,"ACM",FunctionRole.SearchMode,ControlKind.Choice,"",state.Mode=="acm");
                    }
                    Add(RadarCommands.Track,"TRK",FunctionRole.SearchMode,ControlKind.Choice,"",state.Mode=="track");
                    Add(RadarCommands.Standby,"STBY",FunctionRole.SearchMode,ControlKind.Choice,"",state.Mode=="standby");
                    Add(RadarCommands.Waveform,"WAVE",FunctionRole.SearchMode,ControlKind.Choice,state.Waveform);
                    break;
                case RadarPages.Scan:
                    title="SCAN CONTROLS";
                    string width=state.ScanWidthDeg.ToString("0.#")+"°";
                    Add(RadarCommands.WidthCycle,"WIDTH",FunctionRole.ScanWidth,ControlKind.Choice,width);
                    Add(RadarCommands.WidthDecrease,"NARROW",FunctionRole.ScanWidth,ControlKind.Decrement,width);
                    Add(RadarCommands.WidthIncrease,"WIDE",FunctionRole.ScanWidth,ControlKind.Increment,width);
                    Add(RadarCommands.ScanLeft,"SCAN L",FunctionRole.ScanCenter,ControlKind.Decrement);
                    Add(RadarCommands.ScanRight,"SCAN R",FunctionRole.ScanCenter,ControlKind.Increment);
                    Add(RadarCommands.ScanCenter,"CENTRE",FunctionRole.ScanCenter,ControlKind.Action,state.ScanCenterDeg.ToString("+0;-0;0"));
                    Add(RadarCommands.ElevUp,"EL +",FunctionRole.Elevation,ControlKind.Increment);
                    Add(RadarCommands.ElevDown,"EL -",FunctionRole.Elevation,ControlKind.Decrement);
                    Add(RadarCommands.ElevAuto,"EL AUTO",FunctionRole.Elevation,ControlKind.Toggle,state.ElevationControl,state.ElevationControl=="AUTO");
                    break;
                case RadarPages.Targets:
                    title="TARGET CONTROLS";
                    Add(RadarCommands.Designate,"DESIG",FunctionRole.Targeting);
                    Add(RadarCommands.Nearby,"NEAR",FunctionRole.Targeting);
                    Add(RadarCommands.Next,"NEXT",FunctionRole.Targeting);
                    Add(RadarCommands.Remove,"REMOVE",FunctionRole.Targeting);
                    Add(RadarCommands.Clear,"CLEAR",FunctionRole.Targeting);
                    Add(RadarCommands.CursorFocus,"CURSOR",FunctionRole.Targeting,ControlKind.Toggle,state.CursorFocused?"ON":"OFF",state.CursorFocused);
                    break;
                case RadarPages.Ground:
                    title="GROUND POINT";
                    GroundAttackSnapshot? ground=state.GroundAttack;
                    Add(RadarCommands.PointContact,"CONTACT",FunctionRole.Targeting,ControlKind.Action,
                        ground?.PointId is long id?"P"+id:"");
                    Add(RadarCommands.PointCursor,"MAP PT",FunctionRole.Targeting);
                    Add(RadarCommands.PointAssign,"ASSIGN",FunctionRole.Targeting,ControlKind.Action,ground?.Weapon??"");
                    Add(RadarCommands.PointUnassign,"UNASSIGN",FunctionRole.Targeting,ControlKind.Action,
                        ground?.AssignedPointId is long assigned?"P"+assigned:"NONE");
                    Add(RadarCommands.PointClear,"CLR PT",FunctionRole.Targeting);
                    break;
                case RadarPages.Display:
                    title="DISPLAY CONTROLS";
                    Add(RadarCommands.NorthUp,"ORIENT",FunctionRole.Presentation,ControlKind.Toggle,state.NorthUp?"N-UP":"HDG-UP",state.NorthUp);
                    Add(RadarCommands.PopoutOpen,"OPEN PIP",FunctionRole.Presentation);
                    Add(RadarCommands.PopoutClose,"CLOSE PIP",FunctionRole.Presentation);
                    Add(RadarCommands.Settings,"SETTINGS",FunctionRole.Presentation);
                    Add(RadarCommands.Bindings,"BINDINGS",FunctionRole.Presentation);
                    break;
                default:
                    title="RADAR";
                    Nav("nav.modes","MODES",RadarPages.Modes);
                    Add(RadarCommands.DomainToggle,"A/A–A/G",FunctionRole.Domain,ControlKind.Toggle,state.Domain=="air"?"A/A":"A/G",state.Domain=="surface");
                    Add(RadarCommands.RangeDecrease,"RNG -",FunctionRole.Range,ControlKind.Decrement,state.RangeKm.ToString("0.#")+" km");
                    Add(RadarCommands.RangeIncrease,"RNG +",FunctionRole.Range,ControlKind.Increment,state.RangeKm.ToString("0.#")+" km");
                    Nav("nav.scan","SCAN",RadarPages.Scan);
                    Nav("nav.targets","TARGETS",RadarPages.Targets);
                    if(state.Domain=="surface" && state.Capabilities.GroundPointDesignation) Nav("nav.ground","GROUND",RadarPages.Ground);
                    Nav("nav.display","DISPLAY",RadarPages.Display);
                    break;
            }
            bool mapping=_aircraft!=state.AircraftGeneration || Snapshot.PageId!=_page || f.Count!=Snapshot.Functions.Count;
            bool changed=mapping;
            for(int i=0;i<f.Count && i<Snapshot.Functions.Count;i++)
            {
                PageFunction a=f[i], b=Snapshot.Functions[i];
                mapping |= a.Id!=b.Id || a.CommandId!=b.CommandId || a.Argument!=b.Argument || a.Kind!=b.Kind || a.Role!=b.Role;
                changed |= a!=b;
            }
            _aircraft=state.AircraftGeneration;
            if (mapping) _revision++;
            if(changed || mapping) Snapshot=new RadarPageSnapshot(_id,_page,title,_revision,f.ToArray());
            return changed || mapping;
        }
        internal CommandResult Resolve(string functionId,long revision,out PageFunction? function)
        {
            function=null;
            if(revision!=_revision) return new CommandResult(CommandStatus.StaleContext,"Page functions changed; begin a new gesture");
            foreach(PageFunction f in Snapshot.Functions) if(f.Id==functionId)
            { function=f; return new CommandResult(CommandStatus.Applied); }
            return new CommandResult(CommandStatus.Unsupported,"Unknown function on this page");
        }
    }
}
