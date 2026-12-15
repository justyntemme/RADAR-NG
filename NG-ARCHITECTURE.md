# RADAR-NG: cockpit radar and deliberate target selection

Status: the manual-targeting release implements measured track history, a shared cursor,
nearby-return cycling, deliberate multiple designation, primary switching/removal,
native-list reconciliation, a throttle binding screen, and the cockpit elevation tape.
Build/regression validation passes; live pilot validation of this release is pending.
See [NG-QUICKSTART.md](NG-QUICKSTART.md) for controls and the flight test sequence.

NG now has separate A/A and A/G domains, with per-domain mode memory. All domain
inputs call the same targeting/mode-state operation. A/G displays measured ground
and naval contacts; ACM is a bounded air-only boresight display gate. Domain and
ACM gating is shared by contact filtering, both renderers and designation. Domain
changes retain native selections and measurement history, clear stale cursor
previews, and require neutral HOTAS input. This applies to NG manual designation;
the explicitly selected legacy implementation retains its previous behavior.

The optional integration foundation is implemented as RADAR-owned API 1.1 in RDA.dll,
with continued support for 1.0 consumers.
See [INTEGRATION-API.md](INTEGRATION-API.md) for public signatures, contextual pages,
notification/revision rules, the exclusive reversible Unity UI mounting lease and
a consumer example. No bezel geometry or dependency on NOclickablecockpits is added.
The host owns aircraft profiles, physical button hit testing and informational legends.
NG PiP/hotkeys/HOTAS and public sessions share validated semantic operations. Search
width is separate from steering and native radar physics; it also controls the
experimental M1 surface sensor's search sector.

The A/A sensor model remains the native game's; NG does not implement new native
STT/seeker physics or antenna steering. In single-player A/G SURF mode, the optional
[M1 surface sensor](SURFACE-M1.md) adds bounded vehicle/building search, terrain
queries and unknown measured returns. It has its own approximate signal model and
scan scheduler; it does not write native faction reports or grant world markers.
The DATA-hat controls the displayed search volume and M1 antenna settings. Native
A/A detection, guidance and faction reporting retain their existing paths.
A selection is labeled SEL, not a claimed physical radar lock. Ground-point
designation and explicit compatible-bomb assignment are described in
[GROUND-ATTACK.md](GROUND-ATTACK.md).

Implementation details:
- Native detection callbacks capture global position and velocity only at observation.
  A bounded 1,024-entry store deduplicates and rejects old timestamps. Six-second local
  marker memory is separate from default 4.5-second fresh/12-second track lifetime.
  Coasting extrapolates the stored velocity; native datalink reports carry position only
  and therefore coast stationary. Global positions survive floating-origin shifts.
- OWN means an actual local detector confirmation (radar/visual). The shared native
  callback does not reliably identify the modality, so it is not labeled radar-only.
  DL means a fresh native HQ report; provenance beyond that is unavailable in the game.
- Cursor hit testing and both display paths cap at the same first 256 eligible returns.
  Selection never manufactures a detection. Old returns are hollow amber; new
  designation requires a fresh, sensor-eligible contact.
- Native AddTargetList/RemoveTargetList calls occur only on pilot actions and are read
  back for confirmation. Adding/promoting preserves the other selected contacts.
  Stable cycle order avoids alternating between only the first two targets.
- Profile bounds and a configurable default limit of eight cap new NG selections;
  unknown capacity-derived aircraft conservatively use four. These are designation
  limits, not a claim about simultaneous missile channels. Native externally created
  selections are respected rather than pruned to this limit.
- The learn screen reads the exact MOZA throttle device and rejects controls already
  mapped in native Rewired maps. No game input maps, registry settings or axes are
  changed. Maintained panel switches are ignored during learning; only new presses
  are captured. Peer-mod raw-button mappings still need pilot verification.
- Track and cursor work has bounded aggregate counters/timers. No global scene scans
  or radar query results are used to manufacture measurements.

## First delivery

The `NG` branch includes the confirmed-local-detection performance fix from `main`.
The first feature delivery adds a native Unity UI radar page using the existing RDA
contact snapshot. It prefers the F-22E middle MFD, retains a popout fallback, and removes
the default extra 20 km air-contact display cap. It does not change HOTAS gestures,
automatic acquisition, native weapon targeting or the radar simulation.

F-22E 1.0.5 asset inspection identifies the live attachment path as
`Cockpit.tacScreen -> canvas/CentreScreen`, with the native radar under
`CentreScreen/Radar/center`. The container is about 285 x 275 canvas units. The page
adds only its own child objects; it does not replace the shared screen material, change
adjacent instruments, or turn off native radar processing. Other aircraft can use the
native `radarCenter` parent when it is an identifiable `Radar` rectangle. Unknown
layouts retain the overlay. In-game fit/readability is pending pilot verification.

Pilot testing confirmed the F-22E page works. FS-41 Eclipse 1.2.2 uses
`Canvas/Mask/RadarPanel/Radar`, with RadarPanel rotated -90 degrees in the texture
layout. An additional RectMask2D on the rotated page produces an invalid clip rect.
The Eclipse correction retains the native axis-aligned Mask and omits that redundant
page mask; live retesting is pending. The popout remains available until the cockpit
scope has a nonempty mesh and is not culled. Heading-up is the intended pilot default;
the existing N key switches it with north-up.

## Pilot workflow

1. Select a search region with antenna azimuth/elevation and display range.
2. See individual measured returns, with own-radar and datalink information distinguishable.
3. Move the throttle thumb-hat cursor over the desired return. A preview bracket identifies the
   exact contact a press will designate, including in a close formation.
4. Tap to designate that contact; select additional tracks deliberately when supported.
5. Maintain one explicit primary target for weapons/readouts. A new, closer contact never
   silently becomes primary. Undesignate without clearing unrelated tracks.
6. Recognize loss of radar updates: the symbol coasts, shows its age, then expires.

This interaction should feel familiar to a War Thunder radar user. The first targeting
release should not claim War Thunder's detection, missile-guidance or STT physics.

## Architecture

```mermaid
flowchart LR
    Native[Confirmed native sensor events] --> Measurements[Sensor measurements]
    Link[Legitimate faction reports] --> Measurements
    Measurements --> Store[Track store]
    Store --> Snapshot[Immutable display snapshot]
    Snapshot --> Cockpit[Cockpit scope]
    Snapshot --> Popout[Popout scope]
    HOTAS[HOTAS and focused display] --> Cursor[Cursor and hit testing]
    Snapshot --> Cursor
    Cursor --> Designation[Designation controller]
    Designation --> Bridge[Native target-list bridge]
    Bridge --> Feedback[Native selection feedback]
    Feedback --> Designation
    Designation --> Snapshot
```

**Sensor measurements.** A small adapter converts confirmed detection events into a
timestamp, stable identity, measured position/velocity, sensor identity and available
identification confidence. It records only information the game actually supplies for
that detection. Local visual/IR information and faction reports must not be relabeled
as own-radar returns. No scene-wide visibility guesses, global query hooks, or default
HUD-marker scraping. A runtime Unit reference is an integration handle, not permission
to read an undetected target's current position or name.

**Track store.** Keep measurement history independently of display refresh. Each entry
holds last measured state, last measurement time, contributing sources, identification
confidence and freshness. Repeated callbacks deduplicate by sensor/target/update period.
Use explicit Fresh -> Coast -> Lost transitions, with bounded history and expiry. Coast
uses the last measured position/velocity and an increasing uncertainty indication; it
must not follow the live Unit transform after detection stops. Clearing a screen or
changing its range does not delete otherwise valid tracks. Aircraft changes and mission
exit clear ownership-specific state.

**Display snapshots.** Both cockpit and popout consume the same stable list, primary
designation and cursor state. Geometry is pure bearing/range projection; rendering never
discovers targets or writes the weapon list. Separate scan coverage, sensor range and
display scale. Current RDA ties some acquisition gates to display range; audit and split
those concerns before adding cursor-driven range stepping or richer scan modes.

**Cursor and hit testing.** Store cursor position in normalized scope coordinates. Map
the chosen throttle thumb hat to a velocity with gentle acceleration; make sensitivity configurable.
Hit-test only rendered, eligible returns within a small screen-space bracket. Maintain
the preview identity until deliberate movement or disappearance changes it. For
overlapping contacts, offer a magnified patch or explicit local cycling; never cycle
every target in the battlefield. Selection resolves against the snapshot the pilot saw,
then revalidates against current track state before committing.

**Designation controller.** Keep radar mode, radar track state, native weapon selection
and pilot designation as separate concepts. RDA currently changes to TRK when the
native target list becomes nonempty; that cannot remain the definition of a radar lock.
Manual mode must also stop TWS auto-acquisition from overwriting the pilot's primary
target. Preserve explicit states such as selected/coasting, selected/no radar track and
designation rejected. Never report a successful weapon lock solely because a UI bracket
was drawn. Track-count limits come from reviewed aircraft capabilities, with conservative
fallbacks for unknown aircraft mods.

**Native target-list bridge.** Reuse the game's normal targeting methods and verify the
resulting target list. Add/remove/reorder only through the designated interaction,
preserving other selected contacts where supported. Do not bypass weapon range, seeker,
line-of-sight or guidance rules. Tactitools and normal game controls can change the list
too: reconcile these changes without an Update loop fighting another plugin's choice.

## Controls and focus

The pilot has selected a multiway thumb hat on the throttle quadrant for cursor slew.
Do not repurpose the flight-stick DATA hat for cursor movement. The exact throttle hat
and its device/button identifiers still need verification against current bindings.
The binding screen implements these actions; physical thumb-hat identification is completed by the pilot using Learn.

| Control | Radar-focused action |
| --- | --- |
| Throttle thumb hat, directions | Slew acquisition cursor |
| Chosen throttle hat center tap, if available and unassigned | Designate previewed return / make it primary |
| Chosen throttle hat center hold, if suitable | Undesignate primary |
| Flight-stick DATA hat | Preserve existing antenna steering and center reset/auto gestures |
| Pinky + DATA | Preserve existing range, waveform, mode and visibility actions |
| TARGET controls | Preserve existing MFD functions |

Audit current game, adapter and virtual-controller bindings before assigning the throttle
hat or designation buttons. A saved binding snapshot alone does not identify which physical
thumb hat the pilot intends. Verify the physical control and live device IDs before applying
bindings; if its center press is unavailable or occupied, choose a nearby unused button.

One input router owns each new action; do not allow the same gesture to trigger both
cursor movement and an existing game/plugin action. Inputs are gated to local aircraft,
unpaused gameplay and radar focus, and reset on focus loss. Cockpit and popout share
focus and state rather than handling one press twice. Preserve the current DATA-hat
antenna adapter when introducing throttle cursor input.

## Delivery sequence and acceptance

The installed sensor-based hostile marker policy is retained alongside the antenna tape. `Contacts.SensorBasedMarkers` defaults on and also appears in the `/`
settings menu; off restores native/assisted presentation. It applies to every mission.
Own-aircraft radar or visual confirmations authorize a marker for a configurable short
memory interval (six seconds by default, to bridge native four-second radar scans).
Fresh native faction datalink also authorizes it, including beyond own-radar range.
Native HUD markers/selection and RDA's world TRK label use the same eligibility rule.
Selection alone cannot create or refresh an MFD measurement. Strict mode relies on
native sensor reporting instead of rebroadcasting selected/display contacts into HQ.
Display scale can extend beyond own-radar range so distant valid datalink reports can
be viewed. This does not extend native detection or guidance. Friendly icons are retained.

Acceptance: no source means no hostile marker or new native selection; local radar,
visual observation or fresh datalink permits it; expired evidence hides it; a valid
96 km datalink contact can be plotted at 160 km scale; disabling the option restores
native behavior. Confirm these across aircraft switches and respawns. Other mods may
draw their own independent overlays, so validate coexistence rather than assuming that
filtering the native HUD suppresses every third-party drawing path. The native HQ
database does not record who authored a report: external mods or missions that explicitly
refresh it are indistinguishable from native faction reports in this first increment.

1. **Current display delivery:** validate the F-22E center screen, adjacent instruments,
   target/camera interaction, visibility toggle, popout fallback, respawn cleanup and
   frame time. Check a genuine radar return beyond 20 km at a larger selected scale.
2. **Track foundation:** add provenance/freshness and persistent track identities while
   preserving the same displayed picture. Verify a contact cannot remain live after its
   sensor stops observing it, or change identity when another aircraft crosses it.
3. **Manual designation:** add the cursor, preview bracket and native bridge. In a quiet
   range mission, choose either of two close aircraft without the default world selector;
   change primary and undesignate; confirm the selected weapon target follows the choice.
   Verify no automatic jump to a newly arriving contact.
4. **Multiple tracks:** choose among separated and overlapping contacts, preserve one
   primary, show stale/linked tracks honestly, and handle native target-list changes.
5. **Advanced radar behavior:** only then consider true scan-volume control, revisit
   timing, RWS/TWS/STT transitions, notching/clutter and missile-support realism. Confirm
   what the game's native radar can implement before promising each mode.

Keep counters for measurements, duplicates, track expiry, designation attempts/results,
snapshot size and UI update cost. Bound retained history and marker pools. Reuse the
existing aggregate timing approach rather than emitting per-target log lines. Compare
equivalent flights with/without the popout and with dense contacts; the cockpit renderer
must not introduce extra scene scans or native radar checks.

No model service or AI is needed for these radar interactions. The remaining uncertainty
is integration behavior and sensor capabilities, which needs game-side observation and
deterministic state handling rather than generated decisions.
