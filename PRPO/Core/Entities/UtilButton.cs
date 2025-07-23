using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("UtilButton")]
    public class UtilButton
    {
        [Key]
    public string ButtonID { get; set; } = Guid.NewGuid().ToString();
        public string MenuID { get; set; } = null!;
        public string ButtonName { get; set; } = null!;
        public string? ButtonIcon { get; set; }
        public string ButtonStyle { get; set; } = null!;
        public string ActionType { get; set; } = null!;
        public string? Description { get; set; }
        public bool IsEnabled { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? CreatedBy { get; set; } = null!;
        public DateTime? ModifiedDate { get; set; }
        public string? ModifiedBy { get; set; }
    }
}
