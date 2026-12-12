using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using ProductsApi.Models;

namespace ProductsApi.Approvals;

// One place that tells everyone about a change request:
// the admin pages (SignalR) and any AI agent that is waiting for a decision (MCP task).
public class ChangeRequestEvents(IHubContext<ChangeRequestHub, IAdminClient> hub)
{
    private readonly ConcurrentDictionary<int, TaskCompletionSource<ChangeRequest>> waiting = new();

    public Task Filed(ChangeRequest request) => hub.Clients.All.RequestFiled(request);

    public async Task Reviewed(ChangeRequest request)
    {
        if (waiting.TryRemove(request.Id, out var waiter))
            waiter.TrySetResult(request);
        await hub.Clients.All.RequestReviewed(request);
    }

    // Completes when an admin approves or rejects this request
    public Task<ChangeRequest> WaitForReview(int requestId) =>
        waiting.GetOrAdd(requestId, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
}
