namespace PRPO.Models
{
    public class ErrorViewModel
    {
        public int StatusCode { get; set; } = 500;
        public string? StatusDescription { get; set; }
        public string? ErrorMessage { get; set; }
        public string? RequestPath { get; set; }
        public Exception? Exception { get; set; }
        public string? RequestId { get; set; }
        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
