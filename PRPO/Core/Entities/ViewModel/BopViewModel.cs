public class BOPPdfViewModel
{
    // Header Information
    public string NomorBOP { get; set; }
    public string KategoriBOP { get; set; }
    public string NomorRAB { get; set; }
    public string NamaProyek { get; set; }
    public DateTime Tanggal { get; set; }
    public string Sitemanager { get; set; }
    public string NorekSM { get; set; }
    public string BankCode { get; set; }
    public string BankName { get; set; }
    public string TipeRAB { get; set; }
    public string KategoriRab { get; set; }
    public string UraianPekerjaan { get; set; }
    public string Tahap { get; set; }
    public string TipeUnit { get; set; }
    public string Terbilang { get; set; }
    public decimal TotalHarga { get; set; }
    public string DibuatOleh { get; set; }
    public string Mengetahui { get; set; }
    public string LogoPath { get; set; } = "wwwroot/Image/Logo.jpg";
    public string? QRcode { get; set; }         // path file QR (opsional)
    public byte[]? QRcodeBytes { get; set; }      // Material Items
    public List<DetailBOPPdfViewModel> DetailBOP { get; set; }

}

public class DetailBOPPdfViewModel
{
    public string Material { get; set; }
    public string Item { get; set; }
    public int Kuantitas { get; set; }
    public string Satuan { get; set; }
    public decimal HargaSatuan { get; set; }
    public string Diskon { get; set; }
    public decimal HargaDiskon { get; set; }
    public string PPN { get; set; }
    public decimal HargaPPN { get; set; }
    public decimal Total { get; set; }


    // Format properties for PDF
    public string HargaSatuanFormatted => HargaSatuan.ToString("N0");
    public string HargaPPnFormatted => HargaPPN.ToString("N0");
    public string HargaDiskonFormatted => HargaDiskon.ToString("N0");
    public string TotalFormatted => Total.ToString("N0");
}