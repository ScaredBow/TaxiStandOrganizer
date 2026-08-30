# Changelog

All notable changes to Taxi Stand Organizer are documented here. The project follows [Semantic Versioning](https://semver.org/) after its first verified release.

## [Unreleased]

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
