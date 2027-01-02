# Changelog

Release notes for the `EasyDotnet` dotnet tool, newest first. Every push to `main` publishes the `<Version>` in `EasyDotnet.IDE/EasyDotnet.IDE.csproj`, so each entry is headed by that version.

## 3.6.0

### Changed

- The tool now targets .NET 10 and requires the .NET 10 runtime and SDK.
- A `global.json` pinning an SDK older than .NET 10 is ignored by the build server.

## 3.5.0

### Added

- `testrunner/run` and `testrunner/debug` accept `ids: string[]` to run several nodes in one operation. `id` still works.

### Fixed

- Multi-targeted projects in solution runs are reported per target framework.

## 3.4.50

### Fixed

- `roslyn/update-available` with `isBelowRecommended: true` is now sent on every `initialize` when the installed `roslyn-language-server` is older than `minimumRecommendedVersion`. Before, it was skipped when the 6-hour update-check throttle was active or NuGet.org could not be reached. In this case `availableVersion` is set to `minimumRecommendedVersion`. The optional "newer version available" notification keeps the throttle and always sends `isBelowRecommended: false`.

## 3.4.49

### Added

- `healthcheck` reports the installed server version as `easydotnet.version`, and warns when NuGet.org has a newer `EasyDotnet` release. The lookup times out after 5 seconds; when it fails the version is reported as info.

## 3.4.48

### Added

- Roslyn extension handler `EasyDotnet.RoslynLanguageServices.Diagnostics.WorkspaceDiagnosticsMessageHandler` returns workspace diagnostics from the projects the language server already has loaded (requires `roslyn start --easy-dotnet-extension`). `roslyn/get-workspace-diagnostics` is unchanged.
  - Request `{ targetPath, minimumSeverity }`: a solution file or null covers all loaded projects; `minimumSeverity` uses LSP numbers and defaults to 1 (errors).
  - Response `{ projectCount, diagnostics, failedProjects }`: `projectCount` is 0 when the target is not loaded; `failedProjects` lists projects that failed to compile.
  - Compiler diagnostics only; analyzer diagnostics and source-generated files are not included.
