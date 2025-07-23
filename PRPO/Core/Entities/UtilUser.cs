using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilUser")]
    public class UtilUser
    {
        [Key]
        [StringLength(20)]
        public string KodePemakai { get; set; }

        [StringLength(50)]
        public string NIK { get; set; }

        [StringLength(30)]
        public string NamaPemakai { get; set; }

        [StringLength(15)]
        public string KodeGroup { get; set; }

        [StringLength(5)]
        public string KodePerusahaan { get; set; }

        [StringLength(5)]
        public string KodeCabang { get; set; }

        public int IdDivisi { get; set; }

        [StringLength(200)]
        public string SandiPemakai { get; set; }

        [StringLength(50)]
        public string AlamatEmail { get; set; }
    }
}
