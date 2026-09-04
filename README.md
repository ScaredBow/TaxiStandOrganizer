# Taxi Stand Organizer

[![Policy tests](https://github.com/ScaredBow/TaxiStandOrganizer/actions/workflows/policy-tests.yml/badge.svg)](https://github.com/ScaredBow/TaxiStandOrganizer/actions/workflows/policy-tests.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

![Taxi Stand Organizer thumbnail](src/TaxiStandOrganizer/Properties/Thumbnail.png)

Taxi Stand Organizer is an experimental Cities: Skylines II code-mod prototype designed to reduce taxi gridlock around ferry terminals, train stations, and other transport hotspots. Near a recognized taxi stand, its systems are intended to remove curbside taxi pickup choices while leaving the stand route available. It also includes bounded passenger-demand pressure and an opt-in logical admission controller that defers a new stand taxi request before vanilla dispatch when the validated inbound supply has reached a configurable limit.

> [!WARNING]
> This repository publishes experimental source code, not a supported mod release. The game-facing project has not yet been built or tested in-game against the official Windows Modding Toolchain in this workspace. Build and test only on a copy of a save. No compiled release should be distributed until the release gate in [docs/RELEASING.md](docs/RELEASING.md) passes.

## Project status

| Check | Status |
|---|---|
| Game-independent policy suite | Passing (66/66) |
| Release-evidence harness | Portable build, integrity, tamper, privacy, and fail-closed gate checks passing; no Windows candidate captured yet |
| Source and documentation review | Complete; release-blocking findings documented |
| GitHub source publication | Public repository and source-verification workflow are live |
| Original product scope | Partial: logical pre-dispatch stand admission is implemented; guaranteed stand boarding and physical taxi admission/holding remain unimplemented |
| Official Modding Toolchain Release build | Pending on Windows with the target game installed |
| In-game acceptance matrix | Pending |
| Public binary / Paradox Mods release | Not approved; publish configuration remains Private |

The source targets the Cities: Skylines II 1.6.0f1-era internal API. Internal ECS fields are not a stable public contract, so the exact target build must be verified before use.

## Intended behavior (pending in-game validation)

- **Protect stand catchments.** The systems are designed to disable only the taxi-boarding transition on parking-lane paths near ordinary roadside stands and stands embedded in buildings such as the Ferry Terminal and Train Terminus. Forward road traffic and normal parking are intended to remain available.
- **Re-plan only safe, unassigned curb calls.** The interceptor is limited to an empty `RideNeeder` marker before a service request is created. Its guards deliberately leave assigned requests, `WaitingTransport` queues, `InVehicle` transitions, and citizens with `CurrentVehicle` unchanged. A citizen whose path is already pending or stuck fails open and is recorded once in diagnostic mode, because vanilla will not consume an obsolete-path request in that state.
- **Test a crowding price signal.** An off-by-default experimental policy can raise the stand's starting fare gradually between configurable soft and hard passenger limits. The signal is capped and records a baseline for later restoration; passenger and traffic effects remain unproven.
- **Meter only a pristine stand request, before dispatch.** The off-by-default admission controller runs immediately before `TaxiDispatchSystem` and only at that request's next dispatch bucket. At the configured logical inbound limit it writes `ServiceRequest.m_Cooldown = 1`, deferring vanilla path submission by one request cycle. It preserves any non-zero vanilla cooldown and fails open for an inactive/unsupported stand, `SkipCooldown`, dispatched, path-owned, deleted, destroyed, temporary, or non-stand requests. It holds eight matching pristine opportunities, permits the ninth, resets the deferral budget, and repeats while saturation remains. Replacing the tracked request, or that request becoming dead, dispatched, or path-owned, clears its transient budget. It never edits an active taxi, route, path, target, or dispatch buffer.
- **Keep admission state transient.** The controller does not add a serialized stand-demand marker or treat a logical count as physical berth capacity. It clears its managed hold bookkeeping on a world change and deliberately does not try to overwrite a saved vanilla cooldown. After preload, not-ready recovery, or re-enabling the feature, it observes one complete 16-bucket cycle without writing holds; no custom hold history survives a reload.
- **Avoid destructive vehicle control.** No system in this project deletes, teleports, despawns, or directly steers taxis.

## What it does not do

The 0.1 source implements logic designed to suppress nearby curb pickup paths; that game-facing effect still requires the official build and in-game matrix. It does not hard-bind a citizen to one specific stand. A citizen may walk to an available stand or choose another transport mode when re-planning. The repository contains a tested, token-correlated assignment/recovery policy core, but no game-facing adapter activates it because a pedestrian path to a stand does not itself prove the required taxi-boarding handoff.

The admission controller meters only an undispatched request; it does not measure physical curb berths, stop an arriving taxi, reserve a holding area, redirect a taxi to another stand or depot, or guarantee that a road queue will clear. Its periodic eight-deferral retry prevents admission itself from suppressing a continuously pristine eligible request indefinitely, but it is not a strict capacity ceiling and cannot promise zero passenger delay or general starvation freedom. Exact official-toolchain and in-game acceptance evidence is still required.

Because taxi availability is stored per lane, a parking lane that touches a catchment is protected along its full length. Short access-road segments around terminals give more precise boundaries.

## Default settings

| Setting | Default |
|---|---:|
| Taxi-stand catchment | 200 m |
| Re-plan unassigned curb calls | On |
| Experimental crowding price signal | Off |
| Experimental stand-admission gate | Off (experimental) |
| Managed taxis per stand | 4 |
| Soft passenger limit | 12 |
| Full-pressure passenger limit | 30 |
| Maximum crowding signal | 150% |

Settings appear under **Options → Taxi Stand Organizer** after a successful game build and installation.

## Build and test

The game-independent policy layer requires the .NET 8 SDK and no game files:

```text
dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj -c Release
```

The standalone release-evidence harness has a separate portable suite:

```text
dotnet run --project tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj -c Release
```

Those checks validate evidence capture and gating logic without invoking a game
build. On the required Windows host, follow
[the release-evidence procedure](docs/RELEASE_EVIDENCE.md) to bind a clean
commit, one newly created official-toolchain artifact, sanitized private logs,
and the completed matrix. A successful evidence gate means only **eligible for
maintainer review**; it is not release approval.

The complete mod must be built on Windows with Cities: Skylines II and its official Modding Toolchain installed. See [docs/BUILDING.md](docs/BUILDING.md) for the full setup, build, installation, and clean-build procedure. A normal .NET build without that toolchain is expected to stop at the missing `Mod.props` import.

After building, use [docs/TESTING.md](docs/TESTING.md) to test a disposable save at ferry and train hotspots, across simulation speeds, save/reload, disable, road redraw, stand deletion, and overlapping catchments. Do not infer in-game safety from policy tests alone.

## Documentation

- [Design and system lifecycle](docs/DESIGN.md)
- [Building and local installation](docs/BUILDING.md)
- [In-game acceptance matrix](docs/TESTING.md)
- [Compatibility and safe removal](docs/COMPATIBILITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Release checklist](docs/RELEASING.md)
- [Release-evidence harness](docs/RELEASE_EVIDENCE.md)
- [Production-readiness record](docs/PRODUCTION_READINESS.md)
- [Implementation roadmap and proposed acceptance targets](docs/IMPLEMENTATION_ROADMAP.md)
- [1.6 API evidence and safety decisions](docs/API_EVIDENCE.md)
- [Contributing](CONTRIBUTING.md)
- [Support](SUPPORT.md)
- [Security policy](SECURITY.md)
- [Changelog](CHANGELOG.md)
- [Artwork provenance](docs/ARTWORK.md)
- [Licensing and third-party notices](NOTICE.md)

## Compatibility

The implementation uses small ECS interceptors rather than replacing `ResidentAISystem` or taxi AI, reducing its compatibility footprint. Conflicts are still possible with mods that replace resident/taxi pathfinding, write `ParkingLane.m_TaxiAvailability`, continuously modify `TaxiStand.m_StartingFee`, or write stand requests and `ServiceRequest` cooldowns. If another mod controls the same behavior, enable it in only one mod. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Contributing and reporting problems

Contributions are welcome while the project remains experimental. Read [CONTRIBUTING.md](CONTRIBUTING.md) before changing simulation code; its safety invariants are part of the acceptance criteria. Ordinary defects belong in the bug-report template. Report potential vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## Reference baseline

- [Official code-modding workflow](https://www.paradoxinteractive.com/games/cities-skylines-ii/modding/dev-diary-3-code-modding)
- [Official taxi and Dispatch Center behavior](https://www.paradoxinteractive.com/games/cities-skylines-ii/features/traffic-ai#service-vehicles)
- [Official game news and patches](https://www.paradoxinteractive.com/games/cities-skylines-ii/news)
- [Community stock-template comparison for 1.6.0f1](https://github.com/CitiesSkylinesModding/StockModTemplatesDiffer/tree/1.6.0f1) (secondary structural reference only)

Licensed under the [MIT License](LICENSE). See [NOTICE.md](NOTICE.md) for artwork provenance, third-party boundaries, trademarks, and the non-affiliation statement.
