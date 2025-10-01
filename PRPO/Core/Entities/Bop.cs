using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("trBOPHdr")]
    public class BOPHdr
    {
        [Key]
        public Guid Id { get; set; }

        [StringLength(20)]
        public string? NoBOP { get; set; }

        [StringLength(15)]
        public string? KodeProyek { get; set; }

        public Guid? RABId { get; set; }

        public Guid? BOPKategori { get; set; }

        [StringLength(50)]
        public string? Nama_Pengaju { get; set; }

        [StringLength(16)]
        public string? NoRek_Pengaju { get; set; }

        [StringLength(100)]
        public string? ImageID { get; set; }

        public string? SessionId { get; set; }

        public string? NoBpay { get; set; }
        public string? BpayNotransaksi { get; set; }

        [StringLength(5)]
        public string? Status { get; set; }

        [StringLength(50)]
        public string? DibuatOleh { get; set; }

        public DateTime? DibuatTanggal { get; set; }

        [StringLength(50)]
        public string? DieditOleh { get; set; }

        public DateTime? DieditTanggal { get; set; }

        public int? Approval { get; set; }

        public int? Approval2 { get; set; }

        [StringLength(50)]
        public string? NamaApproval { get; set; }

        public DateTime? WaktuApproval { get; set; }

        [StringLength(50)]
        public string? NamaReject { get; set; }

        public string? KeteranganReject { get; set; }

        public DateTime? WaktuReject { get; set; }

        [StringLength(50)]
        public string? NamaRevision { get; set; }

        public string? KeteranganRevision { get; set; }

        public DateTime? WaktuRevision { get; set; }

        [StringLength(50)]
        public string? NamaApproval2 { get; set; }

        public DateTime? WaktuApproval2 { get; set; }

        [StringLength(50)]
        public string? NamaReject2 { get; set; }

        public string? KeteranganReject2 { get; set; }

        public DateTime? WaktuReject2 { get; set; }

        [StringLength(50)]
        public string? NamaRevision2 { get; set; }

        public string? KeteranganRevision2 { get; set; }

        public DateTime? WaktuRevision2 { get; set; }

        [ForeignKey("RABId")]
        public virtual Rab? RAB { get; set; }

        [ForeignKey("BOPKategori")]
        public virtual LookupDetail? BOPKategoriNavigation { get; set; }

 

    }

    [Table("trBOPDtl")]
    public class BOPDtl
    {
        [Key]
        public Guid Id { get; set; }

        public Guid? BOPId { get; set; }

        [StringLength(3)]
        public Guid? Uraian_Material { get; set; }

        [StringLength(200)]
        public string? Item { get; set; }

        public int? Kuantitas { get; set; }

        [StringLength(10)]
        public string? Satuan { get; set; }

        public decimal? HargaSatuan { get; set; }

        public int? Diskon { get; set; }

        public int? PPN { get; set; }

        public decimal? Total { get; set; }

        [ForeignKey("BOPId")]
        public virtual BOPHdr? BOP { get; set; }

        [ForeignKey("Uraian_Material")]
        public virtual RabDetail? Rabdetail { get; set; }
    }
}
