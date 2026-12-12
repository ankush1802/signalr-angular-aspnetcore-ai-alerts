using System.Text.Json.Serialization;

namespace ProductsApi.Models;

[JsonConverter(typeof(JsonStringEnumConverter<ChangeStatus>))]
public enum ChangeStatus { Pending, Approved, Rejected }

// One proposed price change, and the audit trail of who decided it
public class ChangeRequest
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public decimal OldPrice { get; set; }
    public decimal NewPrice { get; set; }
    public string Reason { get; set; } = "";
    public ChangeStatus Status { get; set; } = ChangeStatus.Pending;

    public string ProposedBy { get; set; } = "";
    public DateTime ProposedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}
