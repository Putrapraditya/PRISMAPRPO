// namespace contoh

public class ApprovalRequest
{
    public string ItemId { get; set; } = default!;
    public string NewStatus { get; set; } = default!;
    public string? PIN { get; set; }
    public string? Keterangan { get; set; }
}
