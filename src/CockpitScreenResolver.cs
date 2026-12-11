using System;
using UnityEngine;

namespace RDA
{
    internal static class CockpitScreenResolver
    {
        internal static RectTransform? Resolve(object aircraft, out Component? cockpit, out string reason)
        {
            cockpit = null;
            reason = "No local cockpit";
            Type? cockpitType = GameReflect.FindType("Cockpit");
            if (cockpitType == null) return null;
            foreach (UnityEngine.Object instance in GameReflect.FindAll(cockpitType))
            {
                if (instance is not Component candidate) continue;
                object? owner = GameReflect.FindMember(cockpitType, "aircraft")?.Get(candidate);
                if (!ReferenceEquals(owner, aircraft)) continue;
                cockpit = candidate;
                object? tac = GameReflect.FindMember(cockpitType, "tacScreen")?.Get(candidate);
                if (tac is not Component tacComponent || tacComponent == null)
                {
                    reason = "Local TacScreen not initialized";
                    return null;
                }
                var canvas = GameReflect.FindMember(tac.GetType(), "canvas")?.Get(tac) as Canvas;
                var center = GameReflect.FindMember(tac.GetType(), "radarCenter")?.Get(tac) as Transform;
                if (canvas == null || center == null || !center.IsChildOf(canvas.transform))
                {
                    reason = "No native radar panel under local cockpit canvas";
                    return null;
                }
                // F-22E 1.0.5 asset: Canvas/CentreScreen/Radar/center. Mount over the
                // complete middle screen, including its native camera overlay, without
                // touching LeftScreen, RightScreen, LowerCentreScreen or the material atlas.
                var nativePanel = center.parent as RectTransform;
                if (nativePanel == null || !string.Equals(nativePanel.name, "Radar", StringComparison.OrdinalIgnoreCase))
                {
                    reason = "Unrecognized native radar panel; retain popout";
                    return null;
                }
                var screen = nativePanel.parent as RectTransform;
                if (screen != null && screen.name == "CentreScreen" &&
                    tacComponent.name.StartsWith("Aryx_KingRaptor_TacScreen", StringComparison.Ordinal))
                {
                    reason = "F-22E middle MFD (CentreScreen)";
                    return screen;
                }
                // On other native layouts use the referenced Radar rect itself. Never
                // stretch across the shared canvas: it can feed several physical screens.
                if (nativePanel.rect.width < 80 || nativePanel.rect.height < 80)
                {
                    reason = "Native radar panel has no usable size";
                    return null;
                }
                reason = "Native Radar panel";
                return nativePanel;
            }
            return null;
        }
    }
}
