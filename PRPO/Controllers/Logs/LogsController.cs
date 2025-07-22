using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Http;

namespace PRPO.Controllers
{
    [Authorize] // Requires global authentication
    [Route("logs")]
    public class LogsController : Controller
    {
        private readonly string _logDirectory;
        private readonly string _logViewerPassword;
        private const string LogViewerAuthKey = "LogViewerAuthenticated";

        public LogsController(IConfiguration configuration)
        {
            _logDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
            _logViewerPassword = configuration["LogViewer:Password"] ?? "hepcePjE8audX0M7uWWOQs76paH2TpTyidUOaTUBxhRdujsH5PjMqQTqzPhJ9v0K";

            if (!Directory.Exists(_logDirectory))
                Directory.CreateDirectory(_logDirectory);
        }

        [HttpGet("")]
        public IActionResult Index()
        {
            // Check global auth via [Authorize] attribute
            // Additional log viewer auth check
            if (HttpContext.Session.GetString(LogViewerAuthKey) != "true")
            {
                return RedirectToAction("LogViewerLogin", new { returnUrl = Url.Content("~/logs") });
            }

            var files = Directory.GetFiles(_logDirectory, "*.txt")
                .Select(f => Path.GetFileName(f))
                .ToList();

            if (files.Count == 0)
            {
                ViewBag.Message = "No log files found.";
            }

            return View(files);
        }

        [HttpGet("view")]
        public IActionResult ViewLog(string filename, string password = null)
        {
            // Check global auth via [Authorize] attribute

            // Check log viewer auth
            if (HttpContext.Session.GetString(LogViewerAuthKey) != "true")
            {
                if (string.IsNullOrEmpty(password) || password != _logViewerPassword)
                {
                    ViewBag.Filename = filename;
                    ViewBag.ReturnUrl = Request.Path + Request.QueryString;
                    return View("LogViewerLogin");
                }

                // Password is correct, set session flag
                HttpContext.Session.SetString(LogViewerAuthKey, "true");
            }

            if (string.IsNullOrEmpty(filename) || !filename.EndsWith(".txt"))
                return BadRequest("Invalid filename.");

            var filePath = Path.Combine(_logDirectory, filename);

            if (!System.IO.File.Exists(filePath))
                return NotFound("Log file not found.");

            var content = System.IO.File.ReadAllText(filePath);
            return View(new LogViewModel { FileName = filename, Content = content });
        }

        [HttpGet("login")]
        public IActionResult LogViewerLogin(string returnUrl)
        {
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost("login")]
        public IActionResult LogViewerLogin(string password, string returnUrl)
        {
            if (password == _logViewerPassword)
            {
                HttpContext.Session.SetString(LogViewerAuthKey, "true");
                return Redirect(string.IsNullOrEmpty(returnUrl) ? Url.Content("~/logs") : returnUrl);
            }

            ViewBag.Error = "Invalid password";
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpGet("logout")]
        public IActionResult LogViewerLogout()
        {
            HttpContext.Session.Remove(LogViewerAuthKey);
            return RedirectToAction("Index", "Home");
        }
    }

    public class LogViewModel
    {
        public string FileName { get; set; }
        public string Content { get; set; }
    }
}