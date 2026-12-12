using System.ComponentModel;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ProductsApi.Approvals;
using ProductsApi.Data;
using ProductsApi.Models;

namespace ProductsApi.Tools;

[McpServerToolType]
public class ChangeRequestTools(ChangeRequestService changes, ChangeRequestEvents events, AppDbContext db)
{
    [McpServerTool, Description("Propose a new price for a product. This does NOT change the price. " +
        "It files a request that a human admin must approve.")]
    public async Task<string> ProposePriceChange(
        RequestContext<CallToolRequestParams> context,
        int productId,
        [Description("The new price")] decimal newPrice,
        [Description("Why the price should change")] string reason)
    {
        try
        {
            var product = await changes.CheckAsync(productId, newPrice, reason);

            // Ask the person at the AI client to confirm. A nice extra, not the lock:
            // a client can answer this by itself. The admin approval is the lock.
            if (context.Server.IsMrtrSupported)
            {
                if (context.Params!.InputResponses?.TryGetValue("confirm", out var answer) is not true)
                    throw new InputRequiredException(new Dictionary<string, InputRequest>
                    {
                        ["confirm"] = InputRequest.ForElicitation(new ElicitRequestParams
                        {
                            Message = $"File a request to change {product.Name} from {product.Price} to {newPrice:0.00}?",
                            RequestedSchema = new()
                            {
                                Properties = new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>
                                {
                                    ["file"] = new ElicitRequestParams.BooleanSchema { Description = "File this request" }
                                }
                            }
                        })
                    }, requestState: null);

                var result = answer.Deserialize(InputResponse.ElicitResultJsonTypeInfo);
                if (result?.Action != "accept" || result.Content?["file"].GetBoolean() != true)
                    return "Not filed: the user did not confirm.";
            }

            var me = context.User!.FindFirstValue(ClaimTypes.Email)!;
            var request = await changes.ProposeAsync(productId, newPrice, reason, me);
            return $"Request {request.Id} filed and Pending. The price is still {request.OldPrice}. " +
                   "A human admin must approve it before anything changes.";
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool, Description("Wait until a human admin approves or rejects one of your change requests, " +
        "then report the decision. It runs as a background task, so you can keep working while you wait.")]
    public async Task<string> WaitForReview(
        RequestContext<CallToolRequestParams> context,
        int requestId,
        CancellationToken cancellationToken)
    {
        var me = context.User!.FindFirstValue(ClaimTypes.Email)!;

        // Start listening first, so a decision that lands right now is not missed
        var review = events.WaitForReview(requestId);

        var request = await db.ChangeRequests.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == requestId && c.ProposedBy == me, cancellationToken);
        if (request is null)
            return $"You have no change request {requestId}.";

        if (request.Status == ChangeStatus.Pending)
        {
            try
            {
                request = await review.WaitAsync(TimeSpan.FromMinutes(30), cancellationToken);
            }
            catch (TimeoutException)
            {
                return $"Request {requestId} is still Pending after 30 minutes. Nothing has changed.";
            }
        }

        return request.Status == ChangeStatus.Approved
            ? $"Request {request.Id} was approved by {request.ReviewedBy}. The price is now {request.NewPrice}."
            : $"Request {request.Id} was rejected by {request.ReviewedBy}. Note: {request.ReviewNote ?? "none"}. " +
              $"The price stays {request.OldPrice}.";
    }

    [McpServerTool, Description("List the change requests you proposed, with their status.")]
    public async Task<List<ChangeRequest>> MyChangeRequests(RequestContext<CallToolRequestParams> context)
    {
        var me = context.User!.FindFirstValue(ClaimTypes.Email)!;
        return await db.ChangeRequests.AsNoTracking()
            .Where(c => c.ProposedBy == me)
            .OrderByDescending(c => c.Id)
            .Take(20)
            .ToListAsync();
    }
}
