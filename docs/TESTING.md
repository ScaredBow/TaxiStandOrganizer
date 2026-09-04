# In-game acceptance matrix

> **Execution status (2026-08-30): not run.** This table defines required behavior; it is not evidence that the game-facing project compiles, loads, or passes. Fill the result and evidence columns only after testing the exact commit with the exact game build and official Modding Toolchain recorded below.

Use a disposable copy of a city and enable detailed logging while diagnosing failures.
The crowding-price signal and stand-admission gate are off by default. Enable each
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
| TSO-002 | Citizen inside catchment with an assigned request, `WaitingTransport`, or the `InVehicle` transition flag | Every vanilla-owned request, queue position, path, and vehicle handoff continues unchanged | Not run | Capture `assigned-request`, `waiting-transport`, and `in-vehicle-transition` variants |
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
| TSO-015 | Logical inbound count below configured limit at the stand request's next dispatch bucket | The pristine stand request remains eligible for normal vanilla dispatch; the controller writes no cooldown and makes no active-trip mutation | Not run | Record stand request, `UpdateFrame`, `ServiceRequest.m_Cooldown`, `SkipCooldown`, reciprocal inbound count, and dispatch result |
| TSO-016 | Logical inbound count exactly at/above configured limit at the next dispatch bucket | The controller writes `m_Cooldown = 1` only from zero; vanilla skips that bucket, decrements it back to zero, and no taxi/request/route/buffer is rewritten | Not run | Capture the immediately-before/after dispatch state and the following request bucket; include `Dispatched`, `PathInformation`, path ownership, and all cooldown values |
| TSO-017 | Stand is already over the configured limit | Existing dispatched, arriving, boarding, occupied, and returning taxis continue unchanged | Not run | Compare taxi entity, request, target, route, and flag state before/after; record both `BoardingVehicle.m_Vehicle` and the ignored `m_Testing` probe slot |
| TSO-018 | Disable the admission gate while a one-tick hold is pending | The controller stops creating new holds immediately; it does not reset cooldown it cannot prove it owns, and any residual one-tick value clears through vanilla at the next request bucket | Not run | Capture disable, immediate save/reload, and unload paths; prove no new deferral entry survives |
| TSO-019 | Continuous saturation across repeated matching dispatch opportunities | For a continuously pristine eligible request, exactly eight next-bucket deferrals occur, the ninth is permitted, the deferral budget resets, and the cycle repeats while saturation remains. Replacement, death, dispatch, or path ownership clears transient state; a vanilla cooldown or other bucket only pauses it. | Not run | Record request entity/version, every bucket, cooldown write/decrement, logical count, periodic permit, budget reset, reset reason, wait count, and oldest wait duration |
| TSO-020 | Master switch turned off | Fee and curb-availability baselines restore guarded values; the admission controller stops writes and drops only transient bookkeeping without changing active taxis or requests. If graph metadata is missing, curb recovery retains its baseline and retries after repair | Not run | Confirm no post-disable cooldown write; record any vanilla residual cooldown clearing normally. Capture pending/completed curb-recovery diagnostics; do not uninstall while pending |
| TSO-021 | Save/reload with protected curb lanes, then disable immediately | Serialized lane baselines restore without waiting for a vanilla Taxi refresh when graph metadata is valid; temporarily missing metadata preserves the recovery baseline through save/reload until repair permits a complete restoration | Not run | Include a lane outside the current catchment with pending recovery: its baseline must not authorize curb-call cancellation. Verify graph restoration after repair, not just the numeric availability |
| TSO-022 | Load a different city in the same session | No lane state or entity handle carries over from the previous city | Not run | — |
| TSO-023 | Replace lanes without changing total count, edit geometry in place, and create/remove unrelated entities | Query-scoped order filtering plus lane count catches structural edits, and `Curve`/`Lane` change filters catch in-place edits immediately. Unrelated entity churn outside matching chunks does not itself trigger full scans; the 1,024-frame audit is only a safety net | Not run | Record edit and reconciliation frames, trigger reasons, lane counts, and scan duration for each case. Exclude settings, stand changes, vanilla refresh, pending restoration, and scheduled audits when attributing a scan to unrelated churn |
| TSO-024 | Save and reload under pressure | Baseline remains stable; fee does not compound | Not run | — |
| TSO-025 | Simulation at 1×, 2×, 4× | No stranded passengers, duplicate requests, or sustained timing regression outside the recorded tolerance | Not run | Attach scenario-specific `PerformanceMetrics` with a `TSO-025-` evidence ID |
| TSO-026 | Citizen re-plans after the 1.6.0f1 trip/pathfinding-limit changes | No repeated cancel loop; the citizen reaches a stand, chooses another mode, or continues a valid trip | Not run | — |
| TSO-027 | Taxi route encounters legal and illegal U-turn opportunities | No new U-turn loop or access-road blockage is introduced by the 1.6.0f1 cost changes | Not run | — |
| TSO-028 | No taxi depot/Dispatch Center but an active passenger taxi stop remains | The stop can still define protected lanes because there is no depot gate; the simulation remains stable, no unrelated transport changes, and no working request/fare/dispatch behavior is inferred without live taxi service | Not run | Record the stop flags/type, protected-lane count, and absence/presence of taxi service state |
| TSO-029 | Custom stand with missing or malformed taxi passenger prefab data | Catchment discovery and admission fail open for that stand without a simulation exception; supported taxi stops and unrelated transport remain stable | Not run | This is an acceptance assertion, not source-only proof. No dedicated missing-prefab diagnostic exists; use `PlayerLog` to prove stability and record whether the unsupported stand contributed a catchment or cooldown write. |
| TSO-030 | Large-city performance sample before/after enabling | No sustained simulation slowdown or visible reconciliation hitch outside the agreed measurement tolerance | Not run | Attach scenario-specific `PerformanceMetrics` with a `TSO-030-` evidence ID; record population, active lanes/stands, hardware, and timing |
| TSO-031 | Load controlled frozen-shape unsupported-version and malformed-v1 lane and fee markers; also reload while a vanilla service-request cooldown is pending | Marker cases log once per marker type, perform no related mutation or curb-call cancellation, preserve their payload on save, and do not corrupt the stream. The admission controller clears all transient bookkeeping, completes 16 aligned warm-up updates without writing a hold, and does not overwrite a saved cooldown. | Not run | Use a toolchain-built debug fixture only; retain the original disposable save and test supported v1 cleanup separately. Never create a changed-length payload under these component types. Capture request bucket/cooldown before save, during every warm-up update, and after re-arm. |

## Gridlock comparison

For a useful before/after test, keep the road layout, taxi fleet, stand placement, and terminal demand identical. Observe at least one full terminal arrival wave in each run and record:

- new curb taxi requests inside 200 m;
- logical inbound taxis and already-dispatched stand requests;
- each stand request's dispatch bucket, cooldown, consecutive-deferral count, and watchdog permits;
- taxi queue length at the stand;
- longest road queue near the terminal;
- time until the access road clears; and
- any citizen or taxi that remains stuck after the wave.

Release acceptance requires zero new curb requests from **ready-path** citizens inside a recognized stand catchment, explicit evidence for every pending/stuck fail-open observation, no interruption of assigned requests or active vanilla transport queues/handoffs, exact next-bucket cooldown behavior, visible periodic eight-hold/ninth-permit retries for a continuously pristine request, no sustained passenger-starvation loop, and no regression outside the catchment. A candidate cannot claim physical berth control, absolute curb-call prohibition, or starvation-free admission unless official runtime evidence proves it.

## Required evidence bundle

For a production candidate, preserve the exact commit and artifact checksum together with:

- the Release build and post-processor output;
- `Player.log` and `Logs\Modding.log` from load, hotspot testing, save/reload, and disable/removal;
- the completed table above with game and toolchain versions;
- before/after congestion counts for both Ferry Terminal and Train Terminus arrival waves;
- a large-city performance sample, including the number of active taxi stands and protected lanes; and
- confirmation that the final tested archive contains no game assemblies, saves, logs, or local paths.

Policy tests and source review are supporting evidence only; neither can mark an unexecuted row as passed.
