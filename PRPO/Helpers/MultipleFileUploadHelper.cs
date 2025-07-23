using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;


namespace PRPO.Helpers
{
    public class MultipleFileUploadHelper
    {
        private readonly AppDbContext _dbContext;
        private readonly string _uploadFolderPhysical;
        private readonly string _uploadFolderRelative;

        public MultipleFileUploadHelper(AppDbContext dbContext)
        {
            _dbContext = dbContext;

            // Folder relatif dan fisik
            _uploadFolderRelative = Path.Combine("uploads", "upload"); // 👉 relative path for URL
            _uploadFolderPhysical = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", _uploadFolderRelative); // 👉 physical path

            if (!Directory.Exists(_uploadFolderPhysical))
            {
                Directory.CreateDirectory(_uploadFolderPhysical);
            }
        }

        /// <summary>
        /// Upload multiple files and return metadata.
        /// </summary>
        /// <param name="files">List of files from form</param>
        /// <param name="maxFileCount">Max files allowed</param>
        public async Task<FileAttachment> UploadFileAsync(IFormFile file)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("File kosong.");

            var uploadFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "upload");
            if (!Directory.Exists(uploadFolder))
                Directory.CreateDirectory(uploadFolder);

            var storedFileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
            var fullPath = Path.Combine(uploadFolder, storedFileName);

            using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            // Simpan info file ke database, misalnya:
            var fileAttachment = new FileAttachment
            {   
                Id = Guid.NewGuid(),
                OriginalName = file.FileName,
                StoredName = storedFileName,
                Size = file.Length,
                MimeType = file.ContentType,
                UploadPath = Path.Combine("uploads", "upload", storedFileName).Replace("\\", "/"),
                UploadedAt = DateTime.Now
            };

            // Simpan ke DB (sesuaikan konteks db kamu)
            _dbContext.FileAttachments.Add(fileAttachment);
            await _dbContext.SaveChangesAsync();

            return fileAttachment;
        }

    }
}
