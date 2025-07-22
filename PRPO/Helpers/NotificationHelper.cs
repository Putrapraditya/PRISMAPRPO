using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PRPO.Middlewares;
using System.Threading.Tasks;

namespace PRPO.Helpers
{
    public class NotificationHelper
    {
        private static IServiceProvider _serviceProvider;

        // Untuk DI di Startup/Program.cs
        public static void Configure(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public static void SetNotification(ITempDataDictionary tempData, string icon, string title, string message)
        {
            tempData["IconMessage"] = icon;
            tempData["TitleMessage"] = title;
            tempData["DescriptionMessage"] = message;

            // Contoh: Logging manual jika diperlukan
            LogManual($"Notification set: {title} - {message}");
        }

        private static void LogManual(string message)
        {
            if (_serviceProvider == null) return;

            using var scope = _serviceProvider.CreateScope();
            var httpContextAccessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<ErrorHandlerMiddleware>>();
            var errorHandler = new ErrorHandlerMiddleware(logger);

            var httpContext = httpContextAccessor?.HttpContext;

            // Panggil LogErrorManually (async tapi dipaksa sync untuk helper)
            Task.Run(() => errorHandler.LogErrorManually(message, httpContext, null)).Wait();
        }
    }
}