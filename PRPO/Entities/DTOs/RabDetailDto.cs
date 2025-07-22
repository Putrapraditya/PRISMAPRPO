namespace PRPO.Models.DTOs
{
    public class RabDetailDto
    {
        public Guid Id { get; set; }
        public string Jenis { get; set; }
        public string Pekerjaan { get; set; }
        public string Material { get; set; }
        public int Volume { get; set; }
        public string Catatan { get; set; }
        public string Satuan { get; set; }
        public decimal Harga_Satuan { get; set; }
        public decimal Total_Biaya { get; set; }
        public decimal TotalBiayaActual { get; set; }

        public string DibuatOleh { get; set; }
        public DateTime? WaktuDibuat { get; set; }
        public string DubahOleh { get; set; }
        public DateTime? WaktuDiubah { get; set; }
    }
}
