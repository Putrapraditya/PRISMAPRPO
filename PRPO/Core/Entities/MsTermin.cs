using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore.Metadata.Internal;

namespace PRPO.Core.Entities
{
    [Table("MsTerminHdr")]
    public class MsTerminHdr
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [StringLength(50)]
        public string? Kode { get; set; }

        [Required]
        [StringLength(100)]
        public string NamaTermin { get; set; } = string.Empty;
        public int? JumlahTermin { get; set; }  // Nullable karena tidak ada NOT NULL di SQL

        [StringLength(100)]
        public string? DibuatOleh { get; set; }     // Nullable di SQL

        public DateTime? WaktuDibuat { get; set; }  // Nullable di SQL

        [StringLength(100)]
        public string? DieditOleh { get; set; }     // Nullable di SQL

        public DateTime? WaktuDiedit { get; set; }  // Nullable di SQL

        [StringLength(50)]
        public string? Status { get; set; }         // Nullable di SQL

        // Navigation property
        public ICollection<MsTerminDtl> TerminDtls { get; set; } = new List<MsTerminDtl>();
    }
    [Table("MsTerminDtl")]
    public class MsTerminDtl
    {
        [Key]
        public Guid Id { get; set; }
        [ForeignKey("TerminHdr")]
        public Guid IdTerminHdr { get; set; }
        public string NoTermin { get; set; } = null!;
        public int PersenTermin { get; set; }
        public MsTerminHdr TerminHdr { get; set; } = null!;
    }
}
