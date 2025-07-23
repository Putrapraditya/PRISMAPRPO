using PRPO.Core.Entities;
using System;


    public class BAViewModel
    {
    public TrRAB_BAHdr RABHDR { get; set; }  // misal: proyek
    public List<RABBADetailViewModel> RABBA { get; set; }

}

public class RABBADetailViewModel
{
    public Guid Id { get; set; }
    public int Volume { get; set; }
    public string Satuan { get; set; }
    public decimal Harga_Satuan { get; set; }
    public decimal Harga_Satuan_baru { get; set; }
    public string Untuk_Pekerjaan { get; set; }
    public string NamaMaterial { get; set; }
    public string Gambar_Satu { get; set; }
    public string Gambar_Dua { get; set; }
}
