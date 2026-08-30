# In-game acceptance matrix

> **Execution status (2026-08-30): not run.** This table defines required behavior; it is not evidence that the game-facing project compiles, loads, or passes. Fill the result and evidence columns only after testing the exact commit with the exact game build and official Modding Toolchain recorded below.

Use a disposable copy of a city and enable detailed logging while diagnosing failures.
The crowding-price signal and stand-demand gate are off by default. Enable each
only for its dedicated rows, record the exact settings, and return to defaults
for baseline and unrelated-behavior scenarios.

| Test record | Value |
|---|---|
| Commit | Pending |
| Mod version | 0.1.0 source prototype |
| Game build | Target 1.6.0f1; not yet verified |
| Official Modding Toolchain | Pending |
| Build host .NET SDK / compiler | Pending (`dotnet --info`) |
| Tester and date | Pending |
| Save copy / test city | Pending |

| ID | Scenario | Expected result | Result | Evidence / notes |
|---|---|---|---|---|
| TSO-001 | Citizen inside catchment, no request assigned (`ready-path`, `pending-path`, and `stuck-path`) | Ready path: empty curb marker is removed and the citizen re-plans. Pending/stuck: state remains untouched, the bounded fail-open diagnostic appears, and the mod does not newly strand the citizen | Not run | Capture all three required structured variants |
| TSO-002 | Citizen inside catchment, request already assigned | Request and taxi continue unchanged | Not run | — |
| TSO-003 | Citizen outside catchment on a lane that does not cross it | Vanilla curb pickup remains available | Not run | — |
| TSO-004 | Long lane crossing catchment edge | Whole lane is protected; no pickup point remains inside the circle | Not run | — |
| TSO-005 | Stand embedded in Ferry Terminal | Stand is detected and nearby curb transitions are protected | Not run | Attach scenario-specific `FerryTerminalMetrics` and logs with `TSO-005-` evidence IDs |
| TSO-006 | Stand embedded in Train Terminus | Stand is detected and nearby curb transitions are protected | Not run | Attach scenario-specific `TrainTerminusMetrics` and logs with `TSO-006-` evidence IDs |
| TSO-007 | Several stands overlap | Curb transition is disabled once; no repeated request loop | Not run | — |
| TSO-008 | Stand deleted while game runs | Its catchment disappears after the next refresh; other stands continue | Not run | — |
| TSO-009 | Add/move/delete a stand or change the radius while an unassigned call is entering the handoff window | Catchment membership is authoritative before request consumption; every ready-path call is intercepted, no citizen is cancelled against stale membership, and pending/stuck paths follow the documented fail-open rule | Not run | Instrument the curb and pending-system frame/order |
| TSO-010 | Repeated vanilla taxi-availability refresh cycles | Protected curb transitions remain suppressed after every cycle; outside lanes retain vanilla state | Not run | Record `appliedResource`, graph-action enqueue, and visible route results |
| TSO-011 | Queue below soft limit | Starting fee equals baseline | Not run | — |
| TSO-012 | Queue halfway to hard limit | Fee signal is approximately halfway to configured maximum | Not run | — |
| TSO-013 | Queue at/above hard limit | Fee signal is capped; it never compounds | Not run | — |
| TSO-014 | Queue clears | Original stand fee is restored | Not run | — |
| TSO-015 | Managed taxi count below configured limit | Vanilla `RequireVehicles` demand is left unchanged | Not run | Record `RouteVehicle`, live `DispatchedRequest`, flag, and newly created request counts |
| TSO-016 | Managed taxi count exactly at/above configured limit | Only `RequireVehicles` is cleared; subsequent excess stand dispatch is suppressed without churn, and existing assigned or active trips remain unchanged | Not run | Record the same fields across the stand tick, subsequent dispatch ticks, and end-frame playback |
| TSO-017 | Stand is already over the configured limit | Existing dispatched, arriving, boarding, occupied, and returning taxis continue unchanged | Not run | Compare taxi entity, request, target, route, and flag state before/after |
| TSO-018 | Supply experiment disabled while a stand bit is cleared | Ownership marker is removed without setting `RequireVehicles`; vanilla later recomputes ordinary demand | Not run | Disable, immediate save/reload, and unload paths all require evidence |
| TSO-019 | Passenger queue grows while stand supply is capped | Simulation remains live; passengers eventually board or choose another valid route, with no starvation loop | Not run | Record waiting count and oldest wait duration |
| TSO-020 | Master switch turned off | Fee and curb-availability baselines restore guarded values; stand-demand ownership markers are removed without setting positive demand | Not run | Confirm vanilla subsequently recomputes ordinary stand demand |
| TSO-021 | Save/reload with protected curb lanes, then disable immediately | Serialized lane baselines restore without waiting for a vanilla Taxi refresh | Not run | — |
| TSO-022 | Load a different city in the same session | No lane state or entity handle carries over from the previous city | Not run | — |
| TSO-023 | Redraw a road without changing total lane count | An observed structural change triggers immediate reconciliation, or the bounded 1,024-frame fallback detects the in-place curve edit; no stale catchment remains after that bound | Not run | Record the component-order version and reconciliation frame |
| TSO-024 | Save and reload under pressure | Baseline remains stable; fee does not compound | Not run | — |
| TSO-025 | Simulation at 1×, 2×, 4× | No stranded passengers, duplicate requests, or sustained timing regression outside the recorded tolerance | Not run | Attach scenario-specific `PerformanceMetrics` with a `TSO-025-` evidence ID |
| TSO-026 | Citizen re-plans after the 1.6.0f1 trip/pathfinding-limit changes | No repeated cancel loop; the citizen reaches a stand, chooses another mode, or continues a valid trip | Not run | — |
| TSO-027 | Taxi route encounters legal and illegal U-turn opportunities | No new U-turn loop or access-road blockage is introduced by the 1.6.0f1 cost changes | Not run | — |
| TSO-028 | No taxi depot/Dispatch Center but an active passenger taxi stop remains | The stop can still define protected lanes because there is no depot gate; the simulation remains stable, no unrelated transport changes, and no working request/fare/dispatch behavior is inferred without live taxi service | Not run | Record the stop flags/type, protected-lane count, and absence/presence of taxi service state |
| TSO-029 | Custom stand without taxi prefab data | The unsupported stand is ignored without an exception; supported taxi stops and unrelated transport continue normally | Not run | No dedicated missing-prefab diagnostic exists; use `PlayerLog` to prove stability |
| TSO-030 | Large-city performance sample before/after enabling | No sustained simulation slowdown or visible reconciliation hitch outside the agreed measurement tolerance | Not run | Attach scenario-specific `PerformanceMetrics` with a `TSO-030-` evidence ID; record population, active lanes/stands, hardware, and timing |
| TSO-031 | Load controlled frozen-shape unsupported-version and malformed-v1 lane, fee, and demand markers | This version logs once per marker type, performs no related game-state mutation or curb-call cancellation, preserves the stored marker version/payload on save, and does not corrupt the save stream | Not run | Use a toolchain-built debug fixture only; retain the original disposable save and test supported v1 cleanup separately. Never create a changed-length payload under these component types. |

## Gridlock comparison

For a useful before/after test, keep the road layout, taxi fleet, stand placement, and terminal demand identical. Observe at least one full terminal arrival wave in each run and record:

- new curb taxi requests inside 200 m;
- live stand-managed taxis and already-dispatched stand requests;
- new stand taxi requests created before and after the configured supply limit;
- taxi queue length at the stand;
- longest road queue near the terminal;
- time until the access road clears; and
- any citizen or taxi that remains stuck after the wave.

Release acceptance requires zero new curb requests from **ready-path** citizens inside a recognized stand catchment, explicit evidence for every pending/stuck fail-open observation, no interruption of assigned requests, bounded new stand demand at the configured limit, no passenger-starvation loop, and no regression outside the catchment. A candidate cannot claim absolute curb-call prohibition unless the official runtime evidence also proves that the blocked path states never occur in this handoff window.

## Required evidence bundle

For a production candidate, preserve the exact commit and artifact checksum together with:

- the Release build and post-processor output;
- `Player.log` and `Logs\Modding.log` from load, hotspot testing, save/reload, and disable/removal;
- the completed table above with game and toolchain versions;
- before/after congestion counts for both Ferry Terminal and Train Terminus arrival waves;
- a large-city performance sample, including the number of active taxi stands and protected lanes; and
- confirmation that the final tested archive contains no game assemblies, saves, logs, or local paths.

Policy tests and source review are supporting evidence only; neither can mark an unexecuted row as passed.
