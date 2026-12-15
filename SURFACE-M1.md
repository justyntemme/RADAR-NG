# Surface search M1 — experimental flight-test build

M1 adds a local, approximate surface sensor alongside NO's native detection system.
It runs in single-player, in your current aircraft, with **A/G → SURF** selected.
Native A/A detection, missile support, datalink, existing controls and the optional
cockpit adapter retain their existing paths. No new plugin dependency is needed.

## First flight

1. Use a mission with known ground vehicles or buildings. Start with a stock
   radar-equipped aircraft (FS-12 is a useful baseline), then repeat in F-22E.
2. Turn the aircraft's native radar on. Select A/G, then SURF (search), AUTO
   elevation and a 32 km display range. Fly level toward known ground units;
   begin around 10–15 km at roughly 1–3 km AGL. Those are test conditions, not
   guaranteed detection ranges. Radar power, terrain, size and geometry matter.
3. The MFD/PiP status should show **M1 SEARCH**. The scope sweep is the actual
   M1 beam. Allow a complete sweep; narrowing width improves revisit time.
4. Unknown measured returns say **SURFACE**, source **SURF**. They carry no
   magically inferred identity or faction. Native fresh visual/datalink reports
   can provide a separate identified report for the same unit.
5. Put the targeting cursor over a fresh SURF return and use **Contact → PT**.
   This freezes the measured coordinate. **Assign WPN** remains an explicit,
   separate operation for compatible bombs; see [GROUND-ATTACK.md](GROUND-ATTACK.md).
   Unknown surface returns are not automatically added to the native target list.
6. Turn the radar off or point away: measurements should age, coast and expire.
   The prior point stays fixed. A moving vehicle does not drag an assigned GPS point.
7. Repeat behind a ridge. Compare an exposed target with an obstructed one.
   Report aircraft, AGL, approximate distance, mode and what the status said.

No new test mission or HOTAS binding is installed by this milestone. Existing
missions with ground units work; a fixture with surveyed terrain and known
obstructions is still useful for subsequent calibration.

## What the sensor does

- Incrementally examines NO's existing unit registry; supports GroundVehicle and
  Building targets. Does not search the Unity scene. Ships/SEA are not simulated
  by M1 (native naval reports can still be displayed).
- Requires an operational, activated local native radar with at least 95% of its
  requested electrical power, a valid scanner and no native jam indication.
- Caps range to the lesser of the native radar range and the M1 range setting.
  Uses the native hardware cone plus selected search width/centre. AUTO elevation
  estimates depression from native AGL and the displayed range; the search fan is
  ±10° vertically. Manual elevation works too.
- Applies a triangular beam sweep, an approximate target-size / range-to-fourth-
  power / grazing-angle signal gate, three static-geometry coverage probes and
  a native static-layer obstruction ray. All queries ignore triggers.
- Stores only successful measurements in a bounded 256-track history. Positions
  are quantized horizontally by 5–50 m according to range; no hidden live velocity
  is used to update a return between scans. Surface IFF is unknown.
- Does not call native DetectTarget, add reports to faction HQ, or grant native
  HUD/world-marker eligibility. Fresh native reports take priority during fusion;
  a fresh SURF measurement can replace an aged native report without retaining
  its unconfirmed identity. Contact → PT is the route for unknown surface returns.

This is **GENERIC_M1**, not a validated real-aircraft radar model. There is no
SAR/DBS imagery, terrain-intensity map, GMTI velocity discrimination, sea clutter,
RCS/aspect database, waveform-dependent surface processing or native moving-target
lock yet. The PULSE/PD control does not change M1 physics. Terrain coverage probes
are conservative evidence that geometry exists at three locations, not proof that
every intervening tile is loaded. Sparse coverage can cause false negatives; an
unloaded gap between probes can still hide an obstruction. Flight evidence must
resolve this before claiming reliable long-range terrain masking.

## Work limits and diagnostics

`com.iallemmege.RDA.cfg`, **[Surface Search]**:

| Setting | Default | Purpose |
|---|---:|---|
| Enabled | true | Enable M1; false retains native-report-only A/G |
| OwnSensorOnly | false | In A/G, display only M1 measurements for calibration; does not disable native datalink |
| MaxRangeKm | 40 | Further capped by the aircraft's native range |
| ReferenceRangeKm | 20 | Approximate 4 m-radius reflector calibration at favorable grazing angle |
| SweepDegreesPerSecond | 30 | Nominal sweep speed; slows under processing pressure |
| BudgetMilliseconds | 0.75 | Cooperative time allowance for one sensor update |
| MaxQueriesPerFrame | 16 | Hard physics-query limit |
| Diagnostics | true | Aggregate counters/timings, every ten seconds in A/G |
| DetailedSamples | false | Opt-in, maximum sixteen rejection/detection examples per ten seconds |

At most 64 registry entries are visited per update. The sweep waits until entries
have had their turn and advances by at most 0.1 seconds of nominal scan time per
completed pass. It never repays a large backlog in one frame. Every physics query
checks the remaining time allowance. Unity cannot preempt a query already running,
so 0.75 ms is a target, not a hard wall-clock guarantee. Dense scenes can reduce
revisit rate and cause tracks to coast; the registry-pass duration exposes this.
There is no candidate iteration or physics querying in menus or on the A/A page.
Track fusion runs at the existing contact-refresh rate and remains capped at 256
additional entries. Rendering uses the existing scope, not another renderer.

Logs: `BepInEx/logs/RADAR-NG/surface-current.csv`, plus one rotated
`surface-previous.csv` (approximately 1 MB each). Summaries also have the
`[surface-m1]` prefix in the normal BepInEx log. One immutable batch at a time is
queued to a background writer; slow storage drops batches instead of blocking
flight or growing a queue. No Unity objects are accessed on that worker.

Summaries include state, aircraft, AGL, range/angles, registry size and visits,
track count, query count, budget yields, registry-pass maximum duration, each
rejection count, sensor-update mean/max time and game-frame mean/max time. Sensor
timing excludes the infrequent summary formatting and existing display refresh;
the game's overall frame measurement covers more than this plugin. Existing
**[Debug] PerformanceDiagnostics** can separately measure contact refresh and
drawing. Detailed sample IDs/types are diagnostic ground truth, not pilot returns.

For performance comparisons, repeat the same aircraft, scene, camera and route
with Enabled true/false, including a dense ground scene. Compare worst frames as
well as means. Do not attribute a whole-frame difference solely to this sensor
without comparable runs. Collection is bounded; actual flight cost and detection
quality have not yet been measured for this build.

## Next milestone evidence

- Are distant terrain probes absent even when the ground is visually rendered?
- Do native scanner orientation and power checks work on stock FS-12 and F-22E?
- What target sizes/ranges produce Weak versus Detected, in level and banked flight?
- Do measured ridge obstructions agree with Occluded outcomes?
- Do registry-pass latency, budget yields, contact refresh or drawing dominate?
- Does Contact → PT preserve the measured coordinate across floating-origin moves?

Local regression checks cover sweep timing, invalid inputs, signal scaling,
hard query/entry caps, stopping after a slow query, backlog avoidance, capacity
and track expiry. They do not substitute for Unity physics or flight calibration.
