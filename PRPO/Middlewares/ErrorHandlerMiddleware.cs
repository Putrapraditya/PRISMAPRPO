using System;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Http;
using System.IO;
using System.Linq;

namespace PRPO.Middlewares
{
    public class ErrorHandlerMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ErrorHandlerMiddleware> _logger;
        private readonly string _logDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Logs");

        // Untuk pipeline middleware
        public ErrorHandlerMiddleware(RequestDelegate next, ILogger<ErrorHandlerMiddleware> logger)
        {
            _next = next;
            _logger = logger;
            Directory.CreateDirectory(_logDirectory);
        }

        // Untuk penggunaan manual via DI (tanpa RequestDelegate)
        public ErrorHandlerMiddleware(ILogger<ErrorHandlerMiddleware> logger)
        {
            _logger = logger;
            _next = null; // Tidak digunakan dalam mode manual
            Directory.CreateDirectory(_logDirectory);
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);

                // Redirect 4xx/451 → view error dengan status code yang sama
                if (context.Response.StatusCode >= 400 && context.Response.StatusCode <= 451)
                {
                    // Hindari redirect jika sudah di halaman error
                    if (context.Request.Path.StartsWithSegments("/Error"))
                        return;

                    var pathBase = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "";
                    var originalPath = context.Request.Path;
                    context.Response.Redirect($"{pathBase}/Error/{context.Response.StatusCode}?path={Uri.EscapeDataString(originalPath)}");
                }
            }
            catch (Exception ex)
            {
                // Exception → HTML: redirect ke view; AJAX: JSON 500
                await HandleErrorWith200StatusCode(context, ex);
            }
        }

        // ======== Perilaku return view (HTML) vs JSON (AJAX) ========
        private async Task HandleErrorWith200StatusCode(HttpContext context, Exception exception)
        {
            // Log terlebih dahulu
            await LogErrorToFile(context, exception);

            // AJAX/Fetch/API → balas JSON (agar front-end bisa handle)
            if (IsAjaxRequest(context))
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json";

                var errorResponse = new ErrorResponse
                {
                    Success = false,
                    StatusCode = context.Response.StatusCode,
                    ErrorMessage = "Terjadi kesalahan. Silakan coba lagi atau hubungi administrator.",
                    Timestamp = DateTime.UtcNow
                };

                var jsonResponse = JsonSerializer.Serialize(errorResponse, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true
                });

                await context.Response.WriteAsync(jsonResponse);
                return;
            }

            // Non-AJAX (HTML) → redirect ke view Error
            var isOnErrorPage = context.Request.Path.StartsWithSegments("/Error", StringComparison.OrdinalIgnoreCase);

            // 1) Jika belum di /Error dan response belum mulai → redirect ke /Error
            if (!isOnErrorPage && !context.Response.HasStarted)
            {
                var pathBase = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "";
                var originalPath = context.Request.Path.ToString();

                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;

                var target = $"{pathBase}/Error?path={Uri.EscapeDataString(originalPath)}";
                context.Response.Redirect(target);
                return;
            }

            // 2) Jika sudah di /Error (mis. view error sebelumnya meledak),
            //    coba re-execute sekali agar tetap render view alih-alih fallback HTML
            const string ReexecKey = "__ErrorReexecOnce";
            if (isOnErrorPage && !context.Items.ContainsKey(ReexecKey) && _next != null && !context.Response.HasStarted)
            {
                context.Items[ReexecKey] = true; // guard agar tidak loop

                var origPath = context.Request.Path;
                var origQuery = context.Request.QueryString;

                // Pastikan pakai /Error (tanpa status code) dan kirim path asli via query
                context.Request.Path = "/Error";
                context.Request.QueryString = new QueryString($"?path={Uri.EscapeDataString(origPath)}");

                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;

                try
                {
                    await _next(context); // render ErrorController/View
                    return;
                }
                finally
                {
                    // Pulihkan
                    context.Request.Path = origPath;
                    context.Request.QueryString = origQuery;
                }
            }

            // 3) Fallback: jika tidak bisa redirect/re-exec (response sudah started atau view tetap error)
            if (!context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(@"
<!doctype html><html><head><meta charset='utf-8'><title>Error</title></head>
<body>
<h1>Terjadi Kesalahan</h1>
<p>Silakan kembali ke <a href='/'>beranda</a> atau hubungi administrator.</p>
</body></html>");
            }
        }
        // ======== END perubahan ========

        // Method untuk logging manual dari service/controller
        public async Task LogErrorManually(string message, HttpContext context = null, Exception exception = null)
        {
            try
            {
                var logFileName = $"error_{DateTime.Now:yyyyMMdd}.txt";
                var logFilePath = Path.Combine(_logDirectory, logFileName);

                var logContent = new StringBuilder();
                logContent.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

                if (context != null)
                {
                    logContent.AppendLine($"Path: {context.Request.Path}");
                }

                logContent.AppendLine($"Manual Log: {message}");

                if (exception != null)
                {
                    var statusCode = context?.Response?.StatusCode ?? 500;
                    var statusDescription = Enum.IsDefined(typeof(HttpStatusCode), statusCode)
                        ? ((HttpStatusCode)statusCode).ToString()
                        : "Unknown";
                    var (errorCode, detailedMessage) = GetErrorDetails(exception);
                    logContent.AppendLine($"Error Type: {exception.GetType().Name}");
                    logContent.AppendLine($"Status Code: {statusCode} ({statusDescription})");
                    logContent.AppendLine($"Error Code: {errorCode}");
                    logContent.AppendLine($"Message: {exception.Message}");
                    logContent.AppendLine($"Detail Message: {detailedMessage}");
                    logContent.AppendLine($"Stack Trace: {exception.StackTrace}");
                }

                logContent.AppendLine(new string('-', 50));

                await File.AppendAllTextAsync(logFilePath, logContent.ToString());
                CleanupOldLogs();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write manual error to log file");
            }
        }

        private async Task LogErrorToFile(HttpContext context, Exception exception)
        {
            try
            {
                var logFileName = $"error_{DateTime.Now:yyyyMMdd}.txt";
                var logFilePath = Path.Combine(_logDirectory, logFileName);

                var statusCode = context.Response.StatusCode;
                var statusDescription = Enum.IsDefined(typeof(HttpStatusCode), statusCode)
                    ? ((HttpStatusCode)statusCode).ToString()
                    : "Unknown";

                var (errorCode, errorMessage) = GetErrorDetails(exception);

                var logContent = new StringBuilder();
                logContent.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                logContent.AppendLine($"Path: {context.Request.Path}");
                logContent.AppendLine($"Status Code: {statusCode} ({statusDescription})");
                logContent.AppendLine($"Error Code: {errorCode}");
                logContent.AppendLine($"Error Type: {exception.GetType().Name}");
                logContent.AppendLine($"Message: {exception.Message}");
                logContent.AppendLine($"Error Message: {errorMessage}");
                logContent.AppendLine($"Stack Trace: {exception.StackTrace}");
                logContent.AppendLine(new string('-', 50));

                await File.AppendAllTextAsync(logFilePath, logContent.ToString());
                CleanupOldLogs();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write error to log file");
            }
        }

        private static (int errorCode, string errorMessage) GetErrorDetails(Exception exception)
        {
            return exception switch
            {
                InvalidCastException => (1001, "Invalid type conversion"),
                InvalidOperationException => (1002, $"Invalid operation: {exception.Message}"),
                FileNotFoundException => (1003, "File not found"),
                UnauthorizedAccessException => (1004, "Unauthorized access - you do not have permission to perform this action"),
                ArgumentException => (1005, "Invalid argument"),
                NotImplementedException => (1006, "Feature not implemented"),
                TimeoutException => (1007, "Request timeout"),
                SqlException sqlEx => (1008, $"SQL Error: {sqlEx.Message}"),
                DbUpdateConcurrencyException => (1011, "Concurrency conflict detected"),
                DbUpdateException dbUpdateEx when dbUpdateEx.InnerException is SqlException sqlEx =>
                    (1009, $"Database update failed: {sqlEx.Message}"),
                DbUpdateException => (1010, "Database update failed"),
                _ => (9999, "Internal server error")
            };
        }

        private void CleanupOldLogs()
        {
            try
            {
                const int MaxLogFiles = 30;
                const int FilesToKeep = 20;

                var logFiles = Directory.GetFiles(_logDirectory, "error_*.txt")
                    .OrderByDescending(f => f)
                    .ToList();

                if (logFiles.Count > MaxLogFiles)
                {
                    var filesToDelete = logFiles.Skip(FilesToKeep);
                    foreach (var file in filesToDelete)
                    {
                        File.Delete(file);
                        _logger.LogInformation($"Deleted old log file: {file}");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to cleanup old log files");
            }
        }

        // Deteksi AJAX/Fetch untuk pilih JSON vs View
        private static bool IsAjaxRequest(HttpContext context)
        {
            var isXmlHttp = string.Equals(
                context.Request.Headers["X-Requested-With"],
                "XMLHttpRequest",
                StringComparison.OrdinalIgnoreCase);

            var accept = context.Request.Headers["Accept"].ToString() ?? "";
            var wantsJson = accept.Contains("application/json", StringComparison.OrdinalIgnoreCase)
                            || accept.Contains("text/json", StringComparison.OrdinalIgnoreCase);

            var contentType = context.Request.ContentType ?? "";
            var isJsonBody = contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase);

            return isXmlHttp || wantsJson || isJsonBody;
        }
    }

    public class ErrorResponse
    {
        public bool Success { get; set; }
        public int StatusCode { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public static class HttpContextHelper
    {
        private static IHttpContextAccessor _httpContextAccessor;

        public static void Configure(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public static string GetRequestPath()
        {
            return _httpContextAccessor?.HttpContext?.Request?.Path.ToString() ?? "Unknown";
        }
    }
}
