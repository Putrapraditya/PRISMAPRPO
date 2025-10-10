using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Core.Entities;
using Newtonsoft.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authorization;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;
using QRCoder; 
using System.Data;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using QuestPDF.Infrastructure;
using System.Security.Cryptography;
using System.Text;
using DocumentFormat.OpenXml.InkML;
using DocumentFormat.OpenXml.Spreadsheet;
using System.Globalization;
using System.Text.Json;
using System;
using System.Linq;


namespace PRPO.Controllers

{
    [Authorize] 
    [Route("BiayaOperasional")]

    public class BiayaOperasionalController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly IEmployeeService _employeeService;
        private readonly PRPO.Services.IBopPdfService _pdf;



        public BiayaOperasionalController(AppDbContext context, DocumentNumberHelper documentNumberHelper, IConfiguration configuration, IWebHostEnvironment webHostEnvironment, IEmployeeService employeeService, IBopPdfService pdf)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _configuration = configuration;
            _webHostEnvironment = webHostEnvironment;
            _employeeService = employeeService;
            _pdf = pdf;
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
    [FromQuery] string kategori = null,
    [FromQuery] string status = null)
    {
        var kodeproyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
        var now = DateTimeOffset.UtcNow;
        var actualStart = startDate?.UtcDateTime.Date ?? now.AddMonths(-1).UtcDateTime.Date;
        var actualEnd = endDate?.UtcDateTime.Date.AddDays(1) ?? now.UtcDateTime.Date.AddDays(1); // inclusive

        var query = _context.BOPHdrs
            .Include(h => h.RAB)
            .Include(h => h.BOPKategoriNavigation)
            .Where(h => h.KodeProyek == kodeproyek &&
                        h.DibuatTanggal >= actualStart &&
                        h.DibuatTanggal < actualEnd &&
                h.Status != "DEL");

            if (!string.IsNullOrWhiteSpace(kategori))
        {
            query = query.Where(h => h.BOPKategoriNavigation != null &&
                                     h.BOPKategoriNavigation.DisplayLookup.Contains(kategori));
        }

        if (!string.IsNullOrWhiteSpace(status) && status != "0")
        {
            query = query.Where(h => h.Status == status);
        }

        var bopTotals = await _context.BOPDtls
            .Where(d => d.BOPId != null)
            .GroupBy(d => d.BOPId!.Value)
            .Select(g => new { BOPId = g.Key, TotalBiaya = g.Sum(x => x.Total ?? 0) })
            .ToDictionaryAsync(x => x.BOPId, x => x.TotalBiaya);

        var data = await query
            .Select(hdr => new
            {
                hdr.Id,
                hdr.NoBOP,
                StatusRaw = hdr.Status,

                RabId = hdr.RABId,
                NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
                Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
                Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",

                hdr.DibuatOleh,
                hdr.DieditOleh,
                hdr.NamaApproval,
                hdr.NamaReject,
                hdr.NamaRevision,
                hdr.NamaApproval2,
                hdr.NamaReject2,
                hdr.NamaRevision2,

                hdr.DibuatTanggal,
                hdr.DieditTanggal,
                hdr.WaktuApproval,
                hdr.WaktuReject,
                hdr.WaktuRevision,
                hdr.WaktuApproval2,
                hdr.WaktuReject2,
                hdr.WaktuRevision2,

                hdr.KeteranganReject,
                hdr.KeteranganRevision,
                hdr.KeteranganReject2,
                hdr.KeteranganRevision2,

                canedit = hdr.Status == "NEW",
                canview = hdr.Status != "NEW",
                canSend = hdr.Status == "NEW",
                canDelete = hdr.Status == "NEW",
                candownload = hdr.Status == "VERIF" || hdr.Status == "COMPL"
            })
            .OrderByDescending(h => h.DibuatTanggal)
            .ToListAsync();

        var employeeCodes = data
            .SelectMany(d => new[]
            {
            d.DibuatOleh, d.DieditOleh,
            d.NamaApproval, d.NamaReject, d.NamaRevision,
            d.NamaApproval2, d.NamaReject2, d.NamaRevision2
            })
            .Where(code => !string.IsNullOrWhiteSpace(code) && code != "-")
            .Distinct()
            .ToList();

        var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

        static string NameOrCode(string code, IDictionary<string, string> map)
            => string.IsNullOrWhiteSpace(code) || code == "-" ? "-" :
               (map.TryGetValue(code, out var nm) ? nm : code);

        static string Fdt(DateTime? dt)
            => dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("en-US")) : "-";

        static string Fdto(DateTimeOffset? dto)
            => dto.HasValue ? dto.Value.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("en-US")) : "-";

        static string Fnum(decimal value)
            => value.ToString("N0", new CultureInfo("id-ID"));

        decimal GetTotal(Guid id)
            => bopTotals.TryGetValue(id, out var total) ? total : 0m;

        var result = data.Select(d => new
        {
            d.Id,
            d.NoBOP,
            Status = d.StatusRaw,

            d.RabId,
            d.NoRAB,
            d.Tahap,
            d.Kategori,

            TotalBiaya = Fnum(GetTotal(d.Id)),

            DibuatOleh = NameOrCode(d.DibuatOleh, employeeNames),
            DibuatTanggal = Fdto(d.DibuatTanggal),
            DieditOleh = NameOrCode(d.DieditOleh, employeeNames),
            DieditTanggal = Fdto(d.DieditTanggal),

            NamaApproval = NameOrCode(d.NamaApproval, employeeNames),
            WaktuApproval = Fdto(d.WaktuApproval),
            NamaReject = NameOrCode(d.NamaReject, employeeNames),
            d.KeteranganReject,
            WaktuReject = Fdto(d.WaktuReject),
            NamaRevision = NameOrCode(d.NamaRevision, employeeNames),
            d.KeteranganRevision,
            WaktuRevision = Fdto(d.WaktuRevision),

            NamaApproval2 = NameOrCode(d.NamaApproval2, employeeNames),
            WaktuApproval2 = Fdto(d.WaktuApproval2),
            NamaReject2 = NameOrCode(d.NamaReject2, employeeNames),
            d.KeteranganReject2,
            WaktuReject2 = Fdto(d.WaktuReject2),
            NamaRevision2 = NameOrCode(d.NamaRevision2, employeeNames),
            d.KeteranganRevision2,
            WaktuRevision2 = Fdto(d.WaktuRevision2),

            d.canedit,
            d.canview,
            d.canSend,
            d.canDelete,
            d.candownload
        }).ToList();

        return new JsonResult(new { data = result });
    }


    [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            // 1. Combine queries for RAB data, totals, and job descriptions
            var rabQuery = from r in _context.Rabs
                           where r.Status == "APPR" && r.KodeProyek == kodeProyek
                           select new
                           {
                               r.Id,
                               r.NoRAB,
                               TipeLookup = r.TipeLookup.DisplayLookup,
                               KategoriLookup = r.KategoriLookup.DisplayLookup,
                               r.Tahap,
                               r.TipeUnit,
                               r.Total_Unit,
                               r.DibuatOleh,
                               TotalBiayaActual = (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status select rd.Volume * rd.Harga_Satuan_Actual).Sum(),
                               UraianPekerjaan = string.Join(", ", (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status && rd.UraianPekerjaan != null select rd.UraianPekerjaan.NamaPekerjaan).Distinct())
                           };

            var rabData = await rabQuery.ToListAsync();

            // 2. Get all employee info in one go
            var employeeCodes = rabData.Select(r => r.DibuatOleh).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            var employeeData = new Dictionary<string, EmployeeViewModel>();

            if (employeeCodes.Any())
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
                foreach (var emp in employees)
                {
                    // This is a simplification. The service should be updated to return the view model.
                    // For now, we assume the dictionary holds the name.
                    var empDetails = await _employeeService.GetEmployeeByCodeAsync(emp.Key);
                    if (empDetails != null)
                    {
                        employeeData[emp.Key] = empDetails;
                    }
                }
            }


            // 3. Map to final result
            var result = rabData.Select(r =>
            {
                var empInfo = employeeData.GetValueOrDefault(r.DibuatOleh);

                return new
                {
                    r.Id,
                    r.NoRAB,
                    Tipe = r.TipeLookup,
                    Kategori = r.KategoriLookup ?? "-",
                    Tahap = r.Tahap == 0 ? "-" : r.Tahap.ToString(),
                    TipeUnit = r.TipeUnit ?? "-",
                    Total_Unit = r.Total_Unit == 0 ? "-" : r.Total_Unit.ToString(),
                    r.TotalBiayaActual,
                    UraianPekerjaan = string.IsNullOrEmpty(r.UraianPekerjaan) ? "-" : r.UraianPekerjaan,
                    DibuatOleh = r.DibuatOleh ?? "-",
                    AccountNumber = empInfo?.AccountNumber ?? "-",
                    AccountName = empInfo?.AccountName ?? "-"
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
            if (!id.HasValue)
            {
                // Handle case where id is null, maybe redirect or show an error
                return NotFound("BOP ID is required.");
            }

            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var namaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bopData = await (from bop in _context.BOPHdrs
                                 where bop.Id == id
                                 let rab = bop.RAB
                                 select new
                                 {
                                     BopId = bop.Id,
                                     bop.SessionId,
                                     bop.NoBOP,
                                     bop.Nama_Pengaju,
                                     bop.NoRek_Pengaju,
                                     BopKategori = bop.BOPKategoriNavigation.DisplayLookup,
                                     RabId = rab.Id,
                                     rab.NoRAB,
                                     Tipe = rab.TipeLookup.DisplayLookup,
                                     Kategori = rab.KategoriLookup.DisplayLookup,
                                     rab.Tahap,
                                     rab.TipeUnit,
                                     rab.Total_Unit,
                                     rab.DibuatOleh,
                                     UraianPekerjaan = string.Join(", ", (from rd in _context.RabDetails where rd.Rabhdrid == rab.Id && rd.Status && rd.UraianPekerjaan != null select rd.UraianPekerjaan.NamaPekerjaan).Distinct())
                                 }).FirstOrDefaultAsync();

            if (bopData == null)
            {
                return NotFound("BOP data not found or associated RAB is invalid.");
            }

            // Fill ViewBag with data from the single query
            ViewBag.bopid = bopData.BopId;
            ViewBag.KodeProyek = kodeProyek;
            ViewBag.NamaProyek = namaProyek;
            ViewBag.kodeProyek = bopData.RabId.ToString();
            ViewBag.NoRAB = bopData.NoRAB ?? "-";
            ViewBag.NoRABid = bopData.RabId.ToString();
            ViewBag.NoBOP = bopData.NoBOP ?? "-";
            ViewBag.Tipe = bopData.Tipe ?? "-";
            ViewBag.Tahap = bopData.Tahap == 0 ? "-" : bopData.Tahap.ToString();
            ViewBag.Kategori = bopData.Kategori ?? "-";
            ViewBag.TipeUnit = bopData.TipeUnit ?? "-";
            ViewBag.Total_Unit = bopData.Total_Unit == 0 ? "-" : bopData.Total_Unit.ToString();
            ViewBag.bopkategori = bopData.BopKategori ?? "-";
            ViewBag.UraianPekerjaan = string.IsNullOrEmpty(bopData.UraianPekerjaan) ? "-" : bopData.UraianPekerjaan;
            ViewBag.SessionId = bopData.SessionId ?? Guid.NewGuid().ToString();

            // Employee data
            ViewBag.DibuatOleh = bopData.DibuatOleh ?? "-";
            ViewBag.AccountNumber = bopData.NoRek_Pengaju ?? "-";
            ViewBag.AccountName = bopData.Nama_Pengaju ?? "-";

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
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return BadRequest(new { message = "Validasi gagal", Type = "error" });
            }

            try
            {
                if (!request.Uraian_Material.HasValue)
                {
                    return BadRequest(new { message = "Uraian_Material tidak boleh kosong", Type = "error" });
                }

                //var totalDetail = await _context.RabDetails
                //    .Where(d => d.Uraian_material == request.Uraian_Material.Value)
                //    .Select(d => d.Total_Biaya)
                //    .FirstOrDefaultAsync();

                //if (totalDetail == 0)
                //{
                //    return Ok(new { message = "RAB detail tidak ditemukan atau tidak aktif", Type = "warning" });
                //}

                //if (request.Total > totalDetail)
                //{
                //    return Ok(new { message = "Total Biaya melebihi total biaya RAB" + totalDetail, Type = "info" });
                //}

                var rabDetail = await _context.RabDetails
                    .Include(rd => rd.UraianMaterial)
                    .FirstOrDefaultAsync(rd => rd.Id == request.Uraian_Material.Value);

                if (rabDetail == null)
                {
                    return Ok(new { message = "RAB detail tidak ditemukan.", Type = "warning" });
                }

                var namaMaterial = rabDetail.UraianMaterial?.NamaBarang?.Trim();

                if (string.IsNullOrEmpty(namaMaterial) && rabDetail.Uraian_material.HasValue)
                {
                    namaMaterial = await _context.MsSewas
                        .Where(ms => ms.Id == rabDetail.Uraian_material.Value)
                        .Select(ms => ms.namaItem)
                        .FirstOrDefaultAsync();

                    namaMaterial = namaMaterial?.Trim();
                }
                var isMaterialUmum = !string.IsNullOrEmpty(namaMaterial) &&
                                     string.Equals(namaMaterial, "UMUM", StringComparison.OrdinalIgnoreCase);

                if (isMaterialUmum)
                {
                    var totalRab = rabDetail.Total_Biaya;
                    var totalTerpakai = await _context.BOPDtls
                        .Where(b => b.Uraian_Material == request.Uraian_Material.Value)
                        .SumAsync(b => b.Total ?? 0);

                    var sisaTotal = totalRab - totalTerpakai;
                    if (sisaTotal <= 0)
                    {
                        return Ok(new { message = "Sisa total biaya untuk material UMUM telah habis.", Type = "warning" });
                    }

                    var totalRequest = request.Total ?? 0;
                    if (totalRequest > sisaTotal)
                    {
                        return Ok(new
                        {
                            message = $"Total biaya melebihi sisa anggaran UMUM sebesar Rp {sisaTotal:N0}.",
                            Type = "warning"
                        });
                    }
                }

                var bopDetail = new BOPDtl
                {
                    Id = Guid.NewGuid(),
                    BOPId = request.BOPId,
                    Uraian_Material = request.Uraian_Material.Value,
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

                return Ok(new { message = "Data berhasil disimpan", Type = "success" });
            }
            catch (Exception ex)
            {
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



        [HttpPut("Delete/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(Guid id)
        {
            var bop = await _context.BOPDtls.FirstOrDefaultAsync(x => x.Id == id);
            if (bop == null)
                return NotFound(new { ok = false, message = "BOP tidak ditemukan." });


            // Hapus permanen
            _context.BOPDtls.Remove(bop);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Detail BOP berhasil dihapus permanen.",
                type = "success"
            });
        }

        public class PurchasingUserDto
        {
            public string NIK { get; set; } = default!;
            public string RoleID { get; set; } = default!;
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
                        type = "info"
                    });
                }

                if (bop.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari NEW.",
                        type = "warning"
                    });
                }

                // ----- Update status -----
                bop.Status = "SMBT";
                bop.Approval = 0;
                await _context.SaveChangesAsync();


                var noBop = (string?)
                             (bop.GetType().GetProperty("NoBOP")?.GetValue(bop)
                           ?? bop.GetType().GetProperty("NomorBOP")?.GetValue(bop)
                           ?? bop.GetType().GetProperty("Nomor")?.GetValue(bop))
                           ?? "-";



                var sql = @"
    SELECT e.NIK
    FROM UM_DB.dbo.UM_Employee e
    JOIN UM_DB.dbo.UM_User u ON e.NIK = u.UserID
    WHERE u.RoleID LIKE 'PRPO_Purchasing'";

                using (var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection")))
                using (var command = new SqlCommand(sql, connection))
                {
                    await connection.OpenAsync();
                    using (var reader = await command.ExecuteReaderAsync())
                    {
                        while (await reader.ReadAsync())
                        {
                            var nik = reader.GetString(0); // ambil kolom NIK
                            var detailUrl = Url.Action("DetailApproval1BOP  ", "BiayaOperasional", new { id });

                            var payload = new NotificationPayload(
                                UserId: nik,
                                Title: "Pengajuan BOP",
                                Message: $"BOP dengan Nomor {noBop} Membutuhkan verifikasi.",
                               Url: detailUrl,
                                Severity: 1
                            );

                            _context.NotificationOutboxes.Add(new NotificationOutbox
                            {
                                Type = "BOP.Submitted",
                                Payload = System.Text.Json.JsonSerializer.Serialize(payload),
                                Status = 0
                            });
                        }
                    }
                }



                await _context.SaveChangesAsync();
                // ====== /Notif Outbox ======

                return Ok(new
                {
                    success = true,
                    message = "Status berhasil diperbarui dan data telah dikirim.",
                    type = "success"
                });
            }
            catch (Exception ex)
            {
                throw;
                //return Ok(new
                //{
                //    success = false,
                //    message = "Terjadi kesalahan internal server.",
                //    type = "error",
                //    error = ex.Message
                //});
            }
        }


        [HttpPut("Deleteheader/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(Guid id)
        {
            var bop = await _context.BOPHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (bop == null) return NotFound(new { ok = false, message = "bop tidak ditemukan." });

            var current = (bop.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "bop sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya bop berstatus NEW yang dapat dihapus." });

            bop.Status = "DEL";
            bop.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            bop.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();
            return Ok(new
            {
                success = true,
                message = "bop berhasil dihapus.",
                type = "success"
            });
        }
        #endregion

        #region Approval Biaya Operasiona;
        [HttpGet("Approval")]
        public async Task<IActionResult> ApprovalBOP()
        {
            return View();
        }
        [HttpGet("Getapproval1DataalldatabopBiayaOperasional")]
        public async Task<JsonResult> GetapprovalData(
     [FromQuery] DateTime? startDate = null,
     [FromQuery] DateTime? endDate = null,
     [FromQuery] string kategori = null,
     [FromQuery] string status = null)
        {
            var kodeproyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            // Rentang lokal (tanpa UTC). endExclusive = end + 1 hari, jam 00:00 lokal
            var today = DateTime.Now.Date;
            var start = (startDate ?? today.AddMonths(-1)).Date;
            var endExclusive = ((endDate ?? today).Date).AddDays(1);

            var query = _context.BOPHdrs
                .Include(h => h.RAB)
                .Include(h => h.BOPKategoriNavigation)
                .Where(h => h.KodeProyek == kodeproyek
                            && h.Status != "DEL"
                            && h.DibuatTanggal >= start
                            && h.DibuatTanggal < endExclusive);

            if (!string.IsNullOrWhiteSpace(kategori))
            {
                query = query.Where(h => h.BOPKategoriNavigation != null
                                      && h.BOPKategoriNavigation.DisplayLookup.Contains(kategori));
            }

            // Default Approval1: SMBT & Approval == 0
            if (!string.IsNullOrWhiteSpace(status) && status != "0")
                query = query.Where(h => h.Status == status);
            else
                query = query.Where(h => h.Status == "SMBT" && (h.Approval ?? 0) == 0);

            // --- sisanya tetap seperti kode Anda ---
            var bopTotals = await _context.BOPDtls
                .Where(d => d.BOPId != null)
                .GroupBy(d => d.BOPId!.Value)
                .Select(g => new { BOPId = g.Key, TotalBiaya = g.Sum(x => x.Total ?? 0) })
                .ToDictionaryAsync(x => x.BOPId, x => x.TotalBiaya);

            var data = await query
                .Select(hdr => new
                {
                    hdr.Id,
                    hdr.NoBOP,
                    StatusRaw = hdr.Status,

                    RabId = hdr.RABId,
                    NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
                    Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
                    Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",

                    hdr.DibuatOleh,
                    hdr.DieditOleh,
                    hdr.NamaApproval,
                    hdr.NamaReject,
                    hdr.NamaRevision,
                    hdr.NamaApproval2,
                    hdr.NamaReject2,
                    hdr.NamaRevision2,

                    hdr.DibuatTanggal,
                    hdr.DieditTanggal,
                    hdr.WaktuApproval,
                    hdr.WaktuReject,
                    hdr.WaktuRevision,
                    hdr.WaktuApproval2,
                    hdr.WaktuReject2,
                    hdr.WaktuRevision2,

                    hdr.KeteranganReject,
                    hdr.KeteranganRevision,
                    hdr.KeteranganReject2,
                    hdr.KeteranganRevision2,

                    canedit = hdr.Status == "NEW",
                    canview = hdr.Status != "NEW",
                    canSend = hdr.Status == "NEW",
                    canDelete = hdr.Status == "NEW",
                    candownload = hdr.Status == "VERIF" || hdr.Status == "COMPL"
                })
                .OrderByDescending(h => h.DibuatTanggal)
                .ToListAsync();

            var employeeCodes = data
                .SelectMany(d => new[] {
            d.DibuatOleh, d.DieditOleh, d.NamaApproval, d.NamaReject, d.NamaRevision,
            d.NamaApproval2, d.NamaReject2, d.NamaRevision2
                })
                .Where(code => !string.IsNullOrWhiteSpace(code) && code != "-")
                .Distinct()
                .ToList();

            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            static string NameOrCode(string code, IDictionary<string, string> map)
                => string.IsNullOrWhiteSpace(code) || code == "-" ? "-" :
                   (map.TryGetValue(code, out var nm) ? nm : code);

            static string Fdto(DateTimeOffset? dto)
                => dto.HasValue ? dto.Value.ToString("dd-MMM-yyyy HH:mm", new System.Globalization.CultureInfo("en-US")) : "-";

            static string Fnum(decimal value)
                => value.ToString("N0", new System.Globalization.CultureInfo("id-ID"));

            decimal GetTotal(Guid id) => bopTotals.TryGetValue(id, out var total) ? total : 0m;

            var result = data.Select(d => new
            {
                d.Id,
                d.NoBOP,
                Status = d.StatusRaw,
                d.RabId,
                d.NoRAB,
                d.Tahap,
                d.Kategori,
                TotalBiaya = Fnum(GetTotal(d.Id)),
                DibuatOleh = NameOrCode(d.DibuatOleh, employeeNames),
                DibuatTanggal = Fdto(d.DibuatTanggal),
                DieditOleh = NameOrCode(d.DieditOleh, employeeNames),
                DieditTanggal = Fdto(d.DieditTanggal),
                NamaApproval = NameOrCode(d.NamaApproval, employeeNames),
                WaktuApproval = Fdto(d.WaktuApproval),
                NamaReject = NameOrCode(d.NamaReject, employeeNames),
                d.KeteranganReject,
                WaktuReject = Fdto(d.WaktuReject),
                NamaRevision = NameOrCode(d.NamaRevision, employeeNames),
                d.KeteranganRevision,
                WaktuRevision = Fdto(d.WaktuRevision),
                NamaApproval2 = NameOrCode(d.NamaApproval2, employeeNames),
                WaktuApproval2 = Fdto(d.WaktuApproval2),
                NamaReject2 = NameOrCode(d.NamaReject2, employeeNames),
                d.KeteranganReject2,
                WaktuReject2 = Fdto(d.WaktuReject2),
                NamaRevision2 = NameOrCode(d.NamaRevision2, employeeNames),
                d.KeteranganRevision2,
                WaktuRevision2 = Fdto(d.WaktuRevision2),
                d.canedit,
                d.canview,
                d.canSend,
                d.canDelete,
                d.candownload
            }).ToList();

            return new JsonResult(new { data = result });
        }

        #endregion

        #region Approval 2 Biaya Operasiona;
        [HttpGet("Approval2")]
        public async Task<IActionResult> Approval2BOP()
        {
            return View();
        }

        [HttpGet("Getapproval2DataalldatabopBiayaOperasional")]
        public async Task<JsonResult> Getapproval2Data(
     [FromQuery] DateTime? startDate = null,
     [FromQuery] DateTime? endDate = null,
     [FromQuery] string kategori = null,
     [FromQuery] string status = null)
        {
            var kodeproyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            // Default rentang lokal (TANPA UTC)
            var todayLocal = DateTime.Now.Date;
            var start = (startDate ?? todayLocal.AddMonths(-1)).Date;     // 00:00 lokal
            var endExclusive = ((endDate ?? todayLocal).Date).AddDays(1); // +1 hari, 00:00 lokal

            // Base query: proyek, tanggal (lokal), exclude DEL
            var query = _context.BOPHdrs
                .Include(h => h.RAB)
                .Include(h => h.BOPKategoriNavigation)
                .Where(h => h.KodeProyek == kodeproyek
                            && h.DibuatTanggal >= start
                            && h.DibuatTanggal < endExclusive
                            && h.Status != "DEL");

            // Kategori (opsional)
            if (!string.IsNullOrWhiteSpace(kategori))
            {
                query = query.Where(h => h.BOPKategoriNavigation != null &&
                                         h.BOPKategoriNavigation.DisplayLookup.Contains(kategori));
            }

            // Status (opsional). Default: Approval2 list (VFER & Approval2 == 0)
            if (!string.IsNullOrWhiteSpace(status) && status != "0")
                query = query.Where(h => h.Status == status);
            else
                query = query.Where(h => h.Status == "VFER" && (h.Approval2 ?? 0) == 0);

            // --- selebihnya kode kamu tetap (totals, mapping, dsb) ---
            var bopTotals = await _context.BOPDtls
                .Where(d => d.BOPId != null)
                .GroupBy(d => d.BOPId!.Value)
                .Select(g => new { BOPId = g.Key, TotalBiaya = g.Sum(x => x.Total ?? 0) })
                .ToDictionaryAsync(x => x.BOPId, x => x.TotalBiaya);

            var data = await query
                .Select(hdr => new
                {
                    hdr.Id,
                    hdr.NoBOP,
                    StatusRaw = hdr.Status,

                    RabId = hdr.RABId,
                    NoRAB = hdr.RAB != null ? hdr.RAB.NoRAB : "-",
                    Tahap = hdr.RAB != null && hdr.RAB.Tahap != null ? hdr.RAB.Tahap.ToString() : "-",
                    Kategori = hdr.BOPKategoriNavigation != null ? hdr.BOPKategoriNavigation.DisplayLookup : "-",

                    hdr.DibuatOleh,
                    hdr.DieditOleh,
                    hdr.NamaApproval,
                    hdr.NamaReject,
                    hdr.NamaRevision,
                    hdr.NamaApproval2,
                    hdr.NamaReject2,
                    hdr.NamaRevision2,

                    hdr.DibuatTanggal,
                    hdr.DieditTanggal,
                    hdr.WaktuApproval,
                    hdr.WaktuReject,
                    hdr.WaktuRevision,
                    hdr.WaktuApproval2,
                    hdr.WaktuReject2,
                    hdr.WaktuRevision2,

                    hdr.KeteranganReject,
                    hdr.KeteranganRevision,
                    hdr.KeteranganReject2,
                    hdr.KeteranganRevision2,

                    canedit = hdr.Status == "NEW",
                    canview = hdr.Status != "NEW",
                    canSend = hdr.Status == "NEW",
                    canDelete = hdr.Status == "NEW",
                    candownload = hdr.Status == "VERIF" || hdr.Status == "COMPL"
                })
                .OrderByDescending(h => h.DibuatTanggal)
                .ToListAsync();

            // translate nama + format angka/tanggal
            var employeeCodes = data.SelectMany(d => new[]
                { d.DibuatOleh, d.DieditOleh, d.NamaApproval, d.NamaReject, d.NamaRevision,
          d.NamaApproval2, d.NamaReject2, d.NamaRevision2 })
                .Where(x => !string.IsNullOrWhiteSpace(x) && x != "-")
                .Distinct()
                .ToList();

            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            static string NameOrCode(string code, IDictionary<string, string> map)
                => string.IsNullOrWhiteSpace(code) || code == "-" ? "-" :
                   (map.TryGetValue(code, out var nm) ? nm : code);

            static string Fdto(DateTime? dt)
                => dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm", new System.Globalization.CultureInfo("en-US")) : "-";

            static string FdtoOff(DateTimeOffset? dto)
                => dto.HasValue ? dto.Value.ToLocalTime().ToString("dd-MMM-yyyy HH:mm", new System.Globalization.CultureInfo("en-US")) : "-";

            static string Fnum(decimal value)
                => value.ToString("N0", new System.Globalization.CultureInfo("id-ID"));

            decimal GetTotal(Guid id)
                => bopTotals.TryGetValue(id, out var total) ? total : 0m;

            var result = data.Select(d => new
            {
                d.Id,
                NoBOP = d.NoBOP,
                Status = d.StatusRaw,

                d.RabId,
                d.NoRAB,
                d.Tahap,
                d.Kategori,

                TotalBiaya = Fnum(GetTotal(d.Id)),

                DibuatOleh = NameOrCode(d.DibuatOleh, employeeNames),
                DibuatTanggal = Fdto(d.DibuatTanggal),   // jika kolom DateTime
                DieditOleh = NameOrCode(d.DieditOleh, employeeNames),
                DieditTanggal = Fdto(d.DieditTanggal),   // sesuaikan jika DateTimeOffset

                NamaApproval = NameOrCode(d.NamaApproval, employeeNames),
                WaktuApproval = Fdto(d.WaktuApproval),
                NamaReject = NameOrCode(d.NamaReject, employeeNames),
                d.KeteranganReject,
                WaktuReject = Fdto(d.WaktuReject),
                NamaRevision = NameOrCode(d.NamaRevision, employeeNames),
                d.KeteranganRevision,
                WaktuRevision = Fdto(d.WaktuRevision),

                NamaApproval2 = NameOrCode(d.NamaApproval2, employeeNames),
                WaktuApproval2 = Fdto(d.WaktuApproval2),
                NamaReject2 = NameOrCode(d.NamaReject2, employeeNames),
                d.KeteranganReject2,
                WaktuReject2 = Fdto(d.WaktuReject2),
                NamaRevision2 = NameOrCode(d.NamaRevision2, employeeNames),
                d.KeteranganRevision2,
                WaktuRevision2 = Fdto(d.WaktuRevision2),

                d.canedit,
                d.canview,
                d.canSend,
                d.canDelete,
                d.candownload
            }).ToList();

            return new JsonResult(new { data = result });
        }
        #endregion

        #region Detail BOP approval 1

        [HttpGet("DetailApproval1BOP/{id}")]
        public async Task<IActionResult> DetailBOP(Guid id)
        {
            return await ShowBopDetailView(id);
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
                      // HargaDiskon = (x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100),
                      HargaDiskon = (x.Kuantitas * x.HargaSatuan) * (x.Diskon ?? 0) / 100,
                      PPN = x.PPN ?? 0,
                      // HargaPPN = ((x.HargaSatuan ?? 0) * (1 - (decimal)(x.Diskon ?? 0) / 100)) * (decimal)(x.PPN ?? 0) / 100,
                      HargaPPN = (x.Kuantitas * x.HargaSatuan) * (x.PPN ?? 0) / 100,
                      TotalBiaya = x.Total ?? 0
                  })
                  .ToListAsync();

            return Json(new { data = detail });
        }


        [HttpGet("GetMaterialBOPListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            // 1. Fetch semua data RabDetails dan MsSewas yang dibutuhkan
            var allRabData = await (from rd in _context.RabDetails
                                    join ms in _context.MsSewas on rd.Uraian_material equals ms.Id
                                    where rd.Rabhdrid == id && rd.Status == true
                                    select new
                                    {
                                        RdId = rd.Id,           // Ini adalah Id dari RabDetails
                                        Jenis = rd.Jenis,
                                        Rabhdrid = rd.Rabhdrid,
                                        Uraian_material = rd.Uraian_material,
                                        VolumeActual = rd.VolumeActual,
                                        Total_Biaya = rd.Total_Biaya,
                                        MsId = ms.Id,
                                        kodeItem = ms.kodeItem,
                                        KodeCoa = ms.KodeCoa,
                                        namaItem = ms.namaItem,
                                        GroupId = ms.GroupId,
                                        SatuanId = ms.SatuanId,
                                        HargaSatuan = ms.HargaSatuan
                                    })
                                   .ToListAsync();

            // 2. Fetch semua BOPDtls sekali saja untuk performance
            var allBopDtls = await (
                from d in _context.BOPDtls
                join h in _context.BOPHdrs on d.BOPId equals h.Id
                where (h.Status ?? "") != "DEL"
                select d
            ).ToListAsync();
            // 3. Fetch LookupDetails yang dibutuhkan
            var lookupDetails = await _context.LookupDetails
                .Where(l => l.Kode == "SPRDGR" || l.Kode == "SSTUAN")
                .ToListAsync();

            // 4. Buat dictionary untuk lookup yang cepat
            var groupLookupDict = lookupDetails
                .Where(l => l.Kode == "SPRDGR")
                .ToDictionary(l => l.KodeLookup ?? "", l => l.DisplayLookup);

            var satuanLookupDict = lookupDetails
                .Where(l => l.Kode == "SSTUAN")
                .ToDictionary(l => l.KodeLookup ?? "", l => l.DisplayLookup);
            var jenisUmumId = Guid.Parse("D82AD313-8F1D-49AB-AB28-64FF27AEB1B2");

            // 5. Proses data dengan logika sisa kuantitas
            var resultData = new List<(RabDetailResult result, int finalKuantitas)>();

            foreach (var x in allRabData)
            {
                var uraianMaterial = x.RdId;
                var volumeActual = x.VolumeActual;
                var totalBiayaRab = x.Total_Biaya;
                var isJenisUmum = x.Uraian_material.HasValue && x.Uraian_material.Value == jenisUmumId;


                // Hitung total kuantitas dari BOPDtls untuk uraian material ini
                var bopDtlsByMaterial = allBopDtls
                    .Where(b => b.Uraian_Material == uraianMaterial)
                    .ToList();

                var totalKuantitasBop = bopDtlsByMaterial
                    .Sum(b => b.Kuantitas ?? 0);

                var totalBiayaBop = bopDtlsByMaterial
                    .Sum(b => b.Total ?? 0);

                var sisaTotalBiaya = totalBiayaRab - totalBiayaBop;

                // Hitung sisa kuantitas
                var sisaKuantitas = volumeActual - totalKuantitasBop;

                var hasBopEntries = bopDtlsByMaterial.Any();

                // Jika masih ada sisa atau belum ada BOPDtls, tampilkan dengan kuantitas sisa
                if (sisaKuantitas > 0 || !hasBopEntries || (isJenisUmum && sisaTotalBiaya > 0))
                {
                    var resultItem = new RabDetailResult
                    {
                        rabId = x.RdId,  // Sekarang menggunakan Id dari RabDetails
                        kode = x.kodeItem,
                        kodeCoa = x.KodeCoa,
                        UraianMaterial = x.Uraian_material?.ToString(),
                        NamaBarang = x.namaItem,
                        groupDisplay = x.GroupId != null && groupLookupDict.ContainsKey(x.GroupId) ?
                                      groupLookupDict[x.GroupId] : null,
                        satuanDisplay = x.SatuanId != null && satuanLookupDict.ContainsKey(x.SatuanId) ?
                                       satuanLookupDict[x.SatuanId] : null,
                        HargaSatuan = x.HargaSatuan,
                        Kuantitas = sisaKuantitas > 0
                            ? sisaKuantitas
                            : (isJenisUmum ? 0 : volumeActual),
                        TotalBiaya = totalBiayaRab,
                        TotalTerpakai = totalBiayaBop,
                        SisaTotalBiaya = sisaTotalBiaya > 0 ? sisaTotalBiaya : 0
                    };

                    resultData.Add((resultItem, sisaKuantitas > 0 ? sisaKuantitas : (isJenisUmum ? 0 : volumeActual)));
                }
                // Jika tidak ada sisa dan tidak memenuhi kondisi exclude, tampilkan dengan kuantitas 0
                else if (sisaKuantitas == 0 && (!isJenisUmum || sisaTotalBiaya <= 0))
                {
                    // Cek apakah memenuhi kondisi exclude
                    var hasMatchingItemTotal = bopDtlsByMaterial
                        .Where(b => b.Item != null)
                        .Any(b => {
                            var totalForItem = allBopDtls
                                .Where(bb => bb.Item == b.Item)
                                .Sum(bb => bb.Total ?? 0);
                            return (b.Total ?? 0) == totalForItem;
                        });

                    var hasMatchingVolume = bopDtlsByMaterial
                        .Any(b => b.Item == null &&
                                 (b.Kuantitas ?? 0) == volumeActual);

                    // Jika tidak memenuhi kondisi exclude, tampilkan dengan kuantitas 0
                    if (!(hasMatchingItemTotal || hasMatchingVolume))
                    {
                        var resultItem = new RabDetailResult
                        {
                            rabId = x.RdId,  // Sekarang menggunakan Id dari RabDetails
                            kode = x.kodeItem,
                            kodeCoa = x.KodeCoa,
                            UraianMaterial = x.Uraian_material?.ToString(),
                            NamaBarang = x.namaItem,
                            groupDisplay = x.GroupId != null && groupLookupDict.ContainsKey(x.GroupId) ?
                                          groupLookupDict[x.GroupId] : null,
                            satuanDisplay = x.SatuanId != null && satuanLookupDict.ContainsKey(x.SatuanId) ?
                                           satuanLookupDict[x.SatuanId] : null,
                            HargaSatuan = x.HargaSatuan,
                            Kuantitas = 0,
                            TotalBiaya = totalBiayaRab,
                            TotalTerpakai = totalBiayaBop,
                            SisaTotalBiaya = sisaTotalBiaya > 0 ? sisaTotalBiaya : 0
                        };

                        resultData.Add((resultItem, 0));
                    }
                }
            }

            // 6. Urutkan dan return hasil akhir
            var result = resultData
                .OrderByDescending(x => x.finalKuantitas)
                .ThenBy(x => x.result.NamaBarang)
                .Select(x => x.result)
                .ToList();

            return Json(new { data = result });
        }

        public class RabDetailResult
        {
            public Guid rabId { get; set; }          // Tipe data GUID dari MsSewas.Id
            public string kode { get; set; }
            public string kodeCoa { get; set; }
            public string UraianMaterial { get; set; }
            public string NamaBarang { get; set; }
            public string groupDisplay { get; set; }
            public string satuanDisplay { get; set; }
            public decimal? HargaSatuan { get; set; }
            public int Kuantitas { get; set; }
            public decimal? TotalBiaya { get; set; }
            public decimal? TotalTerpakai { get; set; }
            public decimal? SisaTotalBiaya { get; set; }
        }

        [HttpGet("GetPinModal")]
        public IActionResult GetPinModal(string itemId, string newStatus, string approvalStep)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(approvalStep == "1" ? "ValidatePinApproval1" : "ValidatePinApproval2"),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePinApproval1")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePinApproval1([FromForm] PinModalViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            bool isValidPin = await _employeeService.ValidatePinAsync(userId, model.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            if (!Guid.TryParse(model.ItemId, out var bopId))
                return Json(new { success = false, message = "ID tidak valid." });

            var bop = await _context.BOPHdrs.FirstOrDefaultAsync(r => r.Id == bopId);
            if (bop == null)
                return Json(new { success = false, message = "Data tidak ditemukan." });

            if (bop.Status != "SMBT")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                return PartialView("_ApprovalReasonModal", model);

            // ---- Update status ----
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
                default:
                    return Json(new { success = false, message = "Status aksi tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            // ---- Enqueue notifikasi (non-blok) ----
            try
            {
                // Nomor BOP (fallback beberapa properti umum)
                string noBop =
                    (bop.GetType().GetProperty("NoBOP")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("NomorBOP")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("Nomor")?.GetValue(bop) as string) ??
                    "-";

                // URL tujuan detail (respect PathBase)
                var detailUrl = Url.Action("DetailBOP", "BiayaOperasional", new { id = bop.Id });

                // Siapa pembuat dokumen?
                string? createdByUserId =
                    (bop.GetType().GetProperty("DibuatOleh")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("CreatedByUserId")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("CreatedBy")?.GetValue(bop) as string);

                // Pesan utama untuk pembuat dokumen
                string msgForCreator = model.NewStatus switch
                {
                    "VFER" => $"BOP dengan Nomor {noBop} Telah di Verifikasi",
                    "NEW" => $"BOP dengan Nomor {noBop} Telah di Revisi",
                    "DECL" => $"BOP dengan Nomor {noBop} Telah di Decline",
                    _ => $"BOP {noBop} diperbarui."
                };
                byte severityForCreator = model.NewStatus == "DECL" ? (byte)3
                                         : model.NewStatus == "NEW" ? (byte)2
                                         : (byte)1;

                // 1) Kirim ke pembuat dokumen (jika diketahui)
                if (!string.IsNullOrWhiteSpace(createdByUserId))
                {
                    var payloadCreator = new NotificationPayload(
                        UserId: createdByUserId,
                        Title: "Perubahan Status BOP",
                        Message: msgForCreator,
                        Url: detailUrl,
                        Severity: severityForCreator
                    );

                    _context.NotificationOutboxes.Add(new NotificationOutbox
                    {
                        Type = "BOP.StatusChanged",
                        Payload = System.Text.Json.JsonSerializer.Serialize(payloadCreator),
                        Status = 0
                    });
                }

                // 2) Tambahan: jika APPROVE (VFER), kirim juga ke semua PRPO_Estimator
                if (model.NewStatus == "VFER")
                {
                    var sql = @"
SELECT e.NIK
FROM UM_DB.dbo.UM_Employee e
JOIN UM_DB.dbo.UM_User u ON e.NIK = u.UserID
WHERE u.RoleID LIKE 'PRPO_Estimator'";

                    using (var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection")))
                    using (var command = new SqlCommand(sql, connection))
                    {
                        await connection.OpenAsync();
                        using (var reader = await command.ExecuteReaderAsync())
                        {
                            while (await reader.ReadAsync())
                            {
                                var nik = reader.GetString(0);
                                // (opsional) hindari duplikat jika creator juga estimator
                                if (!string.IsNullOrWhiteSpace(createdByUserId) &&
                                    string.Equals(nik, createdByUserId, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                                var detailapprUrl = Url.Action("DetailApprovalBOP", "BiayaOperasional", new { id = bop.Id });

                                var payloadEst = new NotificationPayload(
                                    UserId: nik,
                                    Title: "BOP Terverifikasi",
                                    Message: $"BOP dengan Nomor {noBop} Telah di Verifikasi",
                                    Url: detailapprUrl,
                                    Severity: 1 // success/info
                                );

                                _context.NotificationOutboxes.Add(new NotificationOutbox
                                {
                                    Type = "BOP.Approved.NotifyEstimator",
                                    Payload = System.Text.Json.JsonSerializer.Serialize(payloadEst),
                                    Status = 0
                                });
                            }
                        }
                    }
                }

                await _context.SaveChangesAsync();
            }
            catch
            {
                // swallow: jangan blokir alur utama kalau enqueue notif gagal
                // (kalau perlu, log error dengan ILogger)
            }

            return Json(new { success = true, message = "Status berhasil diubah.", redirectUrl = Url.Action("Approval", "BiayaOperasional") });
        }



        #endregion

        #region Detail BOP Approval 2

        [HttpGet("DetailApprovalBOP/{id}")]
        public async Task<IActionResult> DetailBopapproval2(Guid id)
        {
            return await ShowBopDetailView(id, "DetailBopapproval2");
        }


        [HttpGet("GetApprovalActionModal")]
        public IActionResult GetApprovalActionModal(string itemId, string newStatus, string modalType, string formAction)
        {
            var model = new ApprovalActionViewModel
            {
                FormId = "approvalActionForm",
                FormActionUrl = Url.Action(formAction, "BiayaOperasional"),
                ModalTitle = $"Konfirmasi {newStatus}",
                ItemId = itemId,
                NewStatus = newStatus,
                IsPinRequired = true,
                IsKeteranganRequired = modalType == "keterangan",
                KeteranganLabel = newStatus == "NEW" ? "Alasan Revisi" : "Alasan Penolakan"
            };

            return ViewComponent("ApprovalAction", model);
        }

        [HttpPost("ValidatePinApproval2")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePinApproval2([FromForm] PinModalViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            bool isValidPin = await _employeeService.ValidatePinAsync(userId, model.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            if (!Guid.TryParse(model.ItemId, out var bopId))
                return Json(new { success = false, message = "ID tidak valid." });

            var bop = await _context.BOPHdrs.FirstOrDefaultAsync(r => r.Id == bopId);
            if (bop == null)
                return Json(new { success = false, message = "Data tidak ditemukan." });

            if (bop.Status != "VFER")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                return PartialView("_ApprovalReasonModal", model);

            // --- update status level 2 ---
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

                default:
                    return Json(new { success = false, message = "Status aksi tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            // === 1) Panggil SP (PRISMA/PRPO) untuk add transaction wrapper ===
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"EXEC [dbo].[BPAY_SP_TransactionAddWrapper] @HdrId = {bopId}"
            );

            // === Ambil SessionId, NoTransaksi (BpayNoTransaksi), DibuatOleh untuk proses file ===
            var bopMeta = await _context.BOPHdrs
                .Where(x => x.Id == bopId)
                .Select(x => new
                {
                    x.SessionId,
                    x.BpayNotransaksi,
                    x.DibuatOleh
                })
                .FirstOrDefaultAsync();

            // Guard: kalau tak ada NoTransaksi atau SessionId, lewati proses file (tapi approval tetap sukses)
            if (bopMeta?.SessionId != null && !string.IsNullOrWhiteSpace(bopMeta.BpayNotransaksi))
            {
                // === 2) Ambil list file by SessionId ===
                var files = await _context.FileAttachments
                    .AsNoTracking()
                    .Where(f => f.SessionId == bopMeta.SessionId)
                    .ToListAsync();

                if (files.Count > 0)
                {
                    string webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    string targetRoot = _configuration["FileMirror:TargetRoot"] ?? Path.Combine(webRoot, "bpay_mirror");

                    // pastikan folder target ada
                    Directory.CreateDirectory(targetRoot);

                    var prismaFinConn = _configuration.GetConnectionString("PrismaConnection");
                    using var conn = new SqlConnection(prismaFinConn);
                    await conn.OpenAsync();

                    foreach (var f in files)
                    {
                        string relativePath = (f.UploadPath ?? "").TrimStart('/', '\\');

                        // jika UploadPath sudah lengkap ke file -> pakai itu
                        string sourcePath = Path.Combine(webRoot, relativePath);

                        // fallback umum: /uploads/{StoredName}
                        if (!System.IO.File.Exists(sourcePath))
                            sourcePath = Path.Combine(webRoot, "uploads", f.StoredName ?? "");

                        if (!System.IO.File.Exists(sourcePath))
                        {
                            // file sumber tidak ada -> skip (opsional: log)
                            continue;
                        }

                        // >>> PERUBAHAN DI SINI: langsung ke root target, TANPA subfolder
                        string destFileName = f.StoredName ?? Path.GetFileName(sourcePath);
                        string destPath = Path.Combine(targetRoot, destFileName);

                        // copy (overwrite)
                        System.IO.File.Copy(sourcePath, destPath, overwrite: true);

                        // panggil SP PRISMAFIN per file
                        using var cmd = new SqlCommand("[PRISMAFIN].[dbo].[BPAY_SP_TransactionFileUpdate]", conn)
                        {
                            CommandType = CommandType.StoredProcedure,
                            CommandTimeout = 60
                        };
                        cmd.Parameters.Add(new SqlParameter("@SeqNo", SqlDbType.BigInt) { Value = 0L });
                        cmd.Parameters.Add(new SqlParameter("@NoTransaction", SqlDbType.VarChar, 20) { Value = bopMeta.BpayNotransaksi });
                        cmd.Parameters.Add(new SqlParameter("@FileName", SqlDbType.VarChar, 200) { Value = (object?)destFileName ?? DBNull.Value });
                        cmd.Parameters.Add(new SqlParameter("@User", SqlDbType.VarChar, 20) { Value = (object?)bopMeta.DibuatOleh ?? DBNull.Value });
                        cmd.Parameters.Add(new SqlParameter("@Act", SqlDbType.VarChar, 10) { Value = "UPLOAD" });

                        await cmd.ExecuteNonQueryAsync();
                    }
                }
            }

            // -------- Notifikasi via Outbox (non-blok) --------
            try
            {
                string noBop =
                    (bop.GetType().GetProperty("NoBOP")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("NomorBOP")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("Nomor")?.GetValue(bop) as string) ??
                    "-";

                string? createdByUserId =
                    (bop.GetType().GetProperty("DibuatOleh")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("CreatedByUserId")?.GetValue(bop) as string) ??
                    (bop.GetType().GetProperty("CreatedBy")?.GetValue(bop) as string);

                if (!string.IsNullOrWhiteSpace(createdByUserId))
                {
                    string msg = model.NewStatus switch
                    {
                        "VERIF" => $"BOP dengan Nomor {noBop} Telah di Approve",
                        "NEW" => $"BOP dengan Nomor {noBop} Telah di Revisi",
                        "DECL" => $"BOP dengan Nomor {noBop} Telah di Decline",
                        _ => $"BOP {noBop} diperbarui."
                    };

                    byte severity = model.NewStatus == "DECL" ? (byte)3
                                    : model.NewStatus == "NEW" ? (byte)2
                                    : (byte)1;

                    var detailUrl = Url.Action("DetailBOP", "BiayaOperasional", new { id = bop.Id });

                    var payload = new NotificationPayload(
                        UserId: createdByUserId,
                        Title: "Perubahan Status BOP (Approval 2)",
                        Message: msg,
                        Url: detailUrl,
                        Severity: severity
                    );

                    _context.NotificationOutboxes.Add(new NotificationOutbox
                    {
                        Type = "BOP.StatusChanged.L2",
                        Payload = System.Text.Json.JsonSerializer.Serialize(payload),
                        Status = 0
                    });

                    await _context.SaveChangesAsync();
                }
            }
            catch
            {
                // ignore notifikasi error
            }

            return Json(new
            {
                success = true,
                message = "Status berhasil diubah.",
                redirectUrl = Url.Action("Approval2", "BiayaOperasional")
            });
        }

        private static string SanitizePath(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "UNKNOWN";
            foreach (var c in Path.GetInvalidFileNameChars())
                input = input.Replace(c, '_');
            return input.Trim();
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
                    accountName = x.Nama_Pengaju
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
            var employeeDatapdf = new Dictionary<string, (string AccountNumber, string AccountName, string BankCode, string BankName)>();
            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bophdr = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Include(x => x.BOPKategoriNavigation)
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    Id = x.Id,
                    NoBOP = x.NoBOP,
                    BOPKategori = x.BOPKategoriNavigation != null &&
              !string.IsNullOrWhiteSpace(x.BOPKategoriNavigation.DisplayLookup)
    ? x.BOPKategoriNavigation.DisplayLookup
    : "-",
                    NoRAB = x.RAB.NoRAB ?? "-",
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    TipeUnit = x.RAB.TipeUnit ?? "-",
                    DibuatOleh = x.DibuatOleh,
                    Mengetahui = x.NamaApproval,
                    RabHdrId = x.RAB.Id
                })
                .FirstOrDefaultAsync();

            if (bophdr == null)
                return NotFound("BOP Header not found.");

            // Ambil rekening/nama SM dari DB eksternal
            var dibuatOlehList = new List<string> { bophdr.DibuatOleh };
            if (dibuatOlehList.Any())
            {
                var parameters = string.Join(",", dibuatOlehList.Select((_, i) => $"@p{i}"));
                var sql = $@"
        SELECT 
            e.BankCode,
            b.BankName,
            e.Employeecode,
            e.AccountNumber,
            e.AccountName
        FROM DA..HRD_Employee e
        LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
            ON e.BankCode = b.BankCode
        WHERE e.Employeecode IN ({parameters})";

                using var connection = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                using var command = new SqlCommand(sql, connection);

                for (int i = 0; i < dibuatOlehList.Count; i++)
                    command.Parameters.AddWithValue($"@p{i}", dibuatOlehList[i]);

                await connection.OpenAsync();
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var employeeCode = reader["Employeecode"].ToString()!;
                    var accNumberVal = reader["AccountNumber"]?.ToString() ?? string.Empty;
                    var accNameVal = reader["AccountName"]?.ToString() ?? string.Empty;
                    var bankCodeVal = reader["BankCode"]?.ToString() ?? string.Empty;
                    var bankNameVal = reader["BankName"]?.ToString() ?? string.Empty;

                    employeeDatapdf[employeeCode] = (accNumberVal, accNameVal, bankCodeVal, bankNameVal);
                }
            }


            // Uraian pekerjaan (gabung distinct)
            var uraianPekerjaanLookup = await _context.RabDetails
                .Include(rd => rd.UraianPekerjaan)
                .Where(rd => rd.Status == true
                             && rd.Rabhdrid == bophdr.RabHdrId
                             && rd.UraianPekerjaan != null)
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    UraianList = g.Select(x => x.UraianPekerjaan!.NamaPekerjaan).Distinct()
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => string.Join(", ", x.UraianList));

            employeeDatapdf.TryGetValue(bophdr.DibuatOleh, out var employeeInfo);
            var accountNumber = employeeInfo.AccountNumber;
            var accountName = employeeInfo.AccountName;
            var bankCode = employeeInfo.BankCode;
            var bankName = employeeInfo.BankName;

            // Detail BOP
            var data = await _context.BOPDtls
                .Include(x => x.Rabdetail)
                .Where(x => x.BOPId == id)
                .Select(x => new
                {
                    x.Id,
                    x.BOPId,
                    material = _context.MsSewas.Where(mi => mi.Id == x.Rabdetail.Uraian_material).Select(mi => mi.namaItem).FirstOrDefault(),
                    x.Item,
                    x.Kuantitas,
                    x.Satuan,
                    x.HargaSatuan,
                    x.Diskon,
                    x.PPN,
                    x.Total,
                    HargaDiskon = (x.Kuantitas * x.HargaSatuan) * (x.Diskon ?? 0) / 100,
                    HargaPPN = (x.Kuantitas * x.HargaSatuan) * (x.PPN ?? 0) / 100,

                })
                .ToListAsync();

            var totalHargaRaw = data.Sum(d => d.Total ?? 0m);

            // Bulatkan ke rupiah (0 desimal) — away from zero biar konsisten dengan kebiasaan akuntansi
            var totalHargaRounded = decimal.Round(totalHargaRaw, 0, MidpointRounding.AwayFromZero);            // 1) Build URL preview + signature
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var unsigned = $"{id}|{ts}";
            var sig = Sign(unsigned);
            var previewUrl = Url.Action("Preview", "BiayaOperasional", new { id, ts, sig }, Request.Scheme);

            // 2) Generate QR bytes
            var qrData = new QRCodeGenerator().CreateQrCode(previewUrl, QRCodeGenerator.ECCLevel.Q);
            var qrPng = new PngByteQRCode(qrData).GetGraphic(5);   // byte[]

            // 3) (opsional) simpan juga ke file
            var qrDir = Path.Combine(webRootPath, "Image", "qrs");
            Directory.CreateDirectory(qrDir);
            var qrPath = Path.Combine(qrDir, $"bop-{id}.png");
            System.IO.File.WriteAllBytes(qrPath, qrPng);

            var viewModel = new BOPPdfViewModel
            {
                NomorBOP = bophdr.NoBOP,
                KategoriBOP = bophdr.BOPKategori,
                NomorRAB = bophdr.NoRAB,
                NamaProyek = NamaProyek,
                Tanggal = DateTime.Now,
                Sitemanager = accountName,
                NorekSM = accountNumber,
                BankCode = bankCode,
                BankName = bankName,
                TipeRAB = bophdr.Tipe,
                KategoriRab = bophdr.Kategori,
                UraianPekerjaan = uraianPekerjaanLookup.TryGetValue(bophdr.RabHdrId, out var up) ? up : "-",
                Tahap = bophdr.Tahap,
                TipeUnit = bophdr.TipeUnit,
                DetailBOP = data.Select(item => new DetailBOPPdfViewModel
                {
                    Material = item.material?.ToString() ?? "-",
                    Item = item.Item ?? "-",
                    Kuantitas = item.Kuantitas ?? 0,
                    Satuan = item.Satuan ?? "-",
                    HargaSatuan = item.HargaSatuan ?? 0,
                    Diskon = item.Diskon.HasValue ? $"{item.Diskon:0}%" : "-",
                    HargaDiskon = item.HargaDiskon ?? 0,
                    PPN = item.PPN.HasValue ? $"{item.PPN:0}%" : "-",
                    HargaPPN = item.HargaPPN ?? 0,
                    Total = item.Total ?? 0
                }).ToList(),
                Terbilang = ToTerbilang(totalHargaRounded) + " rupiah",
                TotalHarga = totalHargaRounded,
                DibuatOleh = bophdr.DibuatOleh,
                Mengetahui = bophdr.Mengetahui,
                LogoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png"),
                QRcodeBytes = qrPng, // sediakan file ini
            };

            var pdf = _pdf.Generate(viewModel);
            var fileName = $"BOP-{viewModel.NomorBOP}.pdf";
            Response.Headers["Content-Disposition"] = $"inline; filename={fileName}";
            return File(pdf, "application/pdf");
        }

        // Terbilang sederhana (bilangan bulat)
        private static string ToTerbilang(decimal angka)
        {
            // Jika ingin jaga-jaga, pastikan dibulatkan lagi ke 0 desimal di sini.
            // (Boleh dihapus kalau selalu dibulatkan di pemanggil)
            angka = decimal.Round(angka, 0, MidpointRounding.AwayFromZero);

            // Handle nol & negatif
            if (angka == 0) return "nol";
            bool negatif = angka < 0;
            if (negatif) angka = Math.Abs(angka);

            long n = (long)angka;

            string[] satuan = { "", "satu", "dua", "tiga", "empat", "lima", "enam", "tujuh", "delapan", "sembilan", "sepuluh", "sebelas" };

            string Spell(long x)
            {
                if (x < 12) return satuan[x];
                if (x < 20) return Spell(x - 10) + " belas";
                if (x < 100) return Spell(x / 10) + " puluh " + Spell(x % 10);
                if (x < 200) return "seratus " + Spell(x - 100);
                if (x < 1000) return Spell(x / 100) + " ratus " + Spell(x % 100);
                if (x < 2000) return "seribu " + Spell(x - 1000);
                if (x < 1_000_000) return Spell(x / 1000) + " ribu " + Spell(x % 1000);
                if (x < 1_000_000_000) return Spell(x / 1_000_000) + " juta " + Spell(x % 1_000_000);
                if (x < 1_000_000_000_000) return Spell(x / 1_000_000_000) + " miliar " + Spell(x % 1_000_000_000);
                if (x < 1_000_000_000_000_000) return Spell(x / 1_000_000_000_000) + " triliun " + Spell(x % 1_000_000_000_000);
                return Spell(x / 1_000_000_000_000_000) + " kuadriliun " + Spell(x % 1_000_000_000_000_000);
            }

            var teks = System.Text.RegularExpressions.Regex.Replace(Spell(n), @"\s+", " ").Trim();
            return negatif ? "minus " + teks : teks;
        }

        // ==== SIGN & VERIFY MASUK SINI ====
        private string Sign(string data)
        {
            var secret = _configuration["QrSigning:Secret"] ?? throw new InvalidOperationException("QR signing secret missing");
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
            return Convert.ToHexString(sig); // uppercase hex
        }

        private bool Verify(string data, string? signature)
        {
            if (string.IsNullOrWhiteSpace(signature)) return false;
            var expected = Sign(data);
            if (expected.Length != signature.Length) return false;
            var ok = true;
            for (int i = 0; i < expected.Length; i++)
                ok &= expected[i] == signature[i];
            return ok;
        }

        // ==== ACTION PREVIEW ====
        [AllowAnonymous]
        [HttpGet("Preview")]
        public IActionResult Preview(Guid id, long ts, string sig)
        {
            // Validasi signature
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Content("<h2>QR tidak valid / URL tidak asli</h2>", "text/html");

            // (opsional) expiry
            var issued = DateTimeOffset.FromUnixTimeSeconds(ts);
            if (DateTimeOffset.UtcNow - issued > TimeSpan.FromHours(24))
                return Content("<h2>Link kedaluwarsa</h2>", "text/html");

            // iframe ke endpoint anonymous yang benar-benar mengirim PDF
            var pdfUrl = Url.Action(nameof(PreviewPdf), "BiayaOperasional", new { id, ts, sig }, Request.Scheme);

            var html = $@"<!doctype html>
<html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Preview BOP</title>
<style>
html,body,iframe {{ height:100%; width:100%; margin:0; padding:0; border:0 }}
.badge {{ position:fixed; top:10px; left:10px; background:#0ea5e9; color:#fff; padding:6px 10px; border-radius:6px;
         font:12px/1.2 sans-serif; z-index:2 }}
</style>
</head><body>
<div class='badge'>Dokumen valid • PRPO</div>
<iframe src=""{pdfUrl}#toolbar=1&navpanes=0&scrollbar=1"" allowfullscreen></iframe>
</body></html>";
            return Content(html, "text/html");
        }

        [AllowAnonymous]
        [HttpGet("PreviewPdf")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> PreviewPdf(Guid id, long ts, string sig)
        {
            // Validasi signature
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Unauthorized("Signature tidak valid.");

            // (opsional) expiry
            var issued = DateTimeOffset.FromUnixTimeSeconds(ts);
            if (DateTimeOffset.UtcNow - issued > TimeSpan.FromHours(24))
                return Unauthorized("Link kedaluwarsa.");

            // Jangan pakai claim (anonymous). NamaProyek diambil dari DB lewat RAB/KodeProyek
            var namaProyek = await ResolveNamaProyekFromRabAsync(id);

            var pdf = await BuildBopPdfAsync(id, namaProyek);
            var fileName = $"BOP-{pdf.NomorBOP}.pdf";
            Response.Headers["Content-Disposition"] = $"inline; filename={fileName}";
            return File(pdf.Bytes, "application/pdf");
        }

        private sealed record BuiltPdf(string NomorBOP, byte[] Bytes);

        private async Task<string?> ResolveNamaProyekFromRabAsync(Guid bopId)
        {
            var info = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Where(x => x.Id == bopId)
                .Select(x => new { x.RAB.KodeProyek })
                .FirstOrDefaultAsync();

            if (info == null) return null;

            var nama = await _context.MsProyeks
                .Where(p => p.KodeProyek == info.KodeProyek)
                .Select(p => p.NamaProyek)
                .FirstOrDefaultAsync();

            return nama ?? "-";
        }

        private async Task<BuiltPdf> BuildBopPdfAsync(Guid id, string? namaProyekFromCaller)
        {
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var employeeDatapdf = new Dictionary<string, (string AccNo, string AccName)>();

            // --- Header ringkas ---
            var bophdr = await _context.BOPHdrs
                .Include(x => x.RAB)
                .Include(x => x.BOPKategoriNavigation)
                .Where(x => x.Id == id)
                .Select(x => new {
                    x.Id,
                    x.NoBOP,
                    BOPKategori = x.BOPKategoriNavigation != null &&
                                  !string.IsNullOrWhiteSpace(x.BOPKategoriNavigation.DisplayLookup)
                                  ? x.BOPKategoriNavigation.DisplayLookup : "-",
                    NoRAB = x.RAB.NoRAB ?? "-",
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    TipeUnit = x.RAB.TipeUnit ?? "-",
                    DibuatOleh = x.DibuatOleh,
                    RabHdrId = x.RAB.Id,
                    Mengetahui = x.NamaApproval,
                    KodeProyek = x.RAB.KodeProyek
                })
                .FirstOrDefaultAsync();

            if (bophdr == null) throw new InvalidOperationException("BOP Header not found");

            var namaProyek = string.IsNullOrWhiteSpace(namaProyekFromCaller)
                ? (await _context.MsProyeks
                        .Where(p => p.KodeProyek == bophdr.KodeProyek)
                        .Select(p => p.NamaProyek)
                        .FirstOrDefaultAsync()) ?? "-"
                : namaProyekFromCaller;

            // === Ambil SM dari DB eksternal + data bank (tanpa ubah tipe dictionary) ===
            string bankCodeFromDb = "BANKCODE";
            string bankNameFromDb = "BANK NAME";

            if (!string.IsNullOrWhiteSpace(bophdr.DibuatOleh))
            {
                const string sql = @"
                SELECT 
                    e.BankCode,
                    b.BankName,
                    e.AccountNumber,
                    e.AccountName
                FROM DA..HRD_Employee e
                LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
                    ON e.BankCode = b.BankCode
                WHERE e.EmployeeCode = @EmployeeCode";

                using var conn = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@EmployeeCode", bophdr.DibuatOleh);

                await conn.OpenAsync();
                using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    var accNoVal = r["AccountNumber"]?.ToString() ?? string.Empty;
                    var accNameVal = r["AccountName"]?.ToString() ?? string.Empty;
                    var bankCodeVal = r["BankCode"]?.ToString() ?? string.Empty;
                    var bankNameVal = r["BankName"]?.ToString() ?? string.Empty;

                    // simpan nomor/nama rekening ke dictionary kamu (sesuai struktur lama)
                    employeeDatapdf[bophdr.DibuatOleh] = (accNoVal, accNameVal);

                    // simpan bank code/name ke variabel lokal untuk dipakai ke VM
                    if (!string.IsNullOrWhiteSpace(bankCodeVal)) bankCodeFromDb = bankCodeVal;
                    if (!string.IsNullOrWhiteSpace(bankNameVal)) bankNameFromDb = bankNameVal;
                }
            }

            // --- Uraian pekerjaan ---
            var uraianText = await _context.RabDetails
                .Include(rd => rd.UraianPekerjaan)
                .Where(rd => rd.Status && rd.Rabhdrid == bophdr.RabHdrId && rd.UraianPekerjaan != null)
                .Select(rd => rd.UraianPekerjaan!.NamaPekerjaan)
                .Distinct()
                .ToListAsync();
            var uraianJoin = uraianText.Count == 0 ? "-" : string.Join(", ", uraianText);

            // --- Detail ---
            var data = await _context.BOPDtls
                .Include(x => x.Rabdetail)
                .Where(x => x.BOPId == id)
                .Select(x => new {
                    x.Item,
                    x.Kuantitas,
                    x.Satuan,
                    x.HargaSatuan,
                    x.Diskon,
                    x.PPN,
                    x.Total,
                    material = _context.MsSewas.Where(mi => mi.Id == x.Rabdetail.Uraian_material)
                                               .Select(mi => mi.namaItem)
                                               .FirstOrDefault(),
                    HargaDiskon = (x.Kuantitas * x.HargaSatuan) * (x.Diskon ?? 0) / 100,
                    HargaPPN = (x.Kuantitas * x.HargaSatuan) * (x.PPN ?? 0) / 100,
                })
                .ToListAsync();

            var totalHarga = data.Sum(d => d.Total ?? 0m);

            employeeDatapdf.TryGetValue(bophdr.DibuatOleh, out var emp);
            var accountNumber = emp.AccNo;
            var accountName = emp.AccName;

            // --- QR (optional) ---
            var previewUnsigned = $"{id}|{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            var qrData = new QRCoder.QRCodeGenerator().CreateQrCode(previewUnsigned, QRCoder.QRCodeGenerator.ECCLevel.Q);
            var qrPng = new QRCoder.PngByteQRCode(qrData).GetGraphic(5);

            var vm = new BOPPdfViewModel
            {
                NomorBOP = bophdr.NoBOP,
                KategoriBOP = bophdr.BOPKategori,
                NomorRAB = bophdr.NoRAB,
                NamaProyek = namaProyek,
                Tanggal = DateTime.Now,
                Sitemanager = accountName,
                NorekSM = accountNumber,

                // <-- pakai hasil query; fallback ke konstanta sudah di-set di variabel lokal
                BankCode = bankCodeFromDb,
                BankName = bankNameFromDb,

                TipeRAB = bophdr.Tipe,
                KategoriRab = bophdr.Kategori,
                UraianPekerjaan = uraianJoin,
                Tahap = bophdr.Tahap,
                TipeUnit = bophdr.TipeUnit,
                DetailBOP = data.Select(item => new DetailBOPPdfViewModel
                {
                    Material = item.material ?? "-",
                    Item = item.Item ?? "-",
                    Kuantitas = item.Kuantitas ?? 0,
                    Satuan = item.Satuan ?? "-",
                    HargaSatuan = item.HargaSatuan ?? 0,
                    Diskon = item.Diskon.HasValue ? $"{item.Diskon:0}%" : "-",
                    HargaDiskon = item.HargaDiskon ?? 0,
                    PPN = item.PPN.HasValue ? $"{item.PPN:0}%" : "-",
                    HargaPPN = item.HargaPPN ?? 0,
                    Total = item.Total ?? 0
                }).ToList(),
                Terbilang = ToTerbilang(totalHarga) + " rupiah",
                TotalHarga = totalHarga,
                DibuatOleh = bophdr.DibuatOleh,
                Mengetahui = bophdr.Mengetahui,
                LogoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png"),
                QRcodeBytes = qrPng
            };

            var bytes = _pdf.Generate(vm);
            return new BuiltPdf(vm.NomorBOP, bytes);
        }

        #endregion
        private async Task<IActionResult> ShowBopDetailView(Guid id, string viewName = "DetailBOP")
        {
            var namaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            var bopData = await (
                from bop in _context.BOPHdrs.AsNoTracking()
                where bop.Id == id
                let rab = bop.RAB
                select new
                {
                    bop.Id,
                    bop.NoBOP,
                    BOPKategori = bop.BOPKategoriNavigation.DisplayLookup,
                    rab.NoRAB,
                    Tipe = rab.TipeLookup.DisplayLookup,
                    Kategori = rab.KategoriLookup.DisplayLookup,
                    rab.Tahap,
                    rab.TipeUnit,
                    rab.DibuatOleh,
                    bop.SessionId,
                    RabHdrId = rab.Id,
                    UraianPekerjaan = _context.RabDetails
                        .Where(rd => rd.Rabhdrid == rab.Id && rd.Status && rd.UraianPekerjaan != null)
                        .Select(rd => rd.UraianPekerjaan!.NamaPekerjaan)
                        .Distinct()
                        .ToList() // ← important: materialize to IEnumerable<T>
                }
            ).FirstOrDefaultAsync();

            if (bopData == null)
                return NotFound("BOP data not found.");

            var uraianPekerjaanText = bopData.UraianPekerjaan.Count == 0
                ? "-"
                : string.Join(", ", bopData.UraianPekerjaan);

            var employee = await _employeeService.GetEmployeeByCodeAsync(bopData.DibuatOleh);

            ViewBag.Namaproyek = namaProyek;
            ViewBag.NoBOP = bopData.NoBOP;
            ViewBag.bopId = bopData.Id;
            ViewBag.BOPKategori = bopData.BOPKategori;
            ViewBag.NoRAB = bopData.NoRAB;
            ViewBag.Tipe = bopData.Tipe;
            ViewBag.Kategori = bopData.Kategori;
            ViewBag.Tahap = bopData.Tahap == 0 ? "-" : bopData.Tahap.ToString();
            ViewBag.TipeUnit = bopData.TipeUnit;
            ViewBag.sesssionid = bopData.SessionId;
            ViewBag.accountNumber = employee?.AccountNumber ?? "-";
            ViewBag.accountName = employee?.AccountName ?? "-";
            ViewBag.UraianPekerjaan = uraianPekerjaanText;

            return View(viewName);
        }

    }
}


