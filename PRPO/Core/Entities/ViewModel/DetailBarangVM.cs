public class DetailBarangVM
{
    public Guid MsInfraId { get; set; }
    public string? NamaBarang { get; set; }
    public string? SatuanDisplay { get; set; }

    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
}

public class SaldoRowVM
{
    public DateTime? TanggalStok { get; set; }
    public string Act { get; set; } = "";
    public string? NoDokumen { get; set; }
    public int StokSebelum { get; set; }
    public int JmlTerima { get; set; }
    public int JmlPakai { get; set; }
    public int StokSaatIni { get; set; }
    public string? Penerima { get; set; }
    public string? Pemakai { get; set; }
    public DateTime? WaktuPerubahan { get; set; }
}