using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductsApi.Approvals;
using ProductsApi.Data;
using ProductsApi.Models;

namespace ProductsApi.Controllers;

public record ProposeRequest(int ProductId, decimal NewPrice, string Reason);
public record ReviewRequest(string? Note);

[Authorize]
[ApiController]
[Route("api/change-requests")]
public class ChangeRequestsController(AppDbContext db, ChangeRequestService changes, ChangeRequestEvents events) : ControllerBase
{
    string Me => User.FindFirstValue(ClaimTypes.Email)!;

    [HttpPost]
    public async Task<ActionResult<ChangeRequest>> Propose(ProposeRequest request)
    {
        try
        {
            return await changes.ProposeAsync(request.ProductId, request.NewPrice, request.Reason, Me);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<List<ChangeRequest>> List(ChangeStatus? status)
        => await db.ChangeRequests.AsNoTracking()
            .Where(c => status == null || c.Status == status)
            .OrderBy(c => c.Id)
            .ToListAsync();

    [Authorize(Roles = "Admin")]
    [HttpGet("{id}")]
    public async Task<ActionResult<ChangeRequest>> Get(int id)
        => await db.ChangeRequests.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id) is { } c ? c : NotFound();

    [Authorize(Roles = "Admin")]
    [HttpPost("{id}/approve")]
    public async Task<IActionResult> Approve(int id, ReviewRequest? review)
    {
        var request = await db.ChangeRequests.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (request is null) return NotFound();
        if (request.ProposedBy == Me)
            return Problem("You cannot approve your own request.", statusCode: 403);

        await using var tx = await db.Database.BeginTransactionAsync();

        // 1. Move the request out of Pending. Only one reviewer can win this.
        var claimed = await db.ChangeRequests
            .Where(c => c.Id == id && c.Status == ChangeStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Status, ChangeStatus.Approved)
                .SetProperty(c => c.ReviewedBy, Me)
                .SetProperty(c => c.ReviewedAt, DateTime.UtcNow)
                .SetProperty(c => c.ReviewNote, review?.Note));
        if (claimed == 0)
            return Problem("This request is not pending any more.", statusCode: 409);

        // 2. Change the price only if it is still the price the proposal saw.
        var applied = await db.Products
            .Where(p => p.Id == request.ProductId && p.Price == request.OldPrice)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Price, request.NewPrice));
        if (applied == 0)
            return Problem("The product changed since this proposal. Nothing was applied.", statusCode: 409);

        await tx.CommitAsync();
        var approved = await db.ChangeRequests.AsNoTracking().FirstAsync(c => c.Id == id);
        await events.Reviewed(approved);
        return Ok(approved);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{id}/reject")]
    public async Task<IActionResult> Reject(int id, ReviewRequest? review)
    {
        var request = await db.ChangeRequests.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (request is null) return NotFound();
        if (request.ProposedBy == Me)
            return Problem("You cannot reject your own request.", statusCode: 403);

        var claimed = await db.ChangeRequests
            .Where(c => c.Id == id && c.Status == ChangeStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Status, ChangeStatus.Rejected)
                .SetProperty(c => c.ReviewedBy, Me)
                .SetProperty(c => c.ReviewedAt, DateTime.UtcNow)
                .SetProperty(c => c.ReviewNote, review?.Note));
        if (claimed == 0)
            return Problem("This request is not pending any more.", statusCode: 409);

        var rejected = await db.ChangeRequests.AsNoTracking().FirstAsync(c => c.Id == id);
        await events.Reviewed(rejected);
        return Ok(rejected);
    }
}
