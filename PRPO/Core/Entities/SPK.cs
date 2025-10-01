using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PRPO.Core.Entities
{
    [Table("SpkHdr")]
    [Index(nameof(Nomor), IsUnique = true)]
    public class SpkHdr
    {
        [Key]
        public Guid Id { get; set; }

        // ===== Informasi Umum =====
        [Required, StringLength(40)]
        public string Nomor { get; set; } = "";

        [Required, StringLength(20)]
        public string PengajuanSpk { get; set; } = "unit";

        [Column(TypeName = "date")]
        public DateTime? TanggalSpk { get; set; }

        public Guid? JadwalHdrId { get; set; }
        [StringLength(40)]
        public string? KodeJadwal { get; set; }
        public string? KodeProyek { get; set; }
        public string? NoBpay { get; set; }
        public string? BpayNotransaksi { get; set; }

        [StringLength(150)]
        public string? SiteManagerName { get; set; }
        [Required, StringLength(150)]
        public string? Kontraktor { get; set; }

        [Column(TypeName = "date")]
        public DateTime? TglMulai { get; set; }
        [Column(TypeName = "date")]
        public DateTime? TglSelesai { get; set; }

        public Guid? RabHdrId { get; set; }
        public Guid? RabDetailId { get; set; }

        [StringLength(50)]
        public string? RabNomor { get; set; }
        [StringLength(200)]
        public string? JenisPekerjaan { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Kuantitas { get; set; }
        [StringLength(30)]
        public string? Satuan { get; set; }
        public int? Tahap { get; set; }

        [Column("HargaSatuan", TypeName = "decimal(18,2)")]
        public decimal? HargaSatuan { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalHarga { get; set; }

        [StringLength(10)]
        public string? Status { get; set; }
        [StringLength(20)]
        public string? StatusBayar { get; set; }

        [StringLength(400)]
        public string? MappingFilePath { get; set; }
        [StringLength(400)]
        public string? BuktiFilePath { get; set; }
       public DateTime? BuktiUploadTime { get; set; } // NEW
        [StringLength(300)] public string? BuktiKeterangan { get; set; } // NEW

        [StringLength(100)]
        public string? DibuatOleh { get; set; }
        public DateTime WaktuDibuat { get; set; } = DateTime.UtcNow;

        // ===== Tambahan Kolom Baru =====
        [StringLength(100)]
        public string? DieditOleh { get; set; }
        public DateTime? DieditTanggal { get; set; }

        public int? Approval { get; set; }

        [StringLength(100)]
        public string? NamaApproval { get; set; }
        public DateTime? WaktuApproval { get; set; }

        [StringLength(100)]
        public string? NamaReject { get; set; }
        public string? KeteranganReject { get; set; }
        public DateTime? WaktuReject { get; set; }

        [StringLength(100)]
        public string? NamaRevision { get; set; }
        public string? KeteranganRevision { get; set; }
        public DateTime? WaktuRevision { get; set; }
    }


    [Table("TrSpkDtl")]
    [Index(nameof(SpkHdrId))]
    [Index(nameof(BlockLookupId))]
    [Index(nameof(UnitLookupId))]
    public class TrSpkDtl
    {
        [Key] public Guid Id { get; set; }

        [Required] public Guid SpkHdrId { get; set; }             // FK -> SpkHdr.Id

        public Guid? BlockLookupId { get; set; }                   // FK -> LookupDetail.Id (SPKBK)
        public Guid? UnitLookupId { get; set; }                   // FK -> LookupDetail.Id (SPKUT)

        [StringLength(200)] public string? BlockText { get; set; } // cache DisplayLookup
        [StringLength(200)] public string? UnitText { get; set; } // cache DisplayLookup

        [Column(TypeName = "decimal(18,2)")] public decimal? Kuantitas { get; set; }
        [StringLength(30)] public string? Satuan { get; set; }

        [StringLength(100)] public string? DibuatOleh { get; set; }
        public DateTime WaktuDibuat { get; set; } = DateTime.UtcNow;
    }

    [Table("SpkDailyReport")]
    public class SpkDailyReport
    {
        public Guid Id { get; set; }
        public Guid SpkHdrId { get; set; }
        public DateTime ReportDate { get; set; }
        public Guid? TerminDtlId { get; set; }
        public bool IsUnit { get; set; }

        public int? UnitTotal { get; set; }
        public int? UnitDone { get; set; }
        public decimal? QtyTotal { get; set; }
        public decimal? QtyDone { get; set; }
        public decimal? WeightPct { get; set; }

        public string? SelectedInfraIdsJson { get; set; }
        public string? ToolsJson { get; set; }
        public string? Note { get; set; }
        public string? Weather { get; set; }  // "Cerah" | "Mendung" | "Hujan"

        // ⬇️ data kontraktor & subkontraktor
        public int? ContractorTotal { get; set; }
        public int? KepalaTukangTotal { get; set; }
        public int? TukangTotal { get; set; }
        public int? KenekTotal { get; set; }

        public int? SubPlafonTotal { get; set; }
        public int? SubListrikTotal { get; set; }
        public int? SubAtapTotal { get; set; }
        public int? SubKusenKayuTotal { get; set; }
        public int? SubKusenAluminiumTotal { get; set; }

        public string? AttachmentIdsJson { get; set; }
        public string? DokKeterangan { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

}
