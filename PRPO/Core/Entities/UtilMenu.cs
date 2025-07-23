using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilMenu")]
    public class UtilMenu
    {
        [Key]
        public string KodeMenu { get; set; } = null!;
        public string? JudulMenu { get; set; }
        public bool bHeader { get; set; } = false;
        public bool bTampil { get; set; } = false;
        public bool bPemisah { get; set; } = false;
        public int? LevelMenu { get; set; }
        public string? ParentMenu { get; set; }
        public int? UrutanMenu { get; set; }
        public bool bLock { get; set; } = false;

        public virtual UtilMenuControl? MenuControl { get; set; }

    }
}
