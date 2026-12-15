using System;
using RDA.Integration;
using UnityEngine;

namespace RDA
{
    internal sealed class GroundAttack
    {
        internal static GroundAttack? Current;
        internal readonly GroundPointState Points = new GroundPointState();
        private readonly ContactProvider _contacts;
        private readonly ModeState _modes;
        private readonly NgTargeting _targeting;
        private int _generation = -1;
        private WeaponStation? _assignedStation;
        private WeaponInfo? _assignedInfo;
        private string _message = "";
        private float _messageUntil;
        internal GroundAttack(ContactProvider contacts, ModeState modes, NgTargeting targeting)
        { _contacts=contacts; _modes=modes; _targeting=targeting; Current=this; }
        internal Aircraft? Aircraft => _contacts.Player as Aircraft;
        internal WeaponStation? Station => Aircraft?.weaponManager?.currentWeaponStation;
        internal bool Surface => _modes.NgModes.Domain == RadarDomain.Surface;
        internal bool HasReadout => Surface && (Points.Current!=null || Time.unscaledTime<_messageUntil);
        internal void Tick()
        {
            if (_generation != _targeting.Session)
            { _generation=_targeting.Session; Points.Clear(); _assignedStation=null; _assignedInfo=null; _message=""; }
            if (Points.Assignment != null && (!NgConfig.Manual.Value || !Surface ||
                !ReferenceEquals(Station,_assignedStation) || Station?.WeaponInfo != _assignedInfo))
            { Unassign(); Message("POINT ASSIGNMENT CLEARED"); }
        }
        internal CommandResult Availability(string command)
        {
            if (!Surface) return Unavailable("Select A/G first");
            if (command == RadarCommands.PointContact)
            {
                RadarContact? c=_targeting.Find(_targeting.Cursor.Preview);
                if (!_targeting.CanInput || (!_targeting.CanDesignatePreview && !SurfaceSensor.CanPoint(c)) || c==null ||
                    !c.MapPosition.HasValue || (c.Kind!=ContactKind.Ground && c.Kind!=ContactKind.Naval) || !_targeting.Project(c,out _,out _))
                    return Unavailable("Place the cursor over a fresh eligible surface return");
            }
            if (command == RadarCommands.PointCursor && !_targeting.CanInput)
                return Unavailable("Radar cursor is not focused");
            if ((command==RadarCommands.PointAssign || command==RadarCommands.PointClear) && Points.Current==null)
                return Unavailable("Designate a ground point first");
            if (command==RadarCommands.PointUnassign && Points.Assignment==null) return Unavailable("No weapon point assigned");
            if (command==RadarCommands.PointAssign)
            {
                if (!CoordinateBombBridge.Ready) return Unavailable(CoordinateBombBridge.Status);
                if (GameManager.gameState!=GameState.SinglePlayer) return Unavailable("Coordinate weapon adapter is single-player only");
                if (Aircraft==null || !Aircraft.LocalSim) return Unavailable("Local aircraft required");
                if (!CoordinateBombBridge.Compatible(Station,out string reason)) return Unavailable(reason);
                if (Station!.Ammo<=0) return Unavailable("Selected station is empty");
                if (Station.SalvoInProgress) return Unavailable("Wait for the current salvo to finish");
                if (_targeting.SelectedCount>1) return Unavailable("Keep at most one native target selected before assigning a point");
            }
            return new CommandResult(CommandStatus.Applied);
        }
        internal CommandResult Execute(string command)
        {
            CommandResult available=Availability(command); if (!available.Succeeded) return available;
            switch(command)
            {
                case RadarCommands.PointContact:
                    RadarContact c=_targeting.Find(_targeting.Cursor.Preview)!;
                    // Use the measured position, never the unit's current hidden position.
                    GlobalPosition position=c.MapPosition!.Value;
                    if (!Points.Set(position.x,position.y,position.z,c.Source)) return Unavailable("Invalid measured position");
                    Message("POINT "+Points.Current!.Id+" SAVED"); break;
                case RadarCommands.PointCursor:
                    if (!TryCursorPoint(out GlobalPosition point,out string why)) return Unavailable(why);
                    if (!Points.Set(point.x,point.y,point.z,"MAP CURSOR")) return Unavailable("Invalid map position");
                    Message("MAP POINT "+Points.Current!.Id+" SAVED"); break;
                case RadarCommands.PointAssign:
                    Points.Assign(Station!.Number); _assignedStation=Station; _assignedInfo=Station.WeaponInfo;
                    Message("POINT "+Points.Assignment!.Point.Id+" ASSIGNED"); break;
                case RadarCommands.PointUnassign: Unassign(); Message("WEAPON POINT CLEARED"); break;
                case RadarCommands.PointClear: Points.Clear(); _assignedStation=null; _assignedInfo=null; Message("GROUND POINT CLEARED"); break;
            }
            return new CommandResult(CommandStatus.Applied,_message);
        }
        private void Unassign() { Points.Unassign(); _assignedStation=null; _assignedInfo=null; }
        internal bool AssignedTo(Unit owner,WeaponStation? station) => station!=null && Points.Assignment!=null && NgConfig.Manual.Value && Surface &&
            ReferenceEquals(owner,Aircraft) && ReferenceEquals(station,_assignedStation) &&
            ReferenceEquals(Station,station) && station.WeaponInfo==_assignedInfo;
        internal GroundPoint? ReleasePoint(Unit owner,WeaponStation station) => AssignedTo(owner,station) ? Points.Assignment!.Point : null;
        internal void Message(string text) { _message=text; _messageUntil=Time.unscaledTime+4; }
        private static CommandResult Unavailable(string why) => new CommandResult(CommandStatus.Unavailable,why);

        private bool TryCursorPoint(out GlobalPosition result,out string reason)
        {
            result=default; reason="No loaded terrain at this cursor position";
            if (Aircraft==null) return false;
            GlobalPosition own=Aircraft.GlobalPosition();
            float terrain=0;
            // Bounded, on-command sampling only. No whole-map scans or fabricated sea-level target.
            for (int i=0;i<5;i++)
            {
                if (!GroundPointState.Offset(_targeting.Cursor.X,_targeting.Cursor.Y,_modes.DisplayRangeKm()*1000,
                    Config.NorthUp.Value?0:_contacts.OwnshipHeadingDeg,own.y-terrain,out float east,out float north))
                { reason="Cursor slant range is below the aircraft's height above the point"; return false; }
                var above=new GlobalPosition(own.x+east,Mathf.Max(30000,own.y+1000),own.z+north);
                if (!Physics.Raycast(above.ToLocalPosition(),Vector3.down,out RaycastHit hit,60000,
                    PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)) return false;
                GlobalPosition sampled=hit.point.ToGlobalPosition();
                if (Mathf.Abs(sampled.y-terrain)<2)
                { result=sampled; return true; }
                terrain=sampled.y;
            }
            reason="Terrain projection did not converge; move the cursor or use a detected contact"; return false;
        }
        internal bool Project(GroundPoint? point,out float x,out float y)
        {
            x=y=0; if (!Surface || point==null || Aircraft==null) return false;
            Vector3 delta=new GlobalPosition(point.East,point.Elevation,point.North)-Aircraft.GlobalPosition();
            float bearing=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg-(Config.NorthUp.Value?0:_contacts.OwnshipHeadingDeg);
            return CockpitScopeMath.Ppi(delta.magnitude,_modes.DisplayRangeKm()*1000,bearing,out x,out y);
        }
        internal GroundAttackSnapshot Snapshot()
        {
            GroundPoint? p=Points.Current,a=Points.Assignment?.Point;
            bool compatible=CoordinateBombBridge.Compatible(Station,out string reason);
            return new GroundAttackSnapshot(p?.Id,p?.East??0,p?.Elevation??0,p?.North??0,p?.Source??"",
                a?.Id,a?.East??0,a?.Elevation??0,a?.North??0,Station?.WeaponInfo?.shortName??"NONE",
                compatible && CoordinateBombBridge.Ready && GameManager.gameState==GameState.SinglePlayer,
                !CoordinateBombBridge.Ready?CoordinateBombBridge.Status:GameManager.gameState!=GameState.SinglePlayer?
                    "Single-player only":reason);
        }
        internal string Readout
        {
            get
            {
                if(Time.unscaledTime<_messageUntil) return _message;
                GroundPoint? p=Points.Current;
                if(p==null) return "A/G: CONTACT OR MAP POINT\nNO WEAPON POINT ASSIGNED";
                string assigned=Points.Assignment==null?"UNASSIGNED":"WPN → P"+Points.Assignment.Point.Id;
                return "P"+p.Id+" E"+p.East.ToString("0")+" N"+p.North.ToString("0")+" ALT "+p.Elevation.ToString("0")+"m\n"+assigned+" · "+p.Source;
            }
        }
    }
}
