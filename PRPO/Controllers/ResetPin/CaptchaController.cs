using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PRPO.Web.Services;

namespace PRPO.Web.Controllers
{
    public class CaptchaController : Controller
    {
        private readonly ICaptchaService _captcha;
        public CaptchaController(ICaptchaService captcha) => _captcha = captcha;

        [HttpGet("/captcha.png")]
        [AllowAnonymous]
        public IActionResult Get()
        {
            var (text, png) = _captcha.Generate();
            HttpContext.Session.SetString("CaptchaImageText", text);
            return File(png, "image/png");
        }
    }
}
