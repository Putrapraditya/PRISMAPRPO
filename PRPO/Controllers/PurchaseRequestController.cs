using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PRPO.Core.Entities;
using PRPO.Core.Entities.ViewModel;
using PRPO.Helpers;
using PRPO.Infrastructure.Data;
using PRPO.Services;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace PRPO.Controllers
{
    [Route("purchaseRequest")]
    public class PurchaseRequestController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IEmployeeService _employeeService;


        public PurchaseRequestController(AppDbContext context, DocumentNumberHelper documentNumberHelper, IEmployeeService employeeService)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _employeeService = employeeService;
        }

        #region Private Method
        private string GetKodeProyek()
        {
            return User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
        }
        private string GetNamaProyek()
        {
            return User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;
        }
        private string getUser()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier);

        }

        private async Task<PRDetailDto?> GetPRDetailAsync(Guid id)
        {
            var raw = await _context.trPRHdrs
                .Include(x => x.RAB)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (raw == null) return null;

            var vendorCodes = System.Text.Json.JsonSerializer
                                           .Deserialize<List<string>>(raw.Vendor ?? "[]");

            var vendorNames = await _context.MSVendors
                .Where(v => vendorCodes.Contains(v.NoVendor))
                .Select(v => v.NameVendor)
                .ToListAsync();

            var uraian = string.Join(", ",
                _context.RabDetails
                    .Where(rd => rd.Rabhdrid == raw.RAB.Id && rd.Status && rd.UraianPekerjaan != null)
                    .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                    .Distinct());

            return new PRDetailDto
            {
                Id = raw.Id,
                Rabhdrid = raw.RAB.Id,
                Vendor = string.Join(", ", vendorNames),
                NoPR = raw.NoPR,
                NoRAB = raw.RAB.NoRAB,
                Tahap = raw.RAB?.Tahap == 0 ? "-" : raw.RAB?.Tahap.ToString() ?? "-",
                TipeUnit = raw.RAB?.TipeUnit ?? "-",
                TipeLookup = raw.RAB?.TipeLookup?.DisplayLookup ?? "-",
                KategoriLookup = raw.RAB?.KategoriLookup?.DisplayLookup ?? "-",
                UraianPekerjaan = uraian
            };
        }

        public class PRDetailDto
        {
            public Guid Id { get; init; }
            public Guid Rabhdrid { get; init; }
            public string Vendor { get; init; } = string.Empty;
            public string NoPR { get; init; } = string.Empty;
            public string NoRAB { get; init; } = string.Empty;
            public string Tahap { get; init; } = "-";
            public string TipeUnit { get; init; } = "-";
            public string TipeLookup { get; init; } = "-";
            public string KategoriLookup { get; init; } = "-";
            public string UraianPekerjaan { get; init; } = string.Empty;
        }

        private static string MapStatus(string? code) => code switch
        {
            "NEW" => "New",
            "SMBT" => "Submmited",
            "DEL" => "Deleted",
            "APPR" => "Approve",
            "DECL" => "Decline",
            _ => code ?? "-"
        };
        #endregion


        #region Purchase Request
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vendor = await _context.MSVendors
            .Select(x => new SelectListItem
            {
                Value = x.NoVendor,
                Text = x.NameVendor
            }).ToListAsync();

            ViewBag.NamaProyek = GetNamaProyek();
            ViewBag.Vendor = vendor;
            return View();
        }

        [HttpGet("GetdataPurchaseRequestList")]
        public async Task<JsonResult> GetdataPurchaseRequestList( [FromServices] IEmployeeService employeeService, [FromQuery] DateTime? startDate = null, [FromQuery] DateTime? endDate = null, [FromQuery] string? kategori = null,[FromQuery] string? status = null)
        {
            var kodeProyek = GetKodeProyek();

            // default: start = -1 bulan, end = hari ini +1
            var todayLocal = DateTime.Today;
            var actualStart = (startDate?.Date) ?? todayLocal.AddMonths(-1);
            var actualEnd = ((endDate?.Date)?.AddDays(1)) ?? todayLocal.AddDays(1);

            var query = _context.trPRHdrs
                .Include(x => x.RAB)
                .Where(x => x.KodeProyek == kodeProyek
                            && x.DibuatTanggal >= actualStart
                            && x.DibuatTanggal < actualEnd);

            if (!string.IsNullOrWhiteSpace(kategori))
                query = query.Where(x => x.RAB.KategoriLookup.DisplayLookup == kategori);

            if (!string.IsNullOrWhiteSpace(status))
                query = query.Where(x => x.Status == status);

            var data = await query
                .OrderByDescending(x => x.DibuatTanggal)
                .Select(x => new
                {
                    x.Id,
                    stauts = x.Status, // kode status asli
                    NoPR = x.NoPR,
                    Norab = x.RAB.NoRAB,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    TipeUnit = x.RAB.TipeUnit,
                    Jumlahmaterial = 0,
                    dibuatoleh = x.DibuatOleh,
                    DibuatTanggal = x.DibuatTanggal
                })
                .ToListAsync();

            // mapping nama karyawan
            var employeeCodes = data.Select(d => d.dibuatoleh).Distinct().ToList();
            var employeeNames = await employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // mapping status ke label
            string MapStatus(string? code) => code switch
            {
                "NEW" => "New",
                "SMBT" => "Submmited",
                "DEL" => "Deleted",
                "APPR" => "Approve",
                "DECL" => "Decline",
                _ => code ?? "-"
            };

            var result = data.Select(x => new
            {
                x.Id,
                x.stauts,                           // kode status
                stautsText = MapStatus(x.stauts),   // label status untuk tampilan
                x.NoPR,
                x.Norab,
                x.Kategori,
                x.Tahap,
                x.Tipe,
                x.TipeUnit,
                x.Jumlahmaterial,
                dibuatoleh = employeeNames.TryGetValue(x.dibuatoleh, out var name) ? name : x.dibuatoleh,
                timeInput = x.DibuatTanggal.ToString("yyyy-MM-dd HH:mm"),
                canedit = x.stauts == "NEW",
                canview = x.stauts != "NEW"
            });

            return Json(new { data = result });
        }

        [HttpGet("GetPrFilterOptions")]
        public async Task<JsonResult> GetPrFilterOptions()
        {
            var kodeProyek = GetKodeProyek();

            var categories = await _context.Rabs
                .Where(r => r.KodeProyek == kodeProyek)
                .Select(r => r.KategoriLookup.DisplayLookup)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();


            return Json(new { categories });
        }

        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([FromForm] PRCreateVM vm)
        {
            try
            {
                string documentCode = "PR";
                string kodeDivisi = GetKodeProyek();
                string user = getUser();
                var noPR = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now, kodeDivisi: kodeDivisi);

                var pr = new trPRHdr
                {
                    Id = Guid.NewGuid(),
                    NoRab = Guid.Parse(vm.NoRabId),
                    NoPR = noPR,
                    KodeProyek = kodeDivisi,
                    Status = "NEW",
                    DibuatOleh = user,
                    DibuatTanggal = DateTime.Now,
                    Vendor = System.Text.Json.JsonSerializer.Serialize(vm.VendorSelect)
                };

                _context.trPRHdrs.Add(pr);
                await _context.SaveChangesAsync();
                NotificationHelper.SetNotification(TempData, "success", "Berhasil", "Data Berhasil Disimpan");
                return RedirectToAction("Edit", new { id = pr.Id });
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", ex.Message);
                return RedirectToAction("Index");
            }
        }

        public class PRCreateVM
        {
            [Required]
            public string NoRabId { get; set; } = string.Empty;

            // multi-select vendor
            public List<string> VendorSelect { get; set; } = new();
        }

        [HttpGet("Edit/{id}")]
        public async Task<IActionResult> Edit(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid =dto.Rabhdrid;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.NoPR = dto.NoPR;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            return View();
        }

        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            // 1) Ambil data RabDetails beserta total PR yang sudah ada
            var rows = await (
                from rd in _context.RabDetails
                where rd.Rabhdrid == id && rd.Uraian_material != null
                let totalPR = _context.trPRDtls
                    .Where(pr => pr.Uraian_Material == rd.Id)
                    .Sum(pr => (decimal?)pr.Kuantitas) ?? 0
                where totalPR < ((decimal?)rd.Volume ?? 0)
                select new
                {
                    RabDetailId = rd.Id,
                    UraianMaterialId = rd.Uraian_material!.Value,
                    JenisMaterial = rd.tipe_material,
                    Kuantitas = (decimal?)rd.Volume ?? 0 - totalPR // sisa kuantitas
                }
            ).ToListAsync();

            // 2) Join ke sumber sesuai JenisMaterial
            var result = rows.SelectMany(x => x.JenisMaterial switch
            {
                "Ops" => _context.MsSewas
                    .Where(ms => ms.Id == x.UraianMaterialId)
                    .Select(ms => new
                    {
                        x.RabDetailId,
                        Id = ms.Id,
                        kode = ms.kodeItem,
                        kodeCoa = ms.KodeCoa,
                        NamaBarang = ms.namaItem,
                        kuantitas = x.Kuantitas,
                        groupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == ms.GroupId && l.Kode == "SPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = "-",
                        merkDisplay = "-",
                        satuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == ms.SatuanId && l.Kode == "SSTUAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        HargaSatuan = ms.HargaSatuan
                    }),

                "Bahan" => _context.MSInfrastrukturs
                    .Where(mi => mi.Id == x.UraianMaterialId)
                    .Select(mi => new
                    {
                        x.RabDetailId,
                        Id = mi.Id,
                        kode = mi.KodeBarang,
                        kodeCoa = mi.KodeCoa,
                        NamaBarang = mi.NamaBarang,
                        kuantitas = x.Kuantitas,
                        groupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        merkDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        satuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        HargaSatuan = mi.HargaSatuan
                    }),

                "Upah" => _context.MsUpahs
                    .Where(mu => mu.Id == x.UraianMaterialId)
                    .Select(mu => new
                    {
                        x.RabDetailId,
                        Id = mu.Id,
                        kode = mu.KodePekerjaan,
                        kodeCoa = mu.KodeCoa,
                        NamaBarang = mu.NamaPekerjaan,
                        kuantitas = x.Kuantitas,
                        groupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mu.GroupId && l.Kode == "UPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = "-",
                        merkDisplay = "-",
                        satuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mu.SatuanId && l.Kode == "USTRAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        HargaSatuan = mu.HargaSatuan
                    }),

                _ => Enumerable.Empty<object>().AsQueryable()
            }).ToList();

            return Json(new { data = result });
        }

        [HttpPost("InsertDetail")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InsertDetail(trPRDtl model)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return RedirectToAction("Edit", "purchaseRequest", new { id = model.PRHdrId });
            }

            // ✅ Panggil metodenya (pakai tanda kurung)
            var cekstatus = await _context.trPRHdrs
                .Where(h => h.Id == model.PRHdrId)
                .Select(h => h.Status)
                .FirstOrDefaultAsync();

            // Cek jika header tidak ditemukan
            if (cekstatus is null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", "Header PR tidak ditemukan.");
                return RedirectToAction("Edit", "purchaseRequest", new { id = model.PRHdrId });
            }

            // Bandingkan status tanpa sensitif huruf besar/kecil
            if (!string.Equals(cekstatus, "NEW", StringComparison.OrdinalIgnoreCase))
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", "Data hanya bisa ditambah saat status = NEW.");
                return RedirectToAction("Edit", "purchaseRequest", new { id = model.PRHdrId });
            }

            model.Id = Guid.NewGuid();
            _context.Set<trPRDtl>().Add(model);
            await _context.SaveChangesAsync();

            NotificationHelper.SetNotification(TempData, "success", "Berhasil", "Data Berhasil Disimpan");
            return RedirectToAction("Edit", "purchaseRequest", new { id = model.PRHdrId });
        }

        [HttpGet("GetPrDetail/{prHdrId}")]
        public async Task<IActionResult> GetPrDetail(Guid prHdrId)
        {
            // ----- B A H A N -----
            var qBahan =
                from pr in _context.trPRDtls
                join rd in _context.RabDetails on pr.Uraian_Material equals rd.Id
                join rh in _context.Rabs on rd.Rabhdrid equals rh.Id
                join mi in _context.MSInfrastrukturs on rd.Uraian_material equals (Guid?)mi.Id
                where pr.PRHdrId == prHdrId && rd.tipe_material == "Bahan"
                select new
                {
                    PRDtlId = pr.Id,
                    RabDetailId = rd.Id,
                    NoRAB = rh.NoRAB,
                    // tambahan kolom:
                    UraianPekerjaan = rd.UraianPekerjaan != null ? rd.UraianPekerjaan.NamaPekerjaan : null,

                    Id = mi.Id,
                    kode = mi.KodeBarang,
                    kodeCoa = mi.KodeCoa,
                    NamaBarang = mi.NamaBarang,
                    kuantitas = (decimal?)pr.Kuantitas ?? 0,
                    TipeDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    HargaSatuan = mi.HargaSatuan
                };

            // ----- O P S  (Sewa) -----
            var qOps =
                from pr in _context.trPRDtls
                join rd in _context.RabDetails on pr.Uraian_Material equals rd.Id
                join rh in _context.Rabs on rd.Rabhdrid equals rh.Id
                join ms in _context.MsSewas on rd.Uraian_material equals (Guid?)ms.Id
                where pr.PRHdrId == prHdrId && rd.tipe_material == "Ops"
                select new
                {
                    PRDtlId = pr.Id,
                    RabDetailId = rd.Id,
                    NoRAB = rh.NoRAB,
                    // tambahan kolom:
                    UraianPekerjaan = rd.UraianPekerjaan != null ? rd.UraianPekerjaan.NamaPekerjaan : null,

                    Id = ms.Id,
                    kode = ms.kodeItem,
                    kodeCoa = ms.KodeCoa,
                    NamaBarang = ms.namaItem,
                    kuantitas = (decimal?)pr.Kuantitas ?? 0,
                    TipeDisplay = "-",
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == ms.SatuanId && l.Kode == "SSTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    HargaSatuan = ms.HargaSatuan
                };

            // ----- U P A H -----
            var qUpah =
                from pr in _context.trPRDtls
                join rd in _context.RabDetails on pr.Uraian_Material equals rd.Id
                join rh in _context.Rabs on rd.Rabhdrid equals rh.Id
                join mu in _context.MsUpahs on rd.Uraian_material equals (Guid?)mu.Id
                where pr.PRHdrId == prHdrId && rd.tipe_material == "Upah"
                select new
                {
                    PRDtlId = pr.Id,
                    RabDetailId = rd.Id,
                    NoRAB = rh.NoRAB,
                    // tambahan kolom:
                    UraianPekerjaan = rd.UraianPekerjaan != null ? rd.UraianPekerjaan.NamaPekerjaan : null,

                    Id = mu.Id,
                    kode = mu.KodePekerjaan,
                    kodeCoa = mu.KodeCoa,
                    NamaBarang = mu.NamaPekerjaan,
                    kuantitas = (decimal?)pr.Kuantitas ?? 0,
                    TipeDisplay = "-",
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mu.SatuanId && l.Kode == "USTRAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    HargaSatuan = mu.HargaSatuan
                };

            var data = await qBahan
                .Concat(qOps)
                .Concat(qUpah)
                .ToListAsync();

            return Json(new { data });
        }
        [HttpDelete("DeletePrDetail/{id:guid}")]
        public async Task<IActionResult> DeletePrDetail(Guid id)
        {
            // Cari detail
            var detail = await _context.trPRDtls.FirstOrDefaultAsync(d => d.Id == id);
            if (detail == null)
                return Json(new { success = false, message = "Detail tidak ditemukan." });

            // Validasi status header
            var header = await _context.trPRHdrs
                .Where(h => h.Id == detail.PRHdrId)
                .Select(h => new { h.Id, h.Status })
                .FirstOrDefaultAsync();

            if (header == null)
                return Json(new { success = false, message = "Header PR tidak ditemukan." });

            if (!string.Equals(header.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return Json(new { success = false, message = "Tidak bisa hapus. PR hanya bisa dihapus saat status NEW." });

            // Hapus
            _context.trPRDtls.Remove(detail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Detail berhasil dihapus." });
        }

        [HttpPut("SendSummitData/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendSummitData(Guid id)
        {
            try
            {
                var pr = await _context.trPRHdrs.FindAsync(id);
                if (pr == null)
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Data tidak ditemukan.",
                        type = "error"
                    });
                }

                var rabdtl = await _context.trPRDtls.Where(r => r.PRHdrId == pr.Id).ToListAsync();
                if (!rabdtl.Any())
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Silahkan input Data detail terlebih dahulu",
                        type = "info"  // 👈 Ini akan muncul sebagai info (biru)
                    });
                }

                if (pr.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari NEW.",
                        type = "warning"  // 👈 Warning (kuning)
                    });
                }

                // Update status
                pr.Status = "SMBT";
                pr.Approval = 0;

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
                // Log ex ke file jika perlu
                return Ok(new
                {
                    success = false,
                    message = "Terjadi kesalahan internal server.",
                    type = "error",
                    error = ex.Message
                });
            }
        }

        [HttpGet("DetailPR/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid = dto.Rabhdrid;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.NoPR = dto.NoPR;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            return View();
        }

        #endregion

        #region Purchase Request Approval
        [HttpGet("Approval")]
        public IActionResult Approval()
        {
            return View();
        }


        [HttpGet("GetdataPurchaseRequestListApproval")]
        public async Task<JsonResult> GetdataPurchaseRequestListApproval([FromServices] IEmployeeService employeeService, [FromQuery] DateTime? startDate = null, [FromQuery] DateTime? endDate = null, [FromQuery] string? kategori = null)
        {
            var kodeProyek = GetKodeProyek();

            // default: start = -1 bulan, end = hari ini +1
            var todayLocal = DateTime.Today;
            var actualStart = (startDate?.Date) ?? todayLocal.AddMonths(-1);
            var actualEnd = ((endDate?.Date)?.AddDays(1)) ?? todayLocal.AddDays(1);

            var query = _context.trPRHdrs
                .Include(x => x.RAB)
                .Where(x => x.KodeProyek == kodeProyek
                            && x.DibuatTanggal >= actualStart
                            && x.DibuatTanggal < actualEnd && x.Status == "SMBT");

            if (!string.IsNullOrWhiteSpace(kategori))
                query = query.Where(x => x.RAB.KategoriLookup.DisplayLookup == kategori);


            var data = await query
                .OrderByDescending(x => x.DibuatTanggal)
                .Select(x => new
                {
                    x.Id,
                    stauts = x.Status, // kode status asli
                    NoPR = x.NoPR,
                    Norab = x.RAB.NoRAB,
                    Kategori = x.RAB.KategoriLookup.DisplayLookup,
                    Tahap = x.RAB.Tahap == 0 ? "-" : x.RAB.Tahap.ToString(),
                    Tipe = x.RAB.TipeLookup.DisplayLookup,
                    TipeUnit = x.RAB.TipeUnit,
                    Jumlahmaterial = 0,
                    dibuatoleh = x.DibuatOleh,
                    DibuatTanggal = x.DibuatTanggal
                })
                .ToListAsync();

            // mapping nama karyawan
            var employeeCodes = data.Select(d => d.dibuatoleh).Distinct().ToList();
            var employeeNames = await employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // mapping status ke label
            string MapStatus(string? code) => code switch
            {
                "NEW" => "New",
                "SMBT" => "Submmited",
                "DEL" => "Deleted",
                "APPR" => "Approve",
                "DECL" => "Decline",
                _ => code ?? "-"
            };

            var result = data.Select(x => new
            {
                x.Id,
                x.stauts,                           // kode status
                stautsText = MapStatus(x.stauts),   // label status untuk tampilan
                x.NoPR,
                x.Norab,
                x.Kategori,
                x.Tahap,
                x.Tipe,
                x.TipeUnit,
                x.Jumlahmaterial,
                dibuatoleh = employeeNames.TryGetValue(x.dibuatoleh, out var name) ? name : x.dibuatoleh,
                timeInput = x.DibuatTanggal.ToString("yyyy-MM-dd HH:mm"),
                canview = x.stauts != "NEW"
            });

            return Json(new { data = result });
        }
        [HttpGet("DetailApprovalPR/{id}")]
        public async Task<IActionResult> DetailAppr(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid = dto.Rabhdrid;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.NoPR = dto.NoPR;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            return View();
        }

        [HttpGet("GetApprovalActionModal")]
        public IActionResult GetApprovalActionModalProxy(string itemId, string newStatus)
        {
            // ViewComponent butuh ActionUrl yang akan dipakai form PIN
            // Gunakan route POST yang memang ada di controller ini: ValidatePin
            var vm = new ApprovalFlowParams
            {
                ActionUrl = Url.Action(nameof(ValidatePin)), // == /BiayaOperasional/ValidatePin
                ItemId = itemId,
                NewStatus = newStatus
            };
            return ViewComponent("ApprovalFlow", vm);
        }
        [HttpPost("ValidatePin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin([FromForm] ApprovalRequest req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            // 1) Validasi PIN
            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
                return Json(new { success = false, message = "PIN salah." });

            // 2) Jika butuh keterangan & belum diisi → kembalikan PARTIAL HTML modal keterangan
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                // PENTING: kirim model KELAS (ApprovalRequest), JANGAN anonymous
                return PartialView("_ApprovalReasonModal", req);
            }

            // 3) Update domain
            var pr = await _context.trPRHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });

            switch (req.NewStatus)
            {
                case "VERIF":
                    pr.Approval = 1; pr.NamaApproval = username; pr.WaktuApproval = DateTime.Now; pr.Status = "VERIF";
                    break;
                case "NEW":
                    pr.Approval = 2; pr.NamaRevision = username; pr.WaktuRevision = DateTime.Now;
                    pr.KeteranganRevision = req.Keterangan; pr.Status = "NEW";
                    break;
                case "DECL":
                    pr.Approval = 3; pr.NamaReject = username; pr.WaktuReject = DateTime.Now;
                    pr.KeteranganReject = req.Keterangan; pr.Status = "DECL";
                    break;
                default:
                    return Json(new { success = false, message = "Status tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            // 4) Kembalikan JSON (biar JS yang redirect/toast)
            return Json(new { success = true, message = "Status berhasil diubah." });
        }
        #endregion
    }
}
