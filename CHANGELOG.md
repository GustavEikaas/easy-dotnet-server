# Changelog

Release notes for the `EasyDotnet` dotnet tool, newest first. Every push to `main` publishes the `<Version>` in `EasyDotnet.IDE/EasyDotnet.IDE.csproj`, so each entry is headed by that version.

## 3.4.49

### Added

- `healthcheck` reports the installed server version as `easydotnet.version`, and warns when NuGet.org has a newer `EasyDotnet` release. The lookup times out after 5 seconds; when it fails the version is reported as info.

## 3.4.48

### Added

- Roslyn extension handler `EasyDotnet.RoslynLanguageServices.Diagnostics.WorkspaceDiagnosticsMessageHandler` returns workspace diagnostics from the projects the language server already has loaded (requires `roslyn start --easy-dotnet-extension`). `roslyn/get-workspace-diagnostics` is unchanged.
  - Request `{ targetPath, minimumSeverity }`: a solution file or null covers all loaded projects; `minimumSeverity` uses LSP numbers and defaults to 1 (errors).
  - Response `{ projectCount, diagnostics, failedProjects }`: `projectCount` is 0 when the target is not loaded; `failedProjects` lists projects that failed to compile.
  - Compiler diagnostics only; analyzer diagnostics and source-generated files are not included.
