// /Services/CreateNewPinService.cs
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace PRPO.Web.Services
{
    public class CreateNewPinService : ICreateNewPinService
    {
        private readonly PrismaDbContext _db;
        private const string SpName = "UM_DB.dbo.spUM_Reset_PINDCTWEB";

        public CreateNewPinService(PrismaDbContext db)
        {
            _db = db;
        }

        public async Task SetPinAsync(string userId, string newPin, string act, string? pinOld = null)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("UserId tidak boleh kosong.", nameof(userId));
            if (string.IsNullOrWhiteSpace(newPin))
                throw new ArgumentException("PIN baru tidak boleh kosong.", nameof(newPin));
            if (string.IsNullOrWhiteSpace(act))
                throw new ArgumentException("Act tidak boleh kosong.", nameof(act));

            // Validasi ringan sesuai pola VB: 6 digit angka
            if (newPin.Length != 6 || !newPin.All(char.IsDigit))
                throw new ArgumentException("PIN harus 6 digit angka.", nameof(newPin));

            // Untuk CHANGE wajib punya pinOld
            if (act.Equals("CHANGE", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(pinOld))
                    throw new ArgumentException("PIN lama wajib diisi untuk perubahan PIN.", nameof(pinOld));
            }
            else
            {
                // RESET → kosongkan pinOld
                pinOld = pinOld ?? string.Empty;
            }

            await using var conn = (SqlConnection)_db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
                await conn.OpenAsync();

            await using var cmd = new SqlCommand(SpName, conn)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.VarChar) { Value = userId });
            cmd.Parameters.Add(new SqlParameter("@PIN", SqlDbType.VarChar) { Value = newPin });
            cmd.Parameters.Add(new SqlParameter("@Act", SqlDbType.VarChar) { Value = "NEWPIN" });

            try
            {
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                // Samakan perilaku error mapping seperti di VB:
                // - jika pesan mengandung "PIN lama" → tandai error PIN lama
                // - "pernah digunakan" / "tidak memenuhi standard" → tandai error PIN baru
                // Di sini kita lempar apa adanya; controller bisa mapping ke ModelState.
                throw new InvalidOperationException(ex.Message, ex);
            }
        }

        public Task SetNewPinAfterResetAsync(string userId, string newPin)
            => SetPinAsync(userId, newPin, act: "RESET", pinOld: null);

        public Task ChangeExistingPinAsync(string userId, string newPin, string pinOld)
            => SetPinAsync(userId, newPin, act: "CHANGE", pinOld: pinOld);
    }
}
