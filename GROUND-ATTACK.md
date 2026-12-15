# Ground-point designation: first playable slice

This build adds explicit **fixed coordinate** targeting in A/G. It does not add
terrain radar imagery, SAR, GMTI, GPS error/jamming, a navigation route, or a bomb
release-envelope solution. Coordinate weapon mode is an adapter over NO's existing
conventional optical-bomb guidance, not a claim that those weapons have native GPS.

## Pilot workflow

1. In single-player, fly an aircraft carrying conventional guided bombs. The
   compatibility check accepts stations whose missiles use exactly
   `OpticalSeekerBomb`; unguided, nuclear, other seekers and multiplayer are excluded.
   Aircraft identity is irrelevant, so modded aircraft can use compatible stores.
2. Select A/G (the personal pinky + TARGET-centre chord still works). Open the PiP
   if clickable cockpit is not active. Its A/G row has the five point actions.
3. Slew over a fresh detected surface return and choose **Contact → PT**. This
   freezes the reported coordinate, not an invisible unit's live transform.
   Alternatively, **Cursor → PT** projects an empty cursor position onto loaded
   static terrain. This is a manual map point, not a fabricated radar detection.
   It may fail over water, unloaded terrain or where slant range is shorter than
   height above the terrain. No fake sea-level fallback is used.
4. A cyan square marks the current point. Its readout shows P-number, map east/north
   and elevation in metres. These are NO map coordinates, not invented latitude/longitude.
5. Select a compatible bomb station, keep at most one native target selected, then
   press **Assign WPN**. An amber diamond marks the assigned point. The assignment
   is a separate snapshot: saving P2 does not silently redirect a weapon assigned P1.
6. Use the game's normal release control. Gear/ground safety, ammunition, cooldown,
   flight physics, wind handling, fin deployment and fusing remain native. There is
   no automatic release or guarantee the target is reachable. Native selected-target
   bombing cues are not a calculated solution for this independent coordinate point.
7. **Unassign** restores normal weapon targeting while keeping the point. **Clear PT**
   clears both. Changing station or switching to A/A cancels the assignment; aircraft
   changes clear all point state. Already released bombs retain their release snapshot.

The new optional NG Controls entries Button10–14 are unbound by default, in the same
order as the five point actions. Existing throttle/stick bindings are unchanged.
There are no new hardcoded keyboard or MOZA assignments.

## Clickable cockpit handoff

API **1.1** adds `radar.ground` and a contextual `nav.ground` function on the A/G main
page. No existing method or positional DTO constructor was removed or changed.
The existing 1.0 adapter still connects; consumers need to map the new functions
to their own bezel layout. The current NOclickablecockpits layout has an explicit
page/function mapping, so it needs an entry for this new page and navigation action.

| Stable function/command ID | Suggested legend | Meaning |
| --- | --- | --- |
| `nav.ground` | GROUND | Navigate to `radar.ground` through ExecuteFunction |
| `radar.point.from-contact` | CONTACT | Freeze eligible cursor contact position |
| `radar.point.from-cursor` | MAP PT | Project cursor onto loaded terrain |
| `radar.point.assign-weapon` | ASSIGN | Snapshot current point for selected station |
| `radar.point.unassign-weapon` | UNASSIGN | Remove weapon assignment, keep point |
| `radar.point.clear` | CLR PT | Remove point and assignment |
| `back` | BACK | Return to this presentation's main page |

`RadarSnapshot.GroundAttack` gives immutable point/assigned-point coordinates,
source, selected weapon and compatibility status. `RadarCapabilities` adds
`GroundPointDesignation` and `CoordinateBombAdapter`. The latter reports installed
single-player support, not compatibility of every weapon. Use function availability
and dispatch results for actual assignment eligibility.

Page navigation stays presentation-local. Point state is shared. Changing point
values does not invalidate a held button; changing page/function assignment does.
Cockpit pointer and radar cursor remain independent. NOclickablecockpits needs no
native weapon access and RADAR requires no clickable cockpit DLL.

## First flight check

- Compare PiP and MFD cyan/amber symbols while turning and changing range/orientation.
- Save P1, assign it, save P2: the amber assigned symbol must remain at P1. Explicit
  Assign should move it to P2. Point numbers and coordinates must agree in the readout.
- Release at a reachable stationary ground point. Check the log for
  `Coordinate bomb released at fixed point P...` and observe the bomb path.
- After release, designate another point: the first bomb must retain its destination.
- Unassign and fire normally at a native target: native optical guidance must resume.
- Change to an incompatible weapon, switch A/A, rearm/change aircraft, pause and
  return: no stale assignment or unexpected release. Multiple native targets must
  block coordinate release instead of starting a surprise salvo.
- Check the new bezel page once the cockpit project's profile/input work is enabled.

Pure state/projection/page checks and compilation do not validate native Harmony
patch installation, actual bomb accuracy, terrain collision coverage or cockpit fit.
Those require the flight check. Navigation-waypoint import, multiple saved points,
GPS/INS error models, weapon release cues, radar scan/dwell physics and terrain
mapping remain subsequent work.
