# Release-evidence harness

The release-evidence harness records one official-toolchain build and the
private test evidence associated with it. It is deliberately separate from the
game project and has no Cities: Skylines II assembly dependencies.

The harness is an integrity and completeness aid. It does not make the current
source production-ready, prove that a toolchain file came from Paradox, verify
that a gameplay observation is truthful, publish a mod, or approve a release.
The official Windows build and every required in-game matrix row remain
release blockers until they are run successfully for the same candidate.

## Trust and privacy boundaries

- Run `capture` only from a reviewed, clean checkout on the Windows host that
  has the matching official Modding Toolchain and game build installed.
- The user-level `CSII_TOOLPATH` value must identify a directory containing
  `Mod.props` and `Mod.targets`. The harness validates the exact unconditional
  imports used by the project and records hashes before and after the build.
- The toolchain version is an operator attestation. SHA-256 hashes demonstrate
  consistency during this evidence run; they are not vendor signatures and do
  not establish authenticity.
- The harness does not yet fingerprint the resolved `dotnet`/Git executables,
  .NET SDK, user NuGet configuration/cache, evaluated transitive MSBuild import
  graph, installed game assemblies, or every inherited environment variable.
  Use a dedicated reviewed Windows build host and treat those execution inputs
  as part of the maintainer's manual trust review.
- A runtime evidence bundle is classified `private_sanitized_evidence`. Keep it
  outside the repository and out of public issues, releases, and CI artifacts.
  Build logs are path-redacted automatically. Sanitize UTF-8 copies of game
  logs and metrics before adding them. `attach` rejects unsupported roles,
  oversized/binary inputs, common personal-path forms, and recognized secret
  patterns, but that scanner cannot prove a file contains no private data.
- Never attach a save, credential, token, crash dump, game assembly, or a file
  containing another player's personal information. Use a non-path identifier
  for the disposable save copy.

## Portable verification

The harness and its tests require only the .NET 8 SDK. They can be built and
tested on Windows, macOS, or Linux:

```text
dotnet restore tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj
dotnet restore tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj
dotnet build tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release --no-restore --warnaserror
dotnet build tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj -c Release --no-restore --warnaserror
dotnet run --project tests/TaxiStandOrganizer.ReleaseEvidence.Tests/TaxiStandOrganizer.ReleaseEvidence.Tests.csproj -c Release --no-build
```

These checks exercise the evidence logic with temporary repositories and fake
build processes. They do not invoke the game project or replace a Windows
official-toolchain build.

## 1. Prepare exact paths

Determine the post-processed artifact path from the installed toolchain or IDE
configuration on the build host. Do not copy a path from another developer and
do not guess a game or deployment directory.

Both the evidence output path and every explicit artifact path must be absent
before `capture` starts. This prevents an unrelated or stale binary from being
admitted as output from the recorded build. If an older candidate occupies the
path, preserve it elsewhere or remove it through the toolchain's normal clean
workflow before beginning. The harness never deletes it for you.

The harness checks artifact absence again after the fixed clean command and
immediately before build. A clean target that unexpectedly creates the named
candidate therefore blocks capture rather than being mistaken for build output.

The artifact's parent directory may already exist; the artifact file or
directory named by `--artifact` may not. Do not point `--artifact` at a generic
deployment directory that already contains other mods or older output.

The evidence output must be outside the source repository. Artifact paths are
operator-supplied; when the post-processed candidate has more than one required
file, pass distinct paths that do not contain one another. Each artifact path
must be created by the fixed build that `capture` invokes.

## 2. Run the Windows preflight

From the clean repository root, record the exact toolchain version displayed by
the official tooling. Also retain a sanitized `dotnet --info` capture beside
the private bundle for maintainer review; the harness does not currently add
that host fingerprint to its manifest. Then run:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- preflight --repo . --toolchain-version "<exact observed toolchain version>"
```

Preflight blocks a dirty repository, Git `assume-unchanged`, `skip-worktree`,
or other nonstandard tracked-file flags, unexpected or conditional imports,
hidden build-affecting inputs, a non-Windows host, a missing user-level
`CSII_TOOLPATH`, and unreadable or unsafe toolchain files. It reports
fingerprints rather than private absolute paths.

## 3. Capture the candidate build

Run `capture` with a new private bundle path and the exact explicit artifact
path or paths:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- capture --repo . --output "<new private evidence bundle>" --game-build "1.6.0f1" --toolchain-version "<exact observed toolchain version>" --artifact "<post-processed artifact created by this build>"
```

Do not pass arbitrary MSBuild properties. The harness invokes only these fixed,
shell-free commands from the repository root:

```text
dotnet clean src/TaxiStandOrganizer/TaxiStandOrganizer.csproj --configuration Release --nologo --verbosity normal
dotnet build src/TaxiStandOrganizer/TaxiStandOrganizer.csproj --configuration Release --no-incremental --warnaserror --nologo --verbosity normal
```

Capture requires the requested game build to match the reviewed project. It
records the exact Git commit, tree, clean status before and after the build,
fixed command arguments and results, redacted stdout and stderr, toolchain-file
hashes, the source-controlled matrix-definition hash, and SHA-256 digests for
the copied artifact set. Reparse points, changing files, pre-existing artifact
paths, prohibited game files, saves, logs, symbols, dumps, and opaque archives
are rejected.

A successful capture is still `built_unverified`. It is not a release result.

## 4. Add sanitized runtime evidence

Copy and sanitize the required evidence outside the bundle first, then attach
each file with a stable ID and the exact documented role:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- attach --bundle "<private evidence bundle>" --id "TSO-005-player-log" --role "PlayerLog" --file "<sanitized TSO-005 Player.log excerpt>"
```

Required global evidence includes `RuntimeIdentity`, `PlayerLog`, `ModdingLog`,
`FerryTerminalMetrics`, `TrainTerminusMetrics`, and `PerformanceMetrics` roles.
The gate also requires exactly one structured `RuntimeIdentity` attachment that
binds the loaded mod to the manifest's commit, artifact-set digest, game build,
toolchain version, and mod version. Scenario results must reference runtime
evidence with the scenario-specific roles named in the matrix definition. For
every required role except the shared `RuntimeIdentity`, the evidence ID must
start with the exact scenario ID plus a hyphen, such as
`TSO-005-ferry-metrics`. Build logs, source status, and candidate artifacts are
structural evidence and cannot substitute for observed gameplay evidence.

Prepare the runtime-identity file from values in the verified manifest and the
version observed in the loaded private playset:

```json
{
  "schemaVersion": 1,
  "commit": "<manifest source.beforeBuild.commit>",
  "artifactSetSha256": "<manifest artifactSetSha256>",
  "loadedArtifactSha256": "<sha256 of the CandidateArtifact loaded by the game>",
  "gameBuild": "<manifest project.targetGameBuild>",
  "toolchainVersion": "<manifest toolchain.operatorAttestedVersion>",
  "loadedModVersion": "<version observed in game>",
  "capturedUtc": "<UTC timestamp after the candidate manifest was created>"
}
```

Attach it with role `RuntimeIdentity`. This is a structured tester attestation;
it cannot by itself prove which bytes the game loaded.

`attach` verifies the existing bundle before copying a file, rejects duplicate
IDs, unsafe roles, obvious private content, and links, then regenerates the
manifest hash and `SHA256SUMS`. Bundle paths are derived only from the evidence
ID and role; the private source filename is not retained. Integrity files are
flushed and atomically replaced, with in-process rollback on failure. A power
loss can still leave a deliberately fail-closed bundle, so retain a backup and
run `verify` after attachments and whenever the bundle is transferred:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- verify --bundle "<private evidence bundle>"
```

`verify` checks the manifest, every recorded length and SHA-256 digest, the
artifact-set digest, exact fixed build commands, source/toolchain evidence, and
the absence of unmanifested files. It establishes internal consistency only.

## 5. Complete and evaluate the matrix

Create a candidate-bound skeleton in an existing private working directory;
do not edit the source-controlled template:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- init-matrix --bundle "<private evidence bundle>" --definition evidence/acceptance-matrix.definition.json --output "<new private matrix results>"
```

`init-matrix` first verifies the complete bundle, requires the definition's
SHA-256 to match the definition captured during the build, and refuses links,
an existing output, or an output inside the bundle. It binds the new document
to the captured commit, artifact-set digest, game build, and toolchain version;
copies every required scenario and variant exactly once; and leaves every row
at `NotRun` with empty tester, timestamp, save-copy ID, evidence, and notes.
The output parent directory must already exist. Keep this file outside the
repository and bundle until it has been completed and sanitized.

Populate the private skeleton from the copied-save runs:

- leave the pre-bound candidate fields, scenario IDs, and required variants
  unchanged;
- tester, UTC round-trip timestamp, and a non-path save-copy ID;
- `Pass` only for an observed pass; and
- IDs of the scenario-specific attached runtime evidence that support that
  scenario; and
- a nonempty written observation in `notes` for every scenario.

`Fail`, `NotRun`, missing, duplicate, unknown, unreferenced, or structurally
unsupported results all block the gate. The source template intentionally keeps
every row at `NotRun`, so it must fail.

After the completed private matrix is final, copy it into the bundle with the
one reserved identity and role:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- attach --bundle "<private evidence bundle>" --id "acceptance-matrix-results" --role "MatrixResults" --file "<completed private matrix results>"
```

The gate requires the `--matrix` file to match that hashed attachment byte for
byte. `MatrixResults` is structural evidence and cannot be cited as proof of an
individual gameplay scenario.

Evaluate the completed private results against the exact definition captured
with the candidate:

```text
dotnet run --project tools/TaxiStandOrganizer.ReleaseEvidence/TaxiStandOrganizer.ReleaseEvidence.csproj -c Release -- gate --bundle "<private evidence bundle>" --definition evidence/acceptance-matrix.definition.json --matrix "<completed private matrix results>"
```

The sole successful gate message is:

```text
eligible_for_maintainer_review
```

That message means only that the structured bundle is internally consistent
and complete enough for a maintainer to review. It does not approve
distribution, change Paradox Mods visibility, create a tag, establish gameplay
safety, or remove any requirement in [RELEASING.md](RELEASING.md). A maintainer
must still review the actual evidence, remaining product-scope blockers, known
limitations, rollback instructions, and final private smoke test.
