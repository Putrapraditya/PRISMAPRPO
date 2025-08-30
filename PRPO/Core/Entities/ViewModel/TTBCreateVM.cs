using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace PRPO.Core.ViewModel
{
    public class TTBCreateVM
    {
        [Required(ErrorMessage = "Tanggal TTB wajib diisi.")]
        [DataType(DataType.Date)]
        public DateTime TanggalTTB { get; set; }   // non-nullable

        public string? Keterangan { get; set; }

        [Required(ErrorMessage = "No PO wajib dipilih.")]
        public Guid? NoPO { get; set; }

        public IFormFile? SuratJalan { get; set; }
        public IFormFile? FotoMaterial { get; set; }
        public IFormFile? PenempatanMaterial { get; set; }
        public IFormFile? FotoLainnya { get; set; }
    }
}
