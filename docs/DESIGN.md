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

It acts only when `RideNeeder.m_RideRequest == Entity.Null`, the citizen's current lane still has both the `Taxi` and `ParkingSpace` flags, **and that exact lane is present in the live curb-suppression set or carries its serialized baseline marker**. Reusing the graph system's state avoids a second, slightly different radius test, prevents repeated replanning at the boundary of a long road segment, and closes the first-frame membership gap after loading a save. The system clears those lane flags, clears a failed path state, marks the path obsolete, and removes the empty marker. Vanilla resident AI then recalculates the trip against the stand-aware graph.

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

Restoration uses a separate ownership query requiring only `TaxiStand` and `TaxiStandFeeBaseline`. It does not require `WaitingPassengers`, because a custom-asset or topology change can remove passenger-count state while the mod-owned fee and its restoration baseline still exist. Such orphaned pressure state is restored on the next pressure-system update.

## Known boundary

Straight-line minimum distance from the stand to each parking-lane curve defines the catchment. Taxi availability is stored per lane, so a lane that touches the catchment is protected along its full length; an unusually long lane can therefore lose curb pickup outside the nominal circle. This conservative tradeoff preserves the stricter rule that no point inside the circle remains a curb pickup. A stand separated by an impassable barrier could also protect a curb lane that is geographically close but not walkably close. The implementation uses a small spatial grid for efficient lookup and performs a bounded full reconciliation every 1,024 simulation frames so in-place road-geometry edits cannot remain stale indefinitely. A future version should replace straight-line admission with pedestrian path cost after the MVP is verified against real 1.6.0f1 saves.

Removing a curb transition does not hard-assign a citizen to one chosen stand. Vanilla pathfinding can select the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi. A guaranteed stand assignment would require temporary citizen destination state, arrival recovery, save migration, and careful handoff to `TransportStopReached`; that more invasive phase is intentionally deferred until the graph-level MVP is verified.

The overload feature shapes passenger demand but does not directly meter inbound taxi vehicles, create off-street holding areas, or spill a full vehicle queue to a second stand. Version 0.1 should therefore be evaluated as a routing-and-demand fix, with physical taxi admission control as a possible second phase.
