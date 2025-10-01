using System;
using System.Threading.Tasks;

namespace PRPO.Web.Services
{
    public interface IResetPinService
    {
        Task<(int? jarakSendOtp, DateTimeOffset? nextOtpTime)> GenerateOtpAsync(string userId, string otp);
        Task<(int? jarakSendOtp, DateTimeOffset? nextOtpTime)> GetNextOtpInfoAsync(string userId);
        Task ResetPinAsync(string userId, string otp);
    }
}
