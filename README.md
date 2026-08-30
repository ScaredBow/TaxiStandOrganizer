# Taxi Stand Organizer

[![Policy tests](https://github.com/ScaredBow/TaxiStandOrganizer/actions/workflows/policy-tests.yml/badge.svg)](https://github.com/ScaredBow/TaxiStandOrganizer/actions/workflows/policy-tests.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

![Taxi Stand Organizer thumbnail](src/TaxiStandOrganizer/Properties/Thumbnail.png)

Taxi Stand Organizer is an experimental Cities: Skylines II code-mod prototype designed to reduce taxi gridlock around ferry terminals, train stations, and other transport hotspots. Near a recognized taxi stand, its systems are intended to remove curbside taxi pickup choices while leaving the stand route available. It also includes an optional, bounded crowding signal for overloaded stands.

> [!WARNING]
> This repository publishes experimental source code, not a supported mod release. The game-facing project has not yet been built or tested in-game against the official Windows Modding Toolchain in this workspace. Build and test only on a copy of a save. No compiled release should be distributed until the release gate in [docs/RELEASING.md](docs/RELEASING.md) passes.

## Project status

| Check | Status |
|---|---|
| Game-independent policy suite | Passing (25/25) |
| Source and documentation review | Complete; release-blocking findings documented |
| Original product scope | Incomplete: hard stand routing and inbound taxi admission control are not implemented |
| Official Modding Toolchain Release build | Pending on Windows with the target game installed |
| In-game acceptance matrix | Pending |
| Public binary / Paradox Mods release | Not approved; publish configuration remains Private |

The source targets the Cities: Skylines II 1.6.0f1-era internal API. Internal ECS fields are not a stable public contract, so the exact target build must be verified before use.

## Intended behavior (pending in-game validation)

- **Protect stand catchments.** The systems are designed to disable only the taxi-boarding transition on parking-lane paths near ordinary roadside stands and stands embedded in buildings such as the Ferry Terminal and Train Terminus. Forward road traffic and normal parking are intended to remain available.
- **Re-plan only unassigned curb calls.** The interceptor is limited to an empty `RideNeeder` marker before a service request is created. Its guards deliberately leave a request already assigned to a taxi unchanged.
- **Relieve overloaded stands.** An optional pressure policy is designed to raise the stand's starting fare gradually between configurable soft and hard passenger limits. The signal is capped and records a baseline for later restoration.
- **Restore persistent changes.** Serialized per-lane and per-stand baselines provide restoration paths for save/load, road or stand changes, setting changes, mod disable, and unload.
- **Avoid destructive vehicle control.** No system in this project deletes, teleports, despawns, or directly steers taxis.

## What it does not do

The 0.1 prototype prevents nearby curb pickup paths; it does not hard-bind a citizen to one specific stand. A citizen can walk to an available stand or choose another transport mode when re-planning. It also does not meter arriving taxi vehicles, reserve holding areas, or spill queues into a second stand. Those features require real-game validation of the safer routing layer first.

Because taxi availability is stored per lane, a parking lane that touches a catchment is protected along its full length. Short access-road segments around terminals give more precise boundaries.

## Default settings

| Setting | Default |
|---|---:|
| Taxi-stand catchment | 200 m |
| Re-plan unassigned curb calls | On |
| Overload protection | On |
| Soft passenger limit | 12 |
| Full-pressure passenger limit | 30 |
| Maximum crowding signal | 150% |

Settings appear under **Options → Taxi Stand Organizer** after a successful game build and installation.

## Build and test

The game-independent policy layer requires the .NET 8 SDK and no game files:

```text
dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj -c Release
```

The complete mod must be built on Windows with Cities: Skylines II and its official Modding Toolchain installed. See [docs/BUILDING.md](docs/BUILDING.md) for the full setup, build, installation, and clean-build procedure. A normal .NET build without that toolchain is expected to stop at the missing `Mod.props` import.

After building, use [docs/TESTING.md](docs/TESTING.md) to test a disposable save at ferry and train hotspots, across simulation speeds, save/reload, disable, road redraw, stand deletion, and overlapping catchments. Do not infer in-game safety from policy tests alone.

## Documentation

- [Design and system lifecycle](docs/DESIGN.md)
- [Building and local installation](docs/BUILDING.md)
- [In-game acceptance matrix](docs/TESTING.md)
- [Compatibility and safe removal](docs/COMPATIBILITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Release checklist](docs/RELEASING.md)
- [Production-readiness record](docs/PRODUCTION_READINESS.md)
- [Contributing](CONTRIBUTING.md)
- [Support](SUPPORT.md)
- [Security policy](SECURITY.md)
- [Changelog](CHANGELOG.md)
- [Artwork provenance](docs/ARTWORK.md)
- [Licensing and third-party notices](NOTICE.md)

## Compatibility

The implementation uses small ECS interceptors rather than replacing `ResidentAISystem`, reducing its compatibility footprint. Conflicts are still possible with mods that replace resident/taxi pathfinding, write `ParkingLane.m_TaxiAvailability`, or continuously modify `TaxiStand.m_StartingFee`. If another mod controls stand crowding prices, enable the feature in only one mod. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Contributing and reporting problems

Contributions are welcome while the project remains experimental. Read [CONTRIBUTING.md](CONTRIBUTING.md) before changing simulation code; its safety invariants are part of the acceptance criteria. Ordinary defects belong in the bug-report template. Report potential vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## Reference baseline

- [Official code-modding workflow](https://www.paradoxinteractive.com/games/cities-skylines-ii/modding/dev-diary-3-code-modding)
- [Official taxi and Dispatch Center behavior](https://www.paradoxinteractive.com/games/cities-skylines-ii/features/traffic-ai#service-vehicles)
- [Official game news and patches](https://www.paradoxinteractive.com/games/cities-skylines-ii/news)
- [Community stock-template comparison for 1.6.0f1](https://github.com/CitiesSkylinesModding/StockModTemplatesDiffer/tree/1.6.0f1) (secondary structural reference only)

Licensed under the [MIT License](LICENSE). See [NOTICE.md](NOTICE.md) for artwork provenance, third-party boundaries, trademarks, and the non-affiliation statement.
