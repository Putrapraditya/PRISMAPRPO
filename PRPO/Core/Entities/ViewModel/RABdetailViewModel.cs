
using PRPO.Core.Entities;

public class RABDetailViewModel
{
    public string Tipe { get; set; }
    public string Tahap { get; set; }
    public string Kategori { get; set; }
    public string TipeUnit { get; set; }

    public string Jenis { get; set; }
    public string Catatan { get; set; }
    public string TipeMaterial { get; set; }
    public string UraianPekerjaan { get; set; }
   public int Volume { get; set; }
    public string Satuan { get; set; }
    public decimal HargaSatuan { get; set; }
    public decimal Total { get; set; }

    public bool? Status { get; set; }
    public string StatusLabel => Status == true ? "Aktif" : "Tidak Aktif";

}