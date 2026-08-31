# Support

Taxi Stand Organizer is an experimental source prototype intended for private test builds.
There is no supported public release, help desk, service-level agreement, or
guaranteed response. Maintainer assistance, compatibility investigation, and
fixes are provided only when time permits.

## Current support status

| Environment | Status |
|---|---|
| Source built with the matching official Cities: Skylines II Modding Toolchain for the documented game build | Best-effort development support |
| A locally compiled 0.1 candidate on a disposable save copy | Experimental testing only; no verified binary exists yet |
| A different game version, outdated toolchain, or modified fork | Unsupported unless a maintainer explicitly asks for that test |
| Builds downloaded from an unofficial third party | Unsupported |
| Compatibility with other pathfinding, traffic, taxi, or stand-fee mods | Case-by-case; no guarantee |

The source currently targets Cities: Skylines II 1.6.0f1-era internal APIs.
Those APIs can change without compatibility guarantees, and every relevant
game or Modding Toolchain update requires a rebuild and a new test pass.

## Before requesting help

1. Back up the city and reproduce the issue on a copy.
2. Confirm the game build, official Modding Toolchain, and mod commit/build
   match.
3. Reproduce with Taxi Stand Organizer as the only enabled simulation,
   pathfinding, traffic, or taxi-behavior mod.
4. Check [README.md](README.md), [docs/TESTING.md](docs/TESTING.md), and
   [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).
5. Enable **Diagnostic logging**, reproduce once, and retain the relevant log
   section.
6. Run the policy suite if working from source:

   ```text
   dotnet run --project tests/TaxiStandOrganizer.PolicyTests/TaxiStandOrganizer.PolicyTests.csproj
   ```

7. If removal is the goal, turn off **Enable Taxi Stand Organizer** and run
   unpaused at 1× through at least one full 256-frame taxi-stand interval.
   Verify that lane availability and stand fees restore and that ordinary
   vanilla taxi demand resumes, then save, quit, and remove the mod from the
   playset.

Never test a new simulation mod or removal procedure on the only copy of an
important city.

## Requesting support or reporting a bug

Use a GitHub issue for ordinary bugs and reproducible compatibility problems.
One complete report is more useful than several partial reports. Include:

- game version and platform;
- official Modding Toolchain version, if built from source;
- mod version or exact commit;
- all Taxi Stand Organizer settings;
- complete enabled-mod and playset lists;
- city population, map, affected hub/asset, and left- or right-hand traffic;
- exact reproduction steps at 1x, 2x, or 4x speed;
- expected and actual behavior;
- whether a request was unassigned or already had a taxi;
- whether the problem persists after save/reload or after disabling the mod;
- diagnostic logs, screenshots, or a short recording; and
- a minimal save copy when it is safe and practical to share one.

Remove account names, local paths, tokens, and other personal information from
logs and attachments. Do not upload a save you do not have permission to
share.

For a suspected vulnerability, do not use a public issue. Follow the private
reporting process in [SECURITY.md](SECURITY.md).

## Known limitations

The 0.1 prototype:

- removes nearby curb pickup choices but does not hard-assign a citizen to one
  taxi stand;
- applies catchments to whole parking lanes, so a long lane touching the radius
  is protected along its full length;
- uses geometric distance rather than verified pedestrian reachability;
- shapes stand demand with a fare signal and can experimentally defer a
  pristine stand request at a configured logical inbound count, but does not
  reserve passenger or physical vehicle capacity;
- does not create off-street taxi holding areas, meter an approach lane, or
  redirect inbound vehicles; and
- can conflict with mods that replace resident/taxi pathfinding, write
  `ParkingLane.m_TaxiAvailability`, continuously change
  `TaxiStand.m_StartingFee`, or control taxi-stand requests or service-request
  cooldowns.

These are design boundaries, not promises for immediate implementation.

## No-public-release caveat

**Do not redistribute, advertise, tag, or upload the current build to Paradox
Mods or any other public channel.** Public release is blocked until a matching
official-toolchain Release build succeeds and the complete real-game matrix in
[docs/TESTING.md](docs/TESTING.md) passes, including save/load, immediate
disable, restoration, hub, boundary, compatibility, and 1x/2x/4x simulation
tests. A maintainer must then explicitly approve release.

Until that happens, the project offers no guarantee that the mod compiles,
loads, preserves a save, reduces congestion, remains compatible with another
mod, or receives support. Use private experimental builds only on disposable
save copies.
