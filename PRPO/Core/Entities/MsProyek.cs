using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MSProyek")]
    public class MsProyek
    {
        [Key]
        public string KodeProyek { get; set; } = null!;

        public string NamaProyek { get; set; } = null!;
        public string NamaPemilik { get; set; } = null!;
        public string NamaGudang { get; set; } = null!;
        public string Alamat { get; set; } = null!;
        public string Kecamatan { get; set; } = null!;
        public string Kota { get; set; } = null!;
        public string Provinsi { get; set; } = null!;
        public string KodePos { get; set; } = null!;
        public string Lantitude { get; set; } = null!;
        public string Longtitute { get; set; } = null!;
        public string LuasTanah { get; set; } = null!;
        public string LuasBangunan { get; set; } = null!;
        public string? Denah { get; set; } = null!;
        public string? Logo { get; set; } = null!;
        public string Status { get; set; } = null!;

        public DateTime? WaktuDibuat { get; set; }
        public string? DibuatOleh { get; set; } = null!;

        public DateTime? WaktuDiEdit { get; set; }
        public string? DiubahOleh { get; set; }
    }
}
