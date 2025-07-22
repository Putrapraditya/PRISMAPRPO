using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Entities
{
    [Table("UtilGroupMenu")]
    public class UtilGroupMenu
    {
        public string KodeGroup { get; set; } = null!;
        public string KodeMenu { get; set; } = null!;
        public bool bView { get; set; }

    }
}
