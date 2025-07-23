using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilGroupUser")]
    public class UtilGroupUser
    {
        [Key]
        public string KodeGroup { get; set; } = null!;
        public string NamaGroup { get; set; } = null!;
        public string? KodeLokasi { get; set; } = null!;
        public bool? bPusat { get; set; }
        public bool? bFilter { get; set; }
        public bool? bConfidential { get; set; }
    }
}
