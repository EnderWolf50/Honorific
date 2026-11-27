# Honorific Taiwan API 13 maintenance

## Lineage

- Upstream: <https://github.com/Caraxi/Honorific> (remote `origin`, default branch `master`). Local `master` tracks it directly.
- Base: `9364d4c0851b6e46b792350bfaa5551b15721e0c` ("Fix command application of animated titles", 2025-12-10). No tag; `git describe` gives `1.4.1.0-53-g9364d4c`. At this commit `Honorific.csproj` uses `Dalamud.NET.Sdk/13.1.0`, `net9.0-windows`, `Version` `1.7.1.2`, and lockfile restore.
- Evidence: the next upstream commit moving `Dalamud.NET.Sdk` is `a74dc0d020a951e77dfe672aa146ede317b8556e` ("Update for 7.4", 2025-12-18), whose first parent is the base. It moves the SDK from `13.1.0` to `14.0.0` and the target framework from `net9.0-windows` to `net10.0-windows`.
- Submodules: none.
- Other remotes compared: none.
- Local commits on `api13`: none.

## Changes

None. The branch is the upstream base unchanged. It carries no localization or behavior changes.

## Build and package

`$DALAMUD_HOME` (machine-local environment variable) points at the Taiwan Dalamud API 13 injector directory. The commands pass it as a command-scoped reference root.

```bash
DALAMUD_LIB_PATH="${DALAMUD_HOME}\\"
dotnet restore Honorific.csproj --locked-mode "-p:DalamudLibPath=${DALAMUD_LIB_PATH}" --nologo
dotnet build Honorific.csproj -c Release --no-restore "-p:DalamudLibPath=${DALAMUD_LIB_PATH}" --nologo
```

Last verified (date: Not recorded):

- Package: `bin/Release/Honorific/latest.zip`.
- `DalamudApiLevel`: 13 (the packaged `Honorific.json` must report it).
- `AssemblyVersion`: Not recorded. The base's `Honorific.csproj` sets `Version` 1.7.1.2.

## Runtime verification

Confirmed in game: none.

Pending in the Taiwan client:

- Load and reload Honorific.
- The configuration UI opens, and stored titles render on nameplates and inspection views.
- The plugin commands, including animated-title and gradient behavior, against live client objects.

## Rebase policy

Do not fast-forward `api13` across the API 14 transition `a74dc0d`; the base is its first parent, so no newer upstream revision stays on API 13. Review and cherry-pick later upstream fixes individually, only once their API 13 compatibility is shown. Keep the base above when rebuilding or distributing this branch.
