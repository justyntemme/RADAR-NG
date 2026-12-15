using BepInEx.Configuration;
namespace RDA
{
    internal static class SurfaceConfig
    {
        internal static ConfigEntry<bool> Enabled=null!, Diagnostics=null!, DetailedSamples=null!, OwnOnly=null!;
        internal static ConfigEntry<float> MaxRangeKm=null!, ReferenceRangeKm=null!, SweepSpeed=null!, BudgetMs=null!;
        internal static ConfigEntry<int> RayBudget=null!;
        internal static void Bind(ConfigFile file)
        {
            Enabled=file.Bind("Surface Search","Enabled",true,"Experimental M1 surface sensor. Requires an operational powered native radar and A/G search mode. Native A/A is unchanged.");
            Diagnostics=file.Bind("Surface Search","Diagnostics",true,"Bounded 10-second summaries and rotating surface CSV logs for sensor calibration. No per-frame file writes.");
            DetailedSamples=file.Bind("Surface Search","DetailedSamples",false,"Opt-in diagnostic samples: at most 16 per 10 seconds. Unit type and rejection reason only; never added to radar returns.");
            OwnOnly=file.Bind("Surface Search","OwnSensorOnly",false,"A/G scope shows only simulated surface-radar measurements, useful for calibration. Does not change native datalink or aircraft settings.");
            MaxRangeKm=file.Bind("Surface Search","MaxRangeKm",40f,new ConfigDescription("Generic M1 maximum, additionally capped by the native radar's reported range.",new AcceptableValueRange<float>(5,80)));
            ReferenceRangeKm=file.Bind("Surface Search","ReferenceRangeKm",20f,new ConfigDescription("Calibration distance for a 4 m radius target at favorable grazing angle; approximate signal model, not certified radar performance.",new AcceptableValueRange<float>(2,40)));
            SweepSpeed=file.Bind("Surface Search","SweepDegreesPerSecond",30f,new ConfigDescription("Surface beam scan rate. Narrowing the scan improves revisit time.",new AcceptableValueRange<float>(10,90)));
            BudgetMs=file.Bind("Surface Search","BudgetMilliseconds",.75f,new ConfigDescription("Cooperative per-frame work budget; a single physics query may exceed it. Actual maxima are logged.",new AcceptableValueRange<float>(.1f,3)));
            RayBudget=file.Bind("Surface Search","MaxQueriesPerFrame",16,new ConfigDescription("Hard physics query count limit per frame.",new AcceptableValueRange<int>(4,32)));
        }
    }
}
