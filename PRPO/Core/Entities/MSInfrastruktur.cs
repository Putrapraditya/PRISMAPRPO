using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MSInfrastruktur")]
    public class MSInfrastruktur
    {
        [Key]
        public Guid Id { get; set; }
        public string? KodeBarang { get; set; }

        public string? KodeCoa { get; set; }
        public string? KodeProyek { get; set; }


        [Required(ErrorMessage = "Nama Barang wajib diisi.")]
        [StringLength(200, ErrorMessage = "Nama Barang Terlalu Panjang.")]
        public string NamaBarang { get; set; }

        [Required(ErrorMessage = "Group wajib dipilih.")]
        public string GroupId { get; set; }

        [Required(ErrorMessage = "Satuan wajib dipilih.")]
        public string SatuanId { get; set; }

        [Required(ErrorMessage = "Tipe wajib dipilih.")]
        public string TipeId { get; set; }

        [Required(ErrorMessage = "Merk wajib dipilih.")]
        public string MerkId { get; set; }

        [Required(ErrorMessage = "Harga Satuan  wajib diisi.")]
        public decimal HargaSatuan { get; set; }

        public bool? IsActive { get; set; }
        public string? Jenis { get; set; }

        public string? gambarInfrastruktur { get; set; } = null!;

        public string? DibuatOleh { get; set; }

        public DateTime? WaktuDibuat { get; set; }

        public string? DiubahOleh { get; set; }

        public DateTime? WaktuDiubah { get; set; }
    }

    [Table("MSInfrastruktursaldo")]
    public class MSInfrastruktursaldo
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid MsInfraId { get; set; }

        [StringLength(20)]
        public string? NoDokumen { get; set; }

        [StringLength(5)]
        public string? Act { get; set; }

        public int? SaldoAwal { get; set; }

        public int? JmlTerima { get; set; }

        public int? JmlPakai { get; set; }

        public int? SaldoAkhir { get; set; }

        [StringLength(50)]
        public string? UserPenerima { get; set; }

        [StringLength(50)]
        public string? UserPemakai { get; set; }

        public DateTime? WaktuPerubahan { get; set; }
    }
}
