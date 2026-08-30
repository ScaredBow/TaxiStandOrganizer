# Cities: Skylines II 1.6 API evidence

Last reviewed: 2026-08-30

This record separates observed 1.6-era game contracts from implementation inferences. Cities: Skylines II simulation internals are not a stable public API. Every game-facing conclusion below remains subordinate to a clean build against the installed 1.6.0f1 `Game.dll` and the copied-save acceptance matrix.

## Evidence levels

| Level | Meaning |
|---|---|
| Official | Paradox documentation describing the supported code-mod workflow or player-visible taxi behavior |
| Current-source observation | Public mod source that explicitly targets game version `1.6.*` |
| Generated reference | Public declarations/decompilation indexed from game assemblies; useful for names and lifecycle research, but not an official compatibility promise |
| Inference | A deliberately constrained design derived from the evidence; it still requires compilation and in-game verification |

Paradox confirms that code mods use ECS systems and the official Modding Toolchain, but it does not publish the taxi/pathfinding signatures used here. See the [official code-modding diary](https://www.paradoxinteractive.com/games/cities-skylines-ii/modding/dev-diary-3-code-modding).

## Citizen curb-call lifecycle

Current `1.6.*` public source provides the following evidence:

- A citizen at a curb has `HumanCurrentLane`, `PathOwner`, and an empty `RideNeeder` before a service request is assigned. Once `RideNeeder.m_RideRequest` is non-null, dispatch state can already refer to the trip. [Realistic Pathfinding resident lifecycle](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L3530-L3616)
- Taxi-stand boarding is a separate `TransportStopReached` flow that reads path elements and asks `RouteUtils` for a boarding vehicle. Walking to the stand entity alone is not proof that this flow will exist. [Realistic Pathfinding stand boarding](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L3658-L3738)
- Normal resident path requests permit walking, taxis, and public transport while keeping the citizen's actual destination as the request target. The observed arrival code then distinguishes ordinary `PathEndReached`, curb-taxi `ParkingSpaceReached`, and stand/public-transport `TransportStopReached` states. [Realistic Pathfinding request construction](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L3893-L3930), [arrival-state handling](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L1557-L1628)
- A current taxi-traffic mod preserves dispatched requests and reports repeatable native crashes when its enforcement ran before `ResidentAISystem`; its current registration runs after resident AI. [Taxi Traffic ordering](https://github.com/River-Mochi/cs2-TaxiTraffic/blob/c510fbe7c94083a322aae18c25b3a239aa928528/Mod.cs#L112-L117), [guarded enforcement](https://github.com/River-Mochi/cs2-TaxiTraffic/blob/c510fbe7c94083a322aae18c25b3a239aa928528/Systems/TaxiTrafficSystem.Enforcement.cs#L39-L147)
- A non-invasive reachability probe can own a separate `PathInformation`/`PathElement` entity while referring to another origin entity. [Traffic Tool Essentials probe creation](https://github.com/ZessonsDE/TrafficToolEssentials/blob/262939dc9c6807143b90ab93cb2686ec06a24e09/TrafficToolEssentials/Systems/DepotZone/DepotZoneDispatchSystem.cs#L1912-L1929), [queue submission](https://github.com/ZessonsDE/TrafficToolEssentials/blob/262939dc9c6807143b90ab93cb2686ec06a24e09/TrafficToolEssentials/Systems/DepotZone/DepotZoneDispatchSystem.cs#L2127-L2181)

These third-party implementations are behavioral observations, not official API contracts; some replace or patch the vanilla systems they illuminate. They justify conservative guards and test hypotheses, but never replace an exact-game build or copied-save verification.

Resulting decision: intercept only a suppression-owned curb marker whose request is still null, whose citizen has no current vehicle, and whose path is neither pending nor stuck; preserve every assigned/in-vehicle trip and fail open when `Obsolete` cannot trigger a new path. The existing game-facing interceptor follows that boundary. The new `StandAssignmentPolicy` requires complete probe snapshots, token-correlated commands, and explicit acknowledgement/recovery handling. Any future executor must atomically recheck the current phase and token before mutating citizen/path state. The policy remains inactive until exact stand-boarding handoff and recovery can be proven.

Inference, not contract: a pedestrian-only request aimed at a selected stand can test reachability, but the separate arrival states mean that probe is expected to end as an ordinary path rather than manufacture the two remaining path elements used by `TransportStopReached` boarding. No verified official API or current `1.6.*` source was found that safely expresses “walk through this exact stand, then take a taxi to the original destination.”

## Taxi stand demand and dispatch

The generated reference lists `TaxiStand.m_TaxiRequest`, `TaxiStand.m_Flags`, and `TaxiStand.m_StartingFee`, with `TaxiStandFlags.RequireVehicles` as the stand-demand flag. [TaxiStand declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Routes/TaxiStand/), [TaxiStandFlags declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Routes/TaxiStandFlags/)

The same reference shows that `TaxiStandSystem` owns `RouteVehicle` and `DispatchedRequest` buffers and updates at a 256-frame interval. [TaxiStandSystem declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Simulation/TaxiStandSystem/)

The current exact-1.6 research reference reports that vanilla desired taxi supply is `3 + ceil(waiting passengers / 4)`. This is desired supply, not curb capacity. [1.6 transportation and dispatch research](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/plugins/cs2-modding/skills/cs2-modding/references/mechanics/transportation-and-vehicles/depots-and-dispatch.md#L76-L83)

Current `1.6.*` source uses `WaitingPassengers.m_Count` as passenger demand and separately classifies the global taxi fleet through returning, dispatched, boarding, and transporting state. It does not expose stand-local occupied berths or inbound reservations. [Taxi Traffic stand/fleet status](https://github.com/River-Mochi/cs2-TaxiTraffic/blob/c510fbe7c94083a322aae18c25b3a239aa928528/Systems/Status/TaxiTrafficSystem.Status.cs#L480-L548)

The public taxi capacity field demonstrated by a current mod is `TransportDepotData.m_VehicleCapacity`: depot fleet storage, not a taxi-stand curb-berth count. [Adjust Transit depot capacity](https://github.com/River-Mochi/CS2-AdjustTransit/blob/f606593f46a5c49473e4e15bad500a45b623b162/Systems/TransitSystem.cs#L72-L151), [taxi depot handling](https://github.com/River-Mochi/CS2-AdjustTransit/blob/f606593f46a5c49473e4e15bad500a45b623b162/Systems/TransitSystem.cs#L274-L287)

An older generated system-order reference places `TaxiDispatchSystem` before `TaxiStandSystem`, so this project must not add a constraint that reverses those vanilla systems. [Generated SystemOrder declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Common/SystemOrder/)

Resulting experiment: after the vanilla stand update, count distinct validated taxis represented by `RouteVehicle` entries whose current route is the stand and live stand-type `DispatchedRequest` entries whose seeker is the stand. A dispatched request must still carry `TaxiRequest`, `ServiceRequest`, and `Dispatched`; its handler must be a live taxi with `TaxiFlags.Dispatched`, and index zero of that taxi's `ServiceDispatch` buffer must still name the exact request. This is the strongest current 1.6-era public reciprocal check, not an official dispatch contract. [Current reciprocal taxi check](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L3542-L3555) A shared set prevents cross-buffer and same-handler double counting. `Taxi.m_TargetRequest` is deliberately not used because no current source proves that it owns an incoming stand request. At the configured logical limit, clear only `RequireVehicles` and record a serialized ownership marker. Cleanup removes a valid v1 marker but never sets the bit to true, because an equal later false write cannot be attributed safely; vanilla remains responsible for recomputing demand. Unsupported or malformed markers are preserved and ignored. Public evidence does not prove that a later dispatch consumes this bit, so the option is off by default and must be instrumented across the exact 1.6.0f1 end-frame/request lifecycle before any effectiveness claim.

## Serialization and recovery precedent

Current `1.6.*` source demonstrates versioned serialized entity references, deferred first-update validation after load, and ownership-guarded cleanup before removing custom components. [Transit Timetables versioned component](https://github.com/AmicusDeus/TransitTimetables/blob/4fc4337cb5382dba8f3e273ce8447b7c5b2b0d7e/LineMeasuredTravel.cs#L29-L50), [deferred load recovery](https://github.com/AmicusDeus/TransitTimetables/blob/4fc4337cb5382dba8f3e273ce8447b7c5b2b0d7e/TimetableDispatchSystem.cs#L429-L469), [clean removal](https://github.com/AmicusDeus/TransitTimetables/blob/4fc4337cb5382dba8f3e273ce8447b7c5b2b0d7e/TimetableDispatchSystem.cs#L1927-L1960)

Any future citizen-assignment adapter must persist only logical stage/entity references, validate them on the first ready update, recreate transient probes, and restore the original target only when the current value is still mod-owned.

This repository therefore freezes each existing v1 component payload permanently. Exact v1 state is trusted only when its semantic and last-writer checks pass. Unknown or malformed markers retain their loaded version and fixed payload, remain serialized, and are ignored by mutation and cleanup paths. Future persistent fields require a separate component type; changing a current payload length would make downgrade stream alignment unknowable without a verified framing contract.

## Explicit safety decisions

| Candidate behavior | Decision | Reason |
|---|---|---|
| Remove an empty curb `RideNeeder` on a suppression-owned lane | Implemented, pending in-game proof | Narrow pre-dispatch window; no taxi/request owns the trip yet |
| Touch a non-null ride request or `Dispatched` trip | Prohibited | Can orphan a service request, vehicle, or passenger |
| Use a separate pedestrian reachability probe | Policy-supported, adapter pending | Current public pattern exists; exact stand endpoint/handoff still needs proof |
| Force a citizen's later taxi leg to a chosen stand | Not implemented | A pedestrian endpoint does not guarantee `TransportStopReached` boarding state |
| Clear `RequireVehicles` at a logical stand-supply limit | Opt-in experimental implementation | Exact consumer, lifecycle/order, and congestion impact are not yet proven |
| Treat `WaitingPassengers` as physical taxi capacity | Prohibited | It is passenger demand, not a berth count |
| Rewrite a taxi `Target`, `CurrentRoute`, `PathOwner`, or state flags | Prohibited | No verified 1.6-safe public transfer protocol exists |
| Destroy stand requests or clear route/dispatch buffers | Prohibited | Bypasses vanilla service-request ownership and cleanup |
| Redirect overflow taxis to another stand/depot | Not implemented | No verified alternate-target or reservation contract exists |

## Required verification

Before any binary release, the exact tested commit must prove all of the following:

1. the observed component/member names compile through the official Mod Post Processor;
2. pending-call interception runs after resident AI and before request creation without native crashes;
3. whether the supply experiment changes later stand-request dispatch at all, while confirming it never alters an existing taxi entity or route;
4. disabling the gate returns demand ownership to vanilla within the documented update interval;
5. ferry-terminal and train-terminus queues improve without passenger starvation or displaced gridlock; and
6. save/reload, city switching, stand deletion, road edits, and large-city performance pass [TESTING.md](TESTING.md).
