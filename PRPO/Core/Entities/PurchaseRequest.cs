using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("trPRHdr")]
    public class trPRHdr
    {
        [Key]
        public Guid Id { get; set; }

        [MaxLength(15)]
        public string NoPR { get; set; }

        public Guid NoRab { get; set; }

        public string Vendor { get; set; }

        [MaxLength(15)]
        public string KodeProyek { get; set; }

        public int? Sendcount { get; set; }

        [MaxLength(5)]
        public string Status { get; set; }

        [MaxLength(100)]
        public string DibuatOleh { get; set; }

        public DateTime DibuatTanggal { get; set; }

        [MaxLength(100)]
        public string? DieditOleh { get; set; }

        public DateTime? DieditTanggal { get; set; }

        public int? Approval { get; set; }

        [MaxLength(50)]
        public string? NamaApproval { get; set; }

        public DateTime? WaktuApproval { get; set; }

        public string? NamaReject { get; set; }

        [MaxLength(100)]
        public string? KeteranganReject { get; set; }

        public DateTime? WaktuReject { get; set; }

        [MaxLength(255)]
        public string? NamaRevision { get; set; }

        [MaxLength(100)]
        public string? KeteranganRevision { get; set; }

        public DateTime? WaktuRevision { get; set; }

        [ForeignKey("NoRab")]
        public Rab? RAB { get; set; }

        // Navigation Property
        public ICollection<trPRDtl>? Details { get; set; }
    }

    [Table("trPRDtl")]
    public class trPRDtl
    {
        [Key]
        public Guid Id { get; set; }

        [ForeignKey(nameof(PRHdr))]
        public Guid PRHdrId { get; set; }

        public Guid Uraian_Material { get; set; }

        public int Kuantitas { get; set; }

        // Jadikan nullable supaya tidak dianggap Required oleh NRT
        public trPRHdr? PRHdr { get; set; }
    }
}
