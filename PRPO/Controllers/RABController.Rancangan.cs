using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Models;
using PRPO.Data;
using System.Threading.Tasks;
using PRPO.Entities;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using PRPO.Middlewares;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Security.Claims;

namespace PRPO.Controllers
{
    [Route("Rancangan-Anggaran-Biaya")]
    public partial class RABController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly ErrorHandlerMiddleware _errorHandler;
        private readonly IConfiguration _configuration;
        private readonly IPermissionService _permissionService;


        public RABController(AppDbContext context, IPermissionService permissionService, ErrorHandlerMiddleware errorHandler, IConfiguration configuration, DocumentNumberHelper documentNumberHelper = null)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _errorHandler = errorHandler;
            _configuration = configuration;
            _permissionService = permissionService;


        }


        #region List RAB

        #region Index RAB
        [HttpGet("")]
        public IActionResult Index()
        {

            return View("Index");
        }

        [HttpGet("GetRabData")]
        public async Task<IActionResult> GetRAB()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }

            // Get all RABs for the project
            var rabs = await _context.Rabs
                .Where(r => r.KodeProyek == kodeProyek)
                .ToListAsync();

            // Get all RAB Detail IDs for these RABs
            var rabHdrIds = rabs.Select(r => r.Id).ToList();
            var DanaTerpakai = 2000000;
            // Calculate total actual cost per RabHdr in one query
            var rabDetailTotals = await _context.RabDetails
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid))
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    TotalBiayaActual = g.Sum(x => x.Volume * x.Harga_Satuan_Actual)
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => x.TotalBiayaActual);

            // Map the data with the calculated totals
            var data = rabs.Select(rab => new
            {
                rab.Id,
                rab.NoRAB,
                rab.Tahap,
                rab.TipeUnit,
                rab.Total_Unit,
                Status = rab.Status switch
                {
                    "NEW" => "New",
                    "SMBT" => "Submitted",
                    "DRFT" => "Draft",
                    "RVSD" => "Revised",
                    "APPR" => "Approved",
                    "REJT" => "Rejected",
                    _ => "Unknown"
                },
                Tipe = _context.LookupDetails
                    .Where(x => x.Kode == "RABTP" && x.KodeLookup == rab.Tipe)
                    .Select(x => x.DisplayLookup)
                    .FirstOrDefault(),
                Kategori = _context.LookupDetails
                    .Where(x => x.Kode == "RABKG" && x.KodeLookup == rab.Kategori)
                    .Select(x => x.DisplayLookup)
                    .FirstOrDefault(),
                TotalBiayaActual = rabDetailTotals.TryGetValue(rab.Id, out var total) ? total : 0m,
                HargaTerpakai = DanaTerpakai,
                HargaSelisih =  rabDetailTotals.GetValueOrDefault(rab.Id, 0m) - DanaTerpakai,
                CanEdit = rab.Status == "NEW",
                CanSend = rab.Status == "NEW",
                CanView = true
            }).ToList();

            return Json(new { data });
        }

        [HttpGet("GetTipeOptions")]
        public async Task<IActionResult> GetTipeOptions()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var tipe = await _context.LookupDetails
                .Where(x => x.Kode == "RABTP" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(tipe);
        }

        [HttpGet("GetKategoriOptions")]
        public async Task<IActionResult> GetKategoriOptions()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var kategori = await _context.LookupDetails
                .Where(x => x.Kode == "RABKG" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(kategori);
        }


        [HttpGet("GetDataById/{id}")]
        public async Task<IActionResult> GetDataById(string id)
        {
            if (!Guid.TryParse(id, out Guid guidId))
            {
                return BadRequest(new { message = "ID tidak valid" });
            }

            var data = await _context.Rabs
                .Where(r => r.Id == guidId) // Sekarang sama-sama Guid
                .Select(r => new
                {
                    Id = r.Id,
                    Tipe = r.Tipe,
                    Kategori = r.Kategori,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    TotalUnit = r.Total_Unit,
                })
                .FirstOrDefaultAsync();

            if (data == null)
            {
                return NotFound(new { message = "Data tidak ditemukan" });
            }

            return Json(data);
        }




        private async Task<string> GenerateNextTipeCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "RABTP")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        private async Task<string> GenerateNextKategoriCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "RABKG")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost("Create-Tipe")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTipe([FromBody] CreateTipeModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (string.IsNullOrEmpty(model.displayLookup))
                return Json(new { success = false, message = "Nama tipe tidak boleh kosong." });
            var newKode = await GenerateNextTipeCode();

            var lookupDetail = new LookupDetail
            {
                Kode = "RABTP",
                KodeLookup = newKode,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Tipe berhasil ditambahkan.", data = lookupDetail });
        }

        [HttpPost("Create-Kategori")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateKategori([FromBody] CreateTipeModel model)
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
                Kode = "RABKG",
                KodeLookup = newKodekg,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Kategori berhasil ditambahkan.", data = lookupDetail });
        }

        [HttpPost("Create-Rab")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRab(Rab model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            string documentCode = "RAB";
            var kodeRAB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                                        .SelectMany(v => v.Errors)
                                        .Select(e => e.ErrorMessage)
                                        .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return View("Index");
            }

            try
            {
              
                model.NoRAB = kodeRAB;
                model.Status = "NEW";
                model.KodeProyek = kodeProyek;
                model.DibuatOleh = User.Identity?.Name ?? "System";

                _context.Rabs.Add(model);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Terjadi Kesalahan", ex.Message);
                return View("Index");
            }
        }

        [HttpPut("SendSummitData/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendSummitData(Guid id)
        {
            try
            {
                var rab = await _context.Rabs.FindAsync(id);

                if (rab == null)
                {
                    return NotFound(new { success = false, message = "Data tidak ditemukan." });
                }

                if (rab.Status != "NEW")
                {
                    return BadRequest(new { success = false, message = "Mau Ngapain Mas !!" });
                }

                rab.Status = "SMBT";
                rab.Approval = 0;
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Status berhasil diperbarui." });
            }
            catch (Exception ex)
            {
                // Anda bisa menambahkan logging error di sini, misalnya: _logger.LogError(ex, "Error saat memperbarui status RAB.");

                return StatusCode(500, new { success = false, message = "Terjadi kesalahan internal server.", error = ex.Message });
            }
        }
        public class CreateTipeModel
        {
            public string displayLookup { get; set; }
            public string kodeLookup { get; set; }
        }


        #endregion

        #region Detail RAB

        [HttpGet("DetailRAB/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var namaproyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            // Data dummy untuk Site Manager
            var siteManagers = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Guntoro", Jabatan = "Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Budi Santoso", Jabatan = "Senior Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Agus Wijaya", Jabatan = "Project Manager" },
        new { Id = Guid.NewGuid(), Nama = "Dewi Lestari", Jabatan = "Assistant Site Manager" }
    };

            // Data dummy untuk Logistik
            var logistiks = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Solihin", Jabatan = "Koordinator Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Rudi Hartono", Jabatan = "Staff Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Siti Rahayu", Jabatan = "Admin Gudang" },
        new { Id = Guid.NewGuid(), Nama = "Ahmad Fauzi", Jabatan = "Supervisor Logistik" }
    };

            var detail = await _context.Rabs
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    r.TipeUnit,
                    r.Tahap,
                    r.Total_Unit,
                    Status = r.Status == "NEW" ? "New" :
                             r.Status == "SMBT" ? "Submitted" :
                             r.Status == "DRFT" ? "Draft" :
                             r.Status == "RVSD" ? "Revised" :
                             r.Status == "APPR" ? "Approved" :
                             r.Status == "REJT" ? "Rejected" :
                             "Unknown",
                    Tipe = _context.LookupDetails
                        .Where(x => x.Kode == "RABTP" && x.KodeLookup == r.Tipe)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    Kategori = _context.LookupDetails
                        .Where(x => x.Kode == "RABKG" && x.KodeLookup == r.Kategori)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    // Data untuk dropdown kategori BA

                })
                .FirstOrDefaultAsync();

            // Simpan data dummy di ViewBag untuk diakses di view
            ViewBag.PersonList = siteManagers;
            ViewBag.Logistiks = logistiks;
            ViewBag.NamaProyek = namaproyek;
            ViewBag.KategoriBAList = _context.LookupDetails
                .Where(x => x.Kode == "BATP") // Asumsi kode untuk kategori BA
                .Select(x => new { x.KodeLookup, x.DisplayLookup })
                .ToList();

            return View(detail);
        }

        [HttpGet("GetRabDetailData/{rabhdrid}")]
        public async Task<IActionResult> GetRABDetail(Guid rabhdrid)
        {
            var data = await GetRABDetailDataAsync(rabhdrid);
            return Json(new { data });
        }

        private async Task<List<object>> GetRABDetailDataAsync(Guid rabhdrid)
        {
            var rawData = await _context.RabDetails
                .Include(r => r.UraianPekerjaan)
                .Include(r => r.UraianMaterial)
                .Where(r => r.Rabhdrid == rabhdrid && r.Status == true)
                .ToListAsync();

            var data = rawData.Select(r =>
            {
                var volumeActual = r.Volume;
                var hargaSatuanActual = r.Harga_Satuan_Actual;

                var totalBiaya = r.Volume * r.Harga_Satuan;
                var totalBiayaActual = volumeActual * hargaSatuanActual;

                return new
                {
                    r.Id,
                    r.Jenis,
                    r.Volume,
                    Pekerjaan = r.UraianPekerjaan?.NamaPekerjaan,
                    Material = r.UraianMaterial?.NamaBarang,
                    VolumeActual = volumeActual,
                    SisaVolume = r.Volume - volumeActual,
                    r.Catatan,
                    r.Satuan,
                    r.Harga_Satuan,
                    Total_Biaya = totalBiaya,
                    HargaSatuanActual = hargaSatuanActual,
                    TotalBiayaActual = totalBiayaActual,
                    Selisih = totalBiaya - totalBiayaActual,
                    r.DibuatOleh,
                    r.WaktuDibuat,
                    r.DubahOleh,
                    r.WaktuDiubah,
                    r.Harga_Satuan_IsEdit,
                    r.Volume_IsEdit
                };
            }).Cast<object>().ToList(); 

            return data;
        }


        [HttpGet("AddDetailRAB/{id}")]
        public async Task<IActionResult> AddDetail(Guid id)
        {
            // Get RAB information
            var rabData = await _context.Rabs
                .Where(x => x.Id == id)
                .Select(r => new
                {
                    IdRAB = r.Id,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    Tipe = _context.LookupDetails
                        .Where(x => x.Kode == "RABTP" && x.KodeLookup == r.Tipe)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    Kategori = _context.LookupDetails
                        .Where(x => x.Kode == "RABKG" && x.KodeLookup == r.Kategori)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault()
                })
                .FirstOrDefaultAsync();

            if (rabData == null)
            {
                return NotFound();
            }

            // Get pekerjaan and material data
            var pekerjaanList = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .Select(p => new
                {
                    Id = p.Id,
                    KodePekerjaan = p.KodePekerjaan,
                    NamaPekerjaan = p.NamaPekerjaan,
                    GroupId = p.GroupId,
                    SatuanId = p.SatuanId
                })
                .ToListAsync();

            var materialList = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true)
                .Select(m => new
                {
                    Id = m.Id,
                    KodeBarang = m.KodeBarang,
                    NamaBarang = m.NamaBarang,
                    GroupId = m.GroupId,
                    SatuanId = m.SatuanId,
                    TipeId = m.TipeId,
                    MerkId = m.MerkId
                })
                .ToListAsync();


            ViewBag.pekerjaanList = pekerjaanList;
            ViewBag.materialList = materialList;
            ViewBag.Tipe = rabData?.Tipe;
            ViewBag.Kategori = rabData?.Kategori;
            ViewBag.Tahap = rabData?.Tahap;
            ViewBag.TipeUnit = rabData?.TipeUnit;
            ViewBag.IdRAB = rabData?.IdRAB;


            return View();
        }

        [HttpGet("GetPekerjaanById")]
        public async Task<IActionResult> GetPekerjaanById(Guid id)
        {
            var upah = await _context.MsUpahs
                .Where(p => p.Id == id)
                .Select(p => new
                {
                    satuan = p.SatuanId,
                    hargaSatuan = p.HargaSatuan,
                    satuanNama = _context.LookupDetails
                        .Where(ld => ld.KodeLookup == p.SatuanId && ld.Kode == "USTUAN")
                        .Select(ld => ld.DisplayLookup)
                        .FirstOrDefault()
                })
                .FirstOrDefaultAsync();

            return Json(new
            {
                satuan = upah.satuanNama,
                hargaSatuan = upah.hargaSatuan
            });
        }

        [HttpGet("GetMaterialById")]
        public async Task<IActionResult> GetMaterialById(Guid id)
        {
            var material = await _context.MSInfrastrukturs
                .Where(m => m.Id == id)
                .Select(m => new
                {
                    satuan = m.SatuanId,
                    hargaSatuan = m.HargaSatuan,
                    satuanNama = _context.LookupDetails
                        .Where(ld => ld.KodeLookup == m.SatuanId && ld.Kode == "ISTUAN")
                        .Select(ld => ld.DisplayLookup)
                        .FirstOrDefault()
                })
                .FirstOrDefaultAsync();

            return Json(new
            {
                satuan = material.satuanNama,
                hargaSatuan = material.hargaSatuan
            });
        }

        [HttpPost("CreateRAB")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddDetail(RabDetail rabDetail)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return RedirectToAction(nameof(Index));
            }

            try
            {
                // Map RabDetail from ViewModel to actual Entity
                var rabEntity = new RabDetail
                {
                    Id = Guid.NewGuid(), // Or use rabDetail.RabDetail.Id if editing
                    Rabhdrid = rabDetail.Rabhdrid,
                    Catatan = rabDetail.Catatan,
                    Jenis = rabDetail.Jenis,
                    tipe_material = rabDetail.tipe_material,
                    Uraian_pekerjaan = rabDetail.Uraian_pekerjaan,
                    Uraian_material = rabDetail.Uraian_material,
                    Volume = rabDetail.Volume,
                    Satuan = rabDetail.Satuan,
                    Harga_Satuan = rabDetail.Harga_Satuan,
                    Total_Biaya = rabDetail.Total_Biaya,
                    Status = rabDetail.Status,
                    Harga_Satuan_Actual = rabDetail.Harga_Satuan,
                    DibuatOleh = User.Identity?.Name ?? "System",
                    WaktuDibuat = DateTime.Now,

                };



                // Add to context
                _context.RabDetails.Add(rabEntity);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "Berhasil", "Data berhasil disimpan.");
                return RedirectToAction("Detail", new { id = rabDetail.Rabhdrid });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                return RedirectToAction("Detail", new { id = rabDetail.Rabhdrid });

            }
        }

        [HttpDelete("DeleteRAB/{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var rabDetail = await _context.RabDetails.FindAsync(id);
            if (rabDetail == null)
            {
                return NotFound();
            }

            rabDetail.Status = false;

            _context.RabDetails.Update(rabDetail);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Data berhasil disoft delete." });
        }

        [HttpPost("UpdateVolumeHarga")]
        public async Task<IActionResult> UpdateVolumeHarga(Guid id, int volume, decimal hargaSatuan)
        {
            var detail = await _context.RabDetails.FindAsync(id);
            if (detail == null)
                return NotFound();

            // Simpan nilai lama
            bool volumeChanged = detail.Volume != volume;
            bool hargaSatuanChanged = detail.Harga_Satuan_Actual != hargaSatuan;

            // Update field yang dibutuhkan
            detail.Volume = volume;
            detail.Harga_Satuan_Actual = hargaSatuan;
            detail.Total_Biaya = volume * hargaSatuan;
            detail.DubahOleh = User.Identity?.Name ?? "System";
            detail.WaktuDiubah = DateTime.Now;

            // Update flag isEdit berdasarkan perubahan
            if (volumeChanged)
            {
                detail.Volume_IsEdit = true;
            }

            if (hargaSatuanChanged)
            {
                detail.Harga_Satuan_IsEdit = true;
            }

            await _context.SaveChangesAsync();
            return Ok();
        }

        #endregion

        #region Berita Acara

        [HttpGet("GetBAContent")]
        public IActionResult GetBAContent(Guid id)
        { 
            return PartialView("_PartialBA");
        }


        [HttpGet("GetDataRABBA/{rabhdrid}")]
        public async Task<IActionResult> GetData(Guid rabhdrid)
        {
            var culture = new System.Globalization.CultureInfo("id-ID");

            var data = await _context.TrRAB_BAHdrs
                .Where(x => x.No_RAB == rabhdrid && x.IsActive == true)
                .Select(x => new
                {
                    x.Id,
                    Noba = _context.Rabs
                        .Where(r => r.Id == x.No_RAB)
                        .Select(r => r.NoRAB)
                        .FirstOrDefault(),

                    KeterangaBa = _context.LookupDetails
                        .Where(ld => ld.Id == x.Keterangan_BA )
                        .Select(ld => ld.DisplayLookup)
                        .FirstOrDefault(),
                    x.Site_Manager,
                    x.Logistik,
                    x.DibuatOleh,
                    DibuatTanggal = x.DibuatTanggal.HasValue
                        ? x.DibuatTanggal.Value.ToString("dd MMM yyyy HH:mm", culture)
                        : "-",
                    DieditOleh = x.DieditOleh ?? "-",
                    DieditTanggal = x.DieditTanggal.HasValue
                        ? x.DieditTanggal.Value.ToString("dd MMM yyyy HH:mm", culture)
                        : "-"
                })
                .ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextKategoriBACode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "BATP")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }


        [HttpPost("CreateBA")]
        public async Task<IActionResult> CreateBA(TrRAB_BAHdr rabBADetail)
        {
            var Nama_proyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var date = DateTime.Now;
            var nama = User.Identity?.Name ?? "System";
            var isactive = true;
            var status = "SMBT";
            string documentCode = "RABBA";
                var No_BA = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
            var rab = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == rabBADetail.No_RAB);

            if (rab.Status == "NEW" || rab.Status == "DECL")
            {
                NotificationHelper.SetNotification(TempData, "error", "BA RAB tidak tersimpan ", "RAB belum disubmit Atau Di approve");
            }



            try
            {
                // Set data BA Header
                rabBADetail.Nama_proyek = Nama_proyek;
                rabBADetail.DibuatTanggal = date;
                rabBADetail.DibuatOleh = nama;
                rabBADetail.IsActive = isactive;
                rabBADetail.Status = status;
                rabBADetail.No_BA = No_BA;

                // Simpan ke tabel TrRAB_BAHdr
                _context.TrRAB_BAHdrs.Add(rabBADetail);

                if (rab != null)
                {
                    rab.Status = "NEW";
                    rab.Approval = 4;
                    rab.ApprovalDirector = 0;
                    _context.Rabs.Update(rab);
                }

                await _context.SaveChangesAsync();

                return RedirectToAction("AddDetailRABBA", "Rancangan-Anggaran-Biaya", new { id = rabBADetail.Id });
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Terjadi Kesalahan", ex.Message);
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                return View();
            }
        }

        [HttpGet("GetKategoriBAList")]
        public async Task<IActionResult> GetKategoriBAList()
        {

            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var kategories = await _context.LookupDetails
                .Where(x => x.Kode == "BATP" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(kategories);
        }

        [HttpPost("AddKategoriBA")]
        public async Task<IActionResult> AddKategoriBA([FromBody] KategoriBAModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            try
            {
                // Validate model
                if (string.IsNullOrWhiteSpace(model.NamaKategori))
                {
                    return Json(new { success = false, message = "Nama kategori tidak boleh kosong" });
                }


                var newKode = await GenerateNextKategoriBACode();

                var lookupDetail = new LookupDetail
                {
                    Kode = "BATP",
                    KodeLookup = newKode,
                    NilaiLookup = kodeProyek,
                    DisplayLookup = model.NamaKategori
                };

                // Save to database
                _context.LookupDetails.Add(lookupDetail);
                await _context.SaveChangesAsync();

                return Json(new
                {
                    success = true,
                    message = "Kategori berhasil ditambahkan",
             
                });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        public class KategoriBAModel
        {
            public string NamaKategori { get; set; }
        }


        [HttpDelete("DeleteRABBA/{id}")]
        public async Task<IActionResult> DeleteBA(Guid id)
        {
            try
            {
                // Use Select to explicitly handle NULL values
                var RABBA = await _context.TrRAB_BAHdrs
                    .Where(x => x.Id == id)
                    .Select(x => new
                    {
                        Entity = x,
                        HasValue = x.No_BA != null && x.Nama_proyek != null // add other critical fields
                    })
                    .FirstOrDefaultAsync();

                if (RABBA == null || !RABBA.HasValue)
                {
                    return NotFound(new { message = "Data tidak ditemukan atau data tidak valid." });
                }

                RABBA.Entity.IsActive = false;
                _context.Update(RABBA.Entity);
                await _context.SaveChangesAsync();

                return Ok(new { message = "Data berhasil di delete." });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually($"Terjadi kesalahan saat menghapus BA dengan ID {id}", HttpContext, ex);
                return StatusCode(500, new { success = false, message = "Terjadi kesalahan internal saat memproses permintaan." });
            }
        }
        #endregion

        #region Detail Berita Acara

        [HttpGet("AddDetailRABBA/{id}")]
        public async Task<IActionResult> AddDataBA(Guid id)
        {
            var viewmodel = new BAViewModel
            {
                RABHDR = await _context.TrRAB_BAHdrs
                    .Include(x => x.Rab)
                    .Include(x => x.Proyek)
                    .Include(x => x.KeteranganBA)
                    .Where(x => x.Id == id)
                    .FirstOrDefaultAsync(),

                RABBA = await _context.TrRAB_BADtls
                    .Include(t => t.UraianMaterial)
                    .Where(t => t.IdBA == id)
                    .Select(t => new RABBADetailViewModel
                    {
                        Id = t.Id,
                        Volume = t.Volume,
                        Satuan = t.Satuan,
                        Harga_Satuan = t.Harga_Satuan,
                        Harga_Satuan_baru = t.Harga_Satuan_baru,
                        Untuk_Pekerjaan = t.Untuk_Pekerjaan,
                        NamaMaterial = t.UraianMaterial.NamaBarang,
                        Gambar_Satu = t.Gambar_Satu,
                        Gambar_Dua = t.Gambar_Dua
                    })
                    .ToListAsync()
            };

            return View(viewmodel);
        }

        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            var result = await _context.MSInfrastrukturs
                .Where(mi => _context.RabDetails
                    .Where(t => t.Rabhdrid == id && t.Uraian_material != null)
                    .Select(t => t.Uraian_material.Value)
                    .Distinct()
                    .Contains(mi.Id))
                    .Select(mi => new
                    {
                        Id = mi.Id,
                        kode = mi.KodeBarang,
                        kodeCoa = mi.KodeCoa,
                        NamaBarang = mi.NamaBarang,
                        groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                        TipeDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                        merkDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                        satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                        HargaSatuan = mi.HargaSatuan,
                    })
                .ToListAsync();

            return Json(new { data = result });
        }

        [HttpPost("AddDetailRABBA/{id}")]
        public async Task<IActionResult> AddDetailRABBA( Guid id,[FromForm] TrRAB_BADtl model,[FromForm] IFormFile GambarSatu,[FromForm] IFormFile GambarDua)
        {
            try
            {
                model.IdBA = id;
                model.Id = Guid.NewGuid();

                // Handle file uploads
                var uploadPath = Path.Combine("uploads", "rab_ba", id.ToString());
                var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");


                if (GambarSatu != null)
                {
                    var uploadResult = await FileUploadHelper.UploadFileAsync(
                        GambarSatu,
                        webRootPath,
                        uploadPath);

                    if (!uploadResult.Success)
                    {
                        return Json(new { success = false, message = $"Gambar 1: {uploadResult.ErrorMessage}" });
                    }
                    model.Gambar_Satu = uploadResult.FilePath;
                }

                if (GambarDua != null)
                {
                    var uploadResult = await FileUploadHelper.UploadFileAsync(
                        GambarDua,
                        webRootPath,
                        uploadPath);

                    if (!uploadResult.Success)
                    {
                        return Json(new { success = false, message = $"Gambar 2: {uploadResult.ErrorMessage}" });
                    }
                    model.Gambar_Dua = uploadResult.FilePath;
                }

                // Save to database (example - implement your actual DB logic)
                _context.TrRAB_BADtls.Add(model);
                await _context.SaveChangesAsync();

                // Return success response
                var responseData = new
                {
                    HeaderId = id,
                    MaterialData = model,
                    File1 = model.Gambar_Satu,
                    File2 = model.Gambar_Dua,
                    ReceivedAt = DateTime.Now
                };

               
                    return Json(new
                    {
                        success = true,
                        message = "Data berhasil disimpan",
                   });
                

            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = $"Terjadi kesalahan: {ex.Message}"
                });
            }
        }


        [HttpGet("GetListRabBADetail/{id}")]
        public async Task<IActionResult> GetListRabBADetail(Guid id)
        {
            var result = await _context.TrRAB_BADtls
                .Include(t => t.UraianMaterial)
                .Where(t => t.IdBA == id)
                .Select(t => new
                {
                    t.Id,
                    t.Volume,
                    t.Satuan,
                    t.Harga_Satuan,
                    t.Harga_Satuan_baru,
                    t.Untuk_Pekerjaan,
                    NamaMaterial = t.UraianMaterial.NamaBarang,
                    t.Gambar_Satu,
                    t.Gambar_Dua
                })
                .ToListAsync();

            return Json(new { data = result });
        }

        [HttpGet("GeneratePdf/{id}")]
        public async Task<IActionResult> GeneratePdf(Guid id)
        {
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            // Get data from database
            var rabHeader = await _context.TrRAB_BAHdrs
                 .Include(x => x.Proyek)
                .Include(x => x.KeteranganBA)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (rabHeader == null)
            {
                return NotFound("Berita Acara tidak ditemukan");
            }

            var rabDetails = await _context.TrRAB_BADtls
                .Include(t => t.UraianMaterial)
                .Where(t => t.IdBA == id)
                .ToListAsync();

            // Calculate total
            var totalHarga = rabDetails.Sum(x => x.Harga_Satuan_baru * x.Volume);

            // Map to PDF ViewModel
            var pdfModel = new BeritaAcaraPdfViewModel
            {
                NomorBA = rabHeader.No_BA,
                KategoriBA = rabHeader.KeteranganBA?.DisplayLookup,
                NamaProyek = rabHeader.Proyek.NamaProyek,
                SiteManager = rabHeader.Site_Manager,
                Logistik = rabHeader.Logistik,
                Tanggal = rabHeader.Tgl_Ditemukan ?? DateTime.Now,
                Kronologi = rabHeader.Kronologi,
                TotalHarga = Convert.ToDecimal(totalHarga),
                Terbilang = TerbilangHelper.ToTerbilang(Convert.ToDecimal(totalHarga)),
                DibuatOleh = rabHeader.DibuatOleh ?? "Unknown",
                Mengetahui = rabHeader.NamaApproval ?? "Unknown",
                Materials = rabDetails.Select(x => new MaterialPdfViewModel
                {
                    NamaMaterial = x.UraianMaterial?.NamaBarang ?? "Unknown",
                    Kuantitas = x.Volume,
                    Satuan = x.Satuan,
                    HargaSatuan = Convert.ToDecimal(x.Harga_Satuan),
                    HargaAktual = Convert.ToDecimal(x.Harga_Satuan_baru),
                    Total = Convert.ToDecimal(x.Harga_Satuan * x.Volume),
                    Gambar1 = Path.Combine(webRootPath, x.Gambar_Satu ?? "Image/default-image.jpg"),
                    Gambar2 = Path.Combine(webRootPath, x.Gambar_Dua ?? "Image/default-image.jpg"),
                }).ToList()
            };

            // Generate PDF
            var pdfService = new PdfGeneratorService();
            var pdfBytes = pdfService.GenerateBeritaAcaraPdf(pdfModel);

            return File(pdfBytes, "application/pdf", $"BeritaAcara_{pdfModel.NomorBA}.pdf");
        }

        #endregion

        #endregion

        #region Approval RAB

        #region Approval Index
        [HttpGet("ApprovalIndex")]
        public IActionResult ApprovalList()
        {
            return View("ApprovalList");
        }

        [HttpGet("GetApprovalRabData")]
        public async Task<IActionResult> GetApprovalRAB()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var hasPermission = _permissionService.HasButtonAccess("f8b317e2-de16-49e7-95cc-f9524d60b4a8");

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }

            var query = _context.Rabs
                .Where(r => r.KodeProyek == kodeProyek);

            if (hasPermission)
            {
                // Bisa lihat RAB yang belum di-approve (level 1) atau sudah di-approve level 1 tapi belum director
                query = query.Where(r => r.Approval == 0 ||
                                         (r.Approval == 4 && r.ApprovalDirector == 0));
            }
            else
            {
                // Hanya lihat RAB yang belum di-approve sama sekali
                query = query.Where(r => r.Approval == 0);
            }

            var rabs = await query.ToListAsync();

            var rabHdrIds = rabs.Select(r => r.Id).ToList();

            var rabDetailTotals = await _context.RabDetails
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid))
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    TotalBiayaActual = g.Sum(x => x.Volume * x.Harga_Satuan_Actual)
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => x.TotalBiayaActual);

            var DanaTerpakai = 2000000;

            var data = rabs.Select(rab => new
            {
                rab.Id,
                rab.NoRAB,
                rab.Tahap,
                rab.TipeUnit,
                rab.Total_Unit,
                Status = rab.Status switch
                {
                    "NEW" => "New",
                    "SMBT" => "Submitted",
                    "DRFT" => "Draft",
                    "RVSD" => "Revised",
                    "APPR" => "Approved",
                    "REJT" => "Rejected",
                    _ => "Unknown"
                },
                Tipe = _context.LookupDetails
                    .Where(x => x.Kode == "RABTP" && x.KodeLookup == rab.Tipe)
                    .Select(x => x.DisplayLookup)
                    .FirstOrDefault(),
                Kategori = _context.LookupDetails
                    .Where(x => x.Kode == "RABKG" && x.KodeLookup == rab.Kategori)
                    .Select(x => x.DisplayLookup)
                    .FirstOrDefault(),
                TotalBiayaActual = rabDetailTotals.TryGetValue(rab.Id, out var total) ? total : 0m,
                HargaTerpakai = DanaTerpakai,
                HargaSelisih = rabDetailTotals.GetValueOrDefault(rab.Id, 0m) - DanaTerpakai,
                CanView = true
            }).ToList();

            return Json(new { data });
        }


        [HttpGet("DetailApproalRAB/{id}")]
        public async Task<IActionResult> DetailApprovalRAB(Guid id)
        {
            var namaproyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            // Data dummy untuk Site Manager
            var siteManagers = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Guntoro", Jabatan = "Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Budi Santoso", Jabatan = "Senior Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Agus Wijaya", Jabatan = "Project Manager" },
        new { Id = Guid.NewGuid(), Nama = "Dewi Lestari", Jabatan = "Assistant Site Manager" }
    };

            // Data dummy untuk Logistik
            var logistiks = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Solihin", Jabatan = "Koordinator Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Rudi Hartono", Jabatan = "Staff Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Siti Rahayu", Jabatan = "Admin Gudang" },
        new { Id = Guid.NewGuid(), Nama = "Ahmad Fauzi", Jabatan = "Supervisor Logistik" }
    };

            var detail = await _context.Rabs
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    r.TipeUnit,
                    r.Tahap,
                    r.Total_Unit,
                    Status = r.Status == "NEW" ? "New" :
                             r.Status == "SMBT" ? "Submitted" :
                             r.Status == "DRFT" ? "Draft" :
                             r.Status == "RVSD" ? "Revised" :
                             r.Status == "APPR" ? "Approved" :
                             r.Status == "REJT" ? "Rejected" :
                             "Unknown",
                    Tipe = _context.LookupDetails
                        .Where(x => x.Kode == "RABTP" && x.KodeLookup == r.Tipe)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    Kategori = _context.LookupDetails
                        .Where(x => x.Kode == "RABKG" && x.KodeLookup == r.Kategori)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    // Data untuk dropdown kategori BA

                })
                .FirstOrDefaultAsync();

            // Simpan data dummy di ViewBag untuk diakses di view
            ViewBag.PersonList = siteManagers;
            ViewBag.Logistiks = logistiks;
            ViewBag.NamaProyek = namaproyek;
            ViewBag.KategoriBAList = _context.LookupDetails
                .Where(x => x.Kode == "BATP") // Asumsi kode untuk kategori BA
                .Select(x => new { x.KodeLookup, x.DisplayLookup })
                .ToList();

            return View(detail);
        }

        [HttpGet("GetApprovalRabDetailData/{rabhdrid}")]
        public async Task<IActionResult> GetApprovalRABDetail(Guid rabhdrid)
        {
            var data = await GetRABDetailDataAsync(rabhdrid);
            return Json(new { data });
        }

        [HttpGet("ApprovalDetailRAB/{id}")]
        public async Task<IActionResult> ApprovalDetail(Guid id)
        {
            // Get RAB information
            var rabData = await _context.Rabs
                .Where(x => x.Id == id)
                .Select(r => new
                {
                    IdRAB = r.Id,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    Tipe = _context.LookupDetails
                        .Where(x => x.Kode == "RABTP" && x.KodeLookup == r.Tipe)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault(),
                    Kategori = _context.LookupDetails
                        .Where(x => x.Kode == "RABKG" && x.KodeLookup == r.Kategori)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault()
                })
                .FirstOrDefaultAsync();

            if (rabData == null)
            {
                return NotFound();
            }

            // Get pekerjaan and material data
            var pekerjaanList = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .Select(p => new
                {
                    Id = p.Id,
                    KodePekerjaan = p.KodePekerjaan,
                    NamaPekerjaan = p.NamaPekerjaan,
                    GroupId = p.GroupId,
                    SatuanId = p.SatuanId
                })
                .ToListAsync();

            var materialList = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true)
                .Select(m => new
                {
                    Id = m.Id,
                    KodeBarang = m.KodeBarang,
                    NamaBarang = m.NamaBarang,
                    GroupId = m.GroupId,
                    SatuanId = m.SatuanId,
                    TipeId = m.TipeId,
                    MerkId = m.MerkId
                })
                .ToListAsync();


            ViewBag.pekerjaanList = pekerjaanList;
            ViewBag.materialList = materialList;
            ViewBag.Tipe = rabData?.Tipe;
            ViewBag.Kategori = rabData?.Kategori;
            ViewBag.Tahap = rabData?.Tahap;
            ViewBag.TipeUnit = rabData?.TipeUnit;
            ViewBag.IdRAB = rabData?.IdRAB;


            return View();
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

        [HttpGet("keterangan-modal")]
        public IActionResult GetKeteranganModal(Guid rabId, string newStatus, string pin)
        {
            var model = new PinViewModel
            {
                RabId = rabId,
                NewStatus = newStatus,
                PIN = pin
            };

            return PartialView("_KeteranganModal", model);
        }

        [HttpPost("validate-pin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin(PinViewModel model)
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var username = User.FindFirstValue(ClaimTypes.Name);
                var hasPermission = _permissionService.HasButtonAccess("f8b317e2-de16-49e7-95cc-f9524d60b4a8");

                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User tidak dikenali." });
                }

               

                bool isValidPin = await ValidatePinFromDatabase(userId, model.PIN);
                if (!isValidPin)
                {
                    return Json(new { success = false, message = "PIN salah." });
                }

                var rab = await _context.Rabs.FindAsync(model.RabId);
                var rabba = await _context.TrRAB_BAHdrs
                    .FirstOrDefaultAsync(r => r.No_RAB == Guid.Parse(rab.Id.ToString()));
                if (rab == null)
                {
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                if (rab.Status != "SMBT")
                {
                    return Json(new { success = false, message = "Status tidak bisa diubah." });
                }
                if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                {
                    return PartialView("_KeteranganModal", model); // Ini mengembalikan HTML
                }

                switch (model.NewStatus)
                {
                    case "APPR":
                        if (rabba == null)
                        {
                            rab.Approval = 1;
                            rab.NamaApproval = username;
                            rab.WaktuApproval = DateTime.Now;

                            rab.Status = "APPR";
                        }
                        else
                        {
                            // Jika sudah ada approval level 1, lanjut ke approval director
                            if (rab.Approval == 4)
                            {
                                rab.ApprovalDirector = 1;
                                rab.NamaApprovalDirector = username;
                                rab.WaktuApprovalDirector = DateTime.Now;

                                rab.Status = "APPR"; // Setelah approval director, status jadi APPR
                            }
                            else
                            {
                                // Jika belum ada approval level 1, lakukan approval level 1 dulu
                                rab.Approval = 4;
                                rab.NamaApproval = username;
                                rab.WaktuApproval = DateTime.Now;

                                rab.Status = "SMBT"; // Status tetap SUBMTD
                            }
                        }

                        break;

                    case "NEW":
                        rab.Approval = 2;
                        rab.WaktuRevision = DateTime.Now;
                        rab.NamaRevision = username;
                        rab.KeteranganRevision = model.Keterangan;
                        rab.Status = model.NewStatus;

                        if (hasPermission)
                        {
                            rab.ApprovalDirector = 2;
                            rab.NamaApprovalDirector = username;
                            rab.WaktuApprovalDirector = DateTime.Now;
                        }
                        break;

                    case "DECL":
                        rab.Approval = 3;
                        rab.WaktuReject = DateTime.Now;
                        rab.NamaReject = username;
                        rab.KeteranganReject = model.Keterangan;
                        rab.Status = model.NewStatus;

                        if (hasPermission)
                        {
                            rab.ApprovalDirector = 3;
                            rab.NamaApprovalDirector = username;
                            rab.WaktuApprovalDirector = DateTime.Now;
                        }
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


        [HttpGet("DetailRABBA/{id}")]
        public async Task<IActionResult> PreviewDataBA(Guid id)
        {
            var viewmodel = new BAViewModel
            {
                RABHDR = await _context.TrRAB_BAHdrs
                    .Include(x => x.Rab)
                    .Include(x => x.Proyek)
                    .Include(x => x.KeteranganBA)
                    .Where(x => x.Id == id)
                    .FirstOrDefaultAsync(),

                RABBA = await _context.TrRAB_BADtls
                    .Include(t => t.UraianMaterial)
                    .Where(t => t.IdBA == id)
                    .Select(t => new RABBADetailViewModel
                    {
                        Id = t.Id,
                        Volume = t.Volume,
                        Satuan = t.Satuan,
                        Harga_Satuan = t.Harga_Satuan,
                        Harga_Satuan_baru = t.Harga_Satuan_baru,
                        Untuk_Pekerjaan = t.Untuk_Pekerjaan,
                        NamaMaterial = t.UraianMaterial.NamaBarang,
                        Gambar_Satu = t.Gambar_Satu,
                        Gambar_Dua = t.Gambar_Dua
                    })
                    .ToListAsync()
            };

            return View(viewmodel);
        }


        [HttpGet("PreviewDetailRAB/{id}")]
        public async Task<IActionResult> PreviewDataRAB(Guid id)
        {
            var detail = await _context.RabDetails
                .Include(x => x.Rab)
                .Include(x => x.UraianPekerjaan)
                .Where(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (detail == null)
            {
                return NotFound();
            }

            // Ambil lookup Kategori dan TipeUnit (di luar expression tree)
            var kategori = await _context.LookupDetails
                .Where(y => y.Kode == "RABKG" && y.KodeLookup == detail.Rab.Kategori)
                .Select(y => y.DisplayLookup)
                .FirstOrDefaultAsync() ?? "-";

            var tipeUnit = await _context.LookupDetails
                .Where(y => y.Kode == "RABTP" && y.KodeLookup == detail.Rab.Tipe)
                .Select(y => y.DisplayLookup)
                .FirstOrDefaultAsync() ?? "-";

            var viewModel = new RABDetailViewModel
            {
                 Tipe = detail.Rab.TipeUnit ?? "-",
                Tahap = detail.Rab.Tahap.ToString(),
                Kategori = kategori,
                TipeUnit = tipeUnit,
                Jenis = detail.Jenis,
                Catatan = detail.Catatan,
                TipeMaterial = detail.tipe_material,
                UraianPekerjaan = detail.UraianPekerjaan.NamaPekerjaan,
                Volume = detail.Volume,
                Satuan = detail.Satuan,
                HargaSatuan = detail.Harga_Satuan,
                Total = detail.Volume * detail.Harga_Satuan,
                Status = detail.Status
            };

            return View(viewModel);
        }

        #endregion

        #endregion

        #region Anggaran
        [HttpGet ("AnggaranIndex")]
        public IActionResult AnggaranIndex()
        {
            return View();
        }


        [HttpGet("GetAnggaranContent")]
        public IActionResult GetAnggaranContent()
        {
            var data = _context.Rabs
                .Select(rab => new
                {
                    rab.Id,
                    Tipe = _context.LookupDetails
                        .Where(x => x.Kode == "RABTP" && x.KodeLookup == rab.Tipe)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault() ?? "-",
                    Kategori = _context.LookupDetails
                        .Where(x => x.Kode == "RABKG" && x.KodeLookup == rab.Kategori)
                        .Select(x => x.DisplayLookup)
                        .FirstOrDefault() ?? "-",
                    Tahap = rab.Tahap,
                    TotalUnit = rab.Total_Unit,

                    // Deklarasi variabel biaya
                    TotalBiayaUpah = 100000,
                    TotalBiayaMaterial = 100000, // bisa diganti dengan properti jika tersedia
                })
                .Select(rab => new
                {
                    rab.Id,
                    rab.Tipe,
                    rab.Kategori,
                    rab.Tahap,
                    rab.TotalUnit,
                    rab.TotalBiayaUpah,
                    rab.TotalBiayaMaterial,

                    // Hitung total biaya keseluruhan
                    TotalBiayaKeseluruhan = rab.TotalBiayaUpah + rab.TotalBiayaMaterial,

                    // Hitung biaya per unit dengan pengecekan pembagian
                    BiayaPerUnit = rab.TotalUnit != 0
                        ? (rab.TotalBiayaUpah + rab.TotalBiayaMaterial) / rab.TotalUnit
                        : 0
                })
                .ToList();

            return Json(new { data });
        }
        #endregion


    }


}