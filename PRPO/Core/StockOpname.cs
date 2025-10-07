using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("TrStockOpnameDtl")]
    public class TrStockOpnameDtl
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [Column("SohdrId")]
        [ForeignKey(nameof(Header))]   // <-- tempel di properti FK
        public Guid SohdrId { get; set; }

        public TrStockOpnameHdr Header { get; set; } = null!;

        [Required] public Guid MaterialId { get; set; }
        public int StockSystem { get; set; }
        public int StockActual { get; set; }
        public int Selisih { get; set; }
        [Column("SO")]
        public bool So { get; set; }
        public string? Keterangan { get; set; }
        public string? BuktiFisik { get; set; }


    }

    [Table("TrStockOpnameHdr")]
    public class TrStockOpnameHdr
    {
        [Key] public Guid Id { get; set; }
        [Required, StringLength(20)] public string NoSO { get; set; } = string.Empty;
        [Required] public DateTime TglSO { get; set; }
        [Required, StringLength(15)] public string KodeProyek { get; set; } = string.Empty;
        [Required, StringLength(100)] public string SOBA { get; set; } = string.Empty;
        [Required, StringLength(5)] public string Status { get; set; } = "NEW";
        [Required, StringLength(50)] public string DibuatOleh { get; set; } = string.Empty;
        public DateTime? DibuatTanggal { get; set; }
        [StringLength(50)] public string? DieditOleh { get; set; }
        public DateTime? DieditTanggal { get; set; }
        public int? Approval { get; set; }
        [StringLength(50)] public string? NamaApproval { get; set; }
        public DateTime? WaktuApproval { get; set; }
        [StringLength(50)] public string? NamaReject { get; set; }
        public string? KeteranganReject { get; set; }
        public DateTime? WaktuReject { get; set; }
        [StringLength(50)] public string? NamaRevision { get; set; }
        public string? KeteranganRevision { get; set; }
        public DateTime? WaktuRevision { get; set; }

        [InverseProperty(nameof(TrStockOpnameDtl.Header))]  // <-- inverse ke nama navigation di detail
        public ICollection<TrStockOpnameDtl> Details { get; set; } = new List<TrStockOpnameDtl>();
    }


}
