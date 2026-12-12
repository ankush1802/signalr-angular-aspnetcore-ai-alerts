using ProductsApi.Data;
using ProductsApi.Models;

namespace ProductsApi.Approvals;

// Filing a proposal. Used by the MCP tool (the AI) and the REST endpoint (people).
// It never changes the product: only an admin's approval does that.
public class ChangeRequestService(AppDbContext db, ChangeRequestEvents events)
{
    public async Task<Product> CheckAsync(int productId, decimal newPrice, string reason)
    {
        var product = await db.Products.FindAsync(productId)
            ?? throw new ArgumentException($"Product {productId} does not exist.");
        if (newPrice <= 0)
            throw new ArgumentException("The new price must be more than 0.");
        if (newPrice == product.Price)
            throw new ArgumentException($"The price is already {product.Price}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Give a reason for the change.");
        return product;
    }

    public async Task<ChangeRequest> ProposeAsync(int productId, decimal newPrice, string reason, string proposedBy)
    {
        var product = await CheckAsync(productId, newPrice, reason);

        var request = new ChangeRequest
        {
            ProductId = product.Id,
            OldPrice = product.Price,
            NewPrice = newPrice,
            Reason = reason,
            ProposedBy = proposedBy,
            ProposedAt = DateTime.UtcNow
        };
        db.ChangeRequests.Add(request);
        await db.SaveChangesAsync();
        await events.Filed(request);
        return request;
    }
}
