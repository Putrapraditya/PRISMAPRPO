using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using PRPO.Helpers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Security.Claims;


namespace PRPO.Controllers
{
    [Authorize]
    public class ChangePinController : Controller
    {
        private readonly IConfiguration _config;

        public ChangePinController(IConfiguration config)
        {
            _config = config;
        }

        // GET: /ChangePin
        [HttpGet]
        [Route("ChangePin")]
        public IActionResult Index()
        {
            return View(new ChangePinRequest());
        }

        // POST: /account/pin/change
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Route("account/pin/change")]
        public async Task<IActionResult> Change([FromForm] ChangePinRequest req)
        {
            if (!ModelState.IsValid)
                return View("Index", req.WithClearedSecrets());

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userId))
            {
                ModelState.AddModelError(string.Empty, "User tidak valid.");
                return View("Index", req.WithClearedSecrets());
            }

            var connectionString = _config.GetConnectionString("PrismaConnection");
            var serverMessages = new List<string>(); // Untuk RAISERROR severity ≤ 10

            try
            {
                await using var conn = new SqlConnection(connectionString);
                conn.FireInfoMessageEventOnUserErrors = true;
                conn.InfoMessage += (sender, args) =>
                {
                    if (!string.IsNullOrWhiteSpace(args.Message))
                        serverMessages.Add(args.Message.Trim());
                };

                await conn.OpenAsync();

                await using var cmd = new SqlCommand("UM_DB.dbo.spUM_Change_PINDCTWEB", conn)
                {
                    CommandType = CommandType.StoredProcedure,
                    CommandTimeout = 60
                };

                cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.NVarChar, 50) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@PIN", SqlDbType.VarChar, 6) { Value = req.Pin });
                cmd.Parameters.Add(new SqlParameter("@PINOld", SqlDbType.VarChar, 6)
                {
                    Value = string.IsNullOrWhiteSpace(req.OldPin) ? DBNull.Value : (object)req.OldPin
                });
                cmd.Parameters.Add(new SqlParameter("@Act", SqlDbType.VarChar, 10) { Value = "CHANGE" });

                await cmd.ExecuteNonQueryAsync();

                // Proses pesan dari PRINT / RAISERROR severity ≤ 10
                var errorMessages = serverMessages
                    .Where(m => !IsSuccessMessage(m))
                    .ToList();

                if (errorMessages.Count > 0)
                {
                    MapMessagesToModelState(errorMessages, ModelState);
                    return HandleErrorView(req);
                }

                // Jika tidak ada error → sukses
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "PIN berhasil diganti.");
                return Redirect("~/");
            }
            catch (SqlException ex)
            {
                // Tangkap RAISERROR severity 11–16
                var errorMessages = ex.Errors
                    .Cast<SqlError>()
                    .Select(err => err.Message?.Trim())
                    .Where(msg => !string.IsNullOrEmpty(msg))
                    .ToList();

                if (errorMessages.Count == 0 && !string.IsNullOrEmpty(ex.Message))
                    errorMessages.Add(ex.Message.Trim());

                MapMessagesToModelState(errorMessages, ModelState);
                return HandleErrorView(req);
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, "Terjadi kesalahan sistem: " + ex.Message);
                return View("Index", req.WithClearedSecrets());
            }
        }

        private static bool IsSuccessMessage(string message)
        {
            var lower = message.ToLowerInvariant();
            return lower.Contains("berhasil") || lower.Contains("success");
        }

        private void MapMessagesToModelState(IEnumerable<string> messages, ModelStateDictionary modelState)
        {
            foreach (var msg in messages)
            {
                var trimmed = (msg ?? string.Empty).Trim();
                var lower = trimmed.ToLowerInvariant();

                if (lower.Contains("pin lama") || lower.Contains("old pin"))
                {
                    modelState.AddModelError(nameof(ChangePinRequest.OldPin), trimmed);
                }
                else if (lower.Contains("pin baru") ||
                         lower.Contains("tidak memenuhi") ||
                         lower.Contains("tidak boleh sama") ||
                         lower.Contains("sequential") ||
                         lower.Contains("history") ||
                         lower.Contains("terakhir") ||
                         lower.Contains("policy") ||
                         lower.Contains("format"))
                {
                    AddNewPinError(modelState, trimmed);
                }
                else
                {
                    modelState.AddModelError(string.Empty, trimmed);
                }
            }
        }

        private static void AddNewPinError(ModelStateDictionary modelState, string message)
        {
            modelState.AddModelError(nameof(ChangePinRequest.Pin), message);
        }

        private IActionResult HandleErrorView(ChangePinRequest request)
        {
            // Fallback: jika error belum terikat ke field tertentu
            if (!ModelState.HasErrorFor(nameof(ChangePinRequest.OldPin)) &&
                !ModelState.HasErrorFor(nameof(ChangePinRequest.Pin)))
            {
                var combined = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                var lower = combined.ToLowerInvariant();

                if (lower.Contains("pin lama") || lower.Contains("old pin"))
                    ModelState.AddModelError(nameof(ChangePinRequest.OldPin), combined);
                else
                    ModelState.AddModelError(nameof(ChangePinRequest.Pin), combined);
            }

            return View("Index", request.WithClearedSecrets());
        }
    }

    // Ekstensi untuk cek apakah ModelState punya error di field tertentu
    public static class ModelStateExtensions
    {
        public static bool HasErrorFor(this ModelStateDictionary modelState, string key)
        {
            return modelState.TryGetValue(key, out var entry) && entry.Errors.Count > 0;
        }
    }

    // DTO untuk form ganti PIN
    public class ChangePinRequest
    {
        [Required(ErrorMessage = "Old PIN wajib diisi.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "Old PIN harus 6 digit angka.")]
        public string OldPin { get; set; } = string.Empty;

        [Required(ErrorMessage = "New PIN wajib diisi.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "New PIN harus 6 digit angka.")]
        public string Pin { get; set; } = string.Empty;

        /// <summary>
        /// Mengembalikan objek baru tanpa nilai PIN untuk keamanan saat render ulang view.
        /// </summary>
        public ChangePinRequest WithClearedSecrets()
        {
            return new ChangePinRequest
            {
                OldPin = string.Empty,
                Pin = string.Empty
            };
        }
    }
}