# Design

## Target invariant

Within the configured catchment of any passenger taxi stand, the intended end state is:

1. no **new** curb taxi service request should be created from a ready-path handoff, while pending/stuck states fail open without mod-induced stranding;
2. the taxi path method remains available through the stand;
3. assigned requests and occupied taxis must continue uninterrupted; and
4. road traffic and non-taxi parking must remain usable.

## Why the path graph is the primary control point

The game's taxi availability pass writes a `TimeActionData` entry for each parking lane. A non-zero `ParkingLane.m_TaxiAvailability` adds `TimeActionFlags.EnableBackward`; that backward/secondary transition is the curb taxi-boarding choice. Exact 1.6 generated system order places `ResourceAvailabilitySystem` before `ResidentAISystem`. Taxi Stand Organizer registers catchment reconciliation once immediately before resident AI, and only for lanes whose curve touches a taxi-stand catchment:

- sets `m_TaxiAvailability` to zero;
- writes the same secondary path action without `EnableBackward`; and
- preserves `EnableForward`.

When the observed graph ordering holds, this removes the nearby curb route before selection. It is narrower than disabling the Dispatch Center citywide, changing general lane traffic, or deleting taxis after dispatch. Original non-zero availability is held in a serialized component on each affected lane as the candidate restoration value. A newly applied vanilla taxi-availability pass refreshes or removes that baseline before the catchment is applied again. After preload, the system requires an observed non-Taxi → Taxi resource edge in the current world before treating the pass as authoritative, so a stale `appliedResource` value cannot discard a saved baseline. Exact save/load restoration and queued graph ordering remain game-facing acceptance requirements.

## Safety net for the request handoff

There is a short timing window in which `ResidentAISystem` has reached a curb taxi path and added an empty `RideNeeder`, but the later `RideNeederSystem` has not created the service request yet. The cancellation system is registered once after resident AI. Together with the pre-resident catchment registration, this produces the explicit source-audited sequence `ResourceAvailability → catchment reconciliation → ResidentAI → pending-call interception → RideNeeder` for the target order. The official build and runtime trace must still confirm it.

It acts only when `RideNeeder.m_RideRequest == Entity.Null`, the citizen has no `CurrentVehicle`, the path is neither pending nor stuck, the current lane still has both the `Taxi` and `ParkingSpace` flags, **and that exact lane is present in the live curb-suppression set or carries a valid v1 serialized baseline whose current availability is still the mod-owned zero**. Reusing the graph system's state avoids a second, slightly different radius test, prevents repeated requests at the boundary of a long road segment, and closes the first-frame membership gap after loading a save. An unknown or malformed marker never authorizes cancellation. The system clears those lane flags, clears a failed path state, marks the path obsolete, and removes the empty marker, thereby requesting a later vanilla trip recalculation against the modified graph. It does not observe or guarantee the resulting route. Pending and stuck paths fail open because vanilla does not consume `Obsolete` while either state remains set.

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

## Stand supply gate

`TaxiStandSupplyCapSystem` is intentionally narrower than physical admission control and is off by default. It runs every 16 simulation frames with a single ordering edge after `TaxiStandSystem`; it does not add a conflicting before-`TaxiDispatchSystem` edge because observed vanilla order places dispatch earlier. For each taxi stand it deduplicates and validates taxi `RouteVehicle` entries whose `CurrentRoute` is that stand, plus live, non-temporary `DispatchedRequest` entries whose `ServiceRequest` and `TaxiRequest` state remains present, whose taxi request is type `Stand`, and whose seeker is that stand. A dispatched entry is counted only when `Dispatched.m_Handler` is a live taxi with `TaxiFlags.Dispatched` and index zero of its `ServiceDispatch` buffer still names that exact request. One shared identity set prevents a taxi present in both the route and dispatch representations, duplicate requests, or multiple requests handled by one taxi from increasing the count more than once. When the distinct count is at or above the configured limit and vanilla has set `TaxiStandFlags.RequireVehicles`, the system clears that flag.

The gate has strict ownership boundaries:

- it clears only `RequireVehicles` and never sets the flag;
- it never changes `TaxiStand.m_TaxiRequest`, a request entity, `ServiceDispatch`, a taxi's `Target`, `CurrentRoute`, `PathOwner`, or taxi flags;
- it validates referenced entities before counting them and ignores deleted or destroyed entries;
- it leaves every already-dispatched, arriving, boarding, occupied, or returning taxi untouched; and
- a valid v1 serialized `TaxiStandDemandBaseline` marks a mod-owned clear. Below-limit, disable, orphan recovery, and unload remove that marker but never set `RequireVehicles` to true. Equality cannot distinguish the mod's false write from a later vanilla or third-party false write, so only vanilla may recompute positive demand. Unknown or malformed markers are quarantined and cannot authorize gating or cleanup.

The count is a logical stand-supply count, not a measured number of curb berths. The game does not expose a verified physical taxi-stand capacity field in the evidence available to this repository. The gate therefore cannot reserve road space, spill taxis to another stand, or guarantee queue clearance. Public declarations do not prove that clearing `RequireVehicles` at this point suppresses a later dispatch. Its effectiveness depends on the exact 1.6.0f1 request/end-frame lifecycle and is a mandatory official-toolchain and in-game test gate.

## Persistent-state compatibility

The three existing component wire layouts are permanently frozen:

- `TaxiLaneAvailabilityBaseline`: `byte, ushort`;
- `TaxiStandFeeBaseline`: `byte, ushort, ushort`; and
- `TaxiStandDemandBaseline`: `byte, bool`.

The leading byte must be exactly v1 and the remaining fields must satisfy the component's semantic invariants before the marker can claim ownership. Deserialization consumes the fixed field sequence into temporary values before publishing it. Serialization preserves the stored version; it never rewrites an unknown value to v1. A future feature that needs more persistent fields must add a separate component type instead of changing, extending, reordering, or reinterpreting any of these payloads.

Unsupported-version markers that obey the permanently frozen field sequence, plus semantically malformed v1 markers, are quarantined. Systems log one warning per marker type and loaded city, skip all related game-state mutation, preserve the marker across save and downgrade, and direct the player to the version that created it. Disable and unload likewise leave quarantined state untouched. This cannot make a hypothetical shorter or longer payload safe; changing the sequence under the same component type is prohibited because the reader could fail or lose stream alignment before quarantine. For valid lane state, restoration has an additional last-writer check: the current availability must still equal zero. A later non-zero vanilla or third-party write wins and the supported marker is released without overwriting it.

## Assignment policy core (not active in the game)

`StandAssignmentPolicy` is a game-independent reducer for the more ambitious citizen-to-stand behavior. It models geometric eligibility, complete pedestrian-route probe snapshots, an atomic path commit, walking progress, alternate recovery, and a fail-open cooldown. Every asynchronous probe, commit, cleanup, and handoff is correlated by a monotonic non-zero operation token and topology version. A future adapter must recheck both phase and token in the same transaction that mutates citizen or path state, so a late command cannot affect a newer attempt or trip. An unacknowledged commit or handoff, feature disable, target/topology invalidation, or world transition enters acknowledged cleanup. Cleanup retains ownership until a matching acknowledgement; only a correlated handoff rejection may transition directly to an owned clear-and-probe retry.

The reducer is included to make lifecycle and failure rules reviewable before touching citizen ECS state. No game-facing system invokes it. Current 1.6.* evidence shows that a pedestrian path ending at a taxi stand does not by itself construct the multimodal path elements and `TransportStopReached` state used for taxi boarding. Activating this policy before that handoff is proven could strand citizens, so guaranteed stand boarding remains a release blocker.

## Known boundary

Straight-line minimum distance from the stand to each parking-lane curve defines the catchment. Taxi availability is stored per lane, so a lane that touches the catchment is protected along its full length; an unusually long lane can therefore lose curb pickup outside the nominal circle. This conservative tradeoff preserves the stricter rule that no point inside the circle remains a curb pickup. A stand separated by an impassable barrier could also protect a curb lane that is geographically close but not walkably close. The implementation uses a small spatial grid for efficient lookup. Its 64-bit topology signature combines exact position bit patterns independently of ECS collection order, so reordering an unchanged stop set does not cause a scan. A bounded full reconciliation still runs every 1,024 simulation frames so in-place road-geometry edits cannot remain stale indefinitely. A future version should replace straight-line admission with pedestrian path cost after the MVP is verified against real 1.6.0f1 saves.

Removing a curb transition does not hard-assign a citizen to one chosen stand. Vanilla pathfinding can select the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi. The pure reducer defines temporary state, retries, and cleanup, but a production adapter still requires versioned serialization, real pedestrian probes, original-target restoration, and a proven handoff to `TransportStopReached`.

The overload and supply features shape passenger demand and new stand requests, respectively. They do not meter physical inbound taxi berths, create off-street holding areas, or spill a full vehicle queue to a second stand. Version 0.1 must therefore be evaluated as a routing-and-supply-shaping prototype, not as verified physical taxi admission control.
