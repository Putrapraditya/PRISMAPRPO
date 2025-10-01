using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace PRPO.Web.Services
{
    public class ResetPinService : IResetPinService
    {
        private readonly PrismaDbContext _db;

        public ResetPinService(PrismaDbContext db) => _db = db;

        public async Task<(int? jarakSendOtp, DateTimeOffset? nextOtpTime)> GenerateOtpAsync(string userId, string otp)
        {
            await using var conn = (SqlConnection)_db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open) await conn.OpenAsync();

            await using (var cmd = new SqlCommand("UM_DB.dbo.spUM_GenerateOTPReset_PINDCTWEB", conn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add(new SqlParameter("@lvl", SqlDbType.Int) { Value = 1 });
                cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.VarChar) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@OTP", SqlDbType.VarChar) { Value = otp });
                await cmd.ExecuteNonQueryAsync();
            }

            return await GetNextOtpInfoAsync(userId);
        }

        // lvl=2: ambil jarak (MENIT); nextOtpTime diabaikan
        public async Task<(int? jarakSendOtp, DateTimeOffset? nextOtpTime)> GetNextOtpInfoAsync(string userId)
        {
            int? jarakMinutes = null;
            DateTimeOffset? next = null; // tidak dipakai

            await using var conn = (SqlConnection)_db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open) await conn.OpenAsync();

            await using var cmd = new SqlCommand("UM_DB.dbo.spUM_GenerateOTPReset_PINDCTWEB", conn)
            { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.Add(new SqlParameter("@lvl", SqlDbType.Int) { Value = 2 });
            cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.VarChar) { Value = userId });
            cmd.Parameters.Add(new SqlParameter("@OTP", SqlDbType.VarChar) { Value = "0" });

            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                if (int.TryParse(reader["JarakSendOTP"]?.ToString(), out var jMin))
                    jarakMinutes = jMin;
                // NextOTPTime diabaikan
            }

            return (jarakMinutes, next);
        }


        public async Task ResetPinAsync(string userId, string otp)
        {
            await using var conn = (SqlConnection)_db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open) await conn.OpenAsync();

            await using var tran = await conn.BeginTransactionAsync();
            try
            {
                await using var cmd = new SqlCommand("UM_DB.dbo.spUM_Reset_PINDCTWEB", conn, (SqlTransaction)tran)
                { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@UserID", SqlDbType.VarChar) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@OTP", SqlDbType.VarChar) { Value = otp });

                await cmd.ExecuteNonQueryAsync();
                await tran.CommitAsync();
            }
            catch
            {
                await tran.RollbackAsync();
                throw;
            }
        }
    


}
}
