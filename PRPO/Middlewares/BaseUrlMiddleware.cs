using Microsoft.AspNetCore.Mvc.Controllers;

public class BaseUrlMiddleware
{
    private readonly RequestDelegate _next;

    public BaseUrlMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task Invoke(HttpContext context)
    {
        var request = context.Request;

        // Bangun base URL dari skema, host, dan path base
        var baseUrl = $"{request.Scheme}://{request.Host}{request.PathBase}";

        // Simpan di HttpContext.Items untuk diakses di controller/views
        context.Items["BaseUrl"] = baseUrl;

        // Simpan juga di ViewData jika ingin diakses di views
        if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() != null)
        {
            var controller = context.Request.RouteValues["controller"]?.ToString();
            var action = context.Request.RouteValues["action"]?.ToString();

            if (!string.IsNullOrEmpty(controller)
                && !string.IsNullOrEmpty(action)
                && !controller.Equals("Login", StringComparison.OrdinalIgnoreCase))
            {
                context.Items["CurrentUrl"] = $"{baseUrl}/{controller}/{action}";
            }
        }

        await _next(context);
    }
}