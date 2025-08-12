using System;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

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
                if (context.Response.StatusCode >= 400 && context.Response.StatusCode <= 451)
                {
                    // Hindari redirect jika sudah di halaman error
                    if (context.Request.Path.StartsWithSegments("/Error"))
                    {
                        return; // Stop agar tidak loop
                    }

                    var pathBase = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "";
                    var originalPath = context.Request.Path;
                    context.Response.Redirect($"{pathBase}/Error/{context.Response.StatusCode}?path={Uri.EscapeDataString(originalPath)}");

                }


            }
            catch (Exception ex)
            {
                await HandleErrorWith200StatusCode(context, ex);
            }
        }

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
                    var statusCode = context.Response.StatusCode;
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

                // Send WhatsApp Notification
                await NotifyViaWhatsAppAsync(context, exception, errorMessage);

                CleanupOldLogs();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write manual error to log file");
            }
        }

        private async Task HandleErrorWith200StatusCode(HttpContext context, Exception exception)
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/json";

            await LogErrorToFile(context, exception);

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

        private async Task NotifyViaWhatsAppAsync(HttpContext context, Exception exception, string detailErrorMessage)
        {
            try
            {
                const string targetNumber = "628547895475";
                var message = new StringBuilder();
                message.AppendLine("🚨 *PRPO System Error Alert* 🚨");
                message.AppendLine($"\n*Time:* {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                message.AppendLine($"*Path:* {context.Request.Path}");
                message.AppendLine($"*Error Type:* {exception.GetType().Name}");
                message.AppendLine($"*Message:* {exception.Message}");
                message.AppendLine($"*Details:* {detailErrorMessage}");

                // WARNING: Hard-coded connection string. Ideally, this should come from IConfiguration.
                var connectionString = "Server=10.10.0.223;Database=ERAPRPO;User ID=sa;Password=pass@word1;TrustServerCertificate=True;Connection Timeout=15;";

                using (var connection = new SqlConnection(connectionString))
                {
                    await connection.OpenAsync();
                    var commandText = "INSERT INTO Trx_SendMessage (IdClient, Pesan, bSend) VALUES (@IdClient, @Pesan, 0)";
                    using (var command = new SqlCommand(commandText, connection))
                    {
                        command.Parameters.AddWithValue("@IdClient", targetNumber);
                        command.Parameters.AddWithValue("@Pesan", message.ToString());
                        await command.ExecuteNonQueryAsync();
                    }
                }
                 _logger.LogInformation("Successfully queued error notification to WhatsApp.");
            }
            catch(Exception ex)
            {
                _logger.LogError(ex, "Failed to send WhatsApp error notification.");
                // Log to a separate file to avoid feedback loops if the primary log fails.
                await File.AppendAllTextAsync(Path.Combine(_logDirectory, "whatsapp_notify_errors.txt"), $"{DateTime.Now}: {ex}\n");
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