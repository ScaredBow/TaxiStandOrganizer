# Release process

This project distinguishes **source publication** from a **playable mod release**. The public source repository is an experimental development snapshot. A GitHub Release, compiled archive, public Paradox Mods entry, or claim of supported gameplay requires every gate below.

## 1. Choose and record the target

- Record the exact Cities: Skylines II game build and official Modding Toolchain version.
- Review upstream patch notes for taxi, resident, pathfinding, ECS, serialization, or modding changes.
- Recheck the live version on release day. The source target 1.6.0f1 was current in the 2026-08-30 review, but Paradox has already [announced another upcoming update](https://www.paradoxinteractive.com/games/cities-skylines-ii/news/autumn-breeze).
- Verify compile-sensitive component fields and update ordering against the installed target `Game.dll`.
- Update the README status, compatibility notes, publish configuration, and changelog together.

## 2. Validate the source tree

- Confirm `dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj -c Release` passes.
- Confirm CI passes from a clean checkout.
- Review the diff for generated output, game assemblies, save files, logs, local paths, tokens, and credentials. None belong in the repository or release archive.
- Ensure every persistent mutation has a tested cleanup or recovery path.
  Restore an exact prior value only when ownership is distinguishable; the
  stand-demand experiment must remove its marker without asserting positive
  demand and leave recomputation to vanilla.
- Require review for any change to ECS ordering, request assignment, path transitions, or serialized components.

## 3. Build with the official toolchain

- Use the Windows setup in [BUILDING.md](BUILDING.md), not a hand-made collection of game DLL references.
- Clean and build the `TaxiStandOrganizer` project in Release mode.
- Treat warnings about component layout, Burst, job dependencies, serialization, or system ordering as release blockers until explained.
- Launch the locally deployed build in a private playset and verify the expected mod version is shown.

## 4. Run the real-game matrix

Complete every applicable row in [TESTING.md](TESTING.md) on disposable save copies. At minimum, preserve evidence for:

- roadside stands, Ferry Terminal, and Train Terminus;
- inside, outside, boundary-crossing, and overlapping catchments;
- empty versus already-assigned taxi requests;
- queue pressure below, between, and above thresholds;
- stand-managed taxi counts below, exactly at, and above the supply limit, including end-frame request cleanup;
- supply-gate disable, existing-dispatch preservation, and passenger-starvation monitoring;
- 1x, 2x, and 4x simulation speeds;
- citizen re-planning and taxi U-turn behavior affected by the 1.6.0f1 pathfinding changes;
- save/reload, city switching, road redraw, stand deletion, immediate disable, and safe removal;
- a baseline run without other simulation mods; and
- before/after congestion measurements for repeatable Ferry Terminal and Train Terminus arrival waves; and
- a large-city performance sample that can expose main-thread reconciliation hitches.

Any stranded citizen, interrupted assigned trip, unrestored lane/fee value, save failure, or unexplained simulation error blocks release.

## 5. Prepare the release candidate

- Update `ModVersion`, `GameVersion`, descriptions, and `ChangeLog` in `Properties/PublishConfiguration.xml`.
- Change `AccessLevel` only after the complete gate passes and a maintainer explicitly approves public distribution.
- Move relevant changelog entries from Unreleased to a dated version section.
- Build the final candidate from the reviewed commit and repeat a smoke test with that exact artifact.
- Record checksums for downloadable archives and never bundle game assemblies or a save file.

## 6. Publish and verify

- Create an annotated version tag only for the commit used to build the tested candidate.
- Publish release notes that state the supported game build, known limitations, compatibility risks, backup requirement, and safe removal steps.
- If uploading to Paradox Mods, verify the listing, version, dependency information, access level, thumbnail, and download from a clean private playset before widening access.
- Retain the previous known-good build and removal guidance for rollback.

## Emergency response

If a release can corrupt or strand simulation state, make the binary unavailable, post a concise warning, preserve evidence, and document a safe disable/removal path. Do not advise users to delete the mod before its restoration systems have run unless testing shows that leaving it enabled is more dangerous.
