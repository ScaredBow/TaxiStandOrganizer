# Security Policy

Taxi Stand Organizer is an experimental, local Cities: Skylines II simulation
mod. It runs in the game process with the permissions of the game, so a defect
in native/ECS interaction, serialization, file handling, or a dependency can
have effects beyond incorrect taxi behavior.

## Supported versions

There is currently no supported public release.

| Version or branch | Status |
|---|---|
| Current development source | Best-effort security fixes while the experimental prototype is under development |
| Locally compiled 0.1 candidates | Experimental; no verified binary exists yet; use only with the matching toolchain/game build and disposable save copies |
| Public releases | None; public distribution is not authorized yet |
| Modified forks, older commits, or other game builds | Not supported by this project |

The current source baseline targets Cities: Skylines II 1.6.0f1-era APIs, but
internal game components are not stable. A game or Modding Toolchain update can
invalidate both compatibility and security assumptions.

## Reporting a vulnerability privately

Do not open a public issue, pull request, discussion, or social-media post for
a suspected vulnerability.

Use GitHub's private vulnerability reporting flow:

1. Open the repository's **Security** tab.
2. Select **Advisories** and then **Report a vulnerability**.
3. Submit the report through the private GitHub Security Advisory draft.

If the repository does not show **Report a vulnerability**, do not disclose
technical exploit details publicly. Ask a maintainer, without including the
sensitive details, to enable private vulnerability reporting or provide a
private channel.

Please include:

- the affected commit or private build and game/toolchain version;
- the vulnerability class and realistic impact;
- exact reproduction steps or a minimal proof of concept;
- whether a crafted save, mod, asset, setting, or external file is required;
- logs and crash information with secrets and personal data removed;
- any known mitigation or safe workaround; and
- whether the issue is already known or disclosed elsewhere.

Examples that belong in a private security report include arbitrary code
execution, unsafe file access, path traversal, dependency compromise, exposure
of secrets, or reliably corrupting data through maliciously crafted input.
Ordinary routing bugs, crashes caused by normal play, performance regressions,
and non-adversarial save-restoration defects should normally be filed as public
bugs with sensitive save data omitted.

## Responsible testing and disclosure

- Test only on systems, accounts, and save files you own or are authorized to
  use.
- Use a disposable save copy and the smallest proof of concept necessary.
- Do not collect other people's data, disrupt services, or publish weaponized
  instructions.
- Allow maintainers a reasonable opportunity to reproduce, coordinate, and
  prepare a fix before public disclosure.
- Coordinate any advisory, credit, CVE request, or publication timing through
  the private GitHub Security Advisory.

Reports are handled on a best-effort basis. The project does not promise a
response time, fix deadline, bounty, or continued support for any build. A
maintainer may close a report that is not reproducible, is outside this
project, or affects only an unsupported game/mod version.

## Release status and security assurance

**No build may be presented as a public release until it successfully builds
with the matching official Modding Toolchain and passes the complete in-game
matrix in [docs/TESTING.md](docs/TESTING.md), including save/load, immediate
disable, restoration, and multi-speed tests.** Security review does not replace
that gate, and passing the matrix is not a warranty that the mod is free of
vulnerabilities.

This software is provided under the repository license without a security or
support guarantee. Keep backups and never test an experimental simulation mod
on the only copy of an important city.
