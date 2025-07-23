using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilMenuControl")]
    public class UtilMenuControl
    {
        [Key]
        public string KodeMenu { get; set; } = null!;
        public string? NamaAssembly { get; set; }
        public string? NamaClass { get; set; }

        public virtual UtilMenu? Menu { get; set; }

    }
}
