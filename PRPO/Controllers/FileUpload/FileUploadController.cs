using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.Linq;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;

namespace PRPO.Controllers
{
    [Route("Upload")]
    public class UploadController : Controller
    {
        private readonly AppDbContext _context;

        public UploadController(AppDbContext context)
        {
            _context = context;
        }
        [HttpGet]
        public IActionResult Index()
        {
            return View(); // Views/Upload/Index.cshtml
        }
        [HttpGet("GetFilesBySession")]
        public IActionResult GetFilesBySession(string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId))
                return BadRequest(new { message = "Session ID tidak valid." });

            var files = _context.FileAttachments
                .Where(f => f.SessionId == sessionId)
                .Select(f => new
                {
                    f.Id,
                    f.OriginalName,
                    f.UploadPath
                })
                .ToList();

            return Json(new { files = files });
        }

        [HttpPost("UploadFiles")]
        [RequestFormLimits(MultipartBodyLengthLimit = 50 * 1024 * 1024)] // Max 50MB
        [RequestSizeLimit(50 * 1024 * 1024)]
        public async Task<IActionResult> UploadFiles(List<IFormFile> files, string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId))
                return BadRequest(new { success = false, message = "Session ID kosong." });

            if (files == null || !files.Any())
                return BadRequest(new { success = false, message = "Tidak ada file." });

            if (files.Count > 10)
                return BadRequest(new { success = false, message = "Maksimal 10 file." });

            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
            Directory.CreateDirectory(uploadsFolder);

            var uploadedFiles = new List<object>();

            foreach (var file in files)
            {
                if (file.Length > 10 * 1024 * 1024) // Max 10MB per file
                    return BadRequest(new { success = false, message = $"{file.FileName} melebihi 10MB." });

                var storedName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
                var filePath = Path.Combine(uploadsFolder, storedName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }

                var fileAttachment = new FileAttachment
                {
                    Id = Guid.NewGuid(),
                    OriginalName = file.FileName,
                    StoredName = storedName,
                    UploadPath = $"/uploads/{storedName}",
                    Size = file.Length,
                    SessionId = sessionId,
                    MimeType = file.ContentType,
                    UploadedAt = DateTime.Now
                };

                _context.FileAttachments.Add(fileAttachment);
                await _context.SaveChangesAsync();

                uploadedFiles.Add(new
                {
                    id = fileAttachment.Id,
                    originalName = fileAttachment.OriginalName,
                    storedName = fileAttachment.StoredName,
                    size = fileAttachment.Size,
                    uploadPath = fileAttachment.UploadPath,
                    mimeType = fileAttachment.MimeType
                });
            }

            return Json(new { success = true, message = $"{uploadedFiles.Count} file berhasil diupload.", files = uploadedFiles });
        }

        [HttpGet("CheckSessionId")]
        public IActionResult CheckSessionId(string sessionId)
        {
            try
            {
                var exists = _context.FileAttachments.Any(f => f.SessionId == sessionId);
                var files = _context.FileAttachments
                    .Where(f => f.SessionId == sessionId)
                    .Select(f => new
                    {
                        f.Id,
                        f.OriginalName,
                        f.StoredName,
                        f.Size,
                        f.UploadPath,
                        f.MimeType
                    })
                    .ToList();

                return Json(new
                {
                    exists = exists,
                    files = files
                });
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpDelete("DeleteFile")]
        public IActionResult DeleteFile(Guid fileId)
        {
            try
            {
                var file = _context.FileAttachments.Find(fileId);
                if (file == null)
                    return Json(new { success = false, message = "File tidak ditemukan." });

                var filePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", file.UploadPath.TrimStart('/'));
                if (System.IO.File.Exists(filePath))
                    System.IO.File.Delete(filePath);

                _context.FileAttachments.Remove(file);
                _context.SaveChanges();

                return Json(new { success = true, message = "File berhasil dihapus." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost("SyncFiles")]
        public async Task<IActionResult> SyncFiles([FromBody] SyncDto dto)
        {
            if (string.IsNullOrEmpty(dto.SessionId))
                return BadRequest(new { success = false, message = "Session ID kosong." });

            // 1. Hapus file yang tidak ada di dto.KeepIds
            var toDelete = _context.FileAttachments
                .Where(f => f.SessionId == dto.SessionId && !dto.KeepIds.Contains(f.Id))
                .ToList();

            foreach (var file in toDelete)
            {
                var physical = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", file.UploadPath.TrimStart('/'));
                if (System.IO.File.Exists(physical)) System.IO.File.Delete(physical);
                _context.FileAttachments.Remove(file);
            }

            // 2. Simpan file baru yang dikirim via form (UploadFiles) sudah tersimpan sebelumnya
            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        public class SyncDto
        {
            public string SessionId { get; set; } = default!;
            public List<Guid> KeepIds { get; set; } = new();
        }
    }
}