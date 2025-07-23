using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MsDokumen")]
    public class MsDokumen
    {
        [Key]
        public string KodeDokumen { get; set; } 
        public string KodePerusahaan { get; set; } = null!;
        public string KodeCabang { get; set; } = null!;
        public string KodeDivisi { get; set; } = null!;

        public string? Keterangan { get; set; }

        public string Prefix { get; set; } = null!;
        public string Suffix { get; set; } = null!;
        public int? PanjangNo { get; set; }
        public string ResetBy { get; set; } = null!;

        public bool? bBank { get; set; }
        public string KodeBank { get; set; } = null!;

        public string DibuatOleh { get; set; } = null!;
        public DateTime? DibuatTanggal { get; set; }

        public string DiubahOleh { get; set; } = null!;
        public DateTime? DiubahTanggal { get; set; }
    }
    [Table("MsDokumenDtl")]
    public class MsDokumenDetail
    {
        public string KodeDokumen { get; set; }
        public string KodePerusahaan { get; set; } = null!;
        public string KodeCabang { get; set; } = null!;
        public string KodeDivisi { get; set; } = null!;
        public string Periode { get; set; } = null!;
        public int NoUrut { get; set; }
    }
}
