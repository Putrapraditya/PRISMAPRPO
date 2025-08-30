using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("TrTandaTerimaBarangHdr")]
    public class TrTTBHdr
    {
        [Key]
        public Guid Id { get; set; }

        [Required, MaxLength(20)]
        public string NoTTB { get; set; } = default!; 

        [Required, MaxLength(15)]
        public string KodeProyek { get; set; } = default!;

        [Column(TypeName = "date")]
        public DateTime? TanggalTTB { get; set; }

      
        [Column(TypeName = "varchar(max)")]
        public string? Keterangan { get; set; }

        public Guid? NoPO { get; set; }

        public int? JumlahMaterialOrder { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalHargaMaterialOrder { get; set; }

        public int? JumlahMaterialDiterima { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? TotalHargaMaterialDiterima { get; set; }

        [MaxLength(100)]
        public string? ImageSuratJalan { get; set; }

        [MaxLength(100)]
        public string? ImageFotoMaterial { get; set; }

        [MaxLength(100)]
        public string? ImagePenempatanMaterial { get; set; }

        [MaxLength(100)]
        public string? ImageFotoLainnya { get; set; }

        [MaxLength(20)]
        public string? DibuatOleh { get; set; }

        public DateTime? DibuatTanggal { get; set; }

        [MaxLength(20)]
        public string? DieditOleh { get; set; }

        public DateTime? DieditTanggal { get; set; }

        public string? Status { get; set; }

        public int? Approval { get; set; } 

        [MaxLength(50)]
        public string? NamaApproval { get; set; }

        public DateTime? WaktuApproval { get; set; }

        [MaxLength(50)]
        public string? NamaReject { get; set; }

        // Di SQL Server 'text' deprecated; jika tetap pakai:
        [Column(TypeName = "text")]
        public string? KeteranganReject { get; set; }

        public DateTime? WaktuReject { get; set; }

        [MaxLength(50)]
        public string? NamaRevision { get; set; }

        [Column(TypeName = "text")]
        public string? KeteranganRevision { get; set; }

        public DateTime? WaktuRevision { get; set; }

        [ForeignKey("NoPO")]
        public TrPOHdr? TrPOHdr { get; set; }

    }



    [Table("TrTandaTerimaBarangDtl")]
    public class TrTTBDtl
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid NoTTB { get; set; }   // = TrTTBHdr.Id

        [Required]
        public Guid PODtlId { get; set; } // = TrPODtl.Id

        [Required]
        [Range(1, int.MaxValue, ErrorMessage = "JumlahDiterima harus > 0")]
        public int JumlahDiterima { get; set; }

        public string? Keterangan { get; set; }

        [ForeignKey(nameof(NoTTB))]
        public virtual TrTTBHdr? TrTTBHdr { get; set; }

        [ForeignKey(nameof(PODtlId))]
        public virtual TrPODtl? TrPODtl { get; set; }
    }
}
