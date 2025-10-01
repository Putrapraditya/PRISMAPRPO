public class SvgMapHdr
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public string StoredFileName { get; set; } = null!;
    public string OriginalFileName { get; set; } = null!;
    public string UploadPath { get; set; } = null!;
    public DateTime UploadedAt { get; set; }
    public string? UploadedBy { get; set; }
    public string? Notes { get; set; }
    public ICollection<SvgSectorData> Sectors { get; set; } = new List<SvgSectorData>();
}
public class SvgSectorData
{
    public Guid Id { get; set; }
    public Guid MapId { get; set; }
    public string ElementId { get; set; } = null!;
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? ColorHex { get; set; }
    public decimal? ValueNumber { get; set; }
    public string? ExtraJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public SvgMapHdr Map { get; set; } = null!;
}
