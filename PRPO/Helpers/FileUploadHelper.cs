using Microsoft.AspNetCore.Http;
using System;
using System.IO;
using System.Threading.Tasks;

namespace PRPO.Helpers
{
    public static class FileUploadHelper
    {
        private const long MAX_FILE_SIZE = 1 * 1024 * 1024; // 1MB
        private static readonly string[] ALLOWED_EXTENSIONS = { ".jpg", ".jpeg", ".png" };

        public static async Task<(bool Success, string FilePath, string ErrorMessage)> UploadFileAsync(
            IFormFile file, string basePath, string subPath)
        {
            if (file == null || file.Length <= 0)
            {
                return (false, null, "File tidak boleh kosong.");
            }

            if (file.Length > MAX_FILE_SIZE)
            {
                return (false, null, "Ukuran file maksimal 1 MB.");
            }

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!ALLOWED_EXTENSIONS.Contains(ext))
            {
                return (false, null, "Format file tidak didukung. Hanya JPG, JPEG, PNG yang diperbolehkan.");
            }

            var folderPath = Path.Combine(basePath, subPath);
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
            }

            var fileName = $"{Guid.NewGuid()}_{file.FileName}";
            var filePath = Path.Combine(folderPath, fileName);
            var relativePath = $"{subPath.Replace("\\", "/")}/{fileName}";

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return (true, relativePath, null);
        }

        /// <summary>
        /// Fungsi khusus untuk upload file SVG tanpa batas ukuran
        /// </summary>
        public static async Task<(bool Success, string FilePath, string ErrorMessage)> UploadSvgFileAsync(
            IFormFile file, string basePath, string subPath)
        {
            if (file == null || file.Length <= 0)
            {
                return (false, null, "File SVG tidak boleh kosong.");
            }

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".svg")
            {
                return (false, null, "Hanya file berformat SVG yang diperbolehkan.");
            }

            var folderPath = Path.Combine(basePath, subPath);
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
            }

            var fileName = $"{Guid.NewGuid()}_{file.FileName}";
            var filePath = Path.Combine(folderPath, fileName);
            var relativePath = $"{subPath.Replace("\\", "/")}/{fileName}";

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return (true, relativePath, null);
        }
    }
}