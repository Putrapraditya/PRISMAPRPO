using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MsLookupDtl")]
    public class LookupDetail
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Kode { get; set; } = null!;
        public string KodeLookup { get; set; } = null!;
        public short? NoUrut { get; set; }
        public string NilaiLookup { get; set; } = null!;
        public string? NilaiLookup2 { get; set; } = null!;
        public string? NilaiLookup3 { get; set; } = null!;
        public string? NilaiLookup4 { get; set; } = null!;

        [Required(ErrorMessage = "wajib diisi.")]
        [StringLength(200, ErrorMessage = " Terlalu Panjang.")]
        public string DisplayLookup { get; set; }
        public bool? IsActive { get; set; }
    }

    [Table("MsLookupHdr")]
    public class LookupHeader
    {
        [Key]
        public string Kode { get; set; } = null!;
        public string Keterangan { get; set; } = null!;
        public bool? bLock { get; set; }
    }
}
