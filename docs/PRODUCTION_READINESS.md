# Production-readiness record

Last reviewed: 2026-09-04

Taxi Stand Organizer is **not production-ready yet**. This record separates verified evidence from required work so a passing portable test cannot be mistaken for a playable release.

## Current evidence

| Gate | Evidence | Result |
|---|---|---|
| Live target selection | Official 1.6.0f1 patch announcement and 2026-08-30 release review | Current target confirmed; recheck on release day because another patch is upcoming |
| Pure policy behavior | 66 boundary, blocked-repath, settings-normalization, spatial-key, topology-signature, reconciliation-trigger, truth-table, malformed-input, frozen-wire, quarantine, ownership-cleanup, rounding, monotonicity, token-correlation, conflicting-arrival, acknowledged recovery, and stand-admission checks | Pass for portable policy only |
| Source metadata | Four-way version agreement, exact game-version format, required listing fields, repository URL, private access, and validated 950×950 PNG | Pass |
| Source-package hygiene | Required-file and blocklist checks reject common game binaries, build output, saves, logs, archives, recognized credential patterns, personal home paths, and premature public Paradox access | Pass |
| Documentation structure | XML/YAML parsing and local Markdown-link verification | Pass |
| Release-evidence tooling | Standalone .NET 8 harness and portable tests cover clean-source capture, exact fixed build arguments, reviewed toolchain-import fingerprints, artifact provenance, privacy scanning/redaction, SHA-256 integrity, tamper detection, and incomplete-matrix blocking | Pass for tooling only — no real candidate evidence captured |
| Official Windows Modding Toolchain build | No Windows game installation, `CSII_TOOLPATH`, `Mod.props`, `Mod.targets`, or target `Game.dll` is available in this workspace | Not run — release blocker |
| In-game acceptance and performance | Every row in [TESTING.md](TESTING.md) is explicitly unexecuted | Not run — release blocker |
| GitHub publication | Public repository, protected source workflow, issue templates, and first successful Actions run | Pass for source publication |

## Product-scope blockers

The [implementation roadmap](IMPLEMENTATION_ROADMAP.md) defines the next playable
milestones and the missing end-to-end acceptance scenarios. Its measurement
targets are provisional and are not enforced by the current evidence harness.

The current 0.1 source implements curb-transition suppression, guarded re-planning of an empty request marker, passenger-demand pressure, and an off-by-default logical pre-dispatch stand-admission controller. It does **not** yet complete two parts of the requested end state:

1. **Guaranteed stand routing.** Removing a curb transition does not bind a citizen to a reachable active taxi stand. Vanilla pathfinding may choose the stand, another transport mode, or a route that walks outside the catchment before requesting a taxi.
2. **Physical inbound taxi admission/holding.** The controller can defer a pristine stand request before vanilla dispatch after its logical inbound count reaches a configured limit, but it does not measure physical berths, meter an approach lane, hold an already-dispatched taxi, or spill taxis to another stand/depot. It periodically permits the ninth matching opportunity after eight holds, so it is neither a strict capacity ceiling nor a starvation-free guarantee.

The repository now contains a tested citizen assignment/recovery reducer, but a production implementation still needs a serializable ECS adapter, real pedestrian probes, original-target recovery, and a proven taxi-boarding handoff. Physical vehicle admission additionally needs an authoritative berth/topology source and a safe upstream approach gate. Current evidence does not justify rewriting taxi targets, routes, buffers, or flags to divert vehicles; those actions remain prohibited. See [API_EVIDENCE.md](API_EVIDENCE.md).

## Game-facing code risks to close

- Confirm the source-audited `ParkingLane.m_SecondaryStartNode`, `ParkingLaneFlags.SecondaryStart`, `TimeActionData`, post-import C# 10 override, and net48 record-compiler shim by compiling against the exact installed 1.6.0f1 toolchain. Public generated declarations and captured toolchain properties were used to correct the source, but they do not replace the official build gate.
- Confirm the source-audited single-registration sequence `ResourceAvailability → catchment reconciliation → ResidentAI → pending-call interception → RideNeeder`, and prove that vanilla's queued graph update completes before the mod's suppression action; observing `appliedResource` every simulation frame still does not prove asynchronous queue order.
- Compile and trace the pre-`TaxiDispatchSystem` controller against the installed 1.6.0f1 assemblies: confirm `ServiceRequest.m_Cooldown`, `SkipCooldown`, `UpdateFrame`, and the four-bucket path-submission timing. Prove a cooldown value of one defers exactly one dispatch opportunity without changing vanilla backoff or an active request.
- Prove the transient deferral map clears across save/reload and city changes, the 16-update post-load/re-enable warm-up makes no cooldown writes, a saved one-tick cooldown clears without the mod overwriting it, disabling stops new writes, and periodic ninth-opportunity retries are observable for a continuously pristine request. This bounds admission-only suppression but does not by itself prove absence of passenger starvation.
- Prove inactive/unsupported stands (including missing or malformed taxi passenger prefab metadata) fail open, and that replacing or invalidating a tracked request clears its transient budget without touching vanilla request ownership.
- Compile and prove immediate reconciliation from current stand/settings changes, query-scoped parking-lane order filtering plus lane count, and `Curve`/`Lane` changed-version filters. Same-count replacements and in-place edits must be detected; unrelated entity churn outside matching chunks must not force full scans. The 1,024-frame reconciliation is now a safety audit rather than the road-edit detector. Measure conservative chunk-filter false positives.
- Measure and then reduce the main-thread full parking-lane scan using batched/jobified data and a native spatial/dirty-lane index if it causes a hitch.
- Prove the source-tested v1 wire layouts, unsupported-marker quarantine, lane last-writer guard, and save/downgrade behavior with controlled fixtures through the official toolchain. The portable typed-token tests do not prove the game's serializer or corrupted-save recovery.
- Prove retained lane baselines survive temporary missing graph metadata and restore successfully after repair. Current live catchment membership must still be required for curb-call cancellation; a pending recovery baseline outside it must not authorize cancellation.
- Treat live-simulation disable/restoration as the primary removal path; unload-time restoration remains a teardown fallback. Pending recovery is not a cleaned save: do not uninstall until restoration completes and graph behavior is verified.

## Definition of done

Production readiness requires all of the following for the same commit and binary:

1. The original stand-routing and inbound-vehicle organization behaviors are implemented, documented, reviewed, and supported by real-game evidence; source-only policy code is not sufficient.
2. A clean Release build succeeds against the current official Windows Modding Toolchain and exact installed game build, including Mod Post Processor and local deployment.
3. The mod loads from a clean playset without simulation, serialization, dependency, or pathfinding errors.
4. Every acceptance row passes on copied saves at 1×, 2×, and 4×, including Ferry Terminal, Train Terminus, assigned-trip preservation, save/reload, road/stand edits, city switching, disable/removal, and large-city performance.
5. Repeatable before/after evidence shows fewer curb calls and shorter/clearing access-road queues without moving gridlock elsewhere.
6. The tested artifact, checksum, sanitized private logs, matrix, versions, limitations, and rollback instructions are archived together; the [release-evidence harness](RELEASE_EVIDENCE.md) verifies their internal consistency and reports `eligible_for_maintainer_review` for the exact candidate.
7. GitHub CI passes from the published commit, and Paradox Mods remains Private until the maintainer approves the complete evidence bundle.

Harness eligibility is not authenticity proof, gameplay proof, or maintainer
approval. The official Windows build and complete copied-save matrix above
remain blockers regardless of portable CI status.

See [BUILDING.md](BUILDING.md), [TESTING.md](TESTING.md),
[RELEASE_EVIDENCE.md](RELEASE_EVIDENCE.md), and
[RELEASING.md](RELEASING.md) for the executable handoff.
