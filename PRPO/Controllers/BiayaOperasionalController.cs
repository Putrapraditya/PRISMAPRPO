using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Core.Entities;
using static PRPO.Controllers.RABController;
using Newtonsoft.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;

namespace PRPO.Controllers

{
    [Route("BiayaOperasional")]

    public class BiayaOperasionalController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IConfiguration _configuration;


        public BiayaOperasionalController(AppDbContext context, DocumentNumberHelper documentNumberHelper, IConfiguration configuration)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _configuration = configuration;
        }

        #region Biaya Operasional Index
        public IActionResult Index()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            ViewBag.KodeProyek = kodeProyek;
            ViewBag.NamaProyek = NamaProyek;
            return View();
        }

        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {


            // Ambil semua Id dari Rabs untuk join dengan RabDetails
            var rabHeaders = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(r => r.Status == "APPR")
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    TipeLookup = r.TipeLookup.DisplayLookup,
                    KategoriLookup = r.KategoriLookup.DisplayLookup,
                    r.Tahap,
                    r.TipeUnit,
                    r.Total_Unit,
                    r.DibuatOleh  // Tambahkan kolom DibuatOleh
                })
                .ToListAsync();

            var rabHdrIds = rabHeaders.Select(r => r.Id).ToList();

            // Hitung total biaya actual dari RabDetails
            var rabDetailTotals = await _context.RabDetails
                .Include(rd => rd.UraianPekerjaan)
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid))
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    TotalBiayaActual = g.Sum(x => x.Volume * x.Harga_Satuan_Actual)
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => x.TotalBiayaActual);

            // Ambil list uraian pekerjaan dari semua RabDetails yang aktif
            var uraianPekerjaanLookup = await _context.RabDetails
                .Include(rd => rd.UraianPekerjaan)
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid) && rd.UraianPekerjaan != null)
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    UraianList = g.Select(x => x.UraianPekerjaan.NamaPekerjaan).Distinct()
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => string.Join(", ", x.UraianList));

            // Ambil data employee dari database eksternal
            var employeeData = new Dictionary<string, (string AccountNumber, string AccountName)>();

            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            var dibuatOlehList = rabHeaders
                .Where(r => !string.IsNullOrEmpty(r.DibuatOleh))
                .Select(r => r.DibuatOleh)
                .Distinct()
                .ToList();

            if (dibuatOlehList.Any())
            {
                // Gunakan parameterized query untuk keamanan
                var parameters = string.Join(",", dibuatOlehList.Select((_, i) => $"@p{i}"));
                var sql = $"SELECT Employeecode, accountnumber, AccountName FROM DA..HRD_Employee WHERE Employeecode IN ({parameters})";

                using var command = new SqlCommand(sql, connection);
                for (int i = 0; i < dibuatOlehList.Count; i++)
                {
                    command.Parameters.AddWithValue($"@p{i}", dibuatOlehList[i]);
                }

                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    var employeeCode = reader["Employeecode"].ToString();
                    var accountNumber = reader["accountnumber"].ToString();
                    var accountName = reader["AccountName"].ToString();

                    employeeData[employeeCode] = (accountNumber ?? string.Empty, accountName ?? string.Empty);
                }
            }

            // Gabungkan data header dengan total biaya actual, uraian pekerjaan, dan data employee
            var result = rabHeaders.Select(r =>
            {
                string accountNumber = "-";
                string accountName = "-";

                if (!string.IsNullOrEmpty(r.DibuatOleh) && employeeData.TryGetValue(r.DibuatOleh, out var empData))
                {
                    accountNumber = empData.AccountNumber;
                    accountName = empData.AccountName;
                }

                return new
                {
                    Id = r.Id,
                    NoRAB = r.NoRAB,
                    Tipe = r.TipeLookup,
                    Kategori = r.KategoriLookup ?? "-",
                    Tahap = r.Tahap == 0 ? "-" : r.Tahap.ToString(),
                    TipeUnit = r.TipeUnit ?? "-",
                    Total_Unit = r.Total_Unit == 0 ? "-" : r.Total_Unit.ToString(),
                    TotalBiayaActual = rabDetailTotals.TryGetValue(r.Id, out var total) ? total : 0,
                    UraianPekerjaan = uraianPekerjaanLookup.TryGetValue(r.Id, out var uraian) ? uraian : "-",
                    DibuatOleh = r.DibuatOleh ?? "-",  // Hanya menampilkan nilai DibuatOleh
                    AccountNumber = accountNumber,     // Kolom terpisah untuk AccountNumber
                    AccountName = accountName          // Kolom terpisah untuk AccountName
                };
            }).ToList();

            return Json(new { data = result });
        }

        [HttpPost("createBOP")]
        public async Task<IActionResult> createBOP(string Proyekid, string Rabhdrid, string bop_kategori, string nama_pengaju, string no_rek_pengaju)
        {
            // Validasi input dasar
            if (string.IsNullOrEmpty(Proyekid) ||
                string.IsNullOrEmpty(Rabhdrid) ||
                string.IsNullOrEmpty(bop_kategori))
            {
                return BadRequest(new { message = "Data tidak lengkap." });
            }

            // Parse Guid
            if (!Guid.TryParse(Rabhdrid, out Guid rabId))
                return BadRequest(new { message = "RABId tidak valid." });

            if (!Guid.TryParse(bop_kategori, out Guid kategoriId))
                return BadRequest(new { message = "Kategori BOP tidak valid." });

            // Generate nomor BOP
            string documentCode = "BOP";
            var noBOP = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);

            // Ambil user yang login
            var user = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            // Buat entitas baru
            var bopHdr = new BOPHdr
            {
                Id = Guid.NewGuid(),
                NoBOP = noBOP,
                KodeProyek = Proyekid,
                RABId = rabId,
                BOPKategori = kategoriId,
                Nama_Pengaju = nama_pengaju,
                NoRek_Pengaju = no_rek_pengaju,
                ImageID = null, // bisa diisi nanti jika ada upload
                Status = "1",  // contoh: Draft
                DibuatOleh = user,
                DibuatTanggal = DateTime.Now
            };

            // Simpan ke database
            _context.BOPHdrs.Add(bopHdr);
            await _context.SaveChangesAsync();

            // Siapkan respons
            var responseData = new
            {
                bopHdr.Id,
                bopHdr.NoBOP,
                bopHdr.KodeProyek,
                bopHdr.RABId,
                bopHdr.BOPKategori,
                bopHdr.Nama_Pengaju,
                bopHdr.NoRek_Pengaju,
                bopHdr.Status,
                bopHdr.DibuatOleh,
                bopHdr.DibuatTanggal,
                Message = "BOP berhasil dibuat"
            };

            return RedirectToAction("Create", new { id = bopHdr.Id });
        }

        [HttpGet("CreateBOP/{id?}")]
        public async Task<IActionResult> Create(Guid? id)
        {
            // Reset semua ViewBag
            ViewBag.NamaProyek = "-";
            ViewBag.kodeProyek = "";
            ViewBag.NoRAB = "-";
            ViewBag.Tipe = "-";
            ViewBag.Tahap = "-";
            ViewBag.Kategori = "-";
            ViewBag.TipeUnit = "-";
            ViewBag.Total_Unit = "-";
            ViewBag.UraianPekerjaan = "-";
            ViewBag.DibuatOleh = "-";
            ViewBag.AccountNumber = "-";
            ViewBag.AccountName = "-";
            ViewBag.bopkategori = "-";
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;


            if (!id.HasValue)
            {
                return View("YourViewName"); // atau kembalikan error
            }

            // Ambil RABId dari BOPHdr
            var bopHdr = await _context.BOPHdrs
                .Where(x => x.Id == id)
                .Select(x => x.RABId)
                .FirstOrDefaultAsync();

            var bopkategori = await _context.BOPHdrs
                .Include(x => x.BOPKategoriNavigation)
                  .Where(x => x.Id == id)
                  .Select(x => x.BOPKategoriNavigation.DisplayLookup)
                  .FirstOrDefaultAsync();

            // Ambil data RAB berdasarkan RABId
            var rabHeader = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(r => r.Id == bopHdr && r.Status == "APPR")
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    Tipe = r.TipeLookup.DisplayLookup,
                    Kategori = r.KategoriLookup.DisplayLookup,
                    r.Tahap,
                    r.TipeUnit,
                    r.Total_Unit,
                    r.DibuatOleh,
                })
                .FirstOrDefaultAsync();

            if (rabHeader == null)
            {
                return View("YourViewName");
            }

            // Isi ViewBag dengan data umum
            ViewBag.KodeProyek = kodeProyek;
            ViewBag.NamaProyek = NamaProyek;
            ViewBag.kodeProyek = rabHeader.Id.ToString(); // atau Proyek.Id jika beda
            ViewBag.NoRAB = rabHeader.NoRAB ?? "-";
            ViewBag.Tipe = rabHeader.Tipe ?? "-";
            ViewBag.Tahap = rabHeader.Tahap == 0 ? "-" : rabHeader.Tahap.ToString();
            ViewBag.Kategori = rabHeader.Kategori ?? "-";
            ViewBag.TipeUnit = rabHeader.TipeUnit ?? "-";
            ViewBag.Total_Unit = rabHeader.Total_Unit == 0 ? "-" : rabHeader.Total_Unit.ToString();
            ViewBag.bopkategori = bopkategori;

            // Hitung total biaya actual
            var totalBiayaActual = await _context.RabDetails
                .Where(rd => rd.Rabhdrid == rabHeader.Id && rd.Status == true)
                .SumAsync(rd => rd.Volume * rd.Harga_Satuan_Actual);

            // Ambil uraian pekerjaan
            var uraianList = await _context.RabDetails
                .Include(rd => rd.UraianPekerjaan)
                .Where(rd => rd.Rabhdrid == rabHeader.Id && rd.Status == true && rd.UraianPekerjaan != null)
                .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                .Distinct()
                .ToListAsync();

            ViewBag.UraianPekerjaan = string.Join(", ", uraianList);

            // Ambil data employee (Dibuat Oleh)
            ViewBag.DibuatOleh = rabHeader.DibuatOleh ?? "-";

            var accountNumber = "-";
            var accountName = "-";

            if (!string.IsNullOrEmpty(rabHeader.DibuatOleh))
            {
                using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
                await connection.OpenAsync();

                var sql = "SELECT accountnumber, AccountName FROM DA..HRD_Employee WHERE Employeecode = @empCode";
                using var command = new SqlCommand(sql, connection);
                command.Parameters.AddWithValue("@empCode", rabHeader.DibuatOleh);

                using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    accountNumber = reader["accountnumber"]?.ToString() ?? "-";
                    accountName = reader["AccountName"]?.ToString() ?? "-";
                }
            }

            ViewBag.AccountNumber = accountNumber;
            ViewBag.AccountName = accountName;

            // Kirim ke view
            // Bisa gunakan id di sini untuk ambil data atau set ViewBag, dll
            return View();
        }


        [HttpGet("GetKategoriOptions")]
        public async Task<IActionResult> GetTipeOptions()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var tipe = await _context.LookupDetails
                .Where(x => x.Kode == "BOPKG")
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(tipe);
        }

        private async Task<string> GenerateNextKategoriCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "BOPKG")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }


        [HttpPost("Create-Kategori")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateKategori([FromBody] CreateKategoriModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (string.IsNullOrEmpty(model.displayLookup))
                return Json(new { success = false, message = "Nama kategori tidak boleh kosong." });
            var newKodekg = await GenerateNextKategoriCode();

            var lookupDetail = new LookupDetail
            {
                Kode = "BOPKG",
                KodeLookup = newKodekg,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Kategori berhasil ditambahkan.", data = lookupDetail });
        }

        public class CreateKategoriModel
        {
            public string displayLookup { get; set; }
            public string kodeLookup { get; set; }
        }


        [HttpPost("UploadFiles")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)] // 10MB
        [RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)] // 10MB
        public async Task<IActionResult> UploadFiles(List<IFormFile> files, [FromQuery] string norab)
        {
            try
            {
                if (string.IsNullOrEmpty(norab))
                    return BadRequest(new { message = "Nomor RAB tidak valid." });

                // Sanitize the norab parameter to prevent path traversal attacks
                var sanitizedNorab = Path.GetFileName(norab);
                if (string.IsNullOrEmpty(sanitizedNorab))
                    return BadRequest(new { message = "Nomor RAB tidak valid." });

                if (files == null || files.Count == 0)
                    return BadRequest(new { message = "Tidak ada file yang diupload." });

                var uploadedFiles = new List<object>();
                var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                var uploadPath = Path.Combine(wwwRootPath, "uploads", sanitizedNorab);

                if (!Directory.Exists(uploadPath))
                    Directory.CreateDirectory(uploadPath);

                foreach (var file in files)
                {
                    // Validasi file
                    if (file.Length == 0)
                        continue;

                    // Validasi ekstensi file
                    var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".pdf", ".doc", ".docx", ".xls", ".xlsx" };
                    var fileExtension = Path.GetExtension(file.FileName).ToLower();

                    if (!allowedExtensions.Contains(fileExtension))
                        return BadRequest(new { message = $"Format file {file.FileName} tidak didukung." });

                    var storedName = $"{Guid.NewGuid()}{fileExtension}";
                    var filePath = Path.Combine(uploadPath, storedName);

                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await file.CopyToAsync(stream);
                    }

                    var fileEntity = new FileAttachment
                    {
                        Id = Guid.NewGuid(),
                        OriginalName = file.FileName,
                        StoredName = storedName,
                        UploadPath = $"/uploads/{norab}",
                        Size = file.Length,
                        MimeType = file.ContentType,
                        SessionId = norab,
                        UploadedAt = DateTime.UtcNow
                    };

                    _context.FileAttachments.Add(fileEntity);
                    uploadedFiles.Add(new
                    {
                        originalName = fileEntity.OriginalName,
                        size = fileEntity.Size,
                        uploadedAt = fileEntity.UploadedAt
                    });
                }

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "File berhasil diupload",
                    count = uploadedFiles.Count,
                    files = uploadedFiles
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Terjadi kesalahan internal",
                    error = ex.Message
                });
            }
        }

        // Model


        #endregion


        //[HttpPost("CreateBOP")]
        //public async Task<IActionResult> Create(model)
        //{
        //    string documentCode = "BOP";
        //    var kodeRAB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
        //    return View();
        //}


    }
}


