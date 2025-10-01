using PRPO.Core.Entities;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("TrPemakaianBarangHdr")]
public class TrPemakaianBarangHdr
{
    [Key]
    public Guid Id { get; set; }

    [Required, StringLength(30)]
    public string NoPB { get; set; } = default!;

    [Required, StringLength(50)]
    public string KodeProyek { get; set; } = default!;   // FK ke MsProyek.KodeProyek

    [Required]
    public Guid NoRabId { get; set; }

    public DateTime TanggalPemakaian { get; set; }

    [Required, StringLength(50)]
    public string NamaMandorPenerima { get; set; } = default!;

    [Required, StringLength(5)]
    public string TipePemakaian { get; set; } = default!;

    public int? Tahap { get; set; }
    public Guid? KategoriId { get; set; }
    public Guid? BlokId { get; set; }

    [StringLength(500)]
    public string? Keterangan { get; set; }

    public Guid? BuktiSerahTerimaId { get; set; }
    public Guid? SelfieIdCardId { get; set; }
    public Guid? FotoMaterialId { get; set; }
    public Guid? FotoLainnyaId { get; set; }

    [StringLength(5)]
    public string? Status { get; set; }

    [Required, StringLength(100)]
    public string DibuatOleh { get; set; } = default!;
    public DateTime DibuatTanggal { get; set; }

    [StringLength(100)] public string? DiubahOleh { get; set; }
    public DateTime? DiubahTanggal { get; set; }

    public int? Approval { get; set; }
    [StringLength(100)] public string? NamaApproval { get; set; }
    public DateTime? WaktuApproval { get; set; }
    [StringLength(100)] public string? NamaReject { get; set; }
    public string? KeteranganReject { get; set; }
    public DateTime? WaktuReject { get; set; }
    [StringLength(100)] public string? NamaRevision { get; set; }
    public string? KeteranganRevision { get; set; }
    public DateTime? WaktuRevision { get; set; }

    [ForeignKey(nameof(NoRabId))]
    public Rab? Rab { get; set; }

    [ForeignKey(nameof(KategoriId))]
    public LookupDetail? Kategori { get; set; }

    [ForeignKey(nameof(BlokId))]
    public LookupDetail? Blok { get; set; }

    [ForeignKey(nameof(BuktiSerahTerimaId))]
    public FileAttachment? BuktiSerahTerima { get; set; }

    [ForeignKey(nameof(SelfieIdCardId))]
    public FileAttachment? SelfieIdCard { get; set; }

    [ForeignKey(nameof(FotoMaterialId))]
    public FileAttachment? FotoMaterial { get; set; }

    [ForeignKey(nameof(FotoLainnyaId))]
    public FileAttachment? FotoLainnya { get; set; }

    // Ganti nama nav property + perbaiki ForeignKey → menunjuk ke properti KodeProyek
    [ForeignKey(nameof(KodeProyek))]
    public MsProyek? Proyek { get; set; }
}

[Table("trpemakaianbarangDtl")]
public class TrPemakaianBarangDtl
{
    [Key]
    public Guid Id { get; set; }

    [Required]
    public Guid PBHdrId { get; set; }

    [Required]
    public Guid MaterialId { get; set; }

    [Required]
    public int Kuantitas { get; set; }

    [ForeignKey("PBHdrId")]
    public TrPemakaianBarangHdr? PemakaianBarangHdr { get; set; }

}
