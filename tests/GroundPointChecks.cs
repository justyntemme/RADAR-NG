using System;
using System.Linq;
using RDA;
using RDA.Integration;

internal static class GroundPointChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var points=new GroundPointState();
        check(!points.Assign(2),"An empty cursor cannot create a weapon assignment");
        check(points.Set(100,150,200,"OWN RADAR"),"Measured map coordinates can become a point");
        GroundPoint first=points.Current!;
        check(points.Assign(2) && points.Assignment!.Point==first,"Assignment snapshots the designated coordinate");
        GroundAssignment released=points.Assignment!;
        points.Set(500,30,600,"MAP CURSOR");
        check(points.Assignment!.Point==first && points.Current!.Id!=first.Id,"New designation does not silently retarget an assigned weapon");
        check(!points.Set(float.NaN,0,0,"BAD") && points.Current!.East==500,"Nonfinite designation leaves the current point intact");
        check(!points.Set(0,float.PositiveInfinity,0,"BAD"),"Infinite height cannot reach guidance");
        points.Assign(3);
        check(points.Assignment!.Station==3 && points.Assignment.Point.East==500,"Explicit reassignment adopts the new point");
        check(released.Point==first && released.Station==2,"A released weapon's immutable snapshot cannot be retargeted");
        points.Unassign();
        check(points.Current!=null && points.Assignment==null,"Unassign retains the pilot's point");
        points.Clear();
        check(points.Current==null && points.Assignment==null,"Aircraft reset or Clear removes points and assignments");
        check(released.Point.East==100,"Aircraft reset does not alter already released weapon coordinates");
        points.Set(-100,0,-200,"MAP CURSOR");
        check(points.Current!.Id>first.Id,"Point IDs do not get reused after clear");

        bool Offset(float x,float y,float heading,float height,out float east,out float north) => GroundPointState.Offset(x,y,10000,heading,height,out east,out north);
        check(Offset(0,1,0,6000,out float e,out float n) && Math.Abs(e)<.1 && Math.Abs(n-8000)<.1,"North-up slant range resolves terrain horizontal distance");
        check(Offset(0,1,90,6000,out e,out n) && Math.Abs(e-8000)<.1 && Math.Abs(n)<.1,"Heading-up east nose maps to east coordinate");
        check(Offset(1,0,90,0,out e,out n) && Math.Abs(e)<.1 && Math.Abs(n+10000)<.1,"East-facing right cursor maps south");
        check(!Offset(0,.2f,0,6000,out _,out _),"Slant range shorter than height has no ground solution");
        check(!Offset(1,1,0,0,out _,out _),"Outside-scope points are rejected");
        check(!Offset(0,0,0,0,out _,out _),"Undefined centre bearing is rejected");
        check(!Offset(float.NaN,1,0,0,out _,out _),"Invalid cursor coordinates are rejected");
        check(Offset(0,-1,0,0,out e,out n) && n==-10000,"Rear hemisphere map point remains correctly oriented");

        var state=new RadarSnapshot(1,1,true,"on","surface","search","PULSE",80,60,60,0,0,"AUTO",true,0,null,null,false,true,true,false,true,false,
            new RadarCapabilities(true,true,true,true){GroundPointDesignation=true});
        CommandResult Available(string command) => command==RadarCommands.PointAssign?
            new CommandResult(CommandStatus.Unavailable,"Unsupported weapon"):new CommandResult(CommandStatus.Applied);
        var page=new RadarPageModel("cockpit"); page.Refresh(state,Available);
        check(page.Snapshot.Functions.Any(f=>f.Argument==RadarPages.Ground),"A/G main page exposes contextual Ground submenu");
        page.Navigate(RadarPages.Ground);page.Refresh(state,Available);
        check(page.Snapshot.Functions.Count==6,"Ground submenu contains back and five semantic point operations");
        var assign=page.Snapshot.Functions.Single(f=>f.Id==RadarCommands.PointAssign);
        check(!assign.Enabled && assign.DisabledReason=="Unsupported weapon","Bezel reports incompatible weapon instead of offering a fake assignment");
        long rev=page.Snapshot.FunctionRevision;
        page.Refresh(state with {GroundAttack=new GroundAttackSnapshot(2,1,2,3,"OWN",1,4,5,6,"BOMB",true,"")},Available);
        check(page.Snapshot.FunctionRevision==rev,"Point values do not invalidate a held bezel gesture");
        page.Navigate(RadarPages.Main);page.Refresh(state with {Domain="air"},Available);
        check(!page.Snapshot.Functions.Any(f=>f.Argument==RadarPages.Ground),"Air page omits ground navigation");
    }
}
