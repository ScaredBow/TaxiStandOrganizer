# Compatibility and removal

## Expected to coexist

- vehicle appearance and livery mods;
- taxi capacity or supply changes that do not replace taxi dispatch/pathfinding;
- road tools that regenerate lanes, provided vanilla taxi availability continues to run; and
- transport-line scheduling mods that do not alter taxi stands.

Because the game stores curb taxi availability for an entire lane, any parking
lane whose curve touches the configured catchment is protected along its full
length. Prefer shorter access-road segments around terminals when precise
boundaries matter.

Taxi Stand Organizer does not replace a vanilla simulation system and does not use Harmony patches.

## Possible conflicts

| Other mod behavior | Effect | Recommendation |
|---|---|---|
| Replaces `ResidentAISystem` or `RideNeederSystem` | System ordering or empty-request handoff may differ | Test carefully; report the exact mod/version |
| Writes `ParkingLane.m_TaxiAvailability` | Last writer controls the curb transition | Do not combine until an explicit compatibility rule exists |
| Changes `TaxiStand.m_StartingFee` occasionally | Detected and adopted as the new baseline; cleanup preserves newer external writes | Normally safe |
| Changes taxi-stand fees every frame | Two systems may fight over the value | Disable **Experimental crowding price signal** in one mod |
| Writes `TaxiStand.m_TaxiRequest`, `ServiceRequest.m_Cooldown`, `SkipCooldown`, `UpdateFrame`, or taxi dispatch/path components | Two systems can race a next-bucket admission decision or hide an active request from its safety checks | Disable **Experimental stand-admission gate** in one mod until an explicit compatibility rule is tested |
| Removes `TransportStop`/prefab data from custom stands | Those stands are not recognized | Custom asset author should retain taxi `TransportStopData` |

Realistic Path Finding has its own taxi-stand crowding option in some versions. Use only one crowding-price feature. Likewise, use only one mod that actively meters stand requests before dispatch.

## Safe disable and removal

1. Turn off **Enable Taxi Stand Organizer** in Options.
2. Let the simulation run for at least one full request cycle (up to 256 simulation frames). The queue-pressure system restores owned original stand fees, the curb system uses valid v1 ledger state to restore owned lane transitions, and the admission controller makes no new cooldown writes after disable. It does not reset a residual vanilla cooldown because ownership cannot be proven; vanilla clears a one-tick value at the request's next bucket. If the log reports an unsupported or malformed schema, stop and reload the save with the matching/newer mod instead of forcing removal.
3. Confirm stand prices and taxi calls behave normally outside/inside the former catchment.
4. Save, quit, remove the mod from the playset, and reload the save.

Never remove a simulation mod for the first time on the only copy of an important city.

## Version support

| Game build | Official-toolchain compile | In-game matrix | Status |
|---|---|---|---|
| 1.6.0f1 | Not run | Not run | Current live build as of 2026-08-30; provisional source target only |
| Any other build | Not run | Not run | Unsupported and unevaluated |

Paradox's [1.6.0f1 announcement](https://store.steampowered.com/news/app/949230/view/699893179027031260) is the latest numbered live patch located in the 2026-08-30 release review. It changed citizen trip/pathfinding limits and U-turn costs, which overlap this mod's cancel-and-replan behavior. Those cases therefore require an exact-version regression, not just a successful compile.

Paradox has also described another update as [upcoming](https://www.paradoxinteractive.com/games/cities-skylines-ii/news/autumn-breeze) without a release date. Recheck the live game and toolchain immediately before building any candidate. Internal taxi/pathfinding components are not a stable public API. Record an exact successful build and completed acceptance matrix before changing this table to “supported,” and repeat every acceptance test after each game or Modding Toolchain update.
