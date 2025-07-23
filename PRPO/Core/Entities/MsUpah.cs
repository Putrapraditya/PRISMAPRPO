using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;


namespace PRPO.Core.Entities
{
    [Table("MsUpah")]
    public class MsUpah
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();
        public string? KodePekerjaan { get; set; }


        public string? KodeCoa { get; set; }

        [Required(ErrorMessage = "Nama Pekerjaan wajib diisi.")]
        [StringLength(200, ErrorMessage = "Nama Barang Terlalu Panjang.")]
        public string NamaPekerjaan { get; set; }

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

        public string? gambarpekerjaan { get; set; } = null!;


    


    }
}
