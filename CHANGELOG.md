# Changelog

Release notes for the `EasyDotnet` dotnet tool, newest first. Every push to `main` publishes the `<Version>` in `EasyDotnet.IDE/EasyDotnet.IDE.csproj`, so each entry is headed by that version.

## 3.5.0

### Added

- `testrunner/run` and `testrunner/debug` accept `ids: string[]` to run several nodes in one operation. `id` still works and can be combined with `ids`; duplicates are ignored.
  - A node nested under another requested node runs once, as part of its ancestor.
  - Unknown ids are skipped with a warning. The request fails only when none of them resolve.
  - All affected projects are built in one batch, and progress and the final status cover the whole run.

### Fixed

- Solution runs with a multi-targeted project now build, discover and report each target framework under its own project node. Previously every framework was attributed to the first one.

## 3.4.48

### Added

- Roslyn extension handler `EasyDotnet.RoslynLanguageServices.Diagnostics.WorkspaceDiagnosticsMessageHandler` returns workspace diagnostics from the projects the language server already has loaded (requires `roslyn start --easy-dotnet-extension`). `roslyn/get-workspace-diagnostics` is unchanged.
  - Request `{ targetPath, minimumSeverity }`: a solution file or null covers all loaded projects; `minimumSeverity` uses LSP numbers and defaults to 1 (errors).
  - Response `{ projectCount, diagnostics, failedProjects }`: `projectCount` is 0 when the target is not loaded; `failedProjects` lists projects that failed to compile.
  - Compiler diagnostics only; analyzer diagnostics and source-generated files are not included.
