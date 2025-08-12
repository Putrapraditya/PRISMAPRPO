using System.ComponentModel.DataAnnotations;

namespace PRPO.Core.Entities.ViewModel
{
    public class PinModalViewModel
    {
        public string Title { get; set; } = "Masukkan PIN";
        public int PinLength { get; set; } = 6;
        public string ActionUrl { get; set; }
        public string ItemId { get; set; }
        public string NewStatus { get; set; }
        public string PIN { get; set; }
        public string? Keterangan { get; set; }
    }
}

