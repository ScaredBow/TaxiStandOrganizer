# Contributing to Taxi Stand Organizer

Thank you for helping improve Taxi Stand Organizer. This repository is an
experimental Cities: Skylines II simulation-mod prototype, not a supported
public release. Contributions should favor save safety, narrow changes, and
evidence from the game version being targeted.

## Project scope

The current 0.1 scope is deliberately limited to:

- suppressing the curb-taxi boarding transition on parking lanes near a
  recognized passenger taxi stand;
- cancelling only an empty, unassigned `RideNeeder` before the game creates a
  taxi service request;
- restoring every lane-availability and stand-fee value changed by the mod;
- reducing demand at crowded taxi stands through a bounded fare signal; and
- metering only a pristine vanilla stand request before dispatch through its
  one-tick cooldown, without mutating active taxis or dispatches; and
- measuring whether those changes reduce congestion around transport hubs.

The following are outside the 0.1 scope unless a maintainer agrees to a
separate design first:

- deleting, teleporting, despawning, or directly steering taxis;
- cancelling or rewriting an already assigned taxi request;
- replacing a complete vanilla AI, dispatch, or pathfinding system;
- using Harmony to patch Burst-compiled simulation code;
- globally disabling the Dispatch Center;
- hard-assigning every citizen to a particular stand; and
- implementing vehicle holding areas, stand reservations, or multi-stand
  spillover control.

## Before starting

1. Search existing issues and pull requests for the same problem.
2. For any non-trivial ECS, pathfinding, serialization, or compatibility
   change, open an issue describing the proposed behavior and failure modes
   before writing a large patch.
3. Base compile-sensitive claims on the locally installed `Game.dll` and the
   official Modding Toolchain matching the target game build. Community
   decompilations are useful evidence but are not a stable API contract.
4. Never use the only copy of an important city for development or testing.

## Contribution workflow

1. Create a focused branch from the current development branch.
2. Keep commits small and avoid unrelated formatting or generated-file
   changes.
3. Add or update game-independent policy tests where the behavior can be
   expressed without the game assemblies.
4. Run the portable release-evidence checks when changing build, release,
   evidence, privacy, or matrix behavior.
5. Build with the official Cities: Skylines II Modding Toolchain on Windows
   for the game build named in the pull request.
6. Follow [docs/RELEASE_EVIDENCE.md](docs/RELEASE_EVIDENCE.md) when producing a
   candidate. Artifact paths must be explicit and absent both before capture
   and after its fixed clean command; nonstandard Git index flags are blocked.
   Keep sanitized runtime evidence private.
7. Run the relevant in-game scenarios in [docs/TESTING.md](docs/TESTING.md) on
   disposable save copies.
8. Open a pull request that explains the change, the safety impact, the tests
   performed, and any remaining uncertainty.

A useful pull request includes:

- the game build and Modding Toolchain version;
- the mod commit tested;
- before/after behavior and reproduction steps;
- settings and other enabled simulation/pathfinding mods;
- policy-test and toolchain-build results;
- release-evidence harness results and, for a candidate, the manifest identity
  and gate outcome without uploading private logs;
- the in-game matrix rows exercised, at each tested simulation speed;
- save/reload, disable, and restoration results for persistent-state changes;
  and
- relevant logs, screenshots, or a short recording, with personal information
  removed.

## Code style

- Follow the existing C# style: four-space indentation, file-scoped
  namespaces, nullable reference types, explicit names, and braces for control
  flow.
- Prefer small systems and pure policy helpers over broad patches or hidden
  side effects.
- Use enum members and component types rather than copied numeric values.
- Document why ordering, serialization, or graph mutation is safe. Comments
  should explain lifecycle assumptions rather than restate the code.
- Dispose temporary native collections and use an allocator appropriate to
  their lifetime.
- Do not add dependencies or network access without prior discussion and a
  clear need.

## Simulation safety invariants

Every game-facing change must preserve these invariants:

1. A non-null `RideNeeder.m_RideRequest` is never removed or rewritten. An
   assigned request may already be referenced by dispatch and vehicle state.
2. The request safety net acts only on the exact parking lane currently owned
   by curb-suppression state; it must not use a second, divergent radius test.
3. Normal parking and the forward lane transition remain usable. Only the
   verified taxi-boarding transition may be suppressed.
4. Every persistent mutation has a tested cleanup or recovery path for settings
   changes, stand or road changes, save/load, mod disable, and mod unload. An
   exact prior value may be restored only when ownership is distinguishable.
   Admission bookkeeping is transient and must be dropped on a world change;
   it must not reset a vanilla cooldown whose ownership cannot be proven.
5. Entity handles cached in managed collections are cleared across world and
   city transitions. Serialized state belongs on entities and must be
   versioned.
6. Queries exclude `Deleted`, `Destroyed`, and `Temp` entities where
   appropriate, and component access respects ECS job dependencies.
7. Unknown, malformed, or version-mismatched data fails safely. It must not
   delete citizens or vehicles, orphan requests, or leave a restoration value
   silently unrecoverable. The existing lane and fee v1 wire layouts
   are frozen permanently; future fields require a new component type.
8. An unconditional `ResidentFlags.IgnoreTaxi` is not a normal replan tool: it
   can also remove taxi-stand routing. Any emergency fallback needs a bounded,
   tested state transition.
9. No taxi is deleted, teleported, or despawned to resolve congestion.
10. Stand admission may write `ServiceRequest.m_Cooldown = 1` only at an
    eligible stand request's next dispatch bucket, only when cooldown is zero
    and `SkipCooldown` is absent. It must preserve vanilla backoff and never
    rewrite taxi targets, routes, dispatch buffers, request ownership, or
    active paths. Eight consecutive saturated deferrals must be followed by
    an observable ninth-opportunity permit and a budget reset so a continuously
    pristine eligible request is retried periodically; replacement, death,
    dispatch, or path ownership also resets only transient state. A full 16-update warm-up after
    preload, not-ready recovery, or feature enable must make no cooldown writes.
11. An asynchronous command executor must recheck both policy phase and
    operation token in the same transaction that mutates citizen or path state.
12. A possibly applied but unacknowledged commit or handoff, feature disable,
    target/topology invalidation, or world transition enters owned cleanup. It
    cannot release that ownership before a matching cleanup acknowledgement
    unless vanilla has already taken the trip.

Ordering-sensitive changes must verify the actual target build. The intended
handoff is that curb graph suppression follows vanilla taxi availability,
empty-request cancellation runs after resident processing but before
`RideNeederSystem` consumes the marker, and stand admission has one ordering
edge immediately before `TaxiDispatchSystem`. It must not reorder vanilla
systems or write at a non-matching request bucket; the exact target-build
lifecycle remains a release gate.

## Tests

Run the game-independent policy suite from the repository root:

```text
dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj
```

Run the portable release-evidence suite separately:

```text
dotnet run --project tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj -c Release
```

This suite verifies the harness with isolated repositories and fake build
processes. It neither builds the game project nor marks an in-game matrix row
as passed.

Policy tests are necessary but do not validate ECS field layouts, system
ordering, path-graph updates, serialization, or save restoration. A change to
any game-facing system also requires:

- a successful Release build using the matching official Modding Toolchain;
- testing on a copy of a save with a Dispatch Center and recognized taxi
  stands;
- the applicable [in-game acceptance matrix](docs/TESTING.md), including 1x,
  2x, and 4x simulation speed;
- save/reload and immediate-disable restoration tests; and
- a compatibility pass with no other simulation mods before testing known
  combinations.

## Reporting ordinary bugs

Use a GitHub issue for non-security bugs. Include, when available:

- game version, platform, Modding Toolchain version, and mod commit/version;
- a complete enabled-mod list and playset information;
- Taxi Stand Organizer settings;
- city population and the affected asset or transport hub;
- exact reproduction steps and whether the issue survives save/reload;
- whether the taxi request was unassigned or already assigned;
- expected and actual behavior;
- logs with diagnostic logging enabled; and
- a minimal save, screenshot, or recording if it can be shared safely.

Do not report a vulnerability in a public issue. Follow
[SECURITY.md](SECURITY.md) instead.

## No-public-release gate

**Do not redistribute compiled builds, create a release tag, advertise a
downloadable build, or upload this mod to Paradox Mods or another binary
distribution channel yet.** Publishing the experimental source repository is
not approval for a playable release. A binary release is not authorized until
all of the following have happened:

1. the project builds with the official Modding Toolchain matching the stated
   supported game version;
2. the complete in-game matrix in [docs/TESTING.md](docs/TESTING.md) passes on
   real saves, including save/load, disable, restoration, and simulation-speed
   cases;
3. no unresolved issue can orphan a request, strand a citizen, corrupt a save,
   or leave modified lane/fee state unrestored; and
4. one private evidence bundle for the exact candidate passes `verify` and the
   complete structured matrix reports `eligible_for_maintainer_review`; and
5. a maintainer explicitly reviews that evidence and approves the release.

The evidence message is a review-entry condition, not approval. SHA-256 values
show that recorded inputs stayed consistent; they do not authenticate the
official toolchain or establish gameplay safety.

Until that gate passes, all builds are private experimental test builds and
must be used only on disposable copies of saves.
