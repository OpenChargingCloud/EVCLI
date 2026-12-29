# AGENTS.md

Instructions for coding agents working in this repository. What the program
does and how it is used is in [README.md](README.md); this file is only what
has to be known before changing something.


## What this is

EVCLI is one simulated electric vehicle with a web interface and a prompt:
C# on .NET 11, the web interface in TypeScript and SCSS.

This repository holds little more than the command line switches. Nearly
everything else is in the submodules below `libs/`, each a repository of its
own:

| Where | What belongs there |
|---|---|
| `EVCLI/` | the switches a vehicle is started with, and nothing else |
| `EVCLITests/` | the tests of those switches |
| `libs/EV/` | what a vehicle is and does, its commands, its web interface |
| `libs/WWCP_Node/` | what every kind of node shares: configuration, log, certificates, accounts, SSH |
| `libs/WWCP_ISO15118/` | the protocol: SDP, SLAC, 10BASE-T1S, V2GTP, EXI, sessions |
| `libs/WWCP_Core/` | messages, signatures and the networking node |
| `libs/Hermod/` | HTTP, WebSocket, DNS, TLS, SSH, SMTP |
| `libs/COSE.NET/`, `libs/MetrologicalCBOR.NET/`, `libs/TOTP.NET/` | signatures, CBOR with units, one-time passwords: what Styx and Hermod once held themselves |
| `libs/Styx/`, `libs/Norn/`, `libs/Urdr/` | the other Vanaheimr libraries |

Make a change where it belongs. A vehicle's behaviour does not go into
`EVCLI/Program.cs`, and what every node needs does not go into `libs/EV`.


## Setting up

```
git submodule update --init --recursive
bash libs/WWCP_ISO15118/tools/download-schemas.sh
```

- Without the ISO 15118 schemas nothing that touches ISO 15118 builds. They
  are under ISO's licence: **never commit them, publish them or quote them.**
- The .NET 11 SDK and Node.js 24 are what CI uses; the README names the
  oldest Node.js that works.
- On Windows, `git config --global core.longpaths true` first.


## Building

```
dotnet build EVCLI.slnx
```

The build runs `npm ci` and webpack itself when the frontend changed.
`-p:SkipFrontendBuild=true` leaves that out and reuses `libs/EV/EV/Frontend/dist`.

Add no new warnings: compare with a `--no-incremental` build from before the
change, since an incremental one does not repeat the warnings of projects it
did not compile.


## Testing

Run what the change can reach, the nearest first:

```
dotnet test EVCLITests/EVCLITests.csproj
dotnet test libs/EV/EVTests/EVTests.csproj
dotnet test libs/WWCP_Node/WWCP_Node_Tests/WWCP_Node_Tests.csproj
```

- `EVCLITests` takes a second once it is built, the other two take minutes,
  `WWCP_Node_Tests` the longest. Narrow a run with
  `--filter "FullyQualifiedName~..."` while working.
- `HermodTests` has thousands of tests. Run it filtered to what changed, not
  as a whole.
- For the whole solution, leave out what needs the outside world, as
  `nightly.yml` does:
  `--filter "TestCategory!=LiveDNS&TestCategory!=External&TestCategory!=LiveNetwork"`

The frontend, in `libs/EV/EV/Frontend` and in `libs/WWCP_Node/Frontend`, which
EV's bundles in:

```
npm run typecheck
npm run typecheck:test
npm test
```

Whether the vehicle starts and answers, on Linux and after a Release build:

```
bash tools/smoke-test.sh
```

It keeps everything it writes in a temporary directory. A vehicle started by
hand writes `accounts/`, `certificates/`, `logs/`, `ssh/`, `configuration.json`
and `known-servers.json` - passwords and private keys among them. They are
ignored by git; never commit them, and never print what is in them.

The tests use NUnit. A test that waits should wait for what it checks, with a
generous limit, and not for a fixed time: machines under load are slow, and a
test that only passes on an idle one is broken.


## Style

Follow the file you are in. What differs from common C# habits:

- `String`, `Boolean`, `Int32`, `Double` rather than the keywords.
- Parameters begin with a capital letter, locals with a small one.
- Every member in a `#region` that carries its name and parameters.
- Blank lines after an opening and before a closing brace of longer blocks,
  and assignments and parameters aligned in columns.
- `[ a, b ]` and `[]` collection expressions; `Nullable` is on.
- New C# files begin with the licence header of the others.
- Comments say why, not what.

Texts a person reads:

- The protocol is called **ISO 15118**, never "V2G". Existing identifiers such
  as `V2GTP` or `V2GRoot` keep their names.
- No "a" or "an" right before an interpolated name (`$"a {kind.Name}"`): it
  would read "a electric vehicle". `SourceRulesTests` checks this.
- `--help` stays within 80 columns; a test checks this too. A new switch is
  added to `Usage`, to the README where it matters, and to `ProgramTests`.

Shell scripts have LF line endings (`.gitattributes`).


## Packages

- npm: update within the ranges of `package.json`, and commit
  `package-lock.json` with it. TypeScript stays on 6, and `@types/node` on 24.
- NuGet: keep the version of a package the same in all repositories.
- `overrides` in `libs/EV/EV/Frontend/package.json` are there against known
  vulnerabilities. Remove one only when `npm audit` is clean without it.


## Git and submodules

- Commit and push only when asked to. Never force-push, never rewrite what
  has been pushed, never skip hooks or signing.
- A change in a submodule is a commit in **that** repository first, then a
  commit here that advances the pointer. Push the submodule before this
  repository, or nobody else can check it out:
  `git push --recurse-submodules=check`.
- Check `git status` in each submodule you touched, not only here: other
  people's work may be in progress in there.
- `git submodule update` checks out the pinned commit and detaches HEAD. Do
  not run it over a submodule with local commits or changes.
- A commit that advances submodules names each one with its new commit, and
  says what comes with it.
- This repository is public. No keys, passwords, internal host names or
  private paths in code, tests or commit messages.
