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
- Vanilla stand/public-transport queue handling uses `ResidentFlags.WaitingTransport` before a vehicle is necessarily attached. The curb interceptor therefore treats both `WaitingTransport` and `InVehicle` as vanilla-owned states in addition to excluding `CurrentVehicle`. [Waiting-transport queue lifecycle](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L1761-L1804)
- A non-invasive reachability probe can own a separate `PathInformation`/`PathElement` entity while referring to another origin entity. [Traffic Tool Essentials probe creation](https://github.com/ZessonsDE/TrafficToolEssentials/blob/262939dc9c6807143b90ab93cb2686ec06a24e09/TrafficToolEssentials/Systems/DepotZone/DepotZoneDispatchSystem.cs#L1912-L1929), [queue submission](https://github.com/ZessonsDE/TrafficToolEssentials/blob/262939dc9c6807143b90ab93cb2686ec06a24e09/TrafficToolEssentials/Systems/DepotZone/DepotZoneDispatchSystem.cs#L2127-L2181)

These third-party implementations are behavioral observations, not official API contracts; some replace or patch the vanilla systems they illuminate. They justify conservative guards and test hypotheses, but never replace an exact-game build or copied-save verification.

Resulting decision: intercept only a suppression-owned curb marker whose request is still null, whose citizen has no current vehicle or active `WaitingTransport`/`InVehicle` resident state, and whose path is neither pending nor stuck; preserve every assigned, queued, or in-vehicle trip and fail open when `Obsolete` cannot trigger a new path. The existing game-facing interceptor follows that boundary. The new `StandAssignmentPolicy` requires complete probe snapshots, token-correlated commands, and explicit acknowledgement/recovery handling. Any future executor must atomically recheck the current phase and token before mutating citizen/path state. The policy remains inactive until exact stand-boarding handoff and recovery can be proven.

Inference, not contract: a pedestrian-only request aimed at a selected stand can test reachability, but the separate arrival states mean that probe is expected to end as an ordinary path rather than manufacture the two remaining path elements used by `TransportStopReached` boarding. No verified official API or current `1.6.*` source was found that safely expresses “walk through this exact stand, then take a taxi to the original destination.”

## Taxi-stand admission and dispatch

The generated reference lists `TaxiStand.m_TaxiRequest`, `TaxiStand.m_Flags`, and `TaxiStand.m_StartingFee`. The exact-1.6 research record identifies `m_TaxiRequest` as the stand-owned request lifecycle handle; `RouteVehicle`, `DispatchedRequest`, and `BoardingVehicle` are related stand state, not physical berth reservations. [TaxiStand declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Routes/TaxiStand/), [1.6 transportation and dispatch research](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/plugins/cs2-modding/skills/cs2-modding/references/mechanics/transportation-and-vehicles/depots-and-dispatch.md#L76-L83)

`TaxiStandSystem` owns `RouteVehicle` and `DispatchedRequest` buffers and updates at a 256-frame interval. `TaxiDispatchSystem` updates every 16 frames, assigns requests to 16 `UpdateFrame` buckets, submits pathfinding work four buckets ahead, and ignores a request already carrying `Dispatched` or `PathInformation`. [TaxiStandSystem declaration](https://ps1ke.github.io/Cities-Skylines-2-Modding-Guide/Game/Simulation/TaxiStandSystem/), [TaxiDispatchSystem declaration](https://github.com/ps1ke/Cities-Skylines-2-Modding-Guide/blob/04c14691f4b766cc2cee0595be0b3c56542738be/Game/Simulation/TaxiDispatchSystem.md#L90-L170), [1.6 request lifecycle research](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/plugins/cs2-modding/skills/cs2-modding/references/mechanics/city-services-and-coverage/dispatch.md#L12-L43)

The current exact-1.6 research reference reports that vanilla desired taxi supply is `3 + ceil(waiting passengers / 4)`. This is desired supply, not curb capacity. [1.6 transportation and dispatch research](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/plugins/cs2-modding/skills/cs2-modding/references/mechanics/transportation-and-vehicles/depots-and-dispatch.md#L76-L83)

Current `1.6.*` source uses `WaitingPassengers.m_Count` as passenger demand and separately classifies the global taxi fleet through returning, dispatched, boarding, and transporting state. It does not expose stand-local occupied berths or inbound reservations. `BoardingVehicle.m_Vehicle` prevents simultaneous boarding at a stop; `m_Testing` names a vehicle only probing the stop, so the logical count deliberately ignores that probe slot pending runtime validation. Neither field is physical inbound taxi capacity. [Taxi Traffic stand/fleet status](https://github.com/River-Mochi/cs2-TaxiTraffic/blob/c510fbe7c94083a322aae18c25b3a239aa928528/Systems/Status/TaxiTrafficSystem.Status.cs#L480-L548), [1.6 stop boarding research](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/plugins/cs2-modding/skills/cs2-modding/references/mechanics/transportation-and-vehicles/stops-and-boarding.md#L70-L92)

The public taxi capacity field demonstrated by a current mod is `TransportDepotData.m_VehicleCapacity`: depot fleet storage, not a taxi-stand curb-berth count. [Adjust Transit depot capacity](https://github.com/River-Mochi/CS2-AdjustTransit/blob/f606593f46a5c49473e4e15bad500a45b623b162/Systems/TransitSystem.cs#L72-L151), [taxi depot handling](https://github.com/River-Mochi/CS2-AdjustTransit/blob/f606593f46a5c49473e4e15bad500a45b623b162/Systems/TransitSystem.cs#L274-L287)

The exact 1.6 system-order research places `TaxiDispatchSystem` before `TaxiStandSystem`; the controller therefore has one narrow ordering edge immediately before dispatch and never reorders the two vanilla systems. `ServiceRequestSystem` advances request cooldown at `ModificationEnd`. [1.6 transport system order](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/docs/research/transportation-and-vehicles.md#L488-L500), [1.6 city-service system order](https://github.com/CitiesSkylinesModding/agents-plugins/blob/8e9904cdfb929b3ff65375bbdf7bb316c9a077c3/docs/research/city-services-and-coverage.md#L155-L180)

`SimulationUtils.TickServiceRequest` returns ready only when `m_Cooldown == 0` or `SkipCooldown` is set, decrements the cooldown, and clears `SkipCooldown`. This supplies a narrow upstream defer mechanism: at the exact next dispatch bucket, a custom system may set a pristine stand request's zero cooldown to one. Dispatch then declines that opportunity and vanilla decrements it back to zero, without the mod mutating a taxi or active route. [TickServiceRequest declaration](https://github.com/ps1ke/Cities-Skylines-2-Modding-Guide/blob/04c14691f4b766cc2cee0595be0b3c56542738be/Game/Simulation/SimulationUtils.md#L575-L585), [ServiceRequest declaration](https://github.com/ps1ke/Cities-Skylines-2-Modding-Guide/blob/04c14691f4b766cc2cee0595be0b3c56542738be/Game/Simulation/ServiceRequest.md), [ServiceRequestFlags declaration](https://github.com/ps1ke/Cities-Skylines-2-Modding-Guide/blob/04c14691f4b766cc2cee0595be0b3c56542738be/Game/Simulation/ServiceRequestFlags.md)

Resulting implementation: before `TaxiDispatchSystem`, validate the stand's current `m_TaxiRequest`, active/allow-enter stop state, taxi passenger prefab metadata, request type `Stand`, reciprocal seeker ownership, and no `Dispatched`/`PathInformation`/active path state; then deduplicate live inbound taxis from reciprocal route, boarding, and dispatched-request representations. Do not use `Taxi.m_TargetRequest`, because no current source proves it owns an incoming stand request. [Current reciprocal taxi check](https://github.com/ruzbeh0/RealisticPathFinding/blob/3b7cdb23d18db4bf5c7e29381d562122ad211d5f/RealisticPathFinding/Systems/RPFResidentAISystem.cs#L3542-L3555) If the logical limit is saturated, set cooldown to one only when it was zero and `SkipCooldown` is absent. Preserve all pre-existing vanilla backoff and fail open on ownership ambiguity or unsupported stand data.

The controller increments its transient deferral counter only when it actually blocks that exact request's next bucket. It holds eight consecutive saturated matching opportunities, deliberately permits the ninth, resets the deferral budget, and repeats while the request remains pristine and the logical limit remains saturated. The transient state also resets when the tracked request identity changes or becomes dispatched, path-owned, or dead; unsupported stand data and a count below the limit clear it too. A nonmatching bucket or pre-existing vanilla cooldown does not reset the budget because no mod deferral occurred. This proves only that admission does not indefinitely suppress a continuously pristine eligible request; it does not prove passengers are starvation-free or that the physical road queue has capacity. It is off by default and remains a mandatory official-build and hotspot-matrix gate.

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
| Set `ServiceRequest.m_Cooldown = 1` at an eligible request's next dispatch bucket | Opt-in logical admission implementation | Exact target-build ordering, save behavior, and congestion impact still require official runtime proof |
| Treat `WaitingPassengers` as physical taxi capacity | Prohibited | It is passenger demand, not a berth count |
| Rewrite a taxi `Target`, `CurrentRoute`, `PathOwner`, or state flags | Prohibited | No verified 1.6-safe public transfer protocol exists |
| Destroy stand requests or clear route/dispatch buffers | Prohibited | Bypasses vanilla service-request ownership and cleanup |
| Redirect overflow taxis to another stand/depot | Not implemented | No verified alternate-target or reservation contract exists |

## Required verification

Before any binary release, the exact tested commit must prove all of the following:

1. the observed component/member names compile through the official Mod Post Processor;
2. pending-call interception runs after resident AI and before request creation without native crashes;
3. whether a cooldown written immediately before dispatch defers exactly one path-submission opportunity while preserving non-zero cooldown and `SkipCooldown` behavior;
4. world change, save/reload, disable, the full post-load warm-up cycle, and periodic eight-deferral retries have the observed transient-state and residual-cooldown behavior; and
5. ferry-terminal and train-terminus queues improve without passenger starvation or displaced gridlock; and
6. save/reload, city switching, stand deletion, road edits, and large-city performance pass [TESTING.md](TESTING.md).
