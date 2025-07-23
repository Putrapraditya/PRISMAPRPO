using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table ("FileAttachment")]
    public class FileAttachment
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string OriginalName { get; set; }

        [Required]
        [MaxLength(255)]
        public string StoredName { get; set; }

        [MaxLength(500)]
        public string UploadPath { get; set; }

        public long Size { get; set; }

        public string SessionId { get; set; }


        [MaxLength(100)]
        public string MimeType { get; set; }

        public DateTime UploadedAt { get; set; }
    }
}
