namespace EasyDotnet.RoslynLanguageServices.Diagnostics;

/// <summary>
/// Diagnostic severity with the values of LSP's DiagnosticSeverity (and Neovim's vim.diagnostic.severity),
/// serialized as a number. Lower values are more severe.
/// </summary>
public enum WorkspaceDiagnosticSeverity
{
  Error = 1,
  Warning = 2,
  Information = 3,
  Hint = 4,
}