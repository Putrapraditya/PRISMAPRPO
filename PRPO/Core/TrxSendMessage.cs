using System.ComponentModel.DataAnnotations.Schema;

namespace PRPO.Core.Entities;

[Table("Trx_SendMessage")]
public class TrxSendMessage
{
    public int Id { get; set; }
    public string NIK { get; set; } = null!;         // No PO
    public string IdClient { get; set; } = null!;    // No HP vendor
    public string? Pesan { get; set; }
    public DateTime TimeInput { get; set; }          // default GETDATE()
    public DateTime? TimeSend { get; set; }
    public string? ErrorMsg { get; set; }
    public int? bSend { get; set; }
    public string? Mentions { get; set; }
    public string? Attachment { get; set; }
}
