# RADAR integration API 1.1

Version 1.1 adds the optional ground-point snapshot, capabilities, contextual page
and five commands documented in [GROUND-ATTACK.md](GROUND-ATTACK.md). Existing 1.0
sessions and positional snapshot constructors remain supported.

Status: implemented on NG. Source, consumer compilation and deterministic contract
checks are validated locally. Physical cockpit mounting, clipping and mouse/HOTAS
coexistence still need a flight test with the consumer adapter. Nothing in this API
requires NOclickablecockpits. Existing BIA Runtime requirements remain unchanged.

## Loading and ownership

All public types live in **RDA.dll**, namespace `RDA.Integration`. API version **1.1**
is independent of the plugin's release/assembly version. The host should discover
RADAR by BepInEx GUID `com.iallemmege.RDA`, then check `RadarApi.MajorVersion` and
`MinorVersion`. Load the RDA-typed optional adapter only after discovery; catch
assembly/type/version failures at that optional boundary. Do not reference RDA types
from the host's core assembly or require RADAR for the core plugin to load. Do not
ship a second RDA.dll with the adapter.

Connect explicitly with the adapter's enabled `Behaviour`. Presence alone does not
activate anything. A session can exist in the menu, but mounting/flight commands
require an aircraft. NG manual designation must be enabled to establish a session.
No connection, attachment, visibility change or disconnect rewrites RADAR config.
Explicit user commands such as range or orientation retain their normal persistence.

**All API calls, property access, callbacks and disposal belong on Unity's main
thread.** Snapshot values may be copied for off-thread consumption. Callbacks are
read-only: queue work for the next Update rather than executing commands or mounting
inside them (`Busy` is returned). Disposal is allowed during a callback.

## Public signatures

```csharp
public static class RadarApi {
    public const int MajorVersion = 1, MinorVersion = 1;
    public static bool TryConnect(int apiMajor, int minimumMinor,
        UnityEngine.Behaviour owner, string consumerId,
        out IRadarSession? session, out string reason);
}

public interface IRadarSession : IDisposable {
    bool IsConnected { get; }
    RadarSnapshot Snapshot { get; }
    IReadOnlyList<CommandSpec> Commands { get; }
    CommandResult Execute(string commandId, float value = 0, float secondaryValue = 0);
    IDisposable Subscribe(Action<RadarChange> listener);
    IRadarPresentation CreatePresentation(string presentationId);
    CommandResult SetInputContext(RadarInputContext context);
}
public interface IRadarPresentation : IDisposable {
    RadarPageSnapshot Page { get; }
    CommandResult Navigate(string pageId);
    CommandResult ExecuteFunction(string functionId, long expectedFunctionRevision);
    CommandResult TryAcquireDisplay(UnityEngine.RectTransform contentContainer,
        out IRadarDisplayLease? lease);
}
public interface IRadarDisplayLease : IDisposable {
    bool IsValid { get; }
    RadarDisplayOutput Output { get; }
    CommandResult SetVisible(bool visible);
}
```

Exact DTO signatures are in [Contracts.cs](src/Integration/Contracts.cs) and
[DisplayContracts.cs](src/Integration/DisplayContracts.cs). These are immutable
records/read-only snapshots; consumers cannot write authoritative state. `Commands`
is a discovery catalog, **not a list to put on the main MFD**. No raw units, contact
collections, detector objects or native weapon managers are exported.

At most eight sessions, four presentations per session and eight subscribers per
session are supported. Invalid presentation IDs/duplicate IDs or resource limits
throw argument/operation exceptions. Command failures return `CommandResult`:
`Applied`, `NoChange`, `Unavailable`, `Unsupported`, `InvalidArgument`, `StaleContext`,
`Disconnected`, `WrongThread`, `Busy`, or `Failed`. `Applied` means the operation was
processed, not that a physical radar/seeker lock exists. Designation checks native
weapon-list readback. A clamped increment can succeed without changing the value.

## State, capabilities and notifications

`RadarSnapshot` includes revision, aircraft generation, availability, native radar
power, domain (`air`/`surface`), mode (`standby`/`search`/`tws`/`acm`/`track`), waveform,
display range, full display scan width and maximum width, scan centre, elevation,
cursor focus, preview/primary IDs, selection count, input availability, orientation,
PiP visibility and capabilities. IDs are informational and cannot be supplied to
designate an arbitrary contact; designation operates on RADAR's validated preview.

`FlightInputAllowed` reports base flight/modal availability; `HotasInputAllowed`
additionally accounts for mouse-pointer context. Individual commands can still be
unavailable (for example, no fresh preview, cursor unfocused, or ACM's fixed width).
Use the page functions' current enabled/reason fields and always inspect dispatch
results. Availability is re-evaluated at execution, not trusted from a prior snapshot.

Capabilities advertise air/surface domains, measured manual designation, Unity UI
mounting and **display** scan width. Native antenna steering, native scan-width
control, SAR mapping and GMTI are explicitly false. Waveform/search-mode controls
remain RADAR display behavior; native detection and missile guidance stay with NO.

`Subscribe` immediately supplies the current snapshot. Subsequent notifications are
coalesced to at most 10 Hz with flags `State`, `Capabilities`, `Pages`, `Display`.
Commands refresh cached state immediately; notification delivery is deferred. No
contact-position stream or per-sweep callbacks are emitted. Consumers read cached
presentation/output snapshots after relevant notifications, rather than scanning
game objects. A final `Disconnected` notification applies only to that session.
An exception from a subscriber releases its session and display, preserving RADAR.

## Contextual pages and function revisions

Each presentation has independent navigation. Stable IDs:

| Page ID | Functions |
|---|---|
| `radar.main` | Modes, domain toggle, range −/+, Scan, Targets, Display |
| `radar.modes` | Back, A/A, A/G, supported search modes, waveform |
| `radar.scan` | Back, width cycle/−/+, centre left/right/reset, elevation +/−/auto |
| `radar.targets` | Back, designate, nearby, next primary, remove, clear, cursor focus |
| `radar.display` | Back, orientation, open/close PiP, settings, bindings |
| `radar.ground` | Back, point from contact/cursor, assign/unassign weapon, clear point |

Subpages change the contextual legends/functions; the live radar plot continues
rendering. There are no clickable touchscreen buttons on the cockpit page. A host
may paginate functions to suit its bezel and use `Role`, `Kind`, `Group`, `Order`
and `Value` when authoring its profile. The host owns physical button positions and
informational label layout. RADAR owns function meanings and page hierarchy.

Every `PageFunction` contains `Id`, `CommandId`, `Argument`, `Label`, `Description`,
`Role`, `Kind`, `Value`, `Enabled`, `Selected`, `DisabledReason`, `Group` and `Order`.
`Argument` carries the destination for navigation functions. Use `ExecuteFunction`
instead of dispatching those navigation commands through the global session.

On bezel **press**, capture the function ID and `FunctionRevision`; on release,
execute that pair if the gesture still hits the same physical button. A page change,
function reassignment/order change, or new aircraft invalidates it. Range, elevation,
selection values and enabled/selected-state changes do **not** change that revision.
Execution still rechecks current eligibility. Never retry a stale gesture against a
fresh revision automatically. `RadarSnapshot.Revision` is telemetry/state revision
and must not be used as a click token.

## Commands

Use constants from `RadarCommands`. The dispatcher is shared by NG's PiP, built-in
keyboard/HOTAS paths and external sessions. It keeps sensor eligibility and native
weapon selection inside RADAR. Independent legacy control paths remain for users
who explicitly disable NG manual designation.

| Commands | Behavior / arguments |
|---|---|
| `radar.domain.air`, `.surface`, `.toggle` | Set/switch A/A–A/G |
| `radar.mode.search`, `.tws`, `.acm`, `.track`, `.standby`, `.cycle` | Supported modes only; TWS/ACM unavailable in A/G |
| `radar.range.increase`, `.decrease` | Separate range steps |
| `radar.range.set` | `value`: display range in km, 2–400 |
| `radar.scan-width.cycle`, `.increase`, `.decrease` | 25%, 50%, 100% of mode/hardware display envelope; fixed in STBY/ACM/TRK |
| `radar.scan-center.left`, `.right`, `.reset` | Steer the display search centre, separate from width |
| `radar.elevation.up`, `.down`, `.auto` | Display elevation controls; ACM is boresight |
| `radar.antenna.center` | Recenter scan/elevation and select manual elevation |
| `radar.waveform.cycle`, `radar.orientation.toggle` | Display waveform and heading-up/north-up |
| `radar.cursor.focus` | Toggle radar targeting cursor focus |
| `radar.cursor.move` | `value`, `secondaryValue`: x/y rates in [-1,1], once per frame; RADAR integrates time |
| `radar.cursor.point` | x/y normalized plot position, inside the unit circle; +x right, +y up |
| `radar.target.designate-preview`, `.nearby`, `.next-primary`, `.remove-primary`, `.clear` | Deliberate targeting operations |
| `radar.ui.settings.open`, `.bindings.open` | Existing settings/control windows |
| `radar.ui.popout.open`, `.popout.close` | Temporary PiP visibility override; no config rewrite |
| `radar.ui.display.toggle` | Existing user display-toggle action |

Do not send cockpit-pointer positions to `cursor.point`. That command moves RADAR's
targeting cursor; physical bezel mouse interaction should only dispatch its button's
function. The two cursors are independent.

## UnityUiMount and presentation lease

Supply an **active, sized, dedicated child RectTransform under a Canvas**. Reserve
your legend margins outside it. RADAR creates and owns only its children in that
container; the host retains its container, camera, render texture and aircraft mesh.
No standalone render texture is exported in v1. The existing cockpit canvas/texture
can carry the mounted UI without an extra capture camera or texture-copy pipeline.

Preparation happens before standalone mounting is suspended. A successful lease
starts visible, initially `Preparing`, then `Ready` once the page renders. A visible
page that cannot render within three seconds fails and restores standalone handling.
Attachment failure leaves automatic mounting alone. A second lease returns `Busy`.

`RadarDisplayOutput` describes generation, backend `UnityUiMount`, `ContentBounds`,
`PlotBounds`, `Size`, `RotationDegrees` and `Status`. Bounds are normalized within the
supplied container, origin **bottom-left**, +x right, +y up. Content fills [0,1]²;
plot bounds describe the radar circle's enclosing rectangle, excluding RWR. Size is
in parent UI units, not necessarily texture pixels. Rotation is 0° in this local
coordinate system; the host's container/canvas transform supplies physical rotation.
Resize/status changes trigger display notifications. Treat the generation as a
mount lifetime, not a telemetry revision. No owned mutable renderer/texture handles
are handed to consumers.

`SetVisible(false)` deliberately hides the radar page while retaining the lease.
Automatic mounting and automatic PiP fallback remain suppressed; simulation,
measurement history and weapon support continue. The configured or explicitly
opened PiP can coexist. Navigating to a map/other provider is the host's responsibility.

Dispose the lease to restore RADAR's normal presentation preferences. Disposing the
presentation/session, disabling or destroying its owner, changing aircraft,
destroying the mount, disabling NG, or renderer failure also releases ownership.
RADAR does not delete native UI, modify shared textures, rewrite saved preferences,
or remount over an externally selected page while the lease is valid.

## Pointer/input context

Call `SetInputContext` on actual context transitions:

- `Normal`: default behavior; a visible unclaimed mouse cursor blocks HOTAS gestures.
- `CockpitPointer`: the cockpit mouse is interacting with physical controls; HOTAS
  radar targeting remains usable despite the visible pointer.
- `Modal`: capture/menu/binding interaction; radar flight inputs are blocked.

Modal claims take precedence across sessions. Pause, focus loss, RADAR settings and
RADAR binding capture still block flight input. Release the claim on leaving cockpit
interaction and dispose on disable. The adapter must report modal game/host menus;
RADAR cannot infer whether another plugin's visible pointer represents a menu.
NOclickablecockpits owns suppressing mouse-look/native click actions and physical
button feedback; RADAR neither takes over the OS pointer nor invents bezel hitboxes.

## Minimal consumer

[RadarAdapterExample.cs](examples/RadarAdapterExample.cs) demonstrates optional
connection, mounting, notification handling, stale-gesture tokens, input context and
cleanup. It deliberately contains no aircraft hierarchy names or bezel geometry.
The first profile targets are the stock FS-12 Revoker and then F-22E; their physical
inspection/authoring belongs to the consumer. SR-71 is outside this integration pass.
