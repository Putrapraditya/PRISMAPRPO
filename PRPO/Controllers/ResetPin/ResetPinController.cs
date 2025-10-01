using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PRPO.Web.Models;
using PRPO.Web.Services;
using System.Security.Claims;

namespace PRPO.Web.Controllers
{
    [Authorize]
    public class ResetPinController : Controller
    {
        private readonly IResetPinService _svc;
        private readonly IOneTimeTokenService _pinToken;

        public ResetPinController(IResetPinService svc, IOneTimeTokenService pinToken)
        {
            _svc = svc;
            _pinToken = pinToken;
        }

        private string? getUser() => User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet]
        public IActionResult Index()
        {
            var vm = new ResetPinVM
            {
                EmployeeCode = getUser(),
                SendOtpDisabled = false
            };

            ViewData["StartSeconds"] = 0;           // tidak ada countdown awal
            ViewData["ForceCaptchaRefresh"] = true;
            ViewData["LockCaptcha"] = false;

            return View(vm);
        }

        [ValidateAntiForgeryToken]
        [HttpPost]
        public async Task<IActionResult> SendOtp(ResetPinVM model)
        {
            model.MessageHtml = null;

            // Validasi captcha (hanya di sini)
            var captchaSession = HttpContext.Session.GetString("CaptchaImageText") ?? "";
            if (string.IsNullOrWhiteSpace(model.Captcha) || captchaSession != model.Captcha)
            {
                ModelState.AddModelError(nameof(model.Captcha), "Kode yang Anda masukkan salah");
                ViewData["ForceCaptchaRefresh"] = true;
                ViewData["LockCaptcha"] = false;
                ViewData["StartSeconds"] = 0;
                model.SendOtpDisabled = false;
                return View("Index", model);
            }

            try
            {
                var userId = getUser() ?? model.EmployeeCode ?? "";
                if (string.IsNullOrWhiteSpace(userId))
                {
                    ModelState.AddModelError(string.Empty, "User belum terautentikasi.");
                    ViewData["LockCaptcha"] = false;
                    ViewData["StartSeconds"] = 0;
                    model.SendOtpDisabled = false;
                    return View("Index", model);
                }

                // generate OTP 6 digit
                var otp = string.Concat(Enumerable.Range(0, 6).Select(_ => Random.Shared.Next(10).ToString()));

                // Ambil jarak MENIT; abaikan NextOTPTime
                var (jarakMenit, _) = await _svc.GenerateOtpAsync(userId, otp);

                var startSeconds = Math.Max(0, (jarakMenit ?? 0) * 60);

                // State untuk view
                model.JarakSendOtpMinutes = jarakMenit;
                model.SendOtpDisabled = startSeconds > 0;
                ViewData["LockCaptcha"] = true;
                ViewData["StartSeconds"] = startSeconds;

                model.MessageHtml =
                    $@"<div class=""text-sm text-blue-700 bg-blue-50 border border-blue-200 rounded-lg p-3"">
                        Kode OTP hanya berlaku {(jarakMenit ?? 0)} menit dan sudah berhasil dikirim. Silakan cek Telegram dan Prisma Core.
                      </div>";

                return View("Index", model);
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("tidak terdaftar", StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(nameof(model.EmployeeCode), "Email / Nomor Korporat yang anda masukkan tidak terdaftar");
                    ViewData["ForceCaptchaRefresh"] = true;
                    ViewData["LockCaptcha"] = false;
                    ViewData["StartSeconds"] = 0;
                    model.SendOtpDisabled = false;
                    return View("Index", model);
                }
                else if (ex.Message.Contains("Anda telah melakukan Send OTP", StringComparison.OrdinalIgnoreCase))
                {
                    // Sudah pernah kirim OTP → ambil sisa menit dari lvl=2
                    var userId = getUser() ?? model.EmployeeCode ?? "";
                    var info = await _svc.GetNextOtpInfoAsync(userId);

                    var startSeconds = Math.Max(0, (info.jarakSendOtp ?? 0) * 60);

                    model.SendOtpDisabled = startSeconds > 0;
                    model.JarakSendOtpMinutes = info.jarakSendOtp;
                    ViewData["LockCaptcha"] = true;
                    ViewData["StartSeconds"] = startSeconds;

                    model.MessageHtml =
                        $@"<div class=""text-sm text-red-700 bg-red-50 border border-red-200 rounded-lg p-3"">{ex.Message}</div>";

                    return View("Index", model);
                }

                ModelState.AddModelError(string.Empty, ex.Message);
                ViewData["LockCaptcha"] = false;
                ViewData["StartSeconds"] = 0;
                model.SendOtpDisabled = false;
                return View("Index", model);
            }
        }

        [ValidateAntiForgeryToken]
        [HttpPost]
        public async Task<IActionResult> Submit(ResetPinVM model)
        {
            ModelState.Remove(nameof(ResetPinVM.Captcha));

            if (string.IsNullOrWhiteSpace(model.Otp) || model.Otp.Length != 6)
            {
                ModelState.AddModelError(nameof(model.Otp), "OTP harus 6 digit.");
                ViewData["LockCaptcha"] = false;
                ViewData["StartSeconds"] = 0;
                model.SendOtpDisabled = false;
                return View("Index", model);
            }

            try
            {
                var userId = getUser() ?? model.EmployeeCode ?? "";
                if (string.IsNullOrWhiteSpace(userId))
                {
                    ModelState.AddModelError(string.Empty, "User belum terautentikasi.");
                    ViewData["LockCaptcha"] = false;
                    ViewData["StartSeconds"] = 0;
                    model.SendOtpDisabled = false;
                    return View("Index", model);
                }

                await _svc.ResetPinAsync(userId, model.Otp!);

                var token = _pinToken.Issue(userId, TimeSpan.FromMinutes(5));
                HttpContext.Session.SetString("CreateNewPINUserID", userId);

                return RedirectToAction("Index", "CreateNewPin", new { t = token });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                ViewData["LockCaptcha"] = false;
                ViewData["StartSeconds"] = 0;
                model.SendOtpDisabled = false;
                return View("Index", model);
            }
        }
    }
}
