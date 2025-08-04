public class BopDetailDto
{
    public Guid Id { get; set; }
    public Guid BOPId { get; set; }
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
}