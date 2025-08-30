using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MsJadwalHdr")]
    public class MsJadwalHdr
    {
        [Key] public Guid Id { get; set; }

        [Required, StringLength(150)]
        public string NamaProyek { get; set; } = string.Empty;

        [Required, StringLength(40)]
        public string NomorJadwal { get; set; } = string.Empty;

        [StringLength(50)]
        public string? SiteManagerId { get; set; }

        [StringLength(150)]
        public string? SiteManagerName { get; set; }

        public int? Tahap { get; set; }
        public DateTime? TglMulai { get; set; }
        public DateTime? TglSelesai { get; set; }
        public int? JumlahHari { get; set; }

        [StringLength(100)]
        public string? DibuatOleh { get; set; }

        public DateTime WaktuDibuat { get; set; } = DateTime.UtcNow;

        public ICollection<MsJadwalDtl> Details { get; set; } = new List<MsJadwalDtl>();
    }

    [Table("MsJadwalDtl")]
    public class MsJadwalDtl
    {
        [Key] public Guid Id { get; set; }

        [Required]
        public Guid JadwalHdrId { get; set; }

        [ForeignKey(nameof(JadwalHdrId))]
        public MsJadwalHdr? JadwalHdr { get; set; }

        // info grouping
        public int TermIndex { get; set; }  // 0-based
        public int ItemIndex { get; set; }  // 0-based

        // data dari "Row: middle fields" di term
        public Guid? TerminId { get; set; }
        public decimal? Bobot { get; set; }
        public Guid? NoRabId { get; set; }

        // data dari item di dalam term
        public Guid? RabDetailId { get; set; }

        [StringLength(200)]
        public string? NamaPekerjaan { get; set; }

        public int? Hari { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}
