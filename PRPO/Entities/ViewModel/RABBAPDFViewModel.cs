public class BeritaAcaraPdfViewModel
{
    // Header Information
    public string NomorBA { get; set; }
    public string KategoriBA { get; set; }
    public string NamaProyek { get; set; }
    public string SiteManager { get; set; }
    public string Logistik { get; set; }
    public DateTime Tanggal { get; set; }
    public string Kronologi { get; set; }

    // Material Items
    public List<MaterialPdfViewModel> Materials { get; set; }

    // Footer Information
    public string Terbilang { get; set; }
    public decimal TotalHarga { get; set; }
    public string DibuatOleh { get; set; }
    public string Mengetahui { get; set; }

    // Additional Properties for PDF Layout
    public string LogoPath { get; set; } = "wwwroot/Image/Logo.jpg";
    public DateTime TanggalCetak { get; set; } = DateTime.Now;
}

public class MaterialPdfViewModel
{
    public string NamaMaterial { get; set; }
    public int Kuantitas { get; set; }
    public string Satuan { get; set; }
    public decimal HargaSatuan { get; set; }
    public decimal HargaAktual { get; set; }
    public decimal Total { get; set; }
    public string Gambar1 { get; set; }  // Menyimpan path fisik lengkap
    public string Gambar2 { get; set; }  // Menyimpan path fisik lengkap

    // Format properties for PDF
    public string HargaSatuanFormatted => HargaSatuan.ToString("N0");
    public string HargaAktualFormatted => HargaAktual.ToString("N0");
    public string TotalFormatted => Total.ToString("N0");
}