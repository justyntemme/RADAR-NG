using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace RDA
{
    // Explicit, local single-player coordinate mode for the existing conventional
    // OpticalSeekerBomb flight model. No changes to damage, release safety, fins,
    // arming, drag, thrust or native target lists. Not advertised as native GPS.
    internal static class CoordinateBombBridge
    {
        private sealed record Release(Unit Owner, MissileDefinition Definition, GroundPoint Point);
        private static readonly ConditionalWeakTable<OpticalSeekerBomb,Release> Released = new();
        [ThreadStatic] private static Release? _launch;
        private static Harmony? _patches;
        private static FieldInfo _knownPos=null!, _knownVel=null!, _target=null!, _transform=null!, _visual=null!;
        internal static bool Ready { get; private set; }
        internal static string Status { get; private set; } = "Coordinate bomb adapter is unavailable";

        internal static void Install()
        {
            try
            {
                FieldInfo Require(Type type,string name,Type expected)
                {
                    FieldInfo f=AccessTools.Field(type,name) ?? throw new MissingFieldException(type.Name,name);
                    if(f.FieldType!=expected) throw new InvalidOperationException("Unsupported seeker field: "+name);
                    return f;
                }
                _knownPos=Require(typeof(OpticalSeekerBomb),"knownPos",typeof(GlobalPosition));
                _knownVel=Require(typeof(OpticalSeekerBomb),"knownVel",typeof(Vector3));
                _target=Require(typeof(MissileSeeker),"targetUnit",typeof(Unit));
                _transform=Require(typeof(OpticalSeekerBomb),"targetTransform",typeof(Transform));
                _visual=Require(typeof(OpticalSeekerBomb),"hasVisual",typeof(bool));
                _patches=new Harmony("com.iallemmege.RDA.coordinate-bombs");
                _patches.Patch(AccessTools.Method(typeof(WeaponManager),"Fire"),prefix:Hook(nameof(BeforeWeaponFire)));
                _patches.Patch(AccessTools.Method(typeof(MissileLauncher),"Fire"),prefix:Hook(nameof(BeforeLaunch)),finalizer:Hook(nameof(AfterLaunch)));
                _patches.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),postfix:Hook(nameof(AfterSpawn)));
                _patches.Patch(AccessTools.Method(typeof(OpticalSeekerBomb),"Initialize"),postfix:Hook(nameof(AfterInitialize)));
                Ready=true; Status="Conventional optical-bomb coordinate adapter";
                Log.Info("Coordinate bomb adapter ready; acts only after explicit local A/G point assignment (single-player).");
            }
            catch(Exception ex)
            { _patches?.UnpatchSelf(); _patches=null; Ready=false; Status="Unsupported coordinate adapter: "+ex.Message; Log.Warn(Status); }
        }
        private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CoordinateBombBridge),name);
        internal static bool Compatible(WeaponStation? station,out string reason)
        {
            reason="Select a conventional guided bomb with OpticalSeekerBomb guidance";
            WeaponInfo? info=station?.WeaponInfo;
            if(info==null || info.nuclear || info.gun || !(info.bomb || info.glideBomb) || station?.Weapons==null || station.Weapons.Count==0) return false;
            foreach(Weapon weapon in station.Weapons)
                if(weapon is not MissileLauncher launcher || !Compatible(launcher)) return false;
            reason="Coordinate adapter available"; return true;
        }
        private static bool Compatible(MissileLauncher launcher)
        {
            GameObject? prefab=launcher.missile?.unitPrefab;
            if(prefab==null) return false;
            MissileSeeker? seeker=prefab.GetComponent<MissileSeeker>();
            return seeker!=null && seeker.GetType()==typeof(OpticalSeekerBomb);
        }
        private static bool BeforeWeaponFire(WeaponManager __instance)
        {
            GroundAttack? g=GroundAttack.Current;
            if(g?.Aircraft?.weaponManager!=__instance || !g.AssignedTo(g.Aircraft,__instance.currentWeaponStation)) return true;
            // Native multiple-selection release would start an asynchronous salvo.
            // Keep that untouched outside coordinate mode; do not accidentally salvo
            // a fixed point when the player expected a single release.
            if(!Ready || GameManager.gameState!=GameState.SinglePlayer ||
                __instance.GetTargetList().Count>1 || !Compatible(__instance.currentWeaponStation,out _))
            { g.Message("POINT RELEASE BLOCKED · CHECK STATION / TARGET LIST"); return false; }
            return true;
        }
        private static bool BeforeLaunch(MissileLauncher __instance,Unit owner,ref Unit target,
            WeaponStation weaponStation,out object? __state)
        {
            __state=_launch; _launch=null;
            GroundAttack? g=GroundAttack.Current;
            GroundPoint? point=g?.ReleasePoint(owner,weaponStation);
            if(point==null) return true;
            if(!Ready || GameManager.gameState!=GameState.SinglePlayer || !owner.LocalSim ||
                !Compatible(weaponStation,out _) || !Compatible(__instance) || weaponStation.SalvoInProgress ||
                (owner is Aircraft aircraft && aircraft.weaponManager.GetTargetList().Count>1))
            { g!.Message("POINT RELEASE BLOCKED · CHECK STATION / TARGET LIST"); return false; }
            // Context is scoped to this native launch, restored even on exceptions.
            _launch=new Release(owner,__instance.missile,point);
            target=null!;
            return true;
        }
        private static Exception? AfterLaunch(Exception? __exception,object? __state)
        { _launch=__state as Release; return __exception; }
        private static void AfterSpawn(MissileDefinition missile,Unit owner,Missile __result)
        {
            Release? release=_launch;
            if(release==null || __result==null || !ReferenceEquals(owner,release.Owner) || missile!=release.Definition) return;
            OpticalSeekerBomb? seeker=__result.GetComponent<OpticalSeekerBomb>();
            if(seeker==null) return;
            Released.Remove(seeker); Released.Add(seeker,release);
            // OnStartNetwork/Initialize may already have run inside SpawnMissile.
            // Its postfix consumes the same context. This also handles deferred init.
        }
        private static void AfterInitialize(OpticalSeekerBomb __instance)
        {
            Missile? missile=__instance.GetComponent<Missile>();
            Release? release=Released.TryGetValue(__instance,out Release saved)?saved:_launch;
            if(release==null || missile==null || missile.ownerID!=release.Owner.persistentID ||
                missile.definition!=release.Definition || !missile.LocalSim) return;
            try
            {
                GroundPoint p=release.Point;
                _target.SetValue(__instance,null); _transform.SetValue(__instance,null);
                _visual.SetValue(__instance,false); _knownVel.SetValue(__instance,Vector3.zero);
                _knownPos.SetValue(__instance,new GlobalPosition(p.East,p.Elevation,p.North));
                missile.SetTarget(null);
                Log.Info("Coordinate bomb released at fixed point P"+p.Id+"; native flight and fuse retained.");
            }
            catch(Exception ex) { Log.Warn("Coordinate bomb initialization failed: "+ex.Message); }
        }
        internal static void Dispose()
        { Ready=false; _launch=null; _patches?.UnpatchSelf(); _patches=null; }
    }
}
