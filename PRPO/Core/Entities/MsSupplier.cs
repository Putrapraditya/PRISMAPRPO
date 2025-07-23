using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MsSupplierHdr")]
    public class MsSupplier
    {
        [Key]
        public string KodeSupplier { get; set; } = null!;
        public string NamaSupplier { get; set; } = null!;
        public string? KodeBisnisGroup { get; set; }
        public string Alamat { get; set; } = null!;
        public string KodeKota { get; set; } = null!;
        public string KodePos { get; set; } = null!;
        public string Telepon1 { get; set; } = null!;
        public string Telepon2 { get; set; } = null!;
        public string Fax { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string Website { get; set; } = null!;
        public string TipeNPWP { get; set; } = null!;
        public string NoNPWPPPN { get; set; } = null!;
        public string NamaNPWPPPN { get; set; } = null!;
        public string AlamatNPWPPPN { get; set; } = null!;
        public string NoNPWPPPh { get; set; } = null!;
        public string NamaNPWPPPh { get; set; } = null!;
        public string AlamatNPWPPPh { get; set; } = null!;
        public string NomorKTP { get; set; } = null!;
        public string KodeTOP { get; set; } = null!;
        public string NamaBank { get; set; } = null!;
        public string AtasNamaBank { get; set; } = null!;
        public string NoRekening { get; set; } = null!;
        public string Keterangan { get; set; } = null!;
        public bool? bLock { get; set; }
        public bool? bAktif { get; set; }
        public string DibuatOleh { get; set; } = null!;
        public DateTime? DibuatTanggal { get; set; }
        public string DiubahOleh { get; set; } = null!;
        public DateTime? DiubahTanggal { get; set; }
    }
}
