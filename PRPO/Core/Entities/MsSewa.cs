using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;


namespace PRPO.Core.Entities
{
    [Table("MSSewa")]
    public class MsSewa
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();
        public string? kodeItem { get; set; }


        public string? KodeCoa { get; set; }

        [Required(ErrorMessage = "Nama Item wajib diisi.")]
        [StringLength(200, ErrorMessage = "Nama Item Terlalu Panjang.")]
        public string namaItem { get; set; }

        [Required(ErrorMessage = "Group wajib diisi.")]
        public string GroupId { get; set; }

        [Required(ErrorMessage = "Satuan wajib diisi.")]
        public string SatuanId { get; set; }

        [Required(ErrorMessage = "Harga Satuan wajib diisi.")]
        public decimal HargaSatuan { get; set; }


        public string? DibuatOleh { get; set; }

        public DateTime? WaktuDibuat { get; set; }


        public string? DiubahOleh { get; set; }

        public DateTime? WaktuDiubah { get; set; }

        public bool? IsActive { get; set; }

        public string? gambarSewa { get; set; } = null!;





    }
}
