public class ErrorViewModel
{
    public string? RequestId { get; set; }
    public int StatusCode { get; set; }
    public string? StatusDescription { get; set; }
    public string? ErrorMessage { get; set; }
    public string RequestPath { get; set; }  // The current error page path
    public string OriginalPath { get; set; } // The original path that caused the error
    public string QueryString { get; set; }  // Optional: if you want to show query strings

    public Exception? Exception { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    public bool ShowException => Exception != null;
}