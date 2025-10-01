using System;
using System.ComponentModel.DataAnnotations;

namespace PRPO.Web.Models
{
    public class ResetPinVM
    {
        public string? EmployeeCode { get; set; }

        // Tidak wajib lagi (captcha hanya untuk SendOtp)
        [StringLength(6, MinimumLength = 4)]
        public string? Captcha { get; set; }

        [Display(Name = "Kode OTP")]
        [StringLength(6, MinimumLength = 6, ErrorMessage = "OTP harus 6 digit.")]
        public string? Otp { get; set; }

        public DateTimeOffset? NextOtpTime { get; set; }
        public int? JarakSendOtpMinutes { get; set; }

        public string? MessageHtml { get; set; }
        public bool SendOtpDisabled { get; set; }
    }
}
