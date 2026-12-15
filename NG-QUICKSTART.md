# RADAR-NG manual targeting test build

This build adds deliberate targeting on the cockpit MFD and popout. It uses Nuclear
Option's actual detections and weapon selection. A selection is not a guaranteed
seeker lock; use the aircraft's normal weapon cues before firing.

## First setup

1. Launch a mission and enter your aircraft. F-22E uses the middle MFD; other supported
   radar rectangles use their native panel. The popout remains the fallback.
2. Open `/` settings and **NG throttle bindings / controls**. Use the game's normal
   mouse/menu mode to interact. The binding screen also works while paused.
3. Learn **Cursor up/right/down/left** using the throttle thumb hat, then learn its
   center as **Designate**. Press one direction at a time. It refuses buttons already
   assigned in native game maps. Existing maintained switches can stay in position.
4. Optionally learn **Cycle nearby returns**, **Next selected target**, **Clear
   selections**, and **Cursor focus** on unused throttle controls. Keyboard focus has
   no default assignment: existing F8 waveform/game bindings are preserved.
5. Close settings, return to cockpit control, and release the hat before using it.
   Flight-stick DATA and pinky+DATA antenna/range/mode gestures are unchanged.

The exact thumb hat cannot be identified without you pressing it. These assignments
are deliberately learned rather than guessing which physical switch you mean.
The device name defaults to `MOZA MTQ Throttle Panel`; configuration is in the existing
`com.iallemmege.RDA.cfg`, sections NG and NG Controls. Duplicate matching devices
suspend input. Bindings persist across restarts.

## Targeting

### Air-to-air and air-to-ground

The first A/G fixed-point attack workflow is documented in
[GROUND-ATTACK.md](GROUND-ATTACK.md): contact/cursor → point → explicit weapon
assignment. It is available from the PiP without clickable cockpit. This does not
add SAR/GMTI or a native GPS capability to every bomb.

- Click **A/A** or **A/G** in the popout toolbar to switch domains. Both displays
  show the current domain in their header. The cockpit MFD remains display-only.
- For MFD-only use, open `/` settings and click **A/A–A/G key** to learn a keyboard
  shortcut (modifiers supported; Esc cancels, Backspace clears). Choose an unused
  game/mod binding; RADAR's settings and display-toggle keys are reserved.
- Alternatively learn **Switch A/A - A/G** in **NG throttle bindings / controls**.
  This appends a new optional binding; existing hat/button assignments are retained.
  Neither keyboard nor throttle domain switching has a default assignment.
- **A/A:** confirmed aircraft and missile contacts. F7/MODE cycles STBY, SRC/RWS,
  TWS, ACM and TRK. **ACM** is now an air-only boresight display gate (up to 10 km,
  ±10° azimuth/elevation, further bounded by the aircraft profile). BORE denotes
  its fixed centre; antenna slew does not move this gate. Acquisition stays manual.
- **A/G:** confirmed ground and naval contacts. F7/MODE cycles STBY, SURF and TRK;
  air-only TWS/ACM shortcuts do nothing here. This is a surface-contact PPI, not
  synthetic terrain imagery, SAR or GMTI. The experimental [Surface M1 sensor](SURFACE-M1.md)
  adds its own bounded vehicle/building search in single-player SURF mode;
  it does not modify native detection or faction reports.
- The popout's **W** button cycles display search width through 25%, 50% and 100%
  of the current envelope, independent of scan-centre steering. ACM/TRK/STBY keep
  fixed width. This changes the drawn search window and M1 surface beam width,
  not the native detector.
- Each domain remembers its own mode during the sortie. A new aircraft starts in
  A/A SRC/RWS. Native radar power, waveform display choice and zoom are separate.
- Switching domains preserves measurement history and native weapon selections.
  Selected targets in the other domain disappear from the scope; the readout says
  **PRIMARY IN OTHER DOMAIN / SELECTION RETAINED** when applicable. Next primary
  chooses an eligible selection in the current domain. Returning reveals contacts
  only while their measured tracks remain valid. World markers retain the normal
  sensor-evidence rules and are not filtered by this display choice.
- A mode change clears the old cursor preview and cancels held targeting gestures;
  release the hat before designating again. It does not clear the native target list.

Optional cockpit-control adapters can use API 1.0; see [INTEGRATION-API.md](INTEGRATION-API.md).
An adapter may show contextual labels beside physical bezel buttons while RADAR
continues rendering its plot. Installing such an adapter is not required. Radar's
targeting cursor is separate from the cockpit mouse pointer; an explicit cockpit
pointer claim allows HOTAS targeting while menus and pause still block it.

### Cursor and selections

- Slew the cursor over a return. A white preview bracket identifies the contact.
- Tap the learned center: add it to the selected list and make it primary.
- Designate another return: both stay selected; the newly chosen one is primary.
- Tap an already selected return to promote it without clearing the others.
- Hold center for 0.7 seconds: remove only the primary. Release does not designate.
- Cycle nearby returns when formation members overlap. It cycles only returns near
  the cursor, not every aircraft in the mission.
- Next selected target cycles through all selected contacts with fresh measurements.
- Clear selections removes all current native selections. No targets are acquired
  automatically by NG when the list becomes empty.
- CUR ON/OFF gates the cursor controls. Pause, focus loss, menus, cockpit mouse mode,
  disconnect and aircraft change require neutral controls before accepting gestures.

For a mouse-only test, enable **Enlarged popout: also visible** in `/` settings. In
mouse mode, click a return to designate, right-click to cycle nearby returns, or use
Designate/Nearby/Next primary/Remove/Clear all buttons. The popout and MFD use one
cursor and one selection state. The popout also has range/mode/waveform controls.

## Display

- White bracket: cursor preview. Larger amber diamond: primary selection; smaller
  diamonds: other selected contacts. Selection does not force a switch to TRK.
- Solid return: local confirmed observation. Hollow square: datalink.
- Hollow amber return and COAST: last measurement is aging. It disappears after
  its lifetime, normally 12 seconds; coasting contacts cannot be newly designated.
- OWN: local radar/visual detector confirmation. DL: native faction report.
- SURF: unknown surface return from the experimental M1 sensor; use Contact → PT
  for a fixed coordinate, rather than expecting a native identified target lock.
- Readout: preview (or primary), distance, source, freshness/age and altitude.
- Footer S: selected count/limit; D: linked contacts; R: RWR threats.
- Vertical tape: antenna elevation/search-height cue; numeric EL and AUTO/MAN remain.
- Display zoom is independent of native detection range. The range-scaled scan cue
  shows the sensor envelope; zooming to 160 km does not create a 160 km radar.
- Radar OFF is native hardware state. SRC/TWS/TRK and PULSE/PD/CW are RDA display
  modes here, not a replacement simulation of War Thunder radar or seeker physics.

Sensor-based world markers remain configurable in `/` settings. Own detection or
fresh faction datalink permits them; selection alone never creates evidence. Scope
coast symbols can remain after a world marker has expired, without revealing live
unobserved position.

## Flight test

1. Use two non-stealth targets ahead at BVR range. Confirm returns appear from actual
   detection before you use the normal target selector.
2. Select each through the cursor; verify both remain designated and the native
   weapon primary follows the newly selected one.
3. With three targets, cycle primary through all three; promote the first manually.
4. Put two returns close together; use Nearby and confirm the preview changes before
   designating. Empty scope must not select a remote unknown target.
5. Remove only the primary, then Clear. TWS must not silently reacquire either.
6. Lose detection: observe age/COAST/expiry. If AWACS or other friendly sensors still
   report the target, DL may legitimately keep it fresh. The target should not follow
   its true maneuvers on the scope after all observations stop.
7. Zoom out/in, switch heading/north-up, open/close the popout, and compare cursor and
   primary state. Try a valid distant datalink target beyond your radar range.
8. Pause/unpause with the hat held, alt-tab, and respawn or switch aircraft. No stale
   input should designate a target on resume; release before using controls again.
9. Check F-22E and the Eclipse MFD, adjacent instruments, RWR, missile camera and
   weapon guidance. Those integration/visual checks need a live flight.
10. With detected aircraft and ground/naval targets, switch A/A–A/G using the
    popout, learned key and optional throttle button. Confirm both headers agree,
    domains filter correctly, and selections survive switching back. Try switching
    with designate held, CUR OFF, paused, and after changing aircraft.

Build and deterministic regression checks are available locally. This document is a test guide,
not a claim that all aircraft layouts and third-party controls have been flight-tested.
New work stays on the private NG branch; the upstream performance PR is unchanged.
