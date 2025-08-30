using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

public class PemakaianBarangCreateVM
{
    [Required]
    public Guid NoRabId { get; set; }

    // Pakai DateTime langsung; form input type="date" akan bind yyyy-MM-dd dengan aman
    [Required, DataType(DataType.Date)]
    public DateTime TanggalPemakaian { get; set; }

    // Mandor dipilih sebagai GUID; nanti disimpan sebagai string (kolom VARCHAR)
    public string? NamaMandorPenerima { get; set; }

    // Simpan kode 5 huruf (UNIT/INFRA/PERS/OPER/FASUM/FASOS)
    [MaxLength(5)]
    public string? TipePemakaianCode { get; set; }

    public int? Tahap { get; set; }
    public Guid? KategoriId { get; set; }
    public Guid? BlokId { get; set; }
    public string? Keterangan { get; set; }

    // Uploads
    public IFormFile? BuktiSerahTerima { get; set; }
    public IFormFile? SelfieIdCard { get; set; }
    public IFormFile? FotoMaterial { get; set; }
    public IFormFile? FotoLainnya { get; set; }
}
