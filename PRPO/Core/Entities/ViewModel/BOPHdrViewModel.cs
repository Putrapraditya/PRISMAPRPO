public class BOPHdrViewModel
{
    public Guid Id { get; set; }
    public string NoBOP { get; set; }
    public string Status { get; set; }
    public Guid? RabId { get; set; }
    public string NoRAB { get; set; }
    public string Tahap { get; set; }
    public string Kategori { get; set; }
    public decimal TotalBiaya { get; set; }
    public string DibuatOleh { get; set; }
    public DateTime? DibuatTanggal { get; set; }
    public string DieditOleh { get; set; }
    public DateTime? DieditTanggal { get; set; }
}
