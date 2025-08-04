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
using Microsoft.Identity.Client;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;
using System.Linq;
using System.Data;

namespace PRPO.Controllers

{
    [Route("BiayaOperasional")]

    public class BiayaOperasionalController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _webHostEnvironment;


        public BiayaOperasionalController(AppDbContext context, DocumentNumberHelper documentNumberHelper, IConfiguration configuration, IWebHostEnvironment webHostEnvironment)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _configuration = configuration;
            _webHostEnvironment = webHostEnvironment;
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


        [HttpGet("GetDataalldatabopBiayaOperasional")]
        public async Task<JsonResult> GetData(
     [FromQuery] DateTimeOffset? startDate = null,
     [FromQuery] DateTimeOffset? endDate = null,
     [FromQuery] string kategori = null)
        {
            // ---------------------------------
            // 1. Build default / supplied range
            // ---------------------------------
            var now = DateTimeOffset.UtcNow;
            var actualStart = startDate?.UtcDateTime.Date
                              ?? now.AddMonths(-1).UtcDateTime.Date;
            var actualEnd = endDate?.UtcDateTime.Date.AddDays(1)   // +1 day inclusive
                              ?? now.UtcDateTime.Date.AddDays(1);

            // ---------------------------------
            // 2. Build query with filters
            // ---------------------------------
            var query = _context.BOPHdrs
                .Include(h => h.RAB)
                .Include(h => h.BOPKategoriNavigation)
                .Where(h => h.DibuatTanggal >= actualStart && h.DibuatTanggal < actualEnd);

            // Tambahkan filter keterangan hanya jika tidak null/empty
            if (!string.IsNullOrWhiteSpace(kategori))
            {
                query = query.Where(h => h.BOPKategoriNavigation != null
                                   && h.BOPKategoriNavigation.DisplayLookup.Contains(kategori));
            }

            // ---------------------------------
            // 3. Select result dengan proyeksi
            // ---------------------------------
            var data = await query.Select(hdr => new
            {
                hdr.Id,
                NoBOP = hdr.NoBOP,
                Status = hdr.Status == "NEW" ? "New" :
         hdr.Status == "SMBT" ? "Submitted" :
         hdr.Status == "VFER" ? "Need Verified" :
         hdr.Status == "DECL" ? "Decline" :
         hdr.Status == "VERIF" ? "Verified" :
         hdr.Status == "COMPL" ? "Complited" :
         hdr.Status == "DEL" ? "Deleted" : "Unknown",
                RabId = hdr.RABId,
                NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
                Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
                Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",
                TotalBiaya = _context.BOPDtls
                          .Where(dtl => dtl.BOPId == hdr.Id)
                          .Sum(dtl => (decimal?)dtl.Total) ?? 0,
                DibuatOleh = hdr.DibuatOleh,
                DibuatTanggal = hdr.DibuatTanggal,
                DieditOleh = hdr.DieditOleh,
                DieditTanggal = hdr.DieditTanggal,
                canedit = hdr.Status == "NEW",
                canview = hdr.Status != "NEW",
                canSend = hdr.Status == "NEW",
                candownload = hdr.Status == "VERIF" || hdr.Status == "COMPL"
            })
  .ToListAsync();

            return new JsonResult(new { data });
        }

        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {

            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            // Ambil semua Id dari Rabs untuk join dengan RabDetails
            var rabHeaders = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(r => r.Status == "APPR" && r.KodeProyek == kodeProyek)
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
        [HttpGet("GetCurrentEmployee")]
        public async Task<IActionResult> GetCurrentEmployee()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized("User ID tidak ditemukan.");

            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            using var command = new SqlCommand(
                "SELECT accountnumber AS AccountNumber, AccountName AS AccountName " +
                "FROM DA..HRD_Employee WHERE Employeecode = @userId", connection);
            command.Parameters.AddWithValue("@userId", userId);

            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return Json(new
                {
                    AccountNumber = reader["AccountNumber"].ToString() ?? "-",
                    AccountName = reader["AccountName"].ToString() ?? "-"
                });
            }

            return Json(new { AccountNumber = "-", AccountName = "-" });
        }

        [HttpGet("getdatabopdetail/{id}")]
        public async Task<IActionResult> detdetail(Guid id)
        {

            //  ViewBag.bopid
            var detail = await _context.BOPDtls
                .Include(x => x.BOP)
                  .Where(x => x.BOPId == id)
                  .Select((x) => new {
                      x.Id,
                      x.Item,
                      NoRAB = x.BOP.RAB != null ? x.BOP.RAB.NoRAB : "-",
                      x.Kuantitas,
                      x.Satuan,
                      HargaSatuan = x.HargaSatuan ?? 0,
                      Diskon = x.Diskon ?? 0,
                      HargaDiskon = (x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100),
                      PPN = x.PPN ?? 0,
                      HargaPPN = ((x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100)) * (decimal)(x.PPN ?? 0) / 100,
                      TotalBiaya = x.Total ?? 0
                  })
                  .ToListAsync();

            return Json(new { data = detail });
        }

        [HttpPost("createBOP")]
        [ValidateAntiForgeryToken]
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
                SessionId = Guid.NewGuid().ToString(),
                Status = "NEW",  // contoh: Draft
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

        [HttpGet("CreateBOP/{id}")]
        public async Task<IActionResult> Create(Guid? id)
        {
            // Reset semua ViewBag
            ViewBag.NamaProyek = "-";
            ViewBag.kodeProyek = "";
            ViewBag.NoRAB = "-";
            ViewBag.NoBOP = "-";
            ViewBag.NoRABid = "-";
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
            ViewBag.SessionId = "";
            ViewBag.SessionId = ""; // default

            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;


            if (!id.HasValue)
            {
                return View("YourViewName"); // atau kembalikan error
            }

            // Ambil RABId dari BOPHdr
            var bopHdr = await _context.BOPHdrs
     .Where(x => x.Id == id)
     .Select(x => new {
         x.RABId,
         x.SessionId,
         x.NoBOP,
         x.Nama_Pengaju,
         x.NoRek_Pengaju

     })
     .FirstOrDefaultAsync();

            if (bopHdr == null)
            {
                ViewBag.SessionId = Guid.NewGuid().ToString();
            }
            else
            {
                ViewBag.SessionId = bopHdr.SessionId; // Gunakan yang ada
            }

            var bopkategori = await _context.BOPHdrs
                .Include(x => x.BOPKategoriNavigation)
                  .Where(x => x.Id == id)
                  .Select(x => x.BOPKategoriNavigation.DisplayLookup)
                  .FirstOrDefaultAsync();

            ViewBag.SessionId = bopHdr.SessionId;
            ViewBag.NoBOP = bopHdr.NoBOP;
            // Ambil data RAB berdasarkan RABId
            var rabHeader = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(r => r.Id == bopHdr.RABId && r.Status == "APPR")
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
            ViewBag.bopid = id;
            ViewBag.KodeProyek = kodeProyek;
            ViewBag.NamaProyek = NamaProyek;
            ViewBag.kodeProyek = rabHeader.Id.ToString(); // atau Proyek.Id jika beda
            ViewBag.NoRAB = rabHeader.NoRAB ?? "-";
            ViewBag.NoRABid = rabHeader.Id.ToString();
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
            ViewBag.AccountNumber = bopHdr.NoRek_Pengaju;
            ViewBag.AccountName = bopHdr.Nama_Pengaju;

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

        [HttpGet("GetKategoriOptionsfilter")]
        public async Task<IActionResult> GetTipeOptionsfilter()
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
                    Value = x.DisplayLookup,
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

        [HttpPost("Createdatabopdtl")]
        public async Task<IActionResult> Create([FromBody] BOPDtlRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }


            try
            {
                var totalDetail = await _context.RabDetails
       .Where(d => d.Id == request.Uraian_Material)
       .Select(d => d.Total_Biaya)
       .FirstOrDefaultAsync();

                // If no matching RAB detail found
                if (totalDetail == 0)
                {
                    return Ok(new { message = "RAB detail tidak ditemukan atau tidak aktif", Type = "warning" });
                }

                if (request.Total > totalDetail)
                {
                    return Ok(new { message = "Total Biaya melebihi total biaya RAB", Type = "info" });
                }


                var bopDetail = new BOPDtl
                {
                    Id = Guid.NewGuid(),
                    BOPId = request.BOPId,
                    Uraian_Material = request.Uraian_Material,
                    Item = request.Item?.Trim(),
                    Kuantitas = request.Kuantitas ?? 0,
                    Satuan = request.Satuan?.Trim(),
                    HargaSatuan = request.HargaSatuan ?? 0,
                    Diskon = request.Diskon ?? 0,
                    PPN = request.PPN ?? 0,
                    Total = request.Total ?? 0
                };

                _context.BOPDtls.Add(bopDetail);
                await _context.SaveChangesAsync();

                return Ok(new { message = "Data berhasil disimpan",Type = "success" });
            }
            catch (Exception ex)
            {
                // Lihat error di postman / console
                throw;
            }
        }

        public class BOPDtlRequest
        {
            public Guid? BOPId { get; set; }
            public Guid? Uraian_Material { get; set; }
            public string? Item { get; set; }
            public int? Kuantitas { get; set; }
            public string? Satuan { get; set; }
            public decimal? HargaSatuan { get; set; }
            public int? Diskon { get; set; }
            public int? PPN { get; set; }
            public decimal? Total { get; set; }
        }

        [HttpGet("getdatadetailbopdetail/{id}")]
        public async Task<IActionResult> GetDataDetailBopDetail(Guid id)
        {
            var data = await _context.BOPDtls
                .Where(x => x.BOPId == id)
                .Select(x => new
                {
                    x.Id,
                    x.BOPId,
                    x.Uraian_Material,
                    x.Item,
                    x.Kuantitas,
                    x.Satuan,
                    x.HargaSatuan,
                    x.Diskon,
                    x.PPN,
                    x.Total,
                    HargaDiskon = x.HargaSatuan != null && x.Diskon != null
                        ? x.HargaSatuan - (x.HargaSatuan * x.Diskon / 100)
                        : x.HargaSatuan,
                    HargaPPN = x.HargaSatuan != null && x.Diskon != null && x.PPN != null
                        ? (x.HargaSatuan - (x.HargaSatuan * x.Diskon / 100)) * (1 + (x.PPN.Value / 100m))
                        : x.HargaSatuan
                })
                .ToListAsync();

            return Json(data);
        }

        [HttpPut("SendSummitData/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendSummitData(Guid id)
        {
            try
            {
                var bop = await _context.BOPHdrs.FindAsync(id);

                if (bop == null)
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Data tidak ditemukan.",
                        type = "error"
                    });
                }
                var bopdtl = await _context.BOPDtls.Where(x => x.BOPId == id).ToListAsync();

                if (!bopdtl.Any())
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Silahkan input Data detail terlebih dahulu",
                        type = "info"  // 👈 Ini akan muncul sebagai info (biru)
                    });
                }

                if (bop.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari NEW.",
                        type = "warning"  // 👈 Warning (kuning)
                    });
                }

                bop.Status = "SMBT";
                bop.Approval = 0;
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    message = "Status berhasil diperbarui dan data telah dikirim.",
                    type = "success"
                });
            }
            catch (Exception ex)
            {

                return Ok(new
                {
                    success = false,
                    message = "Terjadi kesalahan internal server.",
                    type = "error",
                    error = ex.Message
                });
            }
        }

        #endregion

        #region Approval Biaya Operasiona;
        [HttpGet("Approval")]
        public async Task<IActionResult> ApprovalBOP()
        {
           return View();
        }

        [HttpGet("Getapproval1DataalldatabopBiayaOperasional")]
        public async Task<JsonResult> GetapprovalData()
        {
            var data = await _context.BOPHdrs
     .Include(h => h.RAB)
     .Include(h => h.BOPKategoriNavigation)
      .Where(x => x.Status == "SMBT" && x.Approval == 0)
   .Select(hdr => new
   {
       hdr.Id,
       NoBOP = hdr.NoBOP,
       Status = hdr.Status == "NEW" ? "New" :
         hdr.Status == "SMBT" ? "Submitted" :
         hdr.Status == "VFER" ? "Need Verified" :
         hdr.Status == "DECL" ? "Decline" :
         hdr.Status == "VERIF" ? "Verified" :
         hdr.Status == "COMPL" ? "Complited" :
         hdr.Status == "DEL" ? "Deleted" : "Unknown",
       RabId = hdr.RABId,
       NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
       Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
       Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",
       TotalBiaya = _context.BOPDtls
                    .Where(dtl => dtl.BOPId == hdr.Id)
                    .Sum(dtl => (decimal?)dtl.Total) ?? 0,
       DibuatOleh = hdr.DibuatOleh,
       DibuatTanggal = hdr.DibuatTanggal,
       DieditOleh = hdr.DieditOleh,
       DieditTanggal = hdr.DieditTanggal
   })
     .ToListAsync();

            return new JsonResult(new { data });
        }
        #endregion

        #region Approval 2 Biaya Operasiona;
        [HttpGet("Approval2")]
        public async Task<IActionResult> Approval2BOP()
        {
            return View();
        }

        [HttpGet("Getapproval2DataalldatabopBiayaOperasional")]
        public async Task<JsonResult> Getapproval2Data()
        {
            var data = await _context.BOPHdrs
     .Include(h => h.RAB)
     .Include(h => h.BOPKategoriNavigation)
      .Where(x => x.Status == "VFER" && x.Approval2 == 0)
   .Select(hdr => new
   {
       hdr.Id,
       NoBOP = hdr.NoBOP,
       Status = hdr.Status == "NEW" ? "New" :
         hdr.Status == "SMBT" ? "Submitted" :
         hdr.Status == "VFER" ? "Need Verified" :
         hdr.Status == "DECL" ? "Decline" :
         hdr.Status == "VERIF" ? "Verified" :
         hdr.Status == "COMPL" ? "Complited" :
         hdr.Status == "DEL" ? "Deleted" : "Unknown",
       RabId = hdr.RABId,
       NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
       Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
       Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",
       TotalBiaya = _context.BOPDtls
                    .Where(dtl => dtl.BOPId == hdr.Id)
                    .Sum(dtl => (decimal?)dtl.Total) ?? 0,
       DibuatOleh = hdr.DibuatOleh,
       DibuatTanggal = hdr.DibuatTanggal,
       DieditOleh = hdr.DieditOleh,
       DieditTanggal = hdr.DieditTanggal
   })
     .ToListAsync();

            return new JsonResult(new { data });
        }
        #endregion

        #region Detail BOP approval 1

        [HttpGet("DetailApproval1BOP/{id}")]
        public async Task<IActionResult> DetailBOP(Guid id)
        {
            var employeeData = new Dictionary<string, (string AccountNumber, string AccountName)>();

            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bophdr = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    Id = x.Id,
                    NoBOP = x.NoBOP,
                    BOPKategori = x.BOPKategori.HasValue ? x.BOPKategori.ToString() : "-",
                    NoRAB = x.RAB.NoRAB ?? "-",
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    TipeUnit = x.RAB.TipeUnit ?? "-",
                    DibuatOleh = x.RAB.DibuatOleh,
                    Sessionid = x.SessionId,
                    RabHdrId = x.RAB.Id // Assuming RabHdrId is the correct property name and is of type Guid
                })
                .FirstOrDefaultAsync();

            if (bophdr != null)
            {
                var dibuatOlehList = new List<string> { bophdr.DibuatOleh };

                if (dibuatOlehList.Any())
                {
                    // Gunakan parameterized query untuk keamanan
                    var parameters = string.Join(",", dibuatOlehList.Select((_, i) => $"@p{i}"));
                    var sql = $"SELECT Employeecode, accountnumber, AccountName FROM DA..HRD_Employee WHERE Employeecode IN ({parameters})";

                    using var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                    using var command = new SqlCommand(sql, connection);
                    for (int i = 0; i < dibuatOlehList.Count; i++)
                    {
                        command.Parameters.AddWithValue($"@p{i}", dibuatOlehList[i]);
                    }

                    await connection.OpenAsync();
                    using var reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        var employeeCode = reader["Employeecode"].ToString();
                        var accNumber = reader["accountnumber"].ToString(); // Renamed to avoid conflict
                        var accName = reader["AccountName"].ToString(); // Renamed to avoid conflict

                        employeeData[employeeCode] = (accNumber ?? string.Empty, accName ?? string.Empty);
                    }
                }

                var rabHdrIds = new List<Guid> { bophdr.RabHdrId }; // Assuming RabHdrId is of type Guid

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

                ViewBag.Namaproyek = NamaProyek;
                ViewBag.NoBOP = bophdr.NoBOP;
                ViewBag.bopId = bophdr.Id;
                ViewBag.BOPKategori = bophdr.BOPKategori;
                ViewBag.NoRAB = bophdr.NoRAB;
                ViewBag.Tipe = bophdr.Tipe;
                ViewBag.Kategori = bophdr.Kategori;
                ViewBag.Tahap = bophdr.Tahap;
                ViewBag.TipeUnit = bophdr.TipeUnit;
                ViewBag.sesssionid = bophdr.Sessionid;

                string accountNumber = string.Empty;
                string accountName = string.Empty;
                if (employeeData.TryGetValue(bophdr.DibuatOleh, out var employeeInfo))
                {
                    accountNumber = employeeInfo.AccountNumber;
                    accountName = employeeInfo.AccountName;
                }

                ViewBag.accountNumber = accountNumber;
                ViewBag.accountName = accountName;
                ViewBag.UraianPekerjaan = uraianPekerjaanLookup.TryGetValue(bophdr.RabHdrId, out var uraian)
                                          ? uraian
                                          : "-";
            }

            return View();
        }

        [HttpGet("getdatadetailBOP/{id}")]
        public async Task<IActionResult> GetDataDetailBOP(Guid id)
        {
            //  ViewBag.bopid
            var detail = await _context.BOPDtls
                .Include(x => x.BOP)
                .Include(x => x.Rabdetail)
                  .Where(x => x.BOPId == id)
                  .Select((x) => new {
                      x.Id,
                      x.Item,
                      Tahap = x.BOP.RAB.Tahap == 0 ? "-" : x.BOP.RAB.Tahap.ToString(),
                      UraianPekerjaan = x.Rabdetail.UraianPekerjaan.NamaPekerjaan,
                      uraianMaterial = _context.MsSewas.Where(mi => mi.Id == x.Rabdetail.Uraian_material).Select(mi => mi.namaItem).FirstOrDefault(),
                      NoRAB = x.BOP.RAB != null ? x.BOP.RAB.NoRAB : "-",
                      x.Kuantitas,
                      x.Satuan,
                      HargaSatuan = x.HargaSatuan ?? 0,
                      Diskon = x.Diskon ?? 0,
                      HargaDiskon = (x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100),
                      PPN = x.PPN ?? 0,
                      HargaPPN = ((x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100)) * (decimal)(x.PPN ?? 0) / 100,
                      TotalBiaya = x.Total ?? 0
                  })
                  .ToListAsync();

            return Json(new { data = detail });
        }


        [HttpGet("GetMaterialBOPListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            // Ambil semua data yang dibutuhkan
            var rabDetails = await _context.RabDetails
                .Where(r => r.Rabhdrid == id && r.Uraian_material != null && r.Jenis == "BOP")
                .ToListAsync();

            var bopDetails = await _context.BOPDtls
                .Include(b => b.BOP)
                .Where(b => b.BOP.RABId == id)
                .ToListAsync();

            // Filter RabDetails berdasarkan kondisi BOP
            var filteredRabIds = new HashSet<Guid>();

            foreach (var rab in rabDetails)
            {
                var relatedBops = bopDetails.Where(b => b.BOP.RABId == rab.Rabhdrid).ToList();

                if (!relatedBops.Any())
                {
                    // Jika tidak ada BOP, tampilkan
                    filteredRabIds.Add(rab.Id);
                    continue;
                }

                foreach (var bop in relatedBops)
                {
                    if (!string.IsNullOrEmpty(bop.Item)) // Periksa apakah Item memiliki value
                    {
                        var totalRab = rab.Volume * rab.Harga_Satuan;
                        // Jika Total di BOP kurang dari total RAB, tampilkan
                        if (bop.Total < totalRab)
                        {
                            filteredRabIds.Add(rab.Id);
                            break; // Keluar dari loop jika sudah memenuhi kondisi
                        }
                    }
                    else // Item di BOPDtls NULL atau empty string
                    {
                        var volumeActual = rab.VolumeActual;
                        if (volumeActual < rab.Volume)
                        {
                            filteredRabIds.Add(rab.Id);
                            break; // Keluar dari loop jika sudah memenuhi kondisi
                        }
                    }
                }
            }

            // Dapatkan MsSewa yang sesuai dengan RabDetails yang difilter
            var msSewaIds = rabDetails
                .Where(r => filteredRabIds.Contains(r.Id))
                .Select(r => r.Uraian_material.Value)
                .Distinct()
                .ToList();

            var result = await _context.MsSewas
                .Where(mi => msSewaIds.Contains(mi.Id))
                .Select(mi => new
                {
                    Id = mi.Id,
                    kode = mi.kodeItem,
                    kodeCoa = mi.KodeCoa,
                    NamaBarang = mi.namaItem,
                    rabDetailId = _context.RabDetails
                        .Where(r => r.Rabhdrid == id && r.Uraian_material == mi.Id)
                        .Select(r => r.Id)
                        .FirstOrDefault(),
                    kuantitas = _context.RabDetails
                        .Where(r => r.Rabhdrid == id && r.Uraian_material == mi.Id)
                        .Sum(r => (decimal?)r.Volume) ?? 0,
                    groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "SPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "SSTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    HargaSatuan = mi.HargaSatuan
                })
                .ToListAsync();

            return Json(new { data = result });
        }

        [HttpGet("pin-modal")]
        public IActionResult GetPinModal(Guid rabId, string newStatus)
        {
            var model = new PinViewModel
            {
                RabId = rabId,
                NewStatus = newStatus
            };

            return PartialView("_PinModal", model);
        }


        [HttpPost("validate-pin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin(PinViewModel model)
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var username = User.FindFirstValue(ClaimTypes.Name);

                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User tidak dikenali." });
                }



                bool isValidPin = await ValidatePinFromDatabase(userId, model.PIN);
                if (!isValidPin)
                {
                    return Json(new { success = false, message = "PIN salah." });
                }

                //var rab = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == model.RabId);
                //var rabba = await _context.TrRAB_BAHdrs
                var bop = await _context.BOPHdrs.FirstOrDefaultAsync(r => r.Id == model.RabId);

                if (bop == null)
                {
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                if (bop.Status != "SMBT")
                {
                    return Json(new { success = false, message = "Status tidak bisa diubah." });
                }
                if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                {
                    return PartialView("_KeteranganModal", model);
                }



                switch (model.NewStatus)
                {
                    case "VFER":
                      
                            bop.Approval = 1;
                             bop.Approval2 = 0;
                            bop.NamaApproval = username;
                            bop.WaktuApproval = DateTime.Now;
                            bop.Status = model.NewStatus;

                        break;

                    case "NEW":
                        bop.Approval = 2;
                        bop.WaktuRevision = DateTime.Now;
                        bop.NamaRevision = username;
                        bop.KeteranganRevision = model.Keterangan;
                        bop.Status = model.NewStatus;

                        break;

                    case "DECL":
                        bop.Approval = 3;
                        bop.WaktuReject = DateTime.Now;
                        bop.NamaReject = username;
                        bop.KeteranganReject = model.Keterangan;
                        bop.Status = model.NewStatus;
                        break;
                }


                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Status berhasil diubah." });
            }
            catch (Exception ex)
            {
                //                return Json(new { success = false, message = "Terjadi kesalahan.", error = ex.Message });
                throw;
            }
        }


        private async Task<bool> ValidatePinFromDatabase(string nik, string pin)
        {
            string query = @"
        SELECT TOP 1 1
        FROM UM_DB..UM_Employee a
        WHERE a.NIK = @NIK
          AND UM_DB.dbo.FnDecrypt(
            'ADV' + ISNULL(LEFT(a.ID_Employee, 4), '0') + '8',
            CONVERT(VARBINARY(MAX), a.PINDCTWEB, 1)
          ) = @PIN";

            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            using var command = new SqlCommand(query, connection);

            command.Parameters.Add(new SqlParameter("@NIK", SqlDbType.VarChar) { Value = nik });
            command.Parameters.Add(new SqlParameter("@PIN", SqlDbType.VarChar) { Value = pin });

            try
            {
                await connection.OpenAsync();
                var result = await command.ExecuteScalarAsync();
                return result != null && result is int && (int)result == 1;
            }
            catch
            {
                return false;
            }
        }




        #endregion

        #region Detail BOP Approval 2

        [HttpGet("DetailApprovalBOP/{id}")]
        public async Task<IActionResult> DetailBopapproval2(Guid id)
        {
            var employeeData = new Dictionary<string, (string AccountNumber, string AccountName)>();

            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bophdr = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    Id = x.Id,
                    NoBOP = x.NoBOP,
                    BOPKategori = x.BOPKategori.HasValue ? x.BOPKategori.ToString() : "-",
                    NoRAB = x.RAB.NoRAB ?? "-",
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    TipeUnit = x.RAB.TipeUnit ?? "-",
                    DibuatOleh = x.RAB.DibuatOleh,
                    Sessionid = x.SessionId,
                    RabHdrId = x.RAB.Id // Assuming RabHdrId is the correct property name and is of type Guid
                })
                .FirstOrDefaultAsync();

            if (bophdr != null)
            {
                var dibuatOlehList = new List<string> { bophdr.DibuatOleh };

                if (dibuatOlehList.Any())
                {
                    // Gunakan parameterized query untuk keamanan
                    var parameters = string.Join(",", dibuatOlehList.Select((_, i) => $"@p{i}"));
                    var sql = $"SELECT Employeecode, accountnumber, AccountName FROM DA..HRD_Employee WHERE Employeecode IN ({parameters})";

                    using var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                    using var command = new SqlCommand(sql, connection);
                    for (int i = 0; i < dibuatOlehList.Count; i++)
                    {
                        command.Parameters.AddWithValue($"@p{i}", dibuatOlehList[i]);
                    }

                    await connection.OpenAsync();
                    using var reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        var employeeCode = reader["Employeecode"].ToString();
                        var accNumber = reader["accountnumber"].ToString(); // Renamed to avoid conflict
                        var accName = reader["AccountName"].ToString(); // Renamed to avoid conflict

                        employeeData[employeeCode] = (accNumber ?? string.Empty, accName ?? string.Empty);
                    }
                }

                var rabHdrIds = new List<Guid> { bophdr.RabHdrId }; // Assuming RabHdrId is of type Guid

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

                ViewBag.Namaproyek = NamaProyek;
                ViewBag.NoBOP = bophdr.NoBOP;
                ViewBag.bopId = bophdr.Id;
                ViewBag.BOPKategori = bophdr.BOPKategori;
                ViewBag.NoRAB = bophdr.NoRAB;
                ViewBag.Tipe = bophdr.Tipe;
                ViewBag.Kategori = bophdr.Kategori;
                ViewBag.Tahap = bophdr.Tahap;
                ViewBag.TipeUnit = bophdr.TipeUnit;
                ViewBag.sesssionid = bophdr.Sessionid;


                string accountNumber = string.Empty;
                string accountName = string.Empty;
                if (employeeData.TryGetValue(bophdr.DibuatOleh, out var employeeInfo))
                {
                    accountNumber = employeeInfo.AccountNumber;
                    accountName = employeeInfo.AccountName;
                }

                ViewBag.accountNumber = accountNumber;
                ViewBag.accountName = accountName;
                ViewBag.UraianPekerjaan = uraianPekerjaanLookup.TryGetValue(bophdr.RabHdrId, out var uraian)
                                          ? uraian
                                          : "-";
            }

            return View();
        }


        [HttpGet("pin-modal2")]
        public IActionResult GetPinModal2(Guid rabId, string newStatus)
        {
            var model = new PinViewModel
            {
                RabId = rabId,
                NewStatus = newStatus
            };

            return PartialView("_PinModal2", model);
        }


        [HttpPost("validate-pin2")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Validat2Pin(PinViewModel model)
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var username = User.FindFirstValue(ClaimTypes.Name);

                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User tidak dikenali." });
                }


                bool isValidPin = await ValidatePinFromDatabase(userId, model.PIN);
                if (!isValidPin)
                {
                    return Json(new { success = false, message = "PIN salah." });
                }

                //var rab = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == model.RabId);
                //var rabba = await _context.TrRAB_BAHdrs
                var bop = await _context.BOPHdrs.FirstOrDefaultAsync(r => r.Id == model.RabId);

                if (bop == null)
                {
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                if (bop.Status != "VFER")
                {
                    return Json(new { success = false, message = "Status tidak bisa diubah." });
                }
                if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                {
                    return PartialView("_KeteranganModal2", model);
                }

                switch (model.NewStatus)
                {
                    case "VERIF":

                        bop.Approval2 = 1;
                        bop.NamaApproval2 = username;
                        bop.WaktuApproval2 = DateTime.Now;
                        bop.Status = model.NewStatus;

                        break;

                    case "NEW":
                        bop.Approval2 = 2;
                        bop.WaktuRevision2 = DateTime.Now;
                        bop.NamaRevision2 = username;
                        bop.KeteranganRevision2 = model.Keterangan;
                        bop.Status = model.NewStatus;


                        break;

                    case "DECL":
                        bop.Approval2 = 3;
                        bop.WaktuReject2 = DateTime.Now;
                        bop.NamaReject2 = username;
                        bop.KeteranganReject2 = model.Keterangan;
                        bop.Status = model.NewStatus;
                        break;
                }


                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Status berhasil diubah." });
            }
            catch (Exception ex)
            {
                //                return Json(new { success = false, message = "Terjadi kesalahan.", error = ex.Message });
                throw;
            }
        }







        #endregion

        #region Detail BOP

        [HttpGet("DetailBOP/{id}")]
        public async Task<IActionResult> DetailBopinpuer(Guid id)
        {

            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bophdr = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Include(x => x.BOPKategoriNavigation)
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    Id = x.Id,
                    NoBOP = x.NoBOP,
                    BOPKategori = x.BOPKategoriNavigation.DisplayLookup ?? "-",
                    NoRAB = x.RAB.NoRAB ?? "-",
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    TipeUnit = x.RAB.TipeUnit ?? "-",
                    DibuatOleh = x.RAB.DibuatOleh,
                    Sessionid = x.SessionId,
                    RabHdrId = x.RAB.Id,
                    accountNumber = x.NoRek_Pengaju,
                    accountName  = x.Nama_Pengaju
                })
                .FirstOrDefaultAsync();

            if (bophdr != null)
            {


                var rabHdrIds = new List<Guid> { bophdr.RabHdrId };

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

                ViewBag.Namaproyek = NamaProyek;
                ViewBag.NoBOP = bophdr.NoBOP;
                ViewBag.bopId = bophdr.Id;
                ViewBag.BOPKategori = bophdr.BOPKategori;
                ViewBag.NoRAB = bophdr.NoRAB;
                ViewBag.Tipe = bophdr.Tipe;
                ViewBag.Kategori = bophdr.Kategori;
                ViewBag.Tahap = bophdr.Tahap;
                ViewBag.TipeUnit = bophdr.TipeUnit;
                ViewBag.sesssionid = bophdr.Sessionid;

              

                ViewBag.accountNumber = bophdr.accountNumber;
                ViewBag.accountName = bophdr.accountName;
                ViewBag.UraianPekerjaan = uraianPekerjaanLookup.TryGetValue(bophdr.RabHdrId, out var uraian)
                                          ? uraian
                                          : "-";
            }

            return View();
        }

        #endregion






        #region PDF
        [HttpGet("GenerateBopPDF/{id}")]
        public async Task<IActionResult> BOPPDF(Guid id)
        {
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var employeeDatapdf = new Dictionary<string, (string AccountNumber, string AccountName)>();

            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bophdr = await _context.BOPHdrs
                 .Include(x => x.RAB)
                 .Where(x => x.Id == id)
                 .Select(x => new
                 {
                     Id = x.Id,
                     NoBOP = x.NoBOP,
                     BOPKategori = x.BOPKategori.HasValue ? x.BOPKategori.ToString() : "-",
                     NoRAB = x.RAB.NoRAB ?? "-",
                     Tipe = x.RAB.TipeLookup.DisplayLookup,
                     Kategori = x.RAB.KategoriLookup.DisplayLookup,
                     Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                     TipeUnit = x.RAB.TipeUnit ?? "-",
                     DibuatOleh = x.RAB.DibuatOleh,
                     RabHdrId = x.RAB.Id
                 })
                 .FirstOrDefaultAsync();

            if (bophdr == null)
            {
                return NotFound("BOP Header not found.");
            }

            var dibuatOlehList = new List<string> { bophdr.DibuatOleh };

            if (dibuatOlehList.Any())
            {
                // Use parameterized query for security
                var parameters = string.Join(",", dibuatOlehList.Select((_, i) => $"@p{i}"));
                var sql = $"SELECT Employeecode, accountnumber, AccountName FROM DA..HRD_Employee WHERE Employeecode IN ({parameters})";

                using var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                using var command = new SqlCommand(sql, connection);
                for (int i = 0; i < dibuatOlehList.Count; i++)
                {
                    command.Parameters.AddWithValue($"@p{i}", dibuatOlehList[i]);
                }

                await connection.OpenAsync();
                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    var employeeCode = reader["Employeecode"].ToString();
                    var accNumber = reader["accountnumber"].ToString();
                    var accName = reader["AccountName"].ToString();

                    employeeDatapdf[employeeCode] = (accNumber ?? string.Empty, accName ?? string.Empty);
                }
            }

            var rabHdrIds = new List<Guid> { bophdr.RabHdrId };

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

            string accountNumber = string.Empty;
            string accountName = string.Empty;
            if (employeeDatapdf.TryGetValue(bophdr.DibuatOleh, out var employeeInfo))
            {
                accountNumber = employeeInfo.AccountNumber;
                accountName = employeeInfo.AccountName;
            }

            var data = await _context.BOPDtls
                .Include(x => x.Rabdetail)
               .Where(x => x.BOPId == id)
               .Select(x => new
               {
                   x.Id,
                   x.BOPId,
                   material = x.Rabdetail.Uraian_material,
                   x.Item,
                   x.Kuantitas,
                   x.Satuan,
                   x.HargaSatuan,
                   x.Diskon,
                   x.PPN,
                   x.Total,
                   HargaDiskon = x.HargaSatuan != null && x.Diskon != null
                       ? x.HargaSatuan - (x.HargaSatuan * x.Diskon / 100)
                       : x.HargaSatuan,
                   HargaPPN = x.HargaSatuan != null && x.Diskon != null && x.PPN != null
                       ? (x.HargaSatuan - (x.HargaSatuan * x.Diskon / 100)) * (1 + (x.PPN.Value / 100m))
                       : x.HargaSatuan
               })
               .ToListAsync();

            var viewModel = new BOPPdfViewModel
            {
                NomorBOP = bophdr.NoBOP ,
                KategoriBOP = bophdr.BOPKategori,
                NomorRAB = bophdr.NoRAB,
                NamaProyek = NamaProyek,
                Tanggal = DateTime.Now, // Assuming you want the current date
                Sitemanager = accountName, // Assuming this is the site manager name
                NorekSM = accountNumber, // Assuming this is the site manager account number
                BankCode = "YourBankCode", // Set this as needed
                BankName = "YourBankName", // Set this as needed
                TipeRAB = bophdr.Tipe,
                KategoriRab = bophdr.Kategori,
                UraianPekerjaan = uraianPekerjaanLookup.ContainsKey(bophdr.RabHdrId) ? uraianPekerjaanLookup[bophdr.RabHdrId] : "-",
                Tahap = bophdr.Tahap,
                TipeUnit = bophdr.TipeUnit,
                DetailBOP = data.Select(item => new DetailBOPPdfViewModel
                {
                    Material = item.material.ToString(),
                    Item = item.Item,
                    Kuantitas = item.Kuantitas ?? 0,
                    Satuan = item.Satuan,
                    HargaSatuan = item.HargaSatuan ?? 0,
                    Diskon = item.Diskon.HasValue ? item.Diskon.ToString() : "-",
                    HargaDiskon = item.HargaDiskon ?? 0,
                    PPN = item.PPN.HasValue ? item.PPN.ToString() : "-",
                    HargaPPN = item.HargaPPN ?? 0,
                    Total = item.Total ?? 0
                }).ToList(),
                Terbilang = "YourTerbilangValue", // Set this as needed
                TotalHarga = data.Sum(item => item.Total) ?? 0,
                DibuatOleh = bophdr.DibuatOleh,
                Mengetahui = "YourMengetahuiValue", // Set this as needed
                LogoPath = Path.Combine(webRootPath, "Image", "Logo.jpg"),
                QRcode = "YourQRcodeValue" // Set this as needed
            };

            return new JsonResult(viewModel);
        }

        #endregion

    }
}


