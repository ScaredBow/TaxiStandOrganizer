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
| Queue below soft limit | Starting fee equals baseline | Not run | — |
| Queue halfway to hard limit | Fee signal is approximately halfway to configured maximum | Not run | — |
| Queue at/above hard limit | Fee signal is capped; it never compounds | Not run | — |
| Queue clears | Original stand fee is restored | Not run | — |
| Master switch turned off | Fee baseline and every tracked curb-availability value are restored | Not run | — |
| Save/reload with protected curb lanes, then disable immediately | Serialized lane baselines restore without waiting for a vanilla Taxi refresh | Not run | — |
| Load a different city in the same session | No lane state or entity handle carries over from the previous city | Not run | — |
| Redraw a road without changing total lane count | Structural version changes and catchments reconcile | Not run | — |
| Save and reload under pressure | Baseline remains stable; fee does not compound | Not run | — |
| Simulation at 1×, 2×, 4× | No stranded passengers or duplicate requests | Not run | — |
| No taxi depot/Dispatch Center | Mod remains inert and does not affect other transport | Not run | — |
| Custom stand without taxi prefab data | Stand is ignored and a diagnostic gap is documented | Not run | — |

## Gridlock comparison

For a useful before/after test, keep the road layout, taxi fleet, stand placement, and terminal demand identical. Observe at least one full terminal arrival wave in each run and record:

- new curb taxi requests inside 200 m;
- taxi queue length at the stand;
- longest road queue near the terminal;
- time until the access road clears; and
- any citizen or taxi that remains stuck after the wave.

Release acceptance requires zero new curb requests inside a recognized stand catchment, no interruption of assigned requests, and no regression outside the catchment.
