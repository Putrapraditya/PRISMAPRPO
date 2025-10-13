using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PRPO.Core.Entities
{
    [Table("MsJadwalHdr")]
    [Index(nameof(NomorJadwal), IsUnique = true)]
    public class MsJadwalHdr
    {
        [Key]
        public Guid Id { get; set; }

        [Required, StringLength(150)]
        public string NamaProyek { get; set; } = string.Empty;

        [Required, StringLength(40)]
        public string NomorJadwal { get; set; } = string.Empty;

        [StringLength(50)]
        public string? SiteManagerId { get; set; }

        [StringLength(150)]
        public string? SiteManagerName { get; set; }

        public int? Tahap { get; set; }

        [StringLength(20)]
        public string? SkemaPembayaran { get; set; }


        [StringLength(300)]
        public string? UraianGlobal { get; set; }


        [Column(TypeName = "decimal(18,2)")]
        public decimal? GlobalBobot { get; set; }

        [Column(TypeName = "date")]
        public DateTime? TglMulai { get; set; }

        [StringLength(50)]
        public string? Kategori { get; set; }
        public string? NoProyek { get; set; }


        [Column(TypeName = "date")]
        public DateTime? TglSelesai { get; set; }

        public int? JumlahHari { get; set; }

        [StringLength(100)]
        public string? DibuatOleh { get; set; }

        public DateTime WaktuDibuat { get; set; } = DateTime.UtcNow;

        [InverseProperty(nameof(MsJadwalDtl.JadwalHdr))]
        public ICollection<MsJadwalDtl> Details { get; set; } = new List<MsJadwalDtl>();
    }

    [Table("MsJadwalDtl")]
    [Index(nameof(JadwalHdrId))]
    [Index(nameof(JadwalHdrId), nameof(TermIndex), nameof(ItemIndex))]
    [Index(nameof(NoRabId))]
    [Index(nameof(RabDetailId))]
    public class MsJadwalDtl
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid JadwalHdrId { get; set; }

        [ForeignKey(nameof(JadwalHdrId))]
        public MsJadwalHdr? JadwalHdr { get; set; }

        public int TermIndex { get; set; } = 0;
        public int ItemIndex { get; set; } = 0;


        public Guid? TerminId { get; set; }

        /// <summary>
        /// Bobot per-termin (0..100). Nullable jika tidak dipakai (mis. borongan).
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? Bobot { get; set; }

        /// <summary>
        /// RAB yang dipilih pada baris termin (digunakan baik Termin maupun Borongan)
        /// </summary>
        public Guid? NoRabId { get; set; }

        /// <summary>
        /// Hasil breakdown dari RAB (item pekerjaan)
        /// </summary>
        public Guid? RabDetailId { get; set; }

        [StringLength(200)]
        public string? NamaPekerjaan { get; set; }

        public int? Hari { get; set; }

        [Column(TypeName = "date")]
        public DateTime? StartDate { get; set; }

        [Column(TypeName = "date")]
        public DateTime? EndDate { get; set; }


        [Column(TypeName = "decimal(18,2)")]
        public decimal? ItemBobot { get; set; }

        [ForeignKey("NoRabId")]
        public virtual Rab? rabhdr { get; set; }

        [ForeignKey("RabDetailId")]
        public virtual RabDetail? RabDetail { get; set; }
    }

    [Table("SpkDailyReview")]
    public class SpkDailyReview
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SpkHdrId { get; set; }
        public Guid JadwalDtlId { get; set; }
        public DateTime ReportDate { get; set; }   // Tanggal laporan
        public bool IsMatch { get; set; }          // true=sesuai, false=tidak
        public string? Note { get; set; }
        public Guid? SanggahanFileId { get; set; } // FileAttachment.Id
        public string? CreatedBy { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.Now;
    }

}
