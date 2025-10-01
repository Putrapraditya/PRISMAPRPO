using System.ComponentModel.DataAnnotations;

namespace PRPO.Web.Models
{
    public class CreatePinVM
    {
        public string? UserId { get; set; }  // diisi dari session / token

        [Required(ErrorMessage = "PIN baru wajib diisi.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "PIN harus 6 digit angka.")]
        [DataType(DataType.Password)]
        public string? NewPin { get; set; }

        [Required(ErrorMessage = "Konfirmasi PIN wajib diisi.")]
        [Compare(nameof(NewPin), ErrorMessage = "Konfirmasi PIN tidak sama.")]
        [DataType(DataType.Password)]
        public string? ConfirmPin { get; set; }

        // Token 5 menit dari ResetPin (wajib dikirim balik saat POST)
        public string? Token { get; set; }

        // Optional: menampilkan pesan sukses / gagal di view
        public string? MessageHtml { get; set; }
    }
}
