using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("MSVendor")]
    public class MSVendor
    {
        [Key]
        public Guid Id { get; set; }

        [StringLength(10)]
        public string? NoVendor { get; set; }

        [StringLength(100)]
        public string NameVendor { get; set; }

        [StringLength(20)]
        public string NoTelp { get; set; }

        [StringLength(100)]
        public string Email { get; set; }

        [StringLength(10)]
        public string BankName { get; set; }

        [StringLength(50)]
        public string NoRek { get; set; }

        [StringLength(50)]
        public string NameRek { get; set; }

        [StringLength(100)]
        public string Alamat { get; set; }

        [StringLength(50)]
        public string PIC { get; set; }

        [StringLength(20)]
        public string NoTelpPic { get; set; }

        [StringLength(100)]
        public string EmailPIC { get; set; }

        public bool IsActive { get; set; }

        [StringLength(100)]
        public string? DibuatOleh { get; set; }

        public DateTime? WaktuDibuat { get; set; }

        [StringLength(100)]
        public string? DieditOleh { get; set; }

        public DateTime? WaktuEdit { get; set; }
    }
}
