# Building and private installation

Taxi Stand Organizer is a Cities: Skylines II code mod. The game-facing project must be built and post-processed by the official Windows Modding Toolchain; a plain .NET installation is sufficient only for the separate policy tests.

The repository currently targets the **Cities: Skylines II 1.6.0f1 API shape**. `src/TaxiStandOrganizer/Properties/PublishConfiguration.xml` names that exact provisional target and intentionally keeps the mod **Private**. Compatibility is unverified until the official-toolchain build and in-game matrix pass. Rebuild and repeat the in-game tests after any game or toolchain update.

## Requirements

For a game build:

- a Windows PC with Cities: Skylines II 1.6.0f1 installed;
- the matching official **Modding Toolchain**, installed or updated from the game's modding tools;
- Visual Studio or Rider configured by that toolchain; and
- this repository in a normal writable development folder.

For policy tests only, Windows, macOS, and Linux are supported as long as the .NET 8 SDK is installed. The tests do not require the game, Unity, or downloaded packages.

## Build the game mod

1. Update the game and official Modding Toolchain, then restart the IDE if either changed.
2. Open `TaxiStandOrganizer.sln` in the Visual Studio or Rider instance configured by the toolchain.
3. Select **Release** and build the `TaxiStandOrganizer` project.
4. Confirm that compilation, mod post-processing, and local deployment all complete without errors.

The equivalent command, from a Windows shell with the official toolchain available, is:

```powershell
dotnet build TaxiStandOrganizer.sln -c Release
```

`Mod.targets` performs required Cities: Skylines II post-processing and deploys the local build. Do not bypass it by compiling or copying the DLL by hand: Unity/ECS calls can require the official post-processor even when ordinary C# compilation succeeds.

## `CSII_TOOLPATH` and `Mod.props` failures

The game project deliberately imports `Mod.props` and `Mod.targets` from the **user-level** `CSII_TOOLPATH` environment variable. Typical symptoms of a missing or stale value are an MSBuild import error such as “the imported project `\Mod.props` was not found,” unresolved `Game`/`Unity` references, or a build that never reaches mod post-processing.

Check the value and both files in PowerShell:

```powershell
$toolPath = [Environment]::GetEnvironmentVariable('CSII_TOOLPATH', 'User')
$toolPath
Test-Path (Join-Path $toolPath 'Mod.props')
Test-Path (Join-Path $toolPath 'Mod.targets')
```

Both `Test-Path` calls must return `True`. `CSII_TOOLPATH` must name the directory containing those files, not `Mod.props` itself. A process- or system-level variable is not enough because this project explicitly reads the user-level value.

If the value is empty, points to an old toolchain, or either file is missing:

1. launch Cities: Skylines II and install, update, or repair the official Modding Toolchain;
2. verify the resulting user-level `CSII_TOOLPATH` rather than guessing an installation path;
3. close and reopen the IDE and terminal; and
4. rebuild in Release.

Do not download a random `Mod.props`, hard-code another developer's path into the project, or add game assemblies as NuGet packages. The official toolchain owns the matching references and post-processing setup.

## Run the portable policy tests

From the repository root on any machine with .NET 8:

```text
dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj
```

These tests exercise catchment, pending-call, and queue-pressure decisions without loading game assemblies. A passing run does **not** prove that the game-facing project compiles against `Game.dll`, loads in the simulation, or has correct ECS ordering. Hosted CI therefore runs only this portable suite; it cannot legally or technically build the game project without a privately installed, licensed game and toolchain. Those checks require the Windows build and [in-game acceptance matrix](TESTING.md).

## Install in a private playset

For a local test build:

1. Let the successful Release build finish its automatic local deployment.
2. Start the game and open the Paradox Mods/playset manager.
3. Create a dedicated private test playset, add the locally deployed **Taxi Stand Organizer**, and make that playset active.
4. Restart the game so the active set is unambiguous.
5. Check `Logs\Modding.log` for the active playset and enabled mod list before loading a city.

For a private Paradox Mods upload, use the IDE's official **Publish** action. Keep `AccessLevel` set to `Private`; the first upload supplies the `ModId`. On another account or PC, make sure that account has access to the private item and that its download has completed before activating the playset. Do not make the item public until the complete acceptance matrix passes.

Paradox requires a thumbnail for publishing; this project includes one at `Properties/Thumbnail.png` with provenance in [ARTWORK.md](ARTWORK.md). Do not reuse a binary compiled before a toolchain or SDK update. Paradox's [Spring Cleaning notes](https://www.paradoxinteractive.com/games/cities-skylines-ii/news/patch-notes-spring-cleaning) explicitly required script-mod recompilation after its SDK update, illustrating why every supported game build needs a fresh official-toolchain candidate.

Always test with a new playset and a copy of a save. Local mods are not cloud-synced, while Paradox playsets may sync between devices.

## Private release gate

Before distributing even a private candidate:

- the Release build and post-processor complete against the installed 1.6.0f1 toolchain;
- portable policy tests pass;
- the expected load messages appear in `Player.log`;
- the before/after hotspot test and every row in [TESTING.md](TESTING.md) pass;
- disable, save/reload, and fee/lane restoration are verified on a copied city; and
- no unresolved conflict remains in the intended playset.

The official workflow is described in Paradox's [Code Modding development diary](https://www.paradoxinteractive.com/games/cities-skylines-ii/modding/dev-diary-3-code-modding). A successful compile is only the start: the same exact output must post-process, deploy, load from the intended playset, and pass the copied-save matrix without simulation or serialization errors.
