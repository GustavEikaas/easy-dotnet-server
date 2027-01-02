using EasyDotnet.Controllers;
using EasyDotnet.IDE.TestRunner.Service;
using StreamJsonRpc;

namespace EasyDotnet.IDE.TestRunner.Controllers;

public class TestRunnerController(TestRunnerService service) : BaseController
{
  [JsonRpcMethod("testrunner/quickDiscover", UseSingleObjectParameterDeserialization = true)]
  public async Task QuickDiscoverAsync(InitializeRequest request, CancellationToken ct)
  {
    try { await service.QuickDiscoverAsync(request.SolutionPath, ct); }
    catch { }
  }

  [JsonRpcMethod("testrunner/initialize", UseSingleObjectParameterDeserialization = true)]
  public async Task<InitializeResult> InitializeAsync(InitializeRequest request, CancellationToken ct)
  {
    try { return await service.InitializeAsync(request.SolutionPath, ct); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("already in progress"))
    { throw new LocalRpcException(ex.Message) { ErrorCode = -32001 }; }
  }

  [JsonRpcMethod("testrunner/run", UseSingleObjectParameterDeserialization = true)]
  public async Task<OperationResult> RunAsync(RunRequest request, CancellationToken ct)
  {
    try { return await service.RunAsync(request.GetNodeIds(), request.Source, ct); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("already in progress"))
    { throw new LocalRpcException(ex.Message) { ErrorCode = -32001 }; }
  }

  [JsonRpcMethod("testrunner/debug", UseSingleObjectParameterDeserialization = true)]
  public async Task<OperationResult> DebugAsync(RunRequest request, CancellationToken ct)
  {
    try { return await service.DebugAsync(request.GetNodeIds(), request.Source, ct); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("already in progress"))
    { throw new LocalRpcException(ex.Message) { ErrorCode = -32001 }; }
  }

  [JsonRpcMethod("testrunner/invalidate", UseSingleObjectParameterDeserialization = true)]
  public async Task<OperationResult> InvalidateAsync(NodeRequest request, CancellationToken ct)
  {
    try { return await service.InvalidateAsync(request.Id, ct); }
    catch (InvalidOperationException ex) when (ex.Message.Contains("already in progress"))
    { throw new LocalRpcException(ex.Message) { ErrorCode = -32001 }; }
  }

  [JsonRpcMethod("testrunner/cancel")]
  public async Task CancelAsync(CancellationToken ct)
  {
    try { await service.CancelAsync(ct); }
    catch { }
  }

  // Read-only — no lock, returns immediately from DetailStore
  [JsonRpcMethod("testrunner/getResults", UseSingleObjectParameterDeserialization = true)]
  public GetResultsResult GetResults(NodeRequest request) =>
      service.GetResults(request.Id);

  [JsonRpcMethod("testrunner/neotestPositions", UseSingleObjectParameterDeserialization = true)]
  public List<NeotestPositionDto> GetNeotestPositions(NeotestPositionsRequest request) =>
      service.GetNeotestPositions(request.FilePath);

  [JsonRpcMethod("testrunner/neotestBatchResults", UseSingleObjectParameterDeserialization = true)]
  public Dictionary<string, NeotestBatchResultDto> GetNeotestBatchResults(NeotestBatchResultsRequest request) =>
      service.GetNeotestBatchResults(request.Ids);

  [JsonRpcMethod("testrunner/syncFile", UseSingleObjectParameterDeserialization = true)]
  public Task<SyncFileResult> SyncFileAsync(SyncFileRequest request) =>
          service.SyncFileAsync(request);

  [JsonRpcMethod("testrunner/getBuildErrors", UseSingleObjectParameterDeserialization = true)]
  public Task GetBuildErrorsAsync(NodeRequest request) =>
       service.GetBuildErrorsAsync(request.Id);
}

public record InitializeRequest(string SolutionPath);
public record NodeRequest(string Id, string? Source = null);

public record RunRequest(string? Id = null, string[]? Ids = null, string? Source = null)
{
  public IReadOnlyList<string> GetNodeIds()
  {
    var ids = new List<string>();
    if (Id is not null)
    {
      ids.Add(Id);
    }

    if (Ids is not null)
    {
      ids.AddRange(Ids.Where(id => id is not null));
    }

    return ids.Count == 0
      ? throw new LocalRpcException("Either 'id' or 'ids' must be provided") { ErrorCode = -32602 }
      : [.. ids.Distinct(StringComparer.Ordinal)];
  }
}