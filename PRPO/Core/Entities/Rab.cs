using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("trRABHdr")]
    public class Rab
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public string? NoRAB { get; set; }

        public Guid Tipe { get; set; }

        public Guid? Kategori { get; set; }

        public int Tahap { get; set; }

        public string? TipeUnit { get; set; }
        public int? Total_Unit { get; set; }

        public string? Status { get; set; }

        public string? DibuatOleh { get; set; }

        public DateTime DibuatTanggal { get; set; } = DateTime.Now;

        public string? DieditOleh { get; set; }

        public DateTime? DieditTanggal { get; set; } = DateTime.Now;

        public string? KodeProyek { get; set; }

        public int? Approval { get; set; }

        public bool IsDelete { get; set; }


        // approval 1

        public string? NamaApproval { get; set; }

        public DateTime? WaktuApproval { get; set; }

        public string? NamaReject { get; set; }

        public string? KeteranganReject { get; set; }

        public DateTime? WaktuReject { get; set; }

        public string? NamaRevision { get; set; }

        public string? KeteranganRevision { get; set; }

        public DateTime? WaktuRevision { get; set; }

        //approval director

        public int? ApprovalDirector { get; set; }

        public string? NamaApprovalDirector { get; set; }

        public DateTime? WaktuApprovalDirector { get; set; }

        public string? NamaRejectDirector { get; set; }

        public string? KeteranganRejectDirector { get; set; }

        public DateTime? WaktuRejectDirector { get; set; }

        public string? NamaRevisionDirector { get; set; }

        public string? KeteranganRevisionDirector { get; set; }

        public DateTime? WaktuRevisionDirector { get; set; }

        [ForeignKey("Tipe")]
        public virtual LookupDetail? TipeLookup { get; set; }

        [ForeignKey("Kategori")]
        public virtual LookupDetail? KategoriLookup { get; set; }
    }



    [Table("trRABDtl")]
    public class RabDetail
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid Rabhdrid { get; set; }

        [StringLength(200)]
        public string Catatan { get; set; }

        public string Jenis { get; set; }

        [StringLength(6)]
        public string tipe_material { get; set; }

        public Guid Uraian_pekerjaan { get; set; }

        public Guid? Uraian_material { get; set; }

        public int Volume { get; set; }
        public int VolumeActual { get; set; }

        [StringLength(10)]
        public string Satuan { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Harga_Satuan { get; set; }
        [Column(TypeName = "decimal(18,2)")]
        public decimal Harga_Satuan_Actual { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Total_Biaya { get; set; }

        public bool Status { get; set; }
         public bool Harga_Satuan_IsEdit { get; set; } = false;
         public bool Volume_IsEdit { get; set; } = false;

        public bool UpdateDetail { get; set; } = false;


        [StringLength(20)]
        public string? DibuatOleh { get; set; }

        public DateTime? WaktuDibuat { get; set; }

        [StringLength(20)]
        public string? DubahOleh { get; set; }

        public DateTime? WaktuDiubah { get; set; }


        [ForeignKey("Uraian_pekerjaan")]
        public MsUpah? UraianPekerjaan { get; set; }

        [ForeignKey("Uraian_material")]
        public MSInfrastruktur? UraianMaterial { get; set; }

        [ForeignKey("Rabhdrid")]
        public Rab? Rab { get; set; }


    }
}