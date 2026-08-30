# Design

## Desired invariant

Within the configured catchment of any passenger taxi stand:

1. no **new** curb taxi service request should be created;
2. the taxi path method remains available through the stand;
3. assigned requests and occupied taxis must continue uninterrupted; and
4. road traffic and non-taxi parking must remain usable.

## Why the path graph is the primary control point

The game's taxi availability pass writes a `TimeActionData` entry for each parking lane. A non-zero `ParkingLane.m_TaxiAvailability` adds `TimeActionFlags.EnableBackward`; that backward/secondary transition is the curb taxi-boarding choice. Taxi Stand Organizer runs after that pass and, only for lanes whose curve touches a taxi-stand catchment:

- sets `m_TaxiAvailability` to zero;
- writes the same secondary path action without `EnableBackward`; and
- preserves `EnableForward`.

This prevents that nearby curb route from being selected in the first place. It is narrower than disabling the Dispatch Center citywide, changing the whole parking lane, or deleting taxis after dispatch. Original non-zero availability is held in a serialized component on each affected lane. Radius changes, stand topology changes, settings disable, mod unload, and save/load therefore retain an exact restoration value. A newly applied vanilla taxi-availability pass refreshes or removes that baseline before the catchment is applied again. After preload, the system requires an observed non-Taxi → Taxi resource edge in the current world before treating the pass as authoritative, so a stale `appliedResource` value cannot discard a saved baseline. The game-facing acceptance test must confirm that vanilla's queued graph update executes before this ordered system's suppression update.

## Safety net for the request handoff

There is a short timing window in which `ResidentAISystem` has reached a curb taxi path and added an empty `RideNeeder`, but `RideNeederSystem` has not created the service request yet. The cancellation system runs between them.

It acts only when `RideNeeder.m_RideRequest == Entity.Null`, the citizen's current lane still has both the `Taxi` and `ParkingSpace` flags, **and that exact lane is present in the live curb-suppression set or carries a valid v1 serialized baseline whose current availability is still the mod-owned zero**. Reusing the graph system's state avoids a second, slightly different radius test, prevents repeated replanning at the boundary of a long road segment, and closes the first-frame membership gap after loading a save. An unknown or malformed marker never authorizes cancellation. The system clears those lane flags, clears a failed path state, marks the path obsolete, and removes the empty marker. Vanilla resident AI then recalculates the trip against the stand-aware graph.

If `m_RideRequest` is non-null, the mod does nothing. At that point a taxi, service request, dispatch record, and vehicle path may already refer to one another; deleting one piece would risk an orphaned request or stranded passenger.

## Finding every taxi stand

Runtime stops are discovered using:

- `Game.Routes.TransportStop` on the stop entity;
- `Game.Prefabs.PrefabRef` to reach its prefab;
- `Game.Prefabs.TransportStopData.m_TransportType == TransportType.Taxi`; and
- the stop's `Game.Objects.Transform.m_Position`.

This identifies both standalone taxi stands and stop entities owned by larger transport buildings.

## Overload protection

`WaitingPassengers.m_Count` measures the stand queue. Between the soft and hard limits, the mod linearly increases `TaxiStand.m_StartingFee` up to the configured maximum. That starting fare affects route choice and may also be paid by riders, so it is exposed as a separate option. New travelers can choose walking or another public-transport mode during terminal surges.

The baseline fee and the last value written by the mod are kept separately while pressure is active. This prevents compounding, recognizes external fee changes, survives a save/load made during a surge, and allows exact restoration. When the queue clears—or the feature is disabled—the baseline is restored and the custom component is removed.

Restoration uses a separate ownership query requiring only `TaxiStand` and `TaxiStandFeeBaseline`. It does not require `WaitingPassengers`, because a custom-asset or topology change can remove passenger-count state while the mod-owned fee and its restoration baseline still exist. Such orphaned pressure state is restored on the next pressure-system update only when an exact v1 baseline remains valid and the current fee still equals this mod's last write.

## Stand supply gate

`TaxiStandSupplyCapSystem` is intentionally narrower than physical admission control and is off by default. It runs every 16 simulation frames with a single ordering edge after `TaxiStandSystem`; it does not add a conflicting before-`TaxiDispatchSystem` edge because observed vanilla order places dispatch earlier. For each taxi stand it deduplicates and validates taxi `RouteVehicle` entries whose `CurrentRoute` is that stand, plus live `DispatchedRequest` entries whose `TaxiRequest` is type `Stand` and names that stand as seeker. When the combined count is at or above the configured limit and vanilla has set `TaxiStandFlags.RequireVehicles`, the system clears that flag.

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

Straight-line minimum distance from the stand to each parking-lane curve defines the catchment. Taxi availability is stored per lane, so a lane that touches the catchment is protected along its full length; an unusually long lane can therefore lose curb pickup outside the nominal circle. This conservative tradeoff preserves the stricter rule that no point inside the circle remains a curb pickup. A stand separated by an impassable barrier could also protect a curb lane that is geographically close but not walkably close. The implementation uses a small spatial grid for efficient lookup and performs a bounded full reconciliation every 1,024 simulation frames so in-place road-geometry edits cannot remain stale indefinitely. A future version should replace straight-line admission with pedestrian path cost after the MVP is verified against real 1.6.0f1 saves.

Removing a curb transition does not hard-assign a citizen to one chosen stand. Vanilla pathfinding can select the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi. The pure reducer defines temporary state, retries, and cleanup, but a production adapter still requires versioned serialization, real pedestrian probes, original-target restoration, and a proven handoff to `TransportStopReached`.

The overload and supply features shape passenger demand and new stand requests, respectively. They do not meter physical inbound taxi berths, create off-street holding areas, or spill a full vehicle queue to a second stand. Version 0.1 must therefore be evaluated as a routing-and-supply-shaping prototype, not as verified physical taxi admission control.
