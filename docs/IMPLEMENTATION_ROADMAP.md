# Implementation roadmap

This roadmap preserves the original product requirement: citizens close to a
usable taxi stand must walk to a reachable stand, board a taxi there, and continue
to their original destination; taxi activity at Ferry Terminal and Train Terminus
must remain organized without blocking the surrounding road network. Curb-call
suppression and logical request deferral alone do not establish either outcome.
See [the readiness record](PRODUCTION_READINESS.md) for current evidence and
[API evidence](API_EVIDENCE.md) for the integration boundaries.

## Critical path

| Order | Deliverable | Evidence required to move forward |
|---|---|---|
| 1 | A reproducible official Windows build on the selected installed game version | Clean commit, toolchain fingerprints, successful Release/post-processor output, candidate checksum, and clean-playset load logs captured through [the evidence procedure](RELEASE_EVIDENCE.md) |
| 2 | One complete assigned stand journey in a small copied city | Trace the same citizen from an unassigned trip through pedestrian reachability, selected stand, vanilla boarding, and arrival at the preserved original destination; include stand invalidation and acknowledged recovery |
| 3 | Capacity-aware hub behavior | A supported source of physical queue/berth and exit availability, a reviewed control point, and matched before/after arrival waves showing that taxis do not block intersections or relocate the queue downstream |
| 4 | Full acceptance and compatibility | Every required scenario at 1×, 2×, and 4× recorded separately against the same candidate; save/reload, disable, city switch, road edits, and large-city measurements |

Steps 1 and code defect repairs can proceed in parallel. Portable policy tests
help develop step 2, but completing the game adapter depends on the installed
assemblies and observable runtime behavior. Do not spend the remaining schedule
expanding portable success criteria while the first playable journey is unproven.

## Stand journey implementation boundary

Preserve the original trip destination and prove pedestrian connectivity before
suppressing its curb pickup. Geometric distance alone cannot establish a usable
stand across water, fences, disconnected paths, or an inaccessible building.
An unavailable stand must trigger an explicit recovery decision; it must not
silently strand the citizen or leave a permanent curb prohibition.

A pedestrian path ending at a stand is not a taxi boarding adapter. The inspected
arrival flow distinguishes ordinary path completion from transport-stop arrival;
boarding consumes a suitable multimodal path and vanilla vehicle/queue state.
The [source evidence and remaining uncertainty](API_EVIDENCE.md) therefore rule
out enabling the assignment policy merely by adding a walking path or manually
setting passenger/vehicle flags. Implement and prove a supported complete journey
integration before registering the adapter. Recheck target validity and path
failure before accepting arrival, including stale or conflicting observations.

## Measurements to implement before hub tuning

Use opt-in bounded diagnostics with run-local identifiers; avoid per-frame logs
for every citizen. Record simulation frame and scenario ID, with counters and
sampled traces for:

- Trip identity, original destination, stand choice, pedestrian reachability,
  command token, boarding acknowledgement, final arrival, and recovery reason.
- Curb calls attempted/allowed/suppressed, including the reason for exceptions.
- Stand request identity, dispatch opportunity, cooldown, hold/permit reason,
  logical inbound count, occupied physical space, blocked exit, and oldest wait.
- Queue lengths at the stand, terminal access road, and adjacent intersections;
  road-clearance time and passenger wait distribution.
- Reconciliation triggers, scanned lane count, elapsed reconciliation time, and
  simulation frame-time distribution, including unrelated entity churn.

Existing diagnostics do not yet supply this complete evidence. Keep raw logs
private and include only sanitized measurements in the candidate bundle.

## Proposed measurable targets

These are **provisional engineering targets**, not agreed release thresholds,
implemented gates, or measured results. Review and freeze them before evaluating
a candidate; report failures rather than changing thresholds after measurement.
Use identical copied starting saves, layouts, fleets, and demand for baseline and
candidate; record three arrival waves per hub at each simulation speed and retain
per-wave results as well as aggregates.

| Outcome | Proposed target |
|---|---|
| Reachable-stand journey | 100/100 controlled eligible trips board at their selected reachable stand and reach the original destination; zero newly created curb requests for this cohort |
| Recovery and ownership | Zero lost destinations, duplicate requests, interrupted existing passengers, or citizens left without a valid trip/recovery state after invalidation |
| Hub congestion | At least 25% lower median access-road clearance time for each hub; zero taxi-caused intersection blockages lasting more than 60 simulated seconds after the wave; no increase in peak queue at monitored adjacent intersections |
| Passenger service | No repeatedly deferred passenger across all three waves; 95th-percentile wait no more than 10% above matched baseline, with individual outliers inspected |
| Simulation cost | No more than 5% increase in median and 95th-percentile simulation frame time on the fixed large-city fixture; report worst reconciliation duration separately |

Choose fixtures with positive measurable baseline congestion; percentage targets
are undefined when the baseline is zero. Predefine the terminal wave boundary,
road-clearance definition, observation window, and simulated-time conversion.
Any unfinished trip or queue at observation end remains censored/unresolved and
cannot be counted as success. Physical control must preserve emergency access and
existing vehicle ownership; a logical taxi count cannot stand in for that proof.

## Missing scenarios to integrate into the release gate

The [existing matrix](TESTING.md) and machine-readable definition must be extended
together before a production candidate can satisfy this roadmap. These additions
are planned coverage, not existing passing rows:

1. Complete selected-stand boarding and onward destination, including an embedded
   stand at each named hub and two overlapping reachable stands.
2. Nearby but unreachable stand, closed/inactive stand, and deletion or road
   disconnection during walking, at arrival, and during recovery acknowledgement.
3. Conflicting arrival/invalid-target/path-failure observations, stale command
   tokens, and save/reload during assignment, boarding, and recovery.
4. Full stand with blocked exit, arriving taxi wave, downstream spillback, and
   emergency traffic; prove actual physical organization and eventual service.
5. Unrelated entity creation/removal without lane edits, followed by in-place
   lane edits; establish scoped reconciliation and its measured cost.
6. Temporarily missing pathfinding metadata during restoration, followed by its
   return; prove retained recovery state, successful retry, and safe disable.

Add required scenario/speed variants and metric fields to the evidence definition
and verifier, then test rejection of missing or incomplete records. A passing
current matrix must not be interpreted as proof of these additional outcomes.
