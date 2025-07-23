using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MsKaryawan")]
    public class MsKaryawan
    {
        [Key]
        public string NIK { get; set; }

        public string? Nama { get; set; }
        public string? KdSex { get; set; }
        public string? Alamat { get; set; }
        public string? RT { get; set; }
        public string? RW { get; set; }
        public string? KdKel { get; set; }
        public string? KdKec { get; set; }
        public string? KdKota { get; set; }
        public string? KdPos { get; set; }
        public string? NoKTP { get; set; }
        public string? NoHp { get; set; }
        public string? TempatLahir { get; set; }
        public DateTime? TglLahir { get; set; }
        public string? Agama { get; set; }
        public string? StatusKawin { get; set; }
        public string KodePerusahaan { get; set; } = null!;
        public string KodeCabang { get; set; } = null!;
        public int? KdDivisi { get; set; }
        public int? KdJabatan { get; set; }
        public string? StatusKaryawan { get; set; }
        public string? StatusPajak { get; set; }
        public string? NoNPWP { get; set; }
        public DateTime? TglNPWP { get; set; }
        public string? KdBank { get; set; }
        public string? AtasNama { get; set; }
        public string? NoRek { get; set; }
        public DateTime? TglMasuk { get; set; }
        public DateTime? TglKeluar { get; set; }
        public bool? bAktif { get; set; }
        public string? DibuatOleh { get; set; }
        public DateTime? DibuatTanggal { get; set; }
        public string? DiubahOleh { get; set; }
        public DateTime? DiubahTanggal { get; set; }
    }
}
