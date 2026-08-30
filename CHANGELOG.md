# Changelog

All notable changes to Taxi Stand Organizer are documented here. The project follows [Semantic Versioning](https://semver.org/) after its first verified release.

## [Unreleased]

### Changed

- Expanded the portable policy suite from 13 to 25 checks, including complete cancellation truth-table coverage, supported-radius boundaries, malformed settings, fee-ownership cleanup, and monotonic/bounded fee sweeps.
- Strengthened CI with warnings-as-errors, formatting verification, read-only permissions, disabled checkout credentials, release-metadata checks, and source-package hygiene checks.
- Made malformed pickup radii fail closed and preserved newer taxi-stand fee writes from other systems during cleanup.
- Recorded 1.6.0f1-specific citizen re-planning, U-turn, and large-city performance scenarios in the release evidence matrix.

### Fixed

- Normalized crowding calculations in 64-bit space and saturated before numeric conversion so malformed maximum integer settings cannot overflow.
- Prevented curb suppression and the pending-call interceptor from acting when a malformed settings asset supplies a catchment radius outside the supported 25–500 m range.
- Restored mod-owned stand fees through a baseline-specific query even if a topology/custom-asset change removes `WaitingPassengers`.
- Removed embedded image metadata and added structural/CRC validation for the public thumbnail.

### Verification still required

- Build the game-facing project with the official Cities: Skylines II Modding Toolchain matching the target game version.
- Complete the full copied-save acceptance matrix at 1x, 2x, and 4x simulation speed.
- Verify save/reload, disable, restoration, road redraw, stand deletion, and compatibility behavior.
- Keep Paradox Mods access private until the release checklist passes.

## 0.1.0 source prototype (unreleased)

### Added

- Taxi-stand discovery for roadside and building-embedded stands.
- Configurable stand catchments that suppress nearby curbside taxi boarding transitions.
- Safe cancellation of only empty, unassigned curb-ride markers.
- Optional bounded queue-pressure pricing with exact baseline restoration.
- Serialized lane and stand baseline components for save/load and disable safety.
- Settings, English localization, diagnostic logging, and project artwork.
- Thirteen game-independent policy checks.
- Build, design, testing, compatibility, troubleshooting, support, security, and contribution documentation.

### Important

- This entry describes a source milestone, not a verified binary release.
- The prototype does not hard-bind citizens to a particular taxi stand or meter inbound taxis.

[Unreleased]: https://github.com/ScaredBow/TaxiStandOrganizer/commits/main
