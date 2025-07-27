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
        public IActionResult UploadFiles(IFormFile files, string sessionId)
        {
            try
            {
                if (files == null || files.Length == 0)
                    return BadRequest(new { success = false, message = "Tidak ada file yang diupload. fdsfdsfsfsfsdssdf" });

                var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
                Directory.CreateDirectory(uploadsFolder);

                var storedName = $"{Guid.NewGuid()}_{DateTime.Now.Ticks}_{Path.GetFileName(files.FileName)}";
                var filePath = Path.Combine(uploadsFolder, storedName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    files.CopyTo(stream);
                }

                var fileAttachment = new FileAttachment
                {
                    Id = Guid.NewGuid(),
                    OriginalName = files.FileName,
                    StoredName = storedName,
                    UploadPath = filePath,
                    Size = files.Length,
                    SessionId = sessionId, // ✅ Pastikan ini benar
                    MimeType = files.ContentType,
                    UploadedAt = DateTime.Now
                };

                _context.FileAttachments.Add(fileAttachment);
                _context.SaveChanges();

                return Json(new { success = true, message = $"File {files.FileName} berhasil diupload." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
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
    }
}