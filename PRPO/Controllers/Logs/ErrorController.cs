using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PRPO.Models;
using System.Diagnostics;
using System.Net;

namespace PRPO.Controllers
{
    [AllowAnonymous]
    public class ErrorController : Controller
    {
        [Route("/Error/{statusCode:int}")]
        public IActionResult Error(int statusCode)
        {
            var statusDescription = Enum.IsDefined(typeof(HttpStatusCode), statusCode)
                ? ((HttpStatusCode)statusCode).ToString()
                : "Unknown";

            var exceptionHandlerPathFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            var originalPath = HttpContext.Request.Query["path"].ToString();

            var model = new PRPO.Models.ErrorViewModel
            {
                StatusCode = statusCode,
                StatusDescription = statusDescription,
                ErrorMessage = GetErrorMessage(statusCode),
                Exception = exceptionHandlerPathFeature?.Error,
                RequestPath = string.IsNullOrWhiteSpace(originalPath) ? HttpContext.Request.Path : originalPath
            };

            return View("Error", model); // Views/Error/Error.cshtml
        }

        [Route("/Error")]
        public IActionResult Error()
        {
            var exceptionHandlerPathFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            var originalPath = HttpContext.Request.Query["path"].ToString();

            var model = new PRPO.Models.ErrorViewModel
            {
                StatusCode = 500,
                StatusDescription = "Internal Server Error",
                ErrorMessage = "An unexpected error occurred while processing your request.",
                RequestPath = string.IsNullOrWhiteSpace(originalPath) ? HttpContext.Request.Path : originalPath,
                Exception = exceptionHandlerPathFeature?.Error,
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
            };

            return View("Error", model); // Views/Error/Error.cshtml
        }

        private string GetErrorMessage(int statusCode)
        {
            return statusCode switch
            {
                400 => "Bad Request - The server cannot process the request due to client error.",
                401 => "Unauthorized - Authentication is required and has failed or not been provided.",
                403 => "Forbidden - The server understood the request but refuses to authorize it.",
                404 => "Not Found - The requested resource could not be found.",
                405 => "Method Not Allowed - The request method is not supported for the requested resource.",
                408 => "Request Timeout - The server timed out waiting for the request.",
                409 => "Conflict - The request could not be completed due to a conflict.",
                413 => "Payload Too Large - The request entity is larger than the server is willing or able to process.",
                415 => "Unsupported Media Type - The server refuses to accept the request because the payload format is unsupported.",
                429 => "Too Many Requests - The user has sent too many requests in a given amount of time.",
                451 => "Unavailable For Legal Reasons - The server is denying access to the resource as a consequence of a legal demand.",
                _ => "An error occurred while processing your request."
            };
        }
    }
}
