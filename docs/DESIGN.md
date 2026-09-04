# Design

## Target invariant

Within the configured catchment of any passenger taxi stand, the intended end state is:

1. no **new** curb taxi service request should be created from a ready-path handoff, while pending/stuck states fail open without mod-induced stranding;
2. the taxi path method remains available through the stand;
3. assigned requests, citizens already queued for transport, and occupied taxis must continue uninterrupted; and
4. road traffic and non-taxi parking must remain usable.

## Why the path graph is the primary control point

The game's taxi availability pass writes a `TimeActionData` entry for each parking lane. A non-zero `ParkingLane.m_TaxiAvailability` adds `TimeActionFlags.EnableBackward`; that backward/secondary transition is the curb taxi-boarding choice. Exact 1.6 generated system order places `ResourceAvailabilitySystem` before `ResidentAISystem`. Taxi Stand Organizer registers catchment reconciliation once immediately before resident AI, and only for lanes whose curve touches a taxi-stand catchment:

- sets `m_TaxiAvailability` to zero;
- writes the same secondary path action without `EnableBackward`; and
- preserves `EnableForward`.

When the observed graph ordering holds, this removes the nearby curb route before selection. It is narrower than disabling the Dispatch Center citywide, changing general lane traffic, or deleting taxis after dispatch. Original non-zero availability is held in a serialized component on each affected lane as the candidate restoration value. A newly applied vanilla taxi-availability pass refreshes or removes that baseline before the catchment is applied again. After preload, the system requires an observed non-Taxi → Taxi resource edge in the current world before treating the pass as authoritative, so a stale `appliedResource` value cannot discard a saved baseline. Exact save/load restoration and queued graph ordering remain game-facing acceptance requirements.

## Safety net for the request handoff

There is a short timing window in which `ResidentAISystem` has reached a curb taxi path and added an empty `RideNeeder`, but the later `RideNeederSystem` has not created the service request yet. The cancellation system is registered once after resident AI. Together with the pre-resident catchment registration, this produces the explicit source-audited sequence `ResourceAvailability → catchment reconciliation → ResidentAI → pending-call interception → RideNeeder` for the target order. The official build and runtime trace must still confirm it.

It acts only when `RideNeeder.m_RideRequest == Entity.Null`, the citizen has no `CurrentVehicle`, `ResidentFlags.InVehicle` and `ResidentFlags.WaitingTransport` are both absent, the path is neither pending nor stuck, the current lane still has both the `Taxi` and `ParkingSpace` flags, **and that exact lane is present in the live curb-suppression set with current availability zero and no invalid serialized baseline**. A retained restoration baseline alone never authorizes cancellation outside the current catchment. The component and resident-flag checks overlap deliberately: vanilla can enter a boarding/transport queue before `CurrentVehicle` is attached, and that handoff remains entirely vanilla-owned. Reusing the graph system's reconciled membership avoids a second, slightly different radius test and prevents repeated requests at the boundary of a long road segment. An unknown or malformed marker never authorizes cancellation. The system clears those lane flags, clears a failed path state, marks the path obsolete, and removes the empty marker, thereby requesting a later vanilla trip recalculation against the modified graph. It does not observe or guarantee the resulting route. Pending and stuck paths fail open because vanilla does not consume `Obsolete` while either state remains set.

If `m_RideRequest` is non-null, the mod does nothing. At that point a taxi, service request, dispatch record, and vehicle path may already refer to one another; deleting one piece would risk an orphaned request or stranded passenger.

## Finding every taxi stand

Runtime stops are discovered using:

- `Game.Routes.TransportStop` on the stop entity;
- `Game.Prefabs.PrefabRef` to reach its prefab;
- `Game.Prefabs.TransportStopData.m_TransportType == TransportType.Taxi`; and
- the stop's `Game.Objects.Transform.m_Position`.

This query is intended to identify both standalone taxi stands and stop entities owned by larger transport buildings. Ferry Terminal and Train Terminus coverage must still be confirmed against the exact runtime prefab/entity shapes.

## Experimental crowding price signal

`WaitingPassengers.m_Count` measures the stand queue. When the off-by-default experiment is enabled, the mod linearly increases `TaxiStand.m_StartingFee` between the soft and hard limits up to the configured maximum. That starting fare may affect route choice and may also be paid by riders. Whether this reduces congestion, displaces demand, or increases waiting is unproven and part of the private acceptance matrix.

The baseline fee and the last value written by the mod are kept separately while pressure is active. The source logic prevents compounding and recognizes external fee changes. Exact save/load and restoration behavior must be proven with the official serializer; on a normal supported path, clearing or disabling pressure restores a still-owned baseline and removes the custom component.

Restoration uses a separate ownership query requiring only `TaxiStand` and `TaxiStandFeeBaseline`. It does not require `WaitingPassengers`, because a custom-asset or topology change can remove passenger-count state while the mod-owned fee and its restoration baseline still exist. Such orphaned pressure state is restored on the next pressure-system update only when an exact v1 baseline remains valid and the current fee still equals this mod's last write.

## Logical stand admission gate

`TaxiStandDispatchAdmissionSystem` is intentionally narrower than physical admission control and is off by default. It runs every 16 simulation frames with one ordering edge immediately before `TaxiDispatchSystem`; it does not reorder either vanilla dispatch or stand processing. It considers only the stand's current `TaxiStand.m_TaxiRequest` when that request is a live, non-temporary `TaxiRequestType.Stand` request whose seeker is that same stand, the stop remains `Active` and `AllowEnter`, and the stand still has exact taxi passenger prefab metadata. It fails open when those stand preconditions are unsupported or malformed, or when the request is dispatched, already path-owned, deleted/destroyed, not in its next dispatch bucket, or carries `SkipCooldown`.

For an eligible request, the controller computes one logical inbound count. It deduplicates live `RouteVehicle` entries whose `CurrentRoute` is the stand, the stand's live `BoardingVehicle.m_Vehicle` when that vehicle is a taxi marked boarding whose `CurrentRoute` is the stand, and live, stand-owned `DispatchedRequest` entries whose request still carries `TaxiRequest`, `ServiceRequest`, and `Dispatched`. A dispatched entry counts only if its handler is a live taxi marked dispatched and index zero of that taxi's `ServiceDispatch` buffer still names the exact request. One shared identity set prevents a taxi represented in multiple stand views, duplicate entries, or multiple requests handled by one taxi from increasing the count twice. `BoardingVehicle.m_Testing` is deliberately excluded because exact source describes it as a probe slot rather than a confirmed boarding vehicle; the acceptance matrix records both slots. `Taxi.m_TargetRequest` is likewise excluded because its ownership of an incoming stand request is unproven.

At or above the configured logical limit, the controller writes only `ServiceRequest.m_Cooldown = 1`, only when the request's existing cooldown is zero, and only at its next `TaxiDispatchSystem` bucket. Vanilla then declines path submission for that bucket and decrements the cooldown. The mod never increments failure count, clears `SkipCooldown`, deletes a request, clears `m_TaxiRequest`, or changes a taxi's target, route, path owner, dispatch buffer, or state flags.

The gate is intentionally not an unbounded hold. It records transient consecutive deferrals for the exact stand/request pair and permits the ninth eligible dispatch opportunity after eight saturated deferrals. It then resets the deferral budget and repeats this eight-hold/one-permit cycle while the same request remains pristine and saturation remains. If the stand replaces its request, or the tracked request becomes dispatched, path-owned, deleted, destroyed, or temporary, the state is discarded; unsupported stand data and a count below the limit also clear it. A nonmatching bucket or pre-existing vanilla cooldown merely pauses the budget because neither is an actual mod deferral. This bounds admission-only suppression for a continuously pristine eligible request; it is not a hard physical capacity ceiling and does not prove passengers are starvation-free.

The count is logical inbound supply, not a measured number of curb berths. The game exposes no verified physical taxi-stand capacity field, so the gate cannot reserve road space, create a holding area, spill taxis to another stand, stop an approaching taxi, or guarantee queue clearance. Its actual congestion effect remains an official-toolchain and in-game test gate.

## Persistent-state compatibility

The two existing component wire layouts are permanently frozen:

- `TaxiLaneAvailabilityBaseline`: `byte, ushort`;
- `TaxiStandFeeBaseline`: `byte, ushort, ushort`.

The leading byte must be exactly v1 and the remaining fields must satisfy the component's semantic invariants before the marker can claim ownership. Deserialization consumes the fixed field sequence into temporary values before publishing it. Serialization preserves the stored version; it never rewrites an unknown value to v1. A future feature that needs more persistent fields must add a separate component type instead of changing, extending, reordering, or reinterpreting any of these payloads.

Unsupported-version markers that obey the permanently frozen field sequence, plus semantically malformed v1 markers, are quarantined. Systems log one warning per marker type and loaded city, skip all related game-state mutation, preserve the marker across save and downgrade, and direct the player to the version that created it. Disable and unload likewise leave quarantined state untouched. This cannot make a hypothetical shorter or longer payload safe; changing the sequence under the same component type is prohibited because the reader could fail or lose stream alignment before quarantine. For valid lane state, restoration has an additional last-writer check: the current availability must still equal zero. A later non-zero vanilla or third-party write wins and the supported marker is released without overwriting it.

If required lane/pathfinding metadata is temporarily missing, curb restoration keeps both the suppressed value and its baseline until the graph action can also be created. Cleanup includes baseline-bearing lanes outside the geometric query, retries while the simulation runs, and logs pending recovery. Such a baseline is recovery state, not live suppression membership. Do not uninstall or treat the save as cleaned while recovery is pending; confirm the completion diagnostic and runtime graph behavior after metadata is repaired. Teardown alone cannot guarantee a later retry.

Admission bookkeeping is deliberately not serialized. Its stand-keyed deferral map is cleared on preload/world transition and any retained vanilla cooldown is not reset by the mod, because the mod cannot prove it owns that field after a save. After preload, not-ready recovery, or feature re-enable, the controller runs a full 16 aligned admission updates without writing a hold. That warm-up allows a saved cooldown to be consumed or a ready request to proceed before new intervention. Disabling immediately stops new writes; any residual one-tick cooldown clears through vanilla at the request's next bucket.

## Assignment policy core (not active in the game)

`StandAssignmentPolicy` is a game-independent reducer for the more ambitious citizen-to-stand behavior. It models geometric eligibility, complete pedestrian-route probe snapshots, an atomic path commit, walking progress, alternate recovery, and a fail-open cooldown. Every asynchronous probe, commit, cleanup, and handoff is correlated by a monotonic non-zero operation token and topology version. A future adapter must recheck both phase and token in the same transaction that mutates citizen or path state, so a late command cannot affect a newer attempt or trip. An unacknowledged commit or handoff, feature disable, target/topology invalidation, or world transition enters acknowledged cleanup. Cleanup retains ownership until a matching acknowledgement; only a correlated handoff rejection may transition directly to an owned clear-and-probe retry.

The reducer is included to make lifecycle and failure rules reviewable before touching citizen ECS state. No game-facing system invokes it. Current 1.6.* evidence shows that a pedestrian path ending at a taxi stand does not by itself construct the multimodal path elements and `TransportStopReached` state used for taxi boarding. Activating this policy before that handoff is proven could strand citizens, so guaranteed stand boarding remains a release blocker.

## Known boundary

Straight-line minimum distance from the stand to each parking-lane curve defines the catchment. Taxi availability is stored per lane, so a lane that touches the catchment is protected along its full length; an unusually long lane can therefore lose curb pickup outside the nominal circle. This conservative tradeoff preserves the stricter rule that no point inside the circle remains a curb pickup. A stand separated by an impassable barrier could also protect a curb lane that is geographically close but not walkably close. The implementation uses a small spatial grid for efficient lookup. Its 64-bit topology signature combines exact position bit patterns independently of ECS collection order, so reordering an unchanged stop set does not cause a scan. Each update checks current stand topology and settings, query-scoped parking-lane order changes plus lane count, and `Curve`/`Lane` changed-version filters. These signals trigger immediate reconciliation, including same-count replacements and in-place geometry edits; unrelated entity churn outside matching chunks does not itself trigger a full scan. The temporary filters are reset before unfiltered query use. Chunk-level filters may conservatively report writes that left values unchanged. The 1,024-frame full reconciliation is a periodic safety audit, not the required detector for road edits. These trigger and performance claims still require official-toolchain and runtime verification. A future version should replace straight-line admission with pedestrian path cost after the MVP is verified against real 1.6.0f1 saves.

Removing a curb transition does not hard-assign a citizen to one chosen stand. Vanilla pathfinding can select the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi. The pure reducer defines temporary state, retries, and cleanup, but a production adapter still requires versioned serialization, real pedestrian probes, original-target restoration, and a proven handoff to `TransportStopReached`.

The overload and admission features shape passenger demand and new stand requests, respectively. The latter meters a vanilla request before dispatch, not a physical inbound taxi berth. Neither creates off-street holding areas nor spills a full vehicle queue to a second stand. Version 0.1 must therefore be evaluated as a routing-and-logical-admission prototype, not as verified physical taxi admission control.
