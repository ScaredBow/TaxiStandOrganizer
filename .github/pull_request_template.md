## Summary

Describe the player-visible change and why it is needed.

## Safety impact

Explain effects on assigned taxi requests, path transitions, serialization, save/load, disable/unload restoration, and compatibility. Write “none” only with a reason.

## Verification

- [ ] Game-independent policy suite passes.
- [ ] New or changed pure policy behavior has automated coverage.
- [ ] Release build succeeds with the official toolchain matching the stated game build, or the PR clearly explains why this is not applicable.
- [ ] Applicable copied-save scenarios in `docs/TESTING.md` pass at the stated simulation speeds.
- [ ] Save/reload and immediate-disable restoration were checked for persistent-state changes.
- [ ] The change was tested without other simulation/pathfinding mods before compatibility testing.
- [ ] No generated output, game assemblies, saves, logs, credentials, or private local paths are included.
- [ ] Documentation and changelog are updated when behavior or support changes.

## Test environment and evidence

List the game build, Modding Toolchain, mod settings, playset, scenarios, simulation speeds, and redacted logs/screenshots. State any verification that remains incomplete.

## Release note

Provide one concise user-facing sentence, or write “No release note” with a reason.
