# Changelog

All notable changes to Taxi Stand Organizer are documented here. The project follows [Semantic Versioning](https://semver.org/) after its first verified release.

## [Unreleased]

### Added

- Added a standalone .NET 8 release-evidence harness with exact clean-commit and reviewed `Mod.props`/`Mod.targets` capture, fixed official-host Release build commands, explicit newly created artifact admission, sanitized private build logs, SHA-256 manifests, tamper verification, structured runtime evidence, and a fail-closed maintainer-review gate.
- Added a source-controlled stable-ID acceptance definition, all-`NotRun` results template, JSON schema, portable harness tests, and a Windows candidate handoff guide.

### Changed

- Expanded the portable policy suite from 13 to 59 checks, including complete cancellation truth-table and blocked-repath coverage, supported-radius boundaries, saved-setting normalization, signed spatial-grid keys, order-independent stand signatures, malformed settings, frozen serialized-wire contracts, quarantine and last-writer cleanup, monotonic/bounded fee sweeps, token-correlated stand assignment recovery, acknowledged cleanup/handoff, and conservative stand-supply gating.
- Strengthened CI with warnings-as-errors, formatting verification, read-only permissions, disabled checkout credentials, immutable current action pins, release-metadata and evidence-JSON checks, hidden GitHub YAML parsing, source-package hygiene, and portable release-evidence tests.
- Added a game-source contract check for official import/language ordering, the net48 record shim, known stale 1.6 member names, namespace-only references, duplicate pending-system registration, disposable-by-reference errors, and Unity source-generator namespace hazards.
- Made malformed pickup radii fail closed and preserved newer taxi-stand fee writes from other systems during cleanup.
- Recorded 1.6.0f1-specific citizen re-planning, U-turn, and large-city performance scenarios in the release evidence matrix.
- Added a pure citizen-to-stand assignment state machine with deterministic reachable-stand selection, correlated asynchronous operations, bounded recovery, and explicit fail-open cleanup. It remains inactive until a safe game-facing boarding adapter is proven.
- Added an opt-in stand-supply experiment that clears only vanilla `RequireVehicles` demand after validated live stand-managed and stand-owned dispatched entries reach a configurable limit; active taxi trips and routes remain untouched.
- Added a serialized stand-demand ownership marker. Cleanup removes a valid v1 marker but never sets demand to true, because an equal later vanilla or third-party false write cannot be distinguished safely; vanilla remains responsible for recomputing demand.
- Bracketed `ResidentAISystem` with one registration per custom system: curb membership reconciles before resident AI and the pending-call interceptor runs after it, while vanilla's later `RideNeederSystem` position closes the handoff window without duplicate scheduling.
- Froze the existing lane, stand-fee, and stand-demand component payloads at v1. Unknown or malformed markers are retained verbatim and ignored so this version cannot overwrite or launder newer save state.

### Fixed

- Corrected stale 1.6.0f1 parking-lane API names, removed namespace-only assembly references, and stopped passing disposable native-list locals by reference so the official game project is no longer blocked by those source-level compile errors.
- Pinned C# 10 after the official toolchain imports for file-scoped namespaces and record structs, and added the .NET Framework `IsExternalInit` compiler marker required by record-generated init accessors.
- Removed duplicate pending-call system registration, made the safety-critical every-frame curb observation cadence explicit, and added a disabled-state fast path that avoids repeated snapshot scans after restoration.
- Kept citizens with `CurrentVehicle`, pending paths, or stuck paths outside curb-call cancellation so removing an empty marker cannot leave a path that vanilla refuses to recalculate.
- Added ready, pending, and stuck path variants to the release matrix plus a once-per-city diagnostic for the safety-first fail-open boundary.
- Made corrupt or unavailable settings, localization, and options-UI services fall back independently so reviewed simulation defaults can still load.
- Clamped successfully loaded numeric settings to the documented UI ranges and enforced a full-pressure queue threshold above the soft threshold.
- Made the unproven crowding-price signal opt-in and corrected UI, listing, logging, and acceptance wording to distinguish whole-lane catchments, requested vanilla re-plans, and ready-path interception from guaranteed stand boarding.
- Constructed the defaults-only settings object before the live object so the game settings registry retains the active instance.
- Made stand topology signatures order-independent and widened them to 64 bits so ECS collection reordering cannot trigger a full lane reconciliation by itself; added signed grid-key and topology-change policy tests.
- Defensively revalidated pathfinding prefab data at the point that a restored curb-boarding graph action is created.
- Validated each non-temporary dispatched stand request against live `ServiceRequest` state, its dispatched taxi handler, and that handler's index-zero `ServiceDispatch` request; deduplicated taxi identities across route and dispatch representations so one taxi cannot consume the logical supply limit twice.
- Normalized crowding calculations in 64-bit space and saturated before numeric conversion so malformed maximum integer settings cannot overflow.
- Prevented curb suppression and the pending-call interceptor from acting when a malformed settings asset supplies a catchment radius outside the supported 25–500 m range.
- Restored mod-owned stand fees through a baseline-specific query even if a topology/custom-asset change removes `WaitingPassengers`.
- Prevented lane cleanup from restoring over a newer non-zero vanilla or third-party availability write, and prevented incompatible markers from authorizing curb-call cancellation, fee compounding, demand gating, or unload cleanup.
- Removed embedded image metadata and added structural/CRC validation for the public thumbnail.

### Verification still required

- Build the game-facing project with the official Cities: Skylines II Modding Toolchain matching the target game version.
- Complete the full copied-save acceptance matrix at 1x, 2x, and 4x simulation speed.
- Verify save/reload, disable, restoration, road redraw, stand deletion, and compatibility behavior.
- Keep Paradox Mods access private until the release checklist passes.
- Prove the `RequireVehicles` gate lifecycle and ordering against the exact installed 1.6.0f1 assemblies and terminal saves.

## 0.1.0 source prototype (unreleased)

### Added

- Taxi-stand discovery for roadside and building-embedded stands.
- Configurable stand catchments that suppress nearby curbside taxi boarding transitions.
- Safe cancellation of only empty, unassigned curb-ride markers.
- Optional bounded queue-pressure pricing with exact baseline restoration.
- Serialized lane-availability and stand-fee baseline components for save/load and disable safety.
- Settings, English localization, diagnostic logging, and project artwork.
- Thirteen game-independent policy checks.
- Build, design, testing, compatibility, troubleshooting, support, security, and contribution documentation.

### Important

- This entry describes a source milestone, not a verified binary release.
- The prototype does not hard-bind citizens to a particular taxi stand or meter inbound taxis.

[Unreleased]: https://github.com/ScaredBow/TaxiStandOrganizer/commits/main
