using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities
{
    [Table("trRAB_BAHdr")]
    public class TrRAB_BAHdr
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [StringLength(15)]
        public string? No_BA { get; set; }


        [Required(ErrorMessage = "RAB wajib dipilih.")]
        public Guid No_RAB { get; set; }

        [Required(ErrorMessage = "Nama proyek wajib diisi.")]
        [StringLength(255)]
        public string Nama_proyek { get; set; } = string.Empty;

        [Required(ErrorMessage = "Kategori BA wajib dipilih.")]
        public Guid Keterangan_BA { get; set; }

        [Required(ErrorMessage = "Site Manager wajib diisi.")]
        [StringLength(455)]
        public string Site_Manager { get; set; } = string.Empty;

        [Required(ErrorMessage = "Logistik wajib diisi.")]
        [StringLength(455)]
        public string Logistik { get; set; } = string.Empty;

        [Required(ErrorMessage = "Tanggal Ditemukan wajib diisi.")]
        public DateTime? Tgl_Ditemukan { get; set; }

        [Required(ErrorMessage = "Kronologi wajib diisi.")]
        public string Kronologi { get; set; } = string.Empty;

        [StringLength(5)]
        public string Status { get; set; }

        public bool IsActive { get; set; }

        public int? Approval { get; set; }

        [StringLength(50)]
        public string? NamaApproval { get; set; }

        public DateTime? WaktuApproval { get; set; }

        [StringLength(255)]
        public string? NamaReject { get; set; }

        [StringLength(100)]
        public string? KeteranganReject { get; set; }

        public DateTime? WaktuReject { get; set; }

        [StringLength(100)]
        public string? DibuatOleh { get; set; }

        public DateTime? DibuatTanggal { get; set; }

        [StringLength(100)]
        public string? DieditOleh { get; set; }

        public DateTime? DieditTanggal { get; set; }


        // Navigasi ke entitas Rab
        [ForeignKey(nameof(No_RAB))]
        public virtual Rab Rab { get; set; } 

        [ForeignKey(nameof(Nama_proyek))]
        public virtual MsProyek Proyek { get; set; } 
        
        [ForeignKey(nameof(Keterangan_BA))]
        public virtual LookupDetail KeteranganBA { get; set; }


        }

    [Table("trRAB_BADtl")]
    public class TrRAB_BADtl
    {
        [Key]
        public Guid Id { get; set; }

        [ForeignKey("TrRAB_BAHdr")]
        public Guid IdBA { get; set; }

        public Guid Uraian_material { get; set; }

        public int Volume { get; set; }

        [StringLength(10)]
        public string Satuan { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Harga_Satuan { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Harga_Satuan_baru { get; set; }

        public string Untuk_Pekerjaan { get; set; }

        [StringLength(255)]
        public string Gambar_Satu { get; set; }

        [StringLength(255)]
        public string Gambar_Dua { get; set; }

        // Navigasi ke Header
        public TrRAB_BAHdr? TrRAB_BAHdr { get; set; }


        [ForeignKey(nameof(Uraian_material))]
        public virtual MSInfrastruktur UraianMaterial { get; set; }
    }
}