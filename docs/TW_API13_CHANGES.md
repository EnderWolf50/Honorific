# Honorific Taiwan API 13 maintenance

## Lineage

- Upstream: <https://github.com/Caraxi/Honorific> (remote `upstream`, default branch `master`). The fork is remote `origin`. Local `master` tracks `upstream/master` directly.
- Base: `9364d4c0851b6e46b792350bfaa5551b15721e0c` ("Fix command application of animated titles", 2025-12-10). No tag; `git describe` gives `1.4.1.0-53-g9364d4c`. At this commit `Honorific.csproj` uses `Dalamud.NET.Sdk/13.1.0`, `net9.0-windows`, `Version` `1.7.1.2`, and lockfile restore.
- Evidence: the next upstream commit moving `Dalamud.NET.Sdk` is `a74dc0d020a951e77dfe672aa146ede317b8556e` ("Update for 7.4", 2025-12-18), whose first parent is the base. It moves the SDK from `13.1.0` to `14.0.0` and the target framework from `net9.0-windows` to `net10.0-windows`.
- Submodules: none.
- Other remotes compared: none.
- Local commits on `api13`: none.

## Changes

- Traditional Chinese (Taiwan) interface localization: added `Loc.cs`, embedded `Localization/zh-TW.json` (214 catalog entries) in `Honorific.csproj`, recorded the string audit in `docs/zh-TW-inventory.tsv`, and wrapped player-facing UI, tooltip, warning, and chat strings in `Plugin.cs`, `ConfigWindow.cs`, `CharacterConfig.cs`, `CustomTitle.cs`, `IpcProvider.cs`, `PerformanceMonitors.cs`, `Gradient/GradientBuilder.cs`, and `Gradient/GradientSystem.cs` with `Loc.T`/`Loc.F` (active only when Dalamud's `UiLanguage == "tw"`, falling back to English otherwise). Hard-coded the manifest `Punchline` and `Description` in `Honorific.json`.
- Traditional Chinese localization gap pass: added explicit `GetDisplayName` helpers with `Loc.T` for `TitleConditionType` (adding `None`), `ClassJobRole` (adding `None`, `Tank`, `Healer`, `DPS`, `Crafter`, `Gatherer`), `GradientAnimationStyle`, and `PerformanceMonitors.DisplayType` (`Milliseconds`, `Ticks`); localized compact housing location preview prefixes (`w{0}`, `p{0}`, `r{0}`) in `ConfigWindow.cs` and the initial `GradientBuilder.PreviewText` (`Preview Title`); expanded `Localization/zh-TW.json` to 226 entries.
- Traditional Chinese review fixes on the gap pass: added `Loc.Label` to `Loc.cs`; the condition type, job role, gradient animation style and performance display-type combo items are drawn with `Loc.Label` of upstream's English label, so the English IDs are upstream's again (the gap pass had made the performance item `Ticks##Ticks`); the Gradient Builder preview text follows a language change while it still holds the default. Translation review: the performance `Ticks` unit stays English (listed in the kept-English file), as in SimpleHeels.
- Kept-English decisions: the debug performance monitor shows milliseconds as `{0: 0.000} 毫秒` (`Loc.F` in `PerformanceMonitors.cs`); the game World reads 伺服器 per the glossary (`World` combo label, `Any World`, `UnknownWorld#{0}` and the two `World not found` chat errors).

## Build and package

`$DALAMUD_HOME` (machine-local environment variable) points at the Taiwan Dalamud API 13 injector directory. The commands pass it explicitly as `DalamudLibPath`.

Build command, run from the repository root:

```bash
dotnet restore Honorific.csproj --locked-mode "-p:DalamudLibPath=$DALAMUD_HOME/" --nologo
dotnet build Honorific.csproj -c Release --no-restore "-p:DalamudLibPath=$DALAMUD_HOME/" --nologo
```

Last verified build: 2026-11-27, commit `10a844238`:

- `DalamudApiLevel`: 13.
- `AssemblyVersion`: 1.7.1.2.
- Package: `bin/Release/Honorific/latest.zip`.
- `latest.zip` SHA-256: `7b9845c0e56e5be12232603072abbbe92c34bad381b6babab7c97c30850e6bdf`.

The base's `Honorific.csproj` sets `Version` 1.7.1.2, which the manifest `AssemblyVersion` matches. The packaged `Honorific.json` must report `DalamudApiLevel` 13.

## Runtime verification

Confirmed in game: none.

Pending in the Taiwan client:

- Load and reload Honorific.
- The configuration UI opens, and stored titles render on nameplates and inspection views.
- The plugin commands, including animated-title and gradient behavior, against live client objects.
- With Dalamud language set to `tw`, open `/honorific` and verify the configuration window (options, character title table, condition/location/gradient pickers, tooltips, warnings) and `/honorific` chat output display in Traditional Chinese; then switch Dalamud to English and verify the UI and chat output revert to English.
- In `/honorific` under `tw`, verify the condition-type dropdown (`None`), job-role dropdown (`Tank`, `Healer`, `DPS`, `Crafter`, `Gatherer`), housing location combo preview (`w`/`p`/`r`), Gradient Builder default preview text and animation style dropdown, and debug performance monitor display-type dropdown render in Traditional Chinese.
- Review fixes: with English, the condition type, job role, animation style and display-type combos behave as upstream; switching Dalamud between English and `tw` with the Gradient Builder open switches its untouched preview text.
- Kept-English decisions: under `tw`, the debug performance monitor shows `毫秒` after millisecond values, the location condition's World combo reads 伺服器/任意伺服器, the identity line shows 未知伺服器#n for a missing world, and `/honorific identity set <name> <bad world>` prints 找不到伺服器; with English all of these are upstream's text.

## Rebase policy

Do not fast-forward `api13` across the API 14 transition `a74dc0d`; the base is its first parent, so no newer upstream revision stays on API 13. Review and cherry-pick later upstream fixes individually, only once their API 13 compatibility is shown. Keep the base above when rebuilding or distributing this branch.
