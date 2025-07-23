using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilGroupButtonPermission")]
    public class UtilGroupButtonPermission
    {
        [Key]
        public int PermissionID { get; set; }
        public string GroupID { get; set; } = null!;
        public string ButtonID { get; set; } = null!;

        public bool IsAllowed { get; set; }

        public DateTime LastModified { get; set; }

        public string ModifiedBy { get; set; } = null!;

        [ForeignKey("ButtonID")]
        public UtilButton? Button { get; set; }

        [ForeignKey("GroupID")]
        public UtilGroupUser? Group { get; set; }

    }
}
