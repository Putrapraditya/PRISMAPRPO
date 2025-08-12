// Controllers/ChangePinController.cs
using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Data.SqlClient;
using PRPO.Helpers;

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

            var userId = User.FindFirst("KodePemakai")?.Value
                         ?? User.Identity?.Name
                         ?? Request.Form["UserID"].ToString();

            if (string.IsNullOrWhiteSpace(userId))
            {
                ModelState.AddModelError(string.Empty, "User tidak valid.");
                return View("Index", req.WithClearedSecrets());
            }

            // Connection string menunjuk ke DB master; SP dipanggil dengan 3-part name
            var cs = _config.GetConnectionString("PrismaConnection");

            // Tampung pesan PRINT / RAISERROR severity ≤ 10
            var serverMessages = new List<string>();

            try
            {
                await using var conn = new SqlConnection(cs);

                // Agar RAISERROR (≤10) & PRINT ikut ke InfoMessage
                conn.FireInfoMessageEventOnUserErrors = true;
                conn.InfoMessage += (s, e) =>
                {
                    if (!string.IsNullOrWhiteSpace(e.Message))
                        serverMessages.Add(e.Message.Trim());
                };

                await conn.OpenAsync();

                await using var cmd = new SqlCommand("UM_DB.dbo.spUM_Change_PINDCTWEB", conn)
                {
                    CommandType = CommandType.StoredProcedure,
                    CommandTimeout = 60
                };

                cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.NVarChar, 50) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@PIN", SqlDbType.VarChar, 6) { Value = req.Pin });
                cmd.Parameters.Add(new SqlParameter("@PINOld", SqlDbType.VarChar, 6) { Value = (object?)req.OldPin ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@Act", SqlDbType.VarChar, 10) { Value = "CHANGE" });

                await cmd.ExecuteNonQueryAsync();

                // Filter pesan info: abaikan indikasi sukses agar tidak dianggap error
                var errorsOnly = serverMessages
                    .Where(m =>
                        !m.Equals("berhasil", StringComparison.OrdinalIgnoreCase) &&
                        !m.ToLowerInvariant().Contains("berhasil") &&
                        !m.ToLowerInvariant().Contains("success"))
                    .ToList();

                if (errorsOnly.Count > 0)
                {
                    MapMessagesToModelState(errorsOnly, ModelState);

                    // Fallback: jika belum menempel ke field tertentu, sematkan paksa
                    if ((ModelState[nameof(ChangePinRequest.OldPin)]?.Errors.Count ?? 0) == 0 &&
                        (ModelState[nameof(ChangePinRequest.Pin)]?.Errors.Count ?? 0) == 0)
                    {
                        var combined = string.Join(" | ", errorsOnly);
                        var lower = combined.ToLowerInvariant();
                        if (lower.Contains("pin lama") || lower.Contains("old pin"))
                            ModelState.AddModelError(nameof(ChangePinRequest.OldPin), combined);
                        else
                            ModelState.AddModelError(nameof(ChangePinRequest.Pin), combined);
                    }

                    return View("Index", req.WithClearedSecrets());
                }

                // Sukses murni → notif + redirect ke root
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "PIN berhasil diganti.");
                return Redirect("~/");
            }
            catch (SqlException ex)
            {
                // RAISERROR severity 11–16 (validasi dari SP) akan masuk ke sini
                var msgs = new List<string>();
                foreach (SqlError err in ex.Errors)
                {
                    if (!string.IsNullOrWhiteSpace(err.Message))
                        msgs.Add(err.Message.Trim());
                }
                if (msgs.Count == 0 && !string.IsNullOrWhiteSpace(ex.Message))
                    msgs.Add(ex.Message.Trim());

                MapMessagesToModelState(msgs, ModelState);

                // Fallback keras
                if ((ModelState[nameof(ChangePinRequest.OldPin)]?.Errors.Count ?? 0) == 0 &&
                    (ModelState[nameof(ChangePinRequest.Pin)]?.Errors.Count ?? 0) == 0)
                {
                    var combined = string.Join(" | ", msgs);
                    var lower = combined.ToLowerInvariant();
                    if (lower.Contains("pin lama") || lower.Contains("old pin"))
                        ModelState.AddModelError(nameof(ChangePinRequest.OldPin), combined);
                    else
                        ModelState.AddModelError(nameof(ChangePinRequest.Pin), combined);
                }

                return View("Index", req.WithClearedSecrets());
            }
            catch (Exception ex)
            {
                // Exception non-SQL
                ModelState.AddModelError(string.Empty, ex.Message);
                return View("Index", req.WithClearedSecrets());
            }
        }

        // Mapping pesan SP -> field
        private static void MapMessagesToModelState(IEnumerable<string> messages, ModelStateDictionary modelState)
        {
            foreach (var m in messages)
            {
                var msg = m ?? string.Empty;
                var lower = msg.ToLowerInvariant();

                // OLD PIN
                if (lower.Contains("pin lama") || lower.Contains("old pin"))
                {
                    modelState.AddModelError(nameof(ChangePinRequest.OldPin), msg);
                    continue;
                }

                // NEW PIN / POLICY
                if (lower.Contains("pin baru")
                    || lower.Contains("tidak memenuhi")
                    || lower.Contains("tidak boleh sama")
                    || lower.Contains("sequential")
                    || lower.Contains("history")
                    || lower.Contains("terakhir")
                    || lower.Contains("policy")
                    || lower.Contains("format"))
                {
                    modelstate_add_new_pin_error(modelState, msg);
                    continue;
                }

                // Umum
                modelState.AddModelError(string.Empty, msg);
            }

            static void modelstate_add_new_pin_error(ModelStateDictionary ms, string message)
                => ms.AddModelError(nameof(ChangePinRequest.Pin), message);
        }
    }

    // DTO form
    public class ChangePinRequest
    {
        [Required(ErrorMessage = "Old PIN wajib diisi.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "Old PIN harus 6 digit angka.")]
        public string OldPin { get; set; } = string.Empty;

        [Required(ErrorMessage = "New PIN wajib diisi.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "New PIN harus 6 digit angka.")]
        public string Pin { get; set; } = string.Empty;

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
