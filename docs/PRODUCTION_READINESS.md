# Production-readiness record

Last reviewed: 2026-08-30

Taxi Stand Organizer is **not production-ready yet**. This record separates verified evidence from required work so a passing portable test cannot be mistaken for a playable release.

## Current evidence

| Gate | Evidence | Result |
|---|---|---|
| Live target selection | Official 1.6.0f1 patch announcement and 2026-08-30 release review | Current target confirmed; recheck on release day because another patch is upcoming |
| Pure policy behavior | Release build with warnings as errors and 25 boundary, truth-table, malformed-input, fee-ownership, rounding, monotonicity, and saturation checks | Pass |
| Source metadata | Four-way version agreement, exact game-version format, required listing fields, repository URL, private access, and validated 950×950 PNG | Pass |
| Source-package hygiene | Required-file and blocklist checks reject common game binaries, build output, saves, logs, archives, recognized credential patterns, personal home paths, and premature public Paradox access | Pass |
| Documentation structure | XML/YAML parsing and local Markdown-link verification | Pass |
| Official Windows Modding Toolchain build | No Windows game installation, `CSII_TOOLPATH`, `Mod.props`, `Mod.targets`, or target `Game.dll` is available in this workspace | Not run — release blocker |
| In-game acceptance and performance | Every row in [TESTING.md](TESTING.md) is explicitly unexecuted | Not run — release blocker |
| GitHub publication | Local `main` repository exists; remote `ScaredBow/TaxiStandOrganizer` does not yet exist | Pending external repository creation/authentication |

## Product-scope blockers

The current 0.1 source implements curb-transition suppression, guarded re-planning of an empty request marker, and passenger-demand pressure. It does **not** yet implement two parts of the requested end state:

1. **Guaranteed stand routing.** Removing a curb transition does not bind a citizen to a reachable active taxi stand. Vanilla pathfinding may choose the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi.
2. **Inbound taxi admission control.** Passenger-count pricing does not measure, meter, hold, or spill a physical vehicle queue. It cannot by itself organize taxis blocking a ferry or train-terminal access road.

A production implementation needs explicit, serializable citizen-to-stand state with reachability and recovery, plus a separate vehicle-side controller with a measured stand capacity, alternate-stand or depot fallback, and fail-open cleanup. Those changes touch internal 1.6.0f1 routing and dispatch state and must be designed against the installed `Game.dll`, compiled through the official post-processor, and tested in the real simulation.

## Game-facing code risks to close

- Verify the exact 1.6.0f1 `ParkingLane` member names and `TimeActionData` flags/nodes used by curb suppression.
- Prove that vanilla resource-availability graph updates execute before the mod's suppression action; sampling `appliedResource` every 16 frames is not proof of asynchronous queue order.
- Replace correctness dependence on the 1,024-frame full reconciliation fallback with authoritative change/event handling for stand, radius, and road changes.
- Measure and then reduce the main-thread full parking-lane scan using batched/jobified data and a native spatial/dirty-lane index if it causes a hitch.
- Define and test version-mismatch behavior for serialized baseline components.
- Treat live-simulation disable/restoration as the primary removal path; unload-time restoration remains a teardown fallback.

## Definition of done

Production readiness requires all of the following for the same commit and binary:

1. The original stand-routing and inbound-vehicle organization behaviors are implemented, documented, and reviewed.
2. A clean Release build succeeds against the current official Windows Modding Toolchain and exact installed game build, including Mod Post Processor and local deployment.
3. The mod loads from a clean playset without simulation, serialization, dependency, or pathfinding errors.
4. Every acceptance row passes on copied saves at 1×, 2×, and 4×, including Ferry Terminal, Train Terminus, assigned-trip preservation, save/reload, road/stand edits, city switching, disable/removal, and large-city performance.
5. Repeatable before/after evidence shows fewer curb calls and shorter/clearing access-road queues without moving gridlock elsewhere.
6. The tested artifact, checksum, logs, matrix, versions, limitations, and rollback instructions are archived together.
7. GitHub CI passes from the published commit, and Paradox Mods remains Private until the maintainer approves the complete evidence bundle.

See [BUILDING.md](BUILDING.md), [TESTING.md](TESTING.md), and [RELEASING.md](RELEASING.md) for the executable handoff.
