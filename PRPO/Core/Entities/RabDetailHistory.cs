using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("RabDetailHistory")]
    public class RabDetailHistory
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid RabId { get; set; }

        [StringLength(150)]
        public string? Action { get; set; }

        public DateTime? TanggalSebelum { get; set; }

        public DateTime TanggalPerubahan { get; set; }

        [StringLength(50)]
        public string? DibuatOleh { get; set; }

        public DateTime DibuatTanggal { get; set; }

        [ForeignKey(nameof(RabId))]
        public Rab? Rab { get; set; }

        public ICollection<RabDetailHistoryItem> Items { get; set; } = new List<RabDetailHistoryItem>();
    }

    [Table("RabDetailHistoryItem")]
    public class RabDetailHistoryItem
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid HistoryId { get; set; }

        public int Sequence { get; set; }

        [StringLength(50)]
        public string? Jenis { get; set; }

        [StringLength(300)]
        public string? Pekerjaan { get; set; }

        [StringLength(300)]
        public string? Material { get; set; }

        [StringLength(50)]
        public string? Satuan { get; set; }

        public int VolumeActual { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal HargaSatuanActual { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Total { get; set; }

        [ForeignKey(nameof(HistoryId))]
        public RabDetailHistory? History { get; set; }
    }
}
