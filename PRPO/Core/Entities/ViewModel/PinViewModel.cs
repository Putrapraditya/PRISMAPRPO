using System.ComponentModel.DataAnnotations;
using Microsoft.Data.SqlClient;
using PRPO.Attributes;
public class PinViewModel
{
    [Required]
    public Guid RabId { get; set; }

    [Required]
    public string NewStatus { get; set; }



    [Required]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "PIN harus 6 digit.")]
    public string PIN { get; set; }

    [RequiredIf("NewStatus", "NEW", "DECL", ErrorMessage = "Keterangan diperlukan.")]
    public string Keterangan { get; set; }
}