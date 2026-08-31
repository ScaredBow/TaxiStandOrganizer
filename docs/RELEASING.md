# Release process

This project distinguishes **source publication** from a **playable mod release**. The public source repository is an experimental development snapshot. A GitHub Release, compiled archive, public Paradox Mods entry, or claim of supported gameplay requires every gate below.

## 1. Choose and record the target

- Record the exact Cities: Skylines II game build, official Modding Toolchain version, and successful build host's `dotnet --info` output.
- Review upstream patch notes for taxi, resident, pathfinding, ECS, serialization, or modding changes.
- Recheck the live version on release day. The source target 1.6.0f1 was current in the 2026-08-30 review, but Paradox has already [announced another upcoming update](https://www.paradoxinteractive.com/games/cities-skylines-ii/news/autumn-breeze).
- Verify compile-sensitive component fields and update ordering against the installed target `Game.dll`.
- Update the README status, compatibility notes, publish configuration, and changelog together.

## 2. Validate the source tree

- Confirm `dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj -c Release` passes.
- Confirm `dotnet run --project tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj -c Release` passes. This tests the portable harness, not the game build.
- Confirm CI passes from a clean checkout.
- Review the diff for generated output, game assemblies, save files, logs, local paths, tokens, and credentials. None belong in the repository or release archive.
- Ensure every persistent mutation has a tested cleanup or recovery path.
  Restore an exact prior value only when ownership is distinguishable; the
  admission controller must not reset a cooldown it cannot prove it owns;
  vanilla consumes any residual one-tick cooldown at the next request bucket.
- Require review for any change to ECS ordering, request assignment, path transitions, or serialized components.
- Treat the existing lane and fee v1 wire sequences as permanent contracts. Add a new component type for future persistent fields; never extend, reorder, or reinterpret the current payloads. Admission deferral state must remain transient unless a separately reviewed persistence contract is introduced.

## 3. Build with the official toolchain

- Use the Windows setup in [BUILDING.md](BUILDING.md), not a hand-made collection of game DLL references.
- Follow [RELEASE_EVIDENCE.md](RELEASE_EVIDENCE.md): run the Windows preflight, clear any nonstandard Git index flags, provide a new private evidence-bundle path, and provide only explicit post-processed artifact paths that are absent before capture and still absent after clean. Never guess another machine's game or toolchain output path.
- Let `capture` clean and build the `TaxiStandOrganizer` project with its fixed Release commands. Do not substitute a pre-existing binary or add arbitrary MSBuild properties.
- Treat warnings about component layout, Burst, job dependencies, serialization, or system ordering as release blockers until explained.
- Launch the locally deployed build in a private playset and verify the expected mod version is shown.
- Treat SHA-256 values for `Mod.props`, `Mod.targets`, build logs, and artifacts as consistency evidence only. The toolchain version remains operator-attested; hashes do not prove Paradox authenticity.

## 4. Run the real-game matrix

Complete every applicable row in [TESTING.md](TESTING.md) on disposable save copies. At minimum, preserve evidence for:

- roadside stands, Ferry Terminal, and Train Terminus;
- inside, outside, boundary-crossing, and overlapping catchments;
- empty versus already-assigned taxi requests;
- queue pressure below, between, and above thresholds;
- logical inbound taxi counts below, exactly at, and above the admission limit at the request's next dispatch bucket;
- admission disable, existing-dispatch preservation, saved-cooldown warm-up, repeated eight-hold/ninth-permit retries, and passenger-starvation monitoring;
- 1x, 2x, and 4x simulation speeds;
- citizen re-planning and taxi U-turn behavior affected by the 1.6.0f1 pathfinding changes;
- save/reload, city switching, road redraw, stand deletion, immediate disable, and safe removal;
- supported-v1 restoration plus controlled unknown/malformed-marker quarantine and downgrade preservation;
- a baseline run without other simulation mods; and
- before/after congestion measurements for repeatable Ferry Terminal and Train Terminus arrival waves; and
- a large-city performance sample that can expose main-thread reconciliation hitches.

Any stranded citizen, interrupted assigned trip, unrestored lane/fee value, save failure, or unexplained simulation error blocks release.

Before attaching runtime evidence, make sanitized copies with personal paths,
usernames, tokens, and unrelated private data removed. Keep the entire bundle
private. Attach the required logs, terminal metrics, performance sample, and
structured runtime identity, then create the pre-bound private results file
with the `init-matrix` procedure in [RELEASE_EVIDENCE.md](RELEASE_EVIDENCE.md).
Do not edit the source-controlled definition or template, and do not hand-copy
scenario IDs into a matrix.

## 5. Prepare the release candidate

- Update `ModVersion`, `GameVersion`, descriptions, and `ChangeLog` in `Properties/PublishConfiguration.xml`.
- Change `AccessLevel` only after the complete gate passes and a maintainer explicitly approves public distribution.
- Move relevant changelog entries from Unreleased to a dated version section.
- Build the final candidate from the reviewed commit and repeat a smoke test with that exact artifact.
- Record checksums for downloadable archives and never bundle game assemblies or a save file.
- Run the harness `verify` command after all attachments, then run `gate` against the exact source-controlled definition and completed private matrix. `eligible_for_maintainer_review` means the bundle is internally consistent and complete enough to inspect; it does not approve a release.

## 6. Publish and verify

- Create an annotated version tag only for the commit used to build the tested candidate.
- Require explicit maintainer approval after reviewing the verified private evidence bundle; never infer approval from the harness gate alone.
- Publish release notes that state the supported game build, known limitations, compatibility risks, backup requirement, and safe removal steps.
- If uploading to Paradox Mods, verify the listing, version, dependency information, access level, thumbnail, and download from a clean private playset before widening access.
- Retain the previous known-good build and removal guidance for rollback.

## Emergency response

If a release can corrupt or strand simulation state, make the binary unavailable, post a concise warning, preserve evidence, and document a safe disable/removal path. Do not advise users to delete the mod before its restoration systems have run unless testing shows that leaving it enabled is more dangerous.
