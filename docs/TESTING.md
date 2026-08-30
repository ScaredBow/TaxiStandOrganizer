# In-game acceptance matrix

> **Execution status (2026-08-30): not run.** This table defines required behavior; it is not evidence that the game-facing project compiles, loads, or passes. Fill the result and evidence columns only after testing the exact commit with the exact game build and official Modding Toolchain recorded below.

Use a disposable copy of a city and enable detailed logging while diagnosing failures.

| Test record | Value |
|---|---|
| Commit | Pending |
| Mod version | 0.1.0 source prototype |
| Game build | Target 1.6.0f1; not yet verified |
| Official Modding Toolchain | Pending |
| Tester and date | Pending |
| Save copy / test city | Pending |

| Scenario | Expected result | Result | Evidence / notes |
|---|---|---|---|
| Citizen inside catchment, no request assigned | Empty curb marker is removed and the citizen re-plans | Not run | — |
| Citizen inside catchment, request already assigned | Request and taxi continue unchanged | Not run | — |
| Citizen outside catchment on a lane that does not cross it | Vanilla curb pickup remains available | Not run | — |
| Long lane crossing catchment edge | Whole lane is protected; no pickup point remains inside the circle | Not run | — |
| Stand embedded in Ferry Terminal | Stand is detected and nearby curb transitions are protected | Not run | — |
| Stand embedded in Train Terminus | Stand is detected and nearby curb transitions are protected | Not run | — |
| Several stands overlap | Curb transition is disabled once; no repeated request loop | Not run | — |
| Stand deleted while game runs | Its catchment disappears after the next refresh; other stands continue | Not run | — |
| Add/move/delete a stand or change the radius while an unassigned call is entering the handoff window | Catchment membership is authoritative before request consumption; no curb call slips through and no citizen is cancelled against stale membership | Not run | Instrument the curb and pending-system frame/order |
| Repeated vanilla taxi-availability refresh cycles | Protected curb transitions remain suppressed after every cycle; outside lanes retain vanilla state | Not run | Record `appliedResource`, graph-action enqueue, and visible route results |
| Queue below soft limit | Starting fee equals baseline | Not run | — |
| Queue halfway to hard limit | Fee signal is approximately halfway to configured maximum | Not run | — |
| Queue at/above hard limit | Fee signal is capped; it never compounds | Not run | — |
| Queue clears | Original stand fee is restored | Not run | — |
| Managed taxi count below configured limit | Vanilla `RequireVehicles` demand is left unchanged | Not run | Record `RouteVehicle`, live `DispatchedRequest`, flag, and newly created request counts |
| Managed taxi count exactly at/above configured limit | Only `RequireVehicles` is cleared; measure whether a subsequent dispatch is actually suppressed | Not run | Record the same fields across the stand tick, subsequent dispatch ticks, and end-frame playback |
| Stand is already over the configured limit | Existing dispatched, arriving, boarding, occupied, and returning taxis continue unchanged | Not run | Compare taxi entity, request, target, route, and flag state before/after |
| Supply experiment disabled while a stand bit is cleared | Ownership marker is removed without setting `RequireVehicles`; vanilla later recomputes ordinary demand | Not run | Disable, immediate save/reload, and unload paths all require evidence |
| Passenger queue grows while stand supply is capped | Simulation remains live; passengers eventually board or choose another valid route, with no starvation loop | Not run | Record waiting count and oldest wait duration |
| Master switch turned off | Fee and curb-availability baselines restore guarded values; stand-demand ownership markers are removed without setting positive demand | Not run | Confirm vanilla subsequently recomputes ordinary stand demand |
| Save/reload with protected curb lanes, then disable immediately | Serialized lane baselines restore without waiting for a vanilla Taxi refresh | Not run | — |
| Load a different city in the same session | No lane state or entity handle carries over from the previous city | Not run | — |
| Redraw a road without changing total lane count | Structural version changes and catchments reconcile | Not run | — |
| Save and reload under pressure | Baseline remains stable; fee does not compound | Not run | — |
| Load controlled frozen-shape unsupported-version and malformed-v1 lane, fee, and demand markers | This version logs once per marker type, performs no related game-state mutation or curb-call cancellation, preserves the stored marker version/payload on save, and does not corrupt the save stream | Not run | Use a toolchain-built debug fixture only; retain the original disposable save and test supported v1 cleanup separately. Never create a changed-length payload under these component types. |
| Simulation at 1×, 2×, 4× | No stranded passengers or duplicate requests | Not run | — |
| Citizen re-plans after the 1.6.0f1 trip/pathfinding-limit changes | No repeated cancel loop; the citizen reaches a stand, chooses another mode, or continues a valid trip | Not run | — |
| Taxi route encounters legal and illegal U-turn opportunities | No new U-turn loop or access-road blockage is introduced by the 1.6.0f1 cost changes | Not run | — |
| No taxi depot/Dispatch Center | Mod remains inert and does not affect other transport | Not run | — |
| Custom stand without taxi prefab data | Stand is ignored and a diagnostic gap is documented | Not run | — |
| Large-city performance sample before/after enabling | No sustained simulation slowdown or visible reconciliation hitch outside the agreed measurement tolerance | Not run | Record city population, active lanes/stands, hardware, and frame/simulation timing |

## Gridlock comparison

For a useful before/after test, keep the road layout, taxi fleet, stand placement, and terminal demand identical. Observe at least one full terminal arrival wave in each run and record:

- new curb taxi requests inside 200 m;
- live stand-managed taxis and already-dispatched stand requests;
- new stand taxi requests created before and after the configured supply limit;
- taxi queue length at the stand;
- longest road queue near the terminal;
- time until the access road clears; and
- any citizen or taxi that remains stuck after the wave.

Release acceptance requires zero new curb requests inside a recognized stand catchment, no interruption of assigned requests, bounded new stand demand at the configured limit, no passenger-starvation loop, and no regression outside the catchment.

## Required evidence bundle

For a production candidate, preserve the exact commit and artifact checksum together with:

- the Release build and post-processor output;
- `Player.log` and `Logs\Modding.log` from load, hotspot testing, save/reload, and disable/removal;
- the completed table above with game and toolchain versions;
- before/after congestion counts for both Ferry Terminal and Train Terminus arrival waves;
- a large-city performance sample, including the number of active taxi stands and protected lanes; and
- confirmation that the final tested archive contains no game assemblies, saves, logs, or local paths.

Policy tests and source review are supporting evidence only; neither can mark an unexecuted row as passed.
