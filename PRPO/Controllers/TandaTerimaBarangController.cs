using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Core.Entities;
using System.Security.Claims;
using System.Globalization;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using PRPO.Core.ViewModel;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;

namespace PRPO.Controllers
{
    [Authorize]

    [Route("TandaTerimaBarang")]
    public class TandaTerimaBarangController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmployeeService _employeeService;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IWebHostEnvironment _env; 


        public TandaTerimaBarangController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper, IWebHostEnvironment env)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
            _documentNumberHelper = documentNumberHelper;
            _env = env; 
        }


        private string GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
        private string GetNamaProyek() => User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;
        private string getUser() => User.FindFirstValue(ClaimTypes.NameIdentifier);
        private async Task<bool> LoadTtbViewDataAsync(Guid id)
        {
            // Ambil data header + info PO terkait
            var hdr = await _context.TrTTBHdrs
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    x.Id,
                    x.NoTTB,
                    x.NoPO,
                    NoPO_String = x.TrPOHdr.NoPO,
                    PoId = x.TrPOHdr.Id,
                    x.TanggalTTB,
                    x.Keterangan,

                    // kolom image
                    x.ImageSuratJalan,
                    x.ImageFotoMaterial,
                    x.ImagePenempatanMaterial,
                    x.ImageFotoLainnya,

                    // data uraian pekerjaan
                    RabId = x.TrPOHdr.Rab.Id,
                    Tipe = x.TrPOHdr.Rab.TipeLookup.DisplayLookup,
                    Kategori = x.TrPOHdr.Rab.KategoriLookup.DisplayLookup,
                    Tahap = x.TrPOHdr.Rab.Tahap
                })
                .FirstOrDefaultAsync();

            if (hdr == null) return false;

            // 2) Uraian Pekerjaan
            var uraianList = await _context.RabDetails
                .Where(rd => rd.Rabhdrid == hdr.RabId && rd.Status && rd.UraianPekerjaan != null)
                .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                .Distinct()
                .ToListAsync();
            var uraianJoin = uraianList.Count > 0 ? string.Join(", ", uraianList) : "-";

            // 3) Hitung jumlah material order & total harga order
            int jumlahMaterialOrder = 0;
            decimal totalHargaOrder = 0m;
            if (hdr.PoId != Guid.Empty)
            {
                var poHdr = await _context.TrPOHdrs.AsNoTracking()
                                .FirstOrDefaultAsync(p => p.Id == hdr.PoId);

                var items = await _context.TrPODtls.AsNoTracking()
                    .Where(d => d.PODhrId == hdr.PoId)
                    .Select(d => new
                    {
                        qty = d.Kuantitas ?? 0,
                        price = d.HargaSatuanActual ?? 0m,
                        disc = d.Diskon ?? 0
                    })
                    .ToListAsync();

                jumlahMaterialOrder = items.Sum(i => i.qty);

                decimal sumDetail = 0m;
                foreach (var it in items)
                {
                    var sub = it.qty * it.price;
                    var discAmt = sub * ((decimal)it.disc / 100m);
                    sumDetail += (sub - discAmt);
                }

                var ppnPercent = (decimal)(poHdr?.PPN ?? 0m);
                var ongkir = poHdr?.Ongkir ?? 0m;

                var ppnAmount = Math.Round(sumDetail * (ppnPercent / 100m), MidpointRounding.AwayFromZero);
                totalHargaOrder = sumDetail + ppnAmount + ongkir;
            }

            // 4) Hitung jumlah material diterima & total harga diterima
            var diterimaItems = await (
                from d in _context.TrTTBDtls.AsNoTracking()
                join p in _context.TrPODtls.AsNoTracking() on d.PODtlId equals p.Id
                where d.NoTTB == hdr.Id
                select new
                {
                    qty = d.JumlahDiterima,
                    price = p.HargaSatuanActual ?? 0m,
                    disc = p.Diskon ?? 0
                }).ToListAsync();

            int jumlahMaterialDiterima = diterimaItems.Sum(i => i.qty);

            decimal totalHargaDiterima = 0m;
            foreach (var it in diterimaItems)
            {
                var sub = it.qty * it.price;
                var discAmt = sub * ((decimal)it.disc / 100m);
                totalHargaDiterima += (sub - discAmt);
            }

            // Helper untuk base url
            string BaseUrl(string? fileOrPath)
            {
                if (string.IsNullOrWhiteSpace(fileOrPath)) return "";
                var prefix = HttpContext.Request.PathBase.HasValue
                             ? HttpContext.Request.PathBase.Value
                             : "";
                if (fileOrPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
                    return prefix + fileOrPath;
                return prefix + Path.Combine("/uploads/ttb", fileOrPath).Replace("\\", "/");
            }

            // Simpan ke ViewBag
            ViewBag.Id = hdr.Id;
            ViewBag.NoTTB = hdr.NoTTB;
            ViewBag.NoPOid = hdr.NoPO;
            ViewBag.NoPO = hdr.NoPO_String;
            ViewBag.TanggalTTB = hdr.TanggalTTB;
            ViewBag.Keterangan = hdr.Keterangan;
            ViewBag.Tipe = hdr.Tipe ?? "-";
            ViewBag.Kategori = hdr.Kategori ?? "-";
            ViewBag.UraianPekerjaan = uraianJoin;
            ViewBag.Tahap = hdr.Tahap == 0 ? "-" : hdr.Tahap.ToString();

            ViewBag.JumlahMaterialOrder = jumlahMaterialOrder;
            ViewBag.TotalHargaMaterialOrder = totalHargaOrder;

            ViewBag.JumlahMaterialDiterima = jumlahMaterialDiterima;
            ViewBag.TotalHargaMaterialDiterima = totalHargaDiterima;

            ViewBag.ImageSuratJalan = BaseUrl(hdr.ImageSuratJalan);
            ViewBag.ImageFotoMaterial = BaseUrl(hdr.ImageFotoMaterial);
            ViewBag.ImagePenempatan = BaseUrl(hdr.ImagePenempatanMaterial);
            ViewBag.ImageFotoLainnya = BaseUrl(hdr.ImageFotoLainnya);

            return true;
        }


        #region TTB
        public IActionResult Index()
        {
            return View();
        }



        [HttpGet("getlistdatatandaterimabarang")]
        public async Task<IActionResult> GetListDataTandaTerimaBarang(
          [FromQuery] string? start,
          [FromQuery] string? end,
          [FromQuery] string? kategori,
          [FromQuery] string? status)
        {
            var kodeProyek = GetKodeProyek();

            DateTime? Parse(string? s)
            {
                if (string.IsNullOrWhiteSpace(s)) return null;
                if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           DateTimeStyles.AssumeLocal, out var dt))
                    return dt;
                return null;
            }
            var startDt = Parse(start);
            var endDt = Parse(end);

            var q = _context.TrTTBHdrs
                .Include(h => h.TrPOHdr)
                .Where(h => h.KodeProyek == kodeProyek);

            // === apply filters ===
            if (!string.IsNullOrWhiteSpace(status))
                q = q.Where(h => h.Status == status);

            if (!string.IsNullOrWhiteSpace(kategori))
                q = q.Where(h => h.TrPOHdr.Rab.KategoriLookup.DisplayLookup == kategori);

            // periode berdasarkan TanggalTTB (inklusif)
            if (startDt.HasValue) q = q.Where(h => h.TanggalTTB >= startDt.Value.Date);
            if (endDt.HasValue) q = q.Where(h => h.TanggalTTB < endDt.Value.Date.AddDays(1));

            var data = await (
                from h in q
                select new
                {
                    h.Id,
                    h.Status,
                    h.NoTTB,
                    h.TrPOHdr.NoPO,
                    tipe = h.TrPOHdr.Rab.TipeLookup.DisplayLookup,
                    kategori = h.TrPOHdr.Rab.KategoriLookup.DisplayLookup,
                    h.TrPOHdr.Rab.Tahap,
                    h.TrPOHdr.Vendors.NameVendor,

                    h.DibuatOleh,
                    h.DibuatTanggal,
                    h.DieditOleh,
                    h.DieditTanggal,
                    h.NamaApproval,
                    h.WaktuApproval,
                    h.NamaRevision,
                    h.WaktuRevision,
                    h.KeteranganRevision,
                    h.NamaReject,
                    h.WaktuReject,
                    h.KeteranganReject,

                    Terima = _context.TrTTBDtls.Where(d => d.NoTTB == h.Id)
                             .Sum(d => (int?)d.JumlahDiterima) ?? 0,

                    Order = _context.TrPODtls.Where(d => d.PODhrId == h.TrPOHdr.Id)
                             .Sum(d => (int?)d.Kuantitas) ?? 0
                }
            )
            .AsNoTracking()
            .ToListAsync();

            var employeeCodes = data
                .SelectMany(x => new[] { x.DibuatOleh, x.DieditOleh, x.NamaApproval, x.NamaRevision, x.NamaReject })
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct()
                .ToList();

            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            string? F(DateTime? dt) =>
                dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm", CultureInfo.InvariantCulture) : null;

            bool Is(string? s, string target) =>
                !string.IsNullOrWhiteSpace(s) && s.Equals(target, StringComparison.OrdinalIgnoreCase);

            var result = data.Select(x =>
            {
                var canEdit = Is(x.Status, "NEW");
                return new
                {
                    id = x.Id,
                    status = x.Status,
                    noTTB = x.NoTTB,
                    noPO = x.NoPO,
                    tipe = x.tipe,
                    kategori = x.kategori,
                    tahap = x.Tahap,
                    nameVendor = x.NameVendor,
                    order = x.Order,
                    terima = x.Terima,
                    outstanding = x.Order - x.Terima,

                    dibuatOleh = employees.TryGetValue(x.DibuatOleh ?? "", out var n1) ? n1 : x.DibuatOleh,
                    dibuatTanggal = F(x.DibuatTanggal),

                    dieditOleh = employees.TryGetValue(x.DieditOleh ?? "", out var n2) ? n2 : x.DieditOleh,
                    dieditTanggal = F(x.DieditTanggal),

                    namaApproval = employees.TryGetValue(x.NamaApproval ?? "", out var n3) ? n3 : x.NamaApproval,
                    waktuApproval = F(x.WaktuApproval),

                    namaRevision = employees.TryGetValue(x.NamaRevision ?? "", out var n4) ? n4 : x.NamaRevision,
                    waktuRevision = F(x.WaktuRevision),
                    keteranganRevision = x.KeteranganRevision,

                    namaReject = employees.TryGetValue(x.NamaReject ?? "", out var n5) ? n5 : x.NamaReject,
                    waktuReject = F(x.WaktuReject),
                    keteranganReject = x.KeteranganReject,

                    canEdit = canEdit,
                    canSend = canEdit,
                    canDelete = canEdit,
                    canView = !canEdit,
                    canDownload = Is(x.Status, "APPR")
                };
            });

            return Json(new { data = result });
        }

        [HttpPut("Send/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(Guid id)
        {
            var ttb = await _context.TrTTBHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (ttb == null) return NotFound(new { ok = false, message = "TTB tidak ditemukan." });

            var current = (ttb.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah SMBT, anggap sukses
            if (current == "SMBT")
                return Ok(new { ok = true, already = true, message = "TTB sudah dikirim sebelumnya." });

            // hanya NEW yang bisa di-send
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya TTB berstatus NEW yang dapat dikirim." });

            ttb.Status = "SMBT";
            ttb.Approval = 0;
            ttb.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ttb.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Status berhasil diperbarui dan data telah dikirim.",
                type = "success"
            });
        }

        [HttpPut("Delete/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(Guid id)
        {
            var ttb = await _context.TrTTBHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (ttb == null) return NotFound(new { ok = false, message = "PO tidak ditemukan." });

            var current = (ttb.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "TTB sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya TTB berstatus NEW yang dapat dihapus." });

            ttb.Status = "DEL";
            ttb.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ttb.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();
            return Ok(new
            {
                success = true,
                message = "TTB berhasil dihapus.",
                type = "success"
            });
        }



        [HttpGet("Create")]
        public async Task<IActionResult> Create()
        {


            return View();
        }

        [HttpGet("getlistpurchaseorder")]
        public async Task<IActionResult> GetListPurchaseOrder()
        {
            var kodeProyek = GetKodeProyek();

            var poQuery = from po in _context.TrPOHdrs
                          .Include(p => p.Rab) // pastikan ada nav property ke Rab
                          where po.Status == "APPR" && po.KodeProyek == kodeProyek
                          select new
                          {
                              po.Id,
                              po.NoPO,
                              RabId = po.Rab.Id,
                              RabNo = po.Rab.NoRAB,
                              TipeLookup = po.Rab.TipeLookup.DisplayLookup,
                              KategoriLookup = po.Rab.KategoriLookup.DisplayLookup,
                              po.Rab.Tahap,
                              po.Rab.TipeUnit,
                              po.Rab.Total_Unit,
                              po.DibuatOleh,
                              TotalHargaMaterial = (from d in _context.TrPODtls
                                                    where d.PODhrId == po.Id
                                                    select (d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0)).Sum(),
                              UraianPekerjaan = string.Join(", ", (
                                  from rd in _context.RabDetails
                                  where rd.Rabhdrid == po.Rab.Id
                                        && rd.Status
                                        && rd.UraianPekerjaan != null
                                  select rd.UraianPekerjaan.NamaPekerjaan
                              ).Distinct())
                          };

            var poData = await poQuery.ToListAsync();

            // ambil employee codes unik
            var employeeCodes = poData.Select(p => p.DibuatOleh)
                                      .Where(c => !string.IsNullOrEmpty(c))
                                      .Distinct()
                                      .ToList();

            var employeeData = new Dictionary<string, EmployeeViewModel>();
            if (employeeCodes.Any())
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
                foreach (var emp in employees)
                {
                    var empDetails = await _employeeService.GetEmployeeByCodeAsync(emp.Key);
                    if (empDetails != null) employeeData[emp.Key] = empDetails;
                }
            }

            var result = poData.Select(p =>
            {
                var empInfo = employeeData.GetValueOrDefault(p.DibuatOleh);
                return new
                {
                    p.Id,
                    p.NoPO,
                    p.RabNo,
                    Tipe = p.TipeLookup,
                    Kategori = p.KategoriLookup ?? "-",
                    Tahap = p.Tahap == 0 ? "-" : p.Tahap.ToString(),
                    TipeUnit = p.TipeUnit ?? "-",
                    Total_Unit = p.Total_Unit == 0 ? "-" : p.Total_Unit.ToString(),
                    p.TotalHargaMaterial,
                    UraianPekerjaan = string.IsNullOrEmpty(p.UraianPekerjaan) ? "-" : p.UraianPekerjaan,
                    DibuatOleh = p.DibuatOleh ?? "-",
                    AccountNumber = empInfo?.AccountNumber ?? "-",
                    AccountName = empInfo?.AccountName ?? "-"
                };
            }).ToList();

            return Json(new { data = result });
        }

        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(TTBCreateVM vm)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return View(vm);
            }

            var kodeProyek = User.FindFirst("KodeProyek")?.Value ?? "-";
            var dibuatOleh = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.Identity?.Name ?? "-";

            // Generate nomor TTB
            var kodeDivisi = GetKodeProyek(); // pastikan ini benar, dan sesuai pola nomor Anda
            var noTTB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(
                "TTB", tanggal: DateTime.Now, kodeDivisi: kodeDivisi);

            var entity = new TrTTBHdr
            {
                Id = Guid.NewGuid(),
                NoTTB = noTTB,
                KodeProyek = kodeProyek,
                TanggalTTB = vm.TanggalTTB,
                Keterangan = vm.Keterangan,
                NoPO = vm.NoPO,
                DibuatOleh = dibuatOleh,
                DibuatTanggal = DateTime.Now,
                Status = "NEW"
            };

            try
            {
                entity.ImageSuratJalan = await SaveFileAsync(vm.SuratJalan, "surat-jalan");
                entity.ImageFotoMaterial = await SaveFileAsync(vm.FotoMaterial, "foto-material");
                entity.ImagePenempatanMaterial = await SaveFileAsync(vm.PenempatanMaterial, "penempatan-material");
                entity.ImageFotoLainnya = await SaveFileAsync(vm.FotoLainnya, "foto-lainnya");

                _context.TrTTBHdrs.Add(entity);

                var affected = await _context.SaveChangesAsync();

                if (affected < 1)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Gagal Simpan", "Tidak ada perubahan yang ditulis.");
                    return View(vm);
                }

                var check = await _context.TrTTBHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == entity.Id);
                if (check == null)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Gagal Simpan", "Data tidak ditemukan setelah disimpan (cek DB/transaction).");
                    return View(vm);
                }

                NotificationHelper.SetNotification(TempData, "success", "Sukses", $"TTB {entity.NoTTB} berhasil dibuat.");
                return RedirectToAction("Edit", new { id = entity.Id });
            }
            catch (DbUpdateException ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "DB Error", ex.GetBaseException().Message);
                return View(vm);
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", ex.Message);
                return View(vm);
            }
        }

        private async Task<string?> SaveFileAsync(Microsoft.AspNetCore.Http.IFormFile? file, string prefix)
        {
            if (file == null || file.Length == 0) return null;

            var uploads = Path.Combine(_env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                                       "uploads", "ttb");
            Directory.CreateDirectory(uploads);

            var ext = Path.GetExtension(file.FileName);
            var fileName = $"{prefix}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(uploads, fileName);

            using (var stream = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(stream);
            }

            return $"/uploads/ttb/{fileName}";
        }

        [HttpGet("Edit/{id}")]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (!await LoadTtbViewDataAsync(id))
                return NotFound("TTB tidak ditemukan.");

            return View();
        }


        [HttpGet("GetPODetails/{id:guid}")]
        public async Task<IActionResult> GetPODetails(Guid id, [FromQuery] Guid? noTTB)
        {
         
            // 1) Ambil semua PODetail untuk PO ini
            var poDtls = await _context.TrPODtls
                .AsNoTracking()
                .Where(d => d.PODhrId == id)
                .Select(d => new
                {
                    d.Id,
                    UraianMaterialId = (Guid?)d.Uraian_Material,
                    KuantitasOrder = d.Kuantitas ?? 0
                })
                .ToListAsync();

            if (poDtls.Count == 0)
                return Json(new { data = Array.Empty<object>() });

            // 2) RabDetails (tipe "Bahan")
            var rabIds = poDtls.Where(x => x.UraianMaterialId.HasValue)
                               .Select(x => x.UraianMaterialId!.Value)
                               .Distinct()
                               .ToList();

            var rabDetails = await _context.RabDetails
                .AsNoTracking()
                .Where(rd => rabIds.Contains(rd.Id) && rd.tipe_material == "Bahan")
                .Select(rd => new { rd.Id, rd.Uraian_material })
                .ToListAsync();

            var rabById = rabDetails.ToDictionary(x => x.Id, x => x);

            // 3) Materials
            var materialIds = rabDetails
                .Select(x => x.Uraian_material)
                .Where(g => g.HasValue)
                .Select(g => g!.Value)
                .Distinct()
                .ToList();

            var materials = await _context.MSInfrastrukturs
                .AsNoTracking()
                .Where(mi => materialIds.Contains(mi.Id))
                .Select(mi => new { mi.Id, mi.KodeBarang, mi.NamaBarang, mi.SatuanId })
                .ToListAsync();

            var matById = materials.ToDictionary(x => x.Id, x => x);

            // 4) Lookup Satuan
            var satuanIds = materials.Select(m => m.SatuanId).Where(s => s != null).Distinct().ToList();

            var satuans = await _context.LookupDetails
                .AsNoTracking()
                .Where(l => l.Kode == "ISTUAN" && satuanIds.Contains(l.KodeLookup))
                .Select(l => new { l.KodeLookup, l.DisplayLookup })
                .ToListAsync();

            var satuanByKode = satuans.ToDictionary(x => x.KodeLookup, x => x.DisplayLookup);

            // 5) Total diterima (semua TTB) per PODtlId
            var poDtlIds = poDtls.Select(x => x.Id).ToList();
            var diterimaAgg = await _context.TrTTBDtls
                .AsNoTracking()
                .Where(t => poDtlIds.Contains(t.PODtlId))
                .GroupBy(t => t.PODtlId)
                .Select(g => new { PODtlId = g.Key, Total = g.Sum(x => (int?)x.JumlahDiterima) ?? 0 })
                .ToListAsync();
            var diterimaByDtl = diterimaAgg.ToDictionary(x => x.PODtlId, x => x.Total);

            // 6) EXISTING detail utk TTB saat ini (NoTTB + PODtlId unik)
            var existingByDtl = new Dictionary<Guid, (int jumlah, string? ket)>();
            if (noTTB.HasValue)
            {
                var existing = await _context.TrTTBDtls
                    .AsNoTracking()
                    .Where(t => t.NoTTB == noTTB.Value && poDtlIds.Contains(t.PODtlId))
                    .Select(t => new { t.PODtlId, t.JumlahDiterima, t.Keterangan })
                    .ToListAsync();

                foreach (var e in existing)
                    existingByDtl[e.PODtlId] = (e.JumlahDiterima, e.Keterangan);
            }

            // 7) Bangun hasil
            var result = new List<object>(poDtls.Count);
            foreach (var d in poDtls)
            {
                if (!d.UraianMaterialId.HasValue || !rabById.ContainsKey(d.UraianMaterialId.Value))
                    continue;

                var rd = rabById[d.UraianMaterialId.Value];

                string kode = "", nama = "", satuan = "";
                if (rd.Uraian_material.HasValue && matById.TryGetValue(rd.Uraian_material.Value, out var mi))
                {
                    kode = mi.KodeBarang ?? "";
                    nama = mi.NamaBarang ?? "";
                    if (!string.IsNullOrEmpty(mi.SatuanId) && satuanByKode.TryGetValue(mi.SatuanId, out var disp))
                        satuan = disp ?? "";
                }

                var orderQty = d.KuantitasOrder;
                var sudah = diterimaByDtl.TryGetValue((Guid)d.Id, out var tot) ? tot : 0;
                var sisa = Math.Max(orderQty - sudah, 0);

                // Ambil existing utk TTB ini (kalau ada)
                existingByDtl.TryGetValue((Guid)d.Id, out var ex);
                var existingJumlah = ex.jumlah;                // default 0 jika tidak ada
                var existingKeterangan = ex.ket;               // bisa null

                result.Add(new
                {
                    poDtlId = d.Id,            // camelCase untuk konsisten dgn JS
                    aksi = string.Empty,
                    kodeMaterial = kode,
                    uraianMaterial = nama,
                    satuan = satuan,
                    kuantitasOrder = orderQty,
                    totalDiterima = sudah,
                    sisa = sisa,
                    existingJumlah,
                    existingKeterangan
                });
            }

            // Optional: urutkan
            var ordered = result.OrderBy(x => ((dynamic)x).kodeMaterial as string).ToList();
            return Json(new { data = ordered });
        }



        public sealed class TtbDetailUpsertRequest
        {
            public Guid NoTTB { get; set; }              // = TrTTBHdr.Id
            public List<TtbDetailItem> Items { get; set; } = new();
        }

        public sealed class TtbDetailItem
        {
            public Guid PODtlId { get; set; }            // = TrPODtl.Id
            public int JumlahDiterima { get; set; }      // > 0
            public string? Keterangan { get; set; }      // opsional
        }

        [HttpPost("SaveDetails")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDetails([FromBody] TtbDetailUpsertRequest req)
        {
            if (req == null || req.Items == null || req.Items.Count == 0)
                return BadRequest("Payload tidak valid.");

            // === CEK STATUS HEADER ===
            var hdr = await _context.TrTTBHdrs
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.Id == req.NoTTB);

            if (hdr == null)
                return BadRequest("Header TTB tidak ditemukan.");

            if (!string.Equals(hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return BadRequest($"TTB dengan status {hdr.Status} tidak bisa menambah detail. Hanya status NEW yang diizinkan.");


            // Ambil data order (kuantitas) per PODtlId
            var poIds = req.Items.Select(i => i.PODtlId).Distinct().ToList();
            var poMap = await _context.TrPODtls
                .Where(x => poIds.Contains((Guid)x.Id))
                .Select(x => new { x.Id, Kuantitas = (int)(x.Kuantitas ?? 0) })
                .ToDictionaryAsync(x => x.Id, x => x.Kuantitas);

            // Ambil total diterima saat ini per PODtlId (jika pakai satu baris per PODtlId, ini cukup ambil langsung dari tabel)
            var ttbMap = await _context.TrTTBDtls
                .Where(x => poIds.Contains(x.PODtlId))
                .Select(x => new { x.PODtlId, x.JumlahDiterima })
                .ToDictionaryAsync(x => x.PODtlId, x => x.JumlahDiterima);

            // Validasi pra-transaksi
            foreach (var it in req.Items)
            {
                if (it.JumlahDiterima <= 0)
                    return BadRequest("JumlahDiterima harus > 0 untuk setiap item.");

                if (!poMap.TryGetValue(it.PODtlId, out var orderQty))
                    return BadRequest($"PO detail {it.PODtlId} tidak ditemukan.");

                var sudahDiterima = ttbMap.TryGetValue(it.PODtlId, out var cur) ? cur : 0;
                var sisa = orderQty - sudahDiterima;
                if (it.JumlahDiterima > sisa)
                    return BadRequest($"Jumlah diterima (+{it.JumlahDiterima}) melebihi sisa ({sisa}) untuk item {it.PODtlId}.");
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            try
            {
                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _context.Database.BeginTransactionAsync();

                    foreach (var it in req.Items)
                    {
                        // Cari by PODtlId (bukan NoTTB)
                        var existing = await _context.TrTTBDtls
                            .FirstOrDefaultAsync(e => e.PODtlId == it.PODtlId);

                        if (existing == null)
                        {
                            // Belum ada → INSERT sekali saja (pakai NoTTB dari request)
                            var entity = new TrTTBDtl
                            {
                                Id = Guid.NewGuid(),
                                NoTTB = req.NoTTB,                  // catat header TTB saat pertama kali masuk
                                PODtlId = it.PODtlId,
                                JumlahDiterima = it.JumlahDiterima, // set awal
                                Keterangan = string.IsNullOrWhiteSpace(it.Keterangan) ? null : it.Keterangan
                            };
                            _context.TrTTBDtls.Add(entity);
                        }
                        else
                        {
                            // Sudah ada → UPDATE (tambah kuantitas, ubah keterangan)
                            checked
                            {
                                existing.JumlahDiterima = existing.JumlahDiterima + it.JumlahDiterima;
                            }

                            // Pilih salah satu kebijakan untuk Keterangan:
                            // 1) Overwrite jika user isi (kalau kosong, biarkan lama):
                            if (!string.IsNullOrWhiteSpace(it.Keterangan))
                                existing.Keterangan = it.Keterangan.Trim();

                            // 2) Atau append (uncomment jika mau gabung):
                            // if (!string.IsNullOrWhiteSpace(it.Keterangan))
                            //     existing.Keterangan = string.Join(" | ", new[]{ existing.Keterangan, it.Keterangan }.Where(s => !string.IsNullOrWhiteSpace(s)));

                            _context.TrTTBDtls.Update(existing);
                        }
                    }

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                });

                return Json(new { ok = true });
            }
            catch (OverflowException)
            {
                return BadRequest("JumlahDiterima terlalu besar (overflow).");
            }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_TrTTBDtl_PODtlId") == true)
            {
                // Race condition: baris lain insert duluan → ulangi sebagai update
                return StatusCode(409, "Terjadi konflik penyimpanan. Coba simpan lagi.");
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Gagal menyimpan detail: {ex.Message}");
            }
        }

        #endregion


        #region Approval TTB

        [HttpGet("Approval")]
        public async Task<IActionResult> Approval()
        {
            return View();

        }


        [HttpGet("getlistApprovaldatatandaterimabarang")]
        public async Task<IActionResult> GetListapprovalDataTandaTerimaBarang(
            [FromQuery] string? start,
            [FromQuery] string? end,
            [FromQuery] string? kategori,
            [FromQuery] string? status)
        {
            var kodeProyek = GetKodeProyek();

            DateTime? Parse(string? s)
            {
                if (string.IsNullOrWhiteSpace(s)) return null;
                if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           DateTimeStyles.AssumeLocal, out var dt))
                    return dt;
                return null;
            }
            var startDt = Parse(start);
            var endDt = Parse(end);

            var q = _context.TrTTBHdrs
                .Include(h => h.TrPOHdr)
                .Where(h => h.KodeProyek == kodeProyek && h.Status != "NEW");

            if (!string.IsNullOrWhiteSpace(status))
                q = q.Where(h => h.Status == status);

            if (!string.IsNullOrWhiteSpace(kategori))
                q = q.Where(h => h.TrPOHdr.Rab.KategoriLookup.DisplayLookup == kategori);

            // periode berdasarkan TanggalTTB (inklusif)
            if (startDt.HasValue) q = q.Where(h => h.TanggalTTB >= startDt.Value.Date);
            if (endDt.HasValue) q = q.Where(h => h.TanggalTTB < endDt.Value.Date.AddDays(1));

            var data = await (
                from h in q
                select new
                {
                    h.Id,
                    h.Status,
                    h.NoTTB,
                    h.TrPOHdr.NoPO,
                    tipe = h.TrPOHdr.Rab.TipeLookup.DisplayLookup,
                    kategori = h.TrPOHdr.Rab.KategoriLookup.DisplayLookup,
                    h.TrPOHdr.Rab.Tahap,
                    h.TrPOHdr.Vendors.NameVendor,

                    h.DibuatOleh,
                    h.DibuatTanggal,
                    h.DieditOleh,
                    h.DieditTanggal,
                    h.NamaApproval,
                    h.WaktuApproval,
                    h.NamaRevision,
                    h.WaktuRevision,
                    h.KeteranganRevision,
                    h.NamaReject,
                    h.WaktuReject,
                    h.KeteranganReject,

                    Terima = _context.TrTTBDtls.Where(d => d.NoTTB == h.Id)
                             .Sum(d => (int?)d.JumlahDiterima) ?? 0,

                    Order = _context.TrPODtls.Where(d => d.PODhrId == h.TrPOHdr.Id)
                             .Sum(d => (int?)d.Kuantitas) ?? 0
                }
            )
            .AsNoTracking()
            .ToListAsync();

            var employeeCodes = data
                .SelectMany(x => new[] { x.DibuatOleh, x.DieditOleh, x.NamaApproval, x.NamaRevision, x.NamaReject })
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct()
                .ToList();

            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            string? F(DateTime? dt) =>
                dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm", CultureInfo.InvariantCulture) : null;

            bool Is(string? s, string target) =>
                !string.IsNullOrWhiteSpace(s) && s.Equals(target, StringComparison.OrdinalIgnoreCase);

            var result = data.Select(x =>
            {
                var canEdit = Is(x.Status, "NEW");
                return new
                {
                    id = x.Id,
                    status = x.Status,
                    noTTB = x.NoTTB,
                    noPO = x.NoPO,
                    tipe = x.tipe,
                    kategori = x.kategori,
                    tahap = x.Tahap,
                    nameVendor = x.NameVendor,
                    order = x.Order,
                    terima = x.Terima,
                    outstanding = x.Order - x.Terima,

                    dibuatOleh = employees.TryGetValue(x.DibuatOleh ?? "", out var n1) ? n1 : x.DibuatOleh,
                    dibuatTanggal = F(x.DibuatTanggal),

                    dieditOleh = employees.TryGetValue(x.DieditOleh ?? "", out var n2) ? n2 : x.DieditOleh,
                    dieditTanggal = F(x.DieditTanggal),

                    namaApproval = employees.TryGetValue(x.NamaApproval ?? "", out var n3) ? n3 : x.NamaApproval,
                    waktuApproval = F(x.WaktuApproval),

                    namaRevision = employees.TryGetValue(x.NamaRevision ?? "", out var n4) ? n4 : x.NamaRevision,
                    waktuRevision = F(x.WaktuRevision),
                    keteranganRevision = x.KeteranganRevision,

                    namaReject = employees.TryGetValue(x.NamaReject ?? "", out var n5) ? n5 : x.NamaReject,
                    waktuReject = F(x.WaktuReject),
                    keteranganReject = x.KeteranganReject,

                    canView = !canEdit,
                    canDownload = Is(x.Status, "APPR")
                };
            });

            return Json(new { data = result });
        }


        [HttpGet("Details/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            if (!await LoadTtbViewDataAsync(id))
                return NotFound("TTB tidak ditemukan.");

            return View();
        }

        [HttpGet("DetailApproval/{id}")]
        public async Task<IActionResult> DetailAppr(Guid id)
        {
            if (!await LoadTtbViewDataAsync(id))
                return NotFound("TTB tidak ditemukan.");

            return View();
        }



        [HttpGet("GetPinModal")]
        public IActionResult GetPinModal(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(nameof(ValidatePinTTB)),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePinTTB")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePinTTB([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
                NotificationHelper.SetNotification(TempData, "error", "error!", "PIN salah");


            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }


            var pr = await _context.TrTTBHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });

            switch (req.NewStatus)
            {
                case "APPR":
                    pr.Approval = 1;
                    pr.NamaApproval = userId;
                    pr.WaktuApproval = DateTime.Now;
                    pr.Status = "APPR";
                    break;
                case "NEW":
                    pr.Approval = 2;
                    pr.NamaRevision = userId;
                    pr.WaktuRevision = DateTime.Now;
                    pr.KeteranganRevision = req.Keterangan;
                    pr.Status = "NEW";
                    break;
                case "DECL":
                    pr.Approval = 3;
                    pr.NamaReject = userId;
                    pr.WaktuReject = DateTime.Now;
                    pr.KeteranganReject = req.Keterangan;
                    pr.Status = "DECL";
                    break;
                default:
                    return Json(new { success = false, message = "Status tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            if (req.NewStatus == "APPR")
            {
                var aggregates = await (
                    from d in _context.TrTTBDtls.AsNoTracking()
                    where d.NoTTB == pr.Id
                    join p in _context.TrPODtls.AsNoTracking()
                        on d.PODtlId equals p.Id
                    join r in _context.RabDetails.AsNoTracking()
                        on p.Uraian_Material equals r.Id
                    select new
                    {
                        MsInfraId = r.Uraian_material,
                        Qty = d.JumlahDiterima
                    })
                    .Where(x => x.MsInfraId != Guid.Empty && x.Qty > 0)
                    .GroupBy(x => x.MsInfraId)
                    .Select(g => new { MsInfraId = g.Key, Qty = g.Sum(z => z.Qty) })
                    .ToListAsync();

                var noTtb = pr.NoTTB;
                var penerima = pr.DibuatOleh; 
                var waktuPerubahan = pr.WaktuApproval ?? DateTime.Now;

                foreach (var item in aggregates)
                {
                    var parms = new[]
                    {
                new SqlParameter("@MsInfraId",      item.MsInfraId),
                new SqlParameter("@Act",            "TTB"),
                new SqlParameter("@QtySigned",      item.Qty),
                new SqlParameter("@NoDokumen",      (object?)noTtb ?? DBNull.Value),
                new SqlParameter("@UserPenerima",   (object?)penerima ?? DBNull.Value),
                new SqlParameter("@UserPemakai",    DBNull.Value),
                new SqlParameter("@WaktuPerubahan", waktuPerubahan)
            };

                    await _context.Database.ExecuteSqlRawAsync(
                        "EXEC dbo.sp_MSInfraSaldo_Insert @MsInfraId, @Act, @QtySigned, @NoDokumen, @UserPenerima, @UserPemakai, @WaktuPerubahan",
                        parms
                    );
                }
            }

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return Json(new { success = true, redirectUrl = Url.Action("Approval") });

        }
        #endregion

    }
}
