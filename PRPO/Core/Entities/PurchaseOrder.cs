using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace PRPO.Core.Entities;

[Table("trPOHdr")]
public class TrPOHdr
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? NoPO { get; set; }
    public Guid? NoRab { get; set; }
    public Guid? Vendor { get; set; }
    public string? KodeProyek { get; set; }
    public string? NoBpay { get; set; }
    public string? BpayNotransaksi { get; set; }
    public int? PPN { get; set; }
    public decimal? Ongkir { get; set; }
    public int? Sendcount { get; set; }
    public string? Status { get; set; }
    public string? DibuatOleh { get; set; }
    public DateTime? DibuatTanggal { get; set; } = DateTime.Now;
    public string? DieditOleh { get; set; }
    public DateTime? DieditTanggal { get; set; }
    public int? Approval { get; set; }
    public string? NamaApproval { get; set; }
    public DateTime? WaktuApproval { get; set; }
    public string? NamaReject { get; set; }
    public string? KeteranganReject { get; set; }
    public DateTime? WaktuReject { get; set; }
    public string? NamaRevision { get; set; }
    public string? KeteranganRevision { get; set; }
    public DateTime? WaktuRevision { get; set; }
    public int? Approval2 { get; set; }
    public string? NamaApproval2 { get; set; }
    public DateTime? WaktuApproval2 { get; set; }
    public string? NamaReject2 { get; set; }
    public string? KeteranganReject2 { get; set; }
    public DateTime? WaktuReject2 { get; set; }
    public string? NamaRevision2 { get; set; }
    public string? KeteranganRevision2 { get; set; }
    public DateTime? WaktuRevision2 { get; set; }

    [ForeignKey("NoRab")]
    public Rab? Rab { get; set; }

    [ForeignKey("Vendor")]
    public MSVendor? Vendors { get; set; }

    [ForeignKey("KodeProyek")]
    public MsProyek? Proyek { get; set; }

    // >>> Kaitkan ke navigation balik TrPODtl.POHdr
    [InverseProperty(nameof(TrPODtl.POHdr))]
    public ICollection<TrPODtl>? Details { get; set; } = new List<TrPODtl>();
}

[Table("trpodtl")]
public class TrPODtl
{
    [Key]
    public Guid? Id { get; set; } = Guid.NewGuid();

    // Pastikan nama kolom di DB memang 'PODhrId'
    [Column("PODhrId")]
    public Guid? PODhrId { get; set; }

    public Guid? Uraian_Material { get; set; }
    public int? Kuantitas { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? HargaSatuanActual { get; set; }

    public int? Diskon { get; set; }

    // >>> Navigation balik ke header, ikat ke FK PODhrId
    [ForeignKey(nameof(PODhrId))]
    public TrPOHdr? POHdr { get; set; }
}
