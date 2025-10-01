using System;

namespace PRPO.Web.Services
{
    public interface IOneTimeTokenService
    {
        // Terbitkan token untuk userId dengan TTL
        string Issue(string userId, TimeSpan ttl);

        // Validasi token → return true jika masih hidup; out userId
        bool Validate(string token, out string? userId);

        // (opsional) Revoke token secara paksa (selesai pakai)
        void Revoke(string token);
    }
}
