using EasyDotnet.ProjXLanguageServer.Protocol;
using EasyDotnet.ProjXLanguageServer.Services;
using Microsoft.VisualStudio.LanguageServer.Protocol;
using StreamJsonRpc;

namespace EasyDotnet.ProjXLanguageServer.Handlers;

public class InitializeHandler(
    ISemanticTokensService semanticTokensService,
    IProjXWorkspaceContext workspaceContext) : BaseController
{
  [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
  public Task<InitializeResult> InitializeAsync(InitializeParams param)
  {
    workspaceContext.Initialize(param);

    var result = new InitializeResult
    {
      Capabilities = new ProjXServerCapabilities
      {
        CompletionProvider = new CompletionOptions
        {
          ResolveProvider = true,
          TriggerCharacters = ["<", ">", "\""],
          WorkDoneProgress = true
        },
        TextDocumentSync = new TextDocumentSyncOptions
        {
          OpenClose = true,
          Change = TextDocumentSyncKind.Full
        },
        HoverProvider = true,
        DefinitionProvider = true,
        CodeActionProvider = true,
        DocumentFormattingProvider = true,
        SignatureHelpProvider = new SignatureHelpOptions
        {
          TriggerCharacters = ["\"", "="],
          RetriggerCharacters = ["\""],
        },
        SemanticTokensOptions = new SemanticTokensOptions
        {
          Legend = semanticTokensService.Legend,
          Full = true,
          Range = false,
        }
      }
    };

    return Task.FromResult(result);
  }

  [JsonRpcMethod("initialized")]
  public void Initialized(InitializedParams param)
  {
  }

  [JsonRpcMethod("shutdown")]
  public Task Shutdown() => Task.CompletedTask;

  [JsonRpcMethod("exit")]
  public void Exit() => Environment.Exit(0);
}
