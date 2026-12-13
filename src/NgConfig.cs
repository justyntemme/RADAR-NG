using BepInEx.Configuration;
using UnityEngine;

namespace RDA
{
    internal static class NgConfig
    {
        internal static ConfigEntry<bool> Manual = null!;
        internal static ConfigEntry<float> FreshSeconds = null!, CoastSeconds = null!, CursorSpeed = null!;
        internal static ConfigEntry<int> MaxSelections = null!;
        internal static ConfigEntry<KeyboardShortcut> Focus = null!, DomainShortcut = null!;
        internal static void Bind(ConfigFile file)
        {
            Manual = file.Bind("NG", "ManualDesignation", true, "Use measured tracks and deliberate MFD selection; disable legacy auto-acquisition.");
            FreshSeconds = file.Bind("NG", "FreshSeconds", 4.5f, new ConfigDescription("Fresh measurement interval, bridging native scans.", new AcceptableValueRange<float>(.5f, 10f)));
            CoastSeconds = file.Bind("NG", "TrackLifetimeSeconds", 12f, new ConfigDescription("Expire measured tracks after this age. Coasting never reads live target position.", new AcceptableValueRange<float>(5f, 30f)));
            CursorSpeed = file.Bind("NG", "CursorSpeed", .55f, new ConfigDescription("Normalized scope radii per second; accelerates gently when held.", new AcceptableValueRange<float>(.1f, 2f)));
            MaxSelections = file.Bind("NG", "MaxSelections", 8, new ConfigDescription("Pilot designation limit, further bounded by the aircraft profile; not a missile guidance capability.", new AcceptableValueRange<int>(1, 32)));
            Focus = file.Bind("NG", "CursorFocus", new KeyboardShortcut(KeyCode.None), "Optional cursor-focus shortcut. Default unassigned to preserve existing flight/game bindings; use CUR ON/OFF or bind a throttle button.");
            DomainShortcut = file.Bind("NG", "ToggleDomain", new KeyboardShortcut(KeyCode.None), "Switch A/A and A/G display/targeting modes. Learn a keyboard shortcut in / settings or a throttle button in NG controls. Unassigned by default to preserve existing controls.");
        }
    }
}
