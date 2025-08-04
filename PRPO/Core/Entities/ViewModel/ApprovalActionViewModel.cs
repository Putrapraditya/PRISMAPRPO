namespace PRPO.Core.Entities.ViewModel
{
    public class ApprovalActionViewModel
    {
        public string FormId { get; set; }
        public string FormActionUrl { get; set; }
        public string ModalTitle { get; set; }
        public string ItemId { get; set; }
        public string NewStatus { get; set; }
        public bool IsPinRequired { get; set; } = true;
        public bool IsKeteranganRequired { get; set; }
        public string KeteranganLabel { get; set; } = "Keterangan";
    }
}
