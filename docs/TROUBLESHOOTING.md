# Troubleshooting

Use a disposable copy of the city and a dedicated test playset while diagnosing Taxi Stand Organizer. This is a simulation mod: never overwrite the only good copy of an important save during a mod, game-version, or compatibility test.

## Quick diagnostic checklist

1. Confirm the game is **1.6.0f1** and the matching official Modding Toolchain was used for the build.
2. Confirm the Release build completed compilation, official post-processing, and local deployment.
3. Activate a test playset containing exactly one copy of Taxi Stand Organizer, then restart the game.
4. In `Logs\Modding.log`, confirm the expected playset is active and the mod is enabled.
5. In `Player.log`, find `Loading Taxi Stand Organizer 0.1.0` followed by `Taxi Stand Organizer initialized.` and check for later exceptions.
6. Under **Options → Taxi Stand Organizer**, verify **Enable Taxi Stand Organizer**, **Block curb pickup near stands**, and the intended catchment radius.
7. Use a connected, functioning taxi stand and a taxi depot with a Dispatch Center. Run the simulation unpaused long enough for taxi availability to refresh.
8. Enable **Detailed logging**, reproduce one terminal arrival wave at 1× speed, and preserve both logs immediately afterward.
9. If the result is still unclear, repeat with only this mod enabled on a copied save or small test city.
10. Complete the relevant rows in [TESTING.md](TESTING.md), including disable and save/reload restoration.

## Build problems

| Symptom | Likely cause and action |
|---|---|
| Imported project `\Mod.props` was not found | The user-level `CSII_TOOLPATH` is empty. Install/repair the official toolchain and follow the checks in [BUILDING.md](BUILDING.md). |
| A longer path ending in `Mod.props` or `Mod.targets` was not found | `CSII_TOOLPATH` is stale or names the wrong directory. It must contain both files from the toolchain matching the installed game. |
| `Game`, `Unity.Entities`, or other game references are unresolved | Open the solution in the toolchain-configured IDE, update/repair the toolchain, restart the IDE, and rebuild. Do not substitute NuGet packages or copied DLLs. |
| Policy tests pass but the mod build fails | The test project is intentionally game-independent. Passing policy tests does not validate game references, ECS APIs, or post-processing. |
| Compilation succeeds but the mod throws `NotImplementedException` in-game | The output was probably not processed through the official `Mod.targets`/Mod Post Processor. Rebuild and use the automatically deployed artifact. |
| A build broke after a game update | Internal taxi/pathfinding APIs are version-sensitive. Update the toolchain, rebuild against the new game assemblies, and rerun the entire acceptance matrix before loading an important city. |

## Logs

On Windows, the game data folder is:

```text
%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\
```

The two useful files are:

- `Player.log` — mod load messages, diagnostics, exceptions, and simulation errors;
- `Logs\Modding.log` — active playset, enabled mods, downloads, and mod-loading decisions.

Search for `TaxiStandOrganizer` and `Taxi Stand Organizer`. Normal startup includes:

```text
Loading Taxi Stand Organizer 0.1.0
Taxi Stand Organizer initialized.
```

With **Detailed logging** enabled, activity may also include:

```text
Taxi curb lanes: protected …, restored …, active …
Requested vanilla re-planning for … unassigned curb taxi calls after removing their empty markers.
Updated overload protection at … taxi stands.
taxi_stand_admission summary held_requests=… watchdog_bypasses=… tracked_requests=… frame=…
```

A warning beginning `Ignored an unsupported or malformed ... (schema N)` means the loaded city contains persistent marker state this build cannot safely own. Stop overwriting that save, preserve its current copy and logs, and reload it with the matching or newer Taxi Stand Organizer build that created the marker. This version deliberately leaves the marker and related vanilla state untouched; removing and re-adding the older build is not a migration.

The mod intentionally does not display its errors as in-game popups, so absence of a popup is not proof that it loaded cleanly. Copy the logs after reproducing the issue because the next launch can replace them. Paradox also documents the `Player.log` location in its [crash-report guidance](https://support.paradoxplaza.com/hc/en-us/articles/14635668574226-My-game-crashed-what-do-I-do).

## Settings to verify

Settings are available under **Options → Taxi Stand Organizer** and are stored by the game at the logical asset location `ModsSettings/TaxiStandOrganizer/TaxiStandOrganizer`. Prefer the Options UI; do not edit the settings asset while the game is running.

On load, numeric values are normalized to the same bounds shown in the Options UI, including a full-pressure queue threshold strictly above the soft threshold. If normalization is needed, `Modding.log` records a warning; the saved asset is not rewritten automatically.

| Setting | Diagnostic meaning |
|---|---|
| Enable Taxi Stand Organizer | Master switch; must be on for every behavior feature. |
| Block curb pickup near stands | Enables stand catchments. Default is on. |
| Taxi stand catchment (metres) | Default 200 m; valid range is 25–500 m. A parking lane that touches the radius is protected along its full length. |
| Request re-plan for safe unassigned calls | Removes only a short-lived, unassigned marker on a ready path and requests a vanilla re-plan. Assigned, queued-for-transport, in-vehicle, pending, and stuck states are left alone. |
| Experimental crowding price signal | Off by default. Enables a temporary fare signal whose passenger and traffic effects require private testing. Do not combine it with another stand-pricing controller. |
| Experimental stand-admission gate | Off-by-default logical pre-dispatch controller. Turn it off when another mod controls taxi-stand requests, dispatch, or service-request cooldowns. |
| Managed taxis per stand | Default 4; valid range is 1–20. Counts distinct live inbound taxis represented by the stand route and still-owned dispatched stand requests; the same taxi counts once across both. It is not physical curb capacity. |
| Soft / full-pressure passenger limits | Defaults are 12 and 30. The fee changes only above the soft limit. |
| Maximum crowding signal | Default 150%; set to 0 to suppress the price signal while retaining the other features. |
| Detailed logging | Enable only while diagnosing; it records counts, not a per-citizen trace. |

To reset suspicious settings, first quit the game and preserve a copy of the matching settings asset under the game data folder. Let the game recreate defaults on the next start rather than editing an unknown serialized format. Exact file extension and physical subfolder are controlled by the game/toolchain version.

## In-game symptoms

| Symptom | Check or explanation |
|---|---|
| The mod does not appear | Confirm the build reached local deployment, the private/local item is in the active playset, downloads are complete, and no older duplicate is present. Restart and inspect `Modding.log`. |
| It loads but curb calls continue | Check the master switch, catchment option, radius, and stand connection. Wait for a taxi-availability refresh. A taxi that already accepted a request is intentionally not interrupted; test **new** calls. |
| Ferry Terminal or Train Terminus is not protected | Confirm its embedded taxi stop is functional and connected. Custom assets missing taxi `TransportStop` prefab data are ignored. Use detailed logging to see whether any lanes become active. |
| Calls appear affected beyond the circle | This is expected for a long parking lane whose curve touches the radius: the game stores taxi availability per lane. Reduce the radius or use shorter access-road segments for a sharper boundary. |
| The stand fee rises | The passenger queue exceeded the soft limit and overload protection is active. Riders may pay the temporary higher fare. Disable that feature or let the queue clear to restore the baseline. |
| The stand fee does not return | Disable overload protection and run unpaused for several seconds. If it persists, look for a mod that continuously writes taxi-stand fees, then isolate it in a clean playset. |
| More taxis still arrive after the logical limit | Already-dispatched taxis are intentionally preserved, and the controller deliberately permits the ninth matching opportunity after every eight saturated holds for a continuously pristine request. Capture the stand request/version, `UpdateFrame`, cooldown, logical count, permits, and budget resets across repeated request cycles. The gate does not stop or redirect an existing taxi. |
| Passengers wait longer after enabling admission | The configured logical limit may be too low. Increase it or disable the gate, then run through repeated request cycles. Record waiting count, oldest wait, cooldown writes, request replacement, periodic permits, and budget resets; periodic retry bounds admission-only suppression but is not proof that starvation cannot occur. |
| Citizens or taxis appear stuck | Pause new testing, preserve the save and logs, then turn off the master switch and run briefly at 1×. The mod does not delete taxis and should never interrupt an assigned ride; report any counterexample with the full reproduction. |
| Behavior changes after road or stand edits | Allow the simulation to run so the structural/topology reconciliation completes. If stale behavior remains, toggle the master switch off, wait for restoration, then on and capture detailed logs. |
| Catchment behavior exists without a taxi depot/Dispatch Center | The source has no depot gate: any active passenger taxi stop can still define protected lanes. Do not infer that requests, fares, or dispatch will work without a live taxi service; record the exact stop state and report unrelated transport changes. |

## Compatibility conflicts

Taxi Stand Organizer does not replace a vanilla system and does not use Harmony, but another mod can still compete for the same simulation state. Test separately if another mod:

- replaces `ResidentAISystem`, `RideNeederSystem`, or taxi pathfinding;
- writes parking-lane taxi availability;
- continuously changes taxi-stand starting fees;
- writes taxi-stand requests, taxi dispatch/path state, `ServiceRequest.m_Cooldown`, or `SkipCooldown`; or
- removes taxi `TransportStop` data from custom stops.

Use only one taxi-stand crowding-price feature and one stand-admission controller. In particular, if a version of Realistic Path Finding supplies stand crowding prices, turn off **Experimental crowding price signal** here or disable the equivalent feature there. See [COMPATIBILITY.md](COMPATIBILITY.md) for the compatibility matrix.

## Back up, disable, and remove safely

Before the first test, use **Save As** to create a clearly named copy. For additional protection, quit the game and copy the `Saves` subtree under the game data folder to another location. Cloud sync is useful, but it is not a substitute for a known-good local copy.

To remove the mod:

1. Load the copied city with Taxi Stand Organizer still enabled.
2. Open its Options page and turn off **Enable Taxi Stand Organizer**.
3. Run the simulation unpaused at 1× for at least one full request cycle (up to 256 simulation frames). Confirm the stand fee returns to normal and ordinary taxi dispatch resumes. Valid v1 lane and fee baselines restore while the world is alive; the admission controller makes no new cooldown writes after disable and clears only its transient bookkeeping. A residual cooldown is vanilla state and clears at the request's next bucket. If an unsupported/malformed-marker warning appears, stop and use the matching or newer mod version instead of forcing removal.
4. Save under a new name, quit to desktop, remove the mod from the playset, and restart the game.
5. Load the newly saved copy and verify taxi behavior before touching the original city.

The mod also attempts restoration during unload, but the game world may already be tearing down. Disabling it in a live simulation first is the safer and testable path. Never make first-time removal changes on the only copy of a city.

## What to include in a report

Provide:

- exact game version, mod version, and Modding Toolchain version/date;
- whether the build was local or a private Paradox Mods upload;
- active playset and complete mod/version list;
- settings, including radius and overload limits;
- `Player.log` and `Logs\Modding.log` captured after reproduction;
- a copied save or minimal test city, plus exact reproduction steps; and
- which rows of [TESTING.md](TESTING.md) passed or failed.

Do not continue repeatedly loading and overwriting a city that reports serialization, load, or restoration errors. Preserve the first failing copy and its logs for diagnosis.
