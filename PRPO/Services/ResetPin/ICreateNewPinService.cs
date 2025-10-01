// /Services/ICreateNewPinService.cs
using System.Threading.Tasks;

namespace PRPO.Web.Services
{
    public interface ICreateNewPinService
    {
        /// <summary>
        /// Entry point generik untuk simpan PIN via spUM_Change_PINDCTWEB.
        /// </summary>
        /// <param name="userId">ID user.</param>
        /// <param name="newPin">PIN baru (6 digit).</param>
        /// <param name="act">"RESET" untuk alur reset via OTP, "CHANGE" untuk ganti PIN biasa.</param>
        /// <param name="pinOld">Wajib diisi kalau act = "CHANGE". Null/empty kalau "RESET".</param>
        Task SetPinAsync(string userId, string newPin, string act, string? pinOld = null);

        /// <summary>
        /// Helper untuk alur RESET (setelah OTP berhasil).
        /// </summary>
        Task SetNewPinAfterResetAsync(string userId, string newPin);

        /// <summary>
        /// Helper untuk alur CHANGE (ganti PIN biasa dengan PIN lama).
        /// </summary>
        Task ChangeExistingPinAsync(string userId, string newPin, string pinOld);
    }
}
