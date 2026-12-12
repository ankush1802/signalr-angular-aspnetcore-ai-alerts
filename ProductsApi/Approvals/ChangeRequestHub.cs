using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ProductsApi.Models;

namespace ProductsApi.Approvals;

// The messages the server can send to an admin page
public interface IAdminClient
{
    Task RequestFiled(ChangeRequest request);
    Task RequestReviewed(ChangeRequest request);
}

// Admin pages connect here to hear about change requests the moment they happen
[Authorize(Roles = "Admin")]
public class ChangeRequestHub : Hub<IAdminClient>
{
}
