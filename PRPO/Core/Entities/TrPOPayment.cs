using PRPO.Core.Entities;
using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

[Table("TrPOPayment")]
public class TrPOPayment
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public Guid PoId { get; set; }

    [Required]
    public Guid VendorId { get; set; }

    [Required]
    public DateTime TanggalBayar { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalBayar { get; set; }

    [StringLength(50)]
    public string Metode { get; set; } = string.Empty;

    [StringLength(20)]
    public string StatusBayar { get; set; } = "Paid";

    [StringLength(255)]
    public string? BuktiFilePath { get; set; }

    [StringLength(100)]
    public string? DibuatOleh { get; set; }
    public DateTime DibuatTanggal { get; set; } = DateTime.Now;

    [StringLength(100)]
    public string? DiubahOleh { get; set; }
    public DateTime? DiubahTanggal { get; set; }

    // Navigation
    [ForeignKey(nameof(PoId))]
    public TrPOHdr? POHdr { get; set; }

    [ForeignKey(nameof(VendorId))]
    public MSVendor? Vendor { get; set; }
}
