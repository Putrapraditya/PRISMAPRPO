using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PRPO.Web.Models;
using PRPO.Web.Services;

namespace PRPO.Web.Controllers
{
    [Authorize]
    // Matikan cache supaya tak bisa "back dari cache"
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public class CreateNewPinController : Controller
    {
        private readonly ICreateNewPinService _svc;
        private readonly IOneTimeTokenService _pinToken;
        public CreateNewPinController(ICreateNewPinService svc, IOneTimeTokenService pinToken)
        {
            _svc = svc;
            _pinToken = pinToken;
        }

        [HttpGet]
        public IActionResult Index([FromQuery] string? t)
        {
            // Validasi token dari query
            if (!_pinToken.Validate(t ?? "", out var userId) || string.IsNullOrWhiteSpace(userId))
            {
                TempData["Error"] = "Sesi pembuatan PIN tidak valid atau sudah kedaluwarsa (≥ 5 menit). Silakan kirim OTP lagi.";
                return RedirectToAction("Index", "ResetPin");
            }

            // (opsional) pastikan UserID konsisten
            HttpContext.Session.SetString("CreateNewPINUserID", userId);

            var vm = new CreatePinVM
            {
                UserId = userId,
                Token = t // simpan untuk form POST
            };
            return View(vm);
        }

        [ValidateAntiForgeryToken]
        [HttpPost]
        public async Task<IActionResult> Index(CreatePinVM model)
        {
            // Validasi token ulang (harus masih hidup)
            if (!_pinToken.Validate(model.Token ?? "", out var userId) || string.IsNullOrWhiteSpace(userId))
            {
                TempData["Error"] = "Sesi pembuatan PIN tidak valid atau sudah kedaluwarsa (≥ 5 menit). Silakan kirim OTP lagi.";
                return RedirectToAction("Index", "ResetPin");
            }

            // Pastikan userId dari token (bukan dari post bebas)
            model.UserId = userId;

            if (!ModelState.IsValid)
                return View(model);

            try
            {
                await _svc.SetNewPinAfterResetAsync(userId, model.NewPin!);

                // Revoke token setelah sukses (sekali pakai)
                _pinToken.Revoke(model.Token!);

                HttpContext.Session.Remove("CreateNewPINUserID");
                TempData["Success"] = "PIN berhasil diperbarui.";
                return RedirectToAction("Index", "Home");
            }
            catch (Exception ex)
            {
                throw;
            }
        }
    }
}
