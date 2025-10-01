    using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Core.Entities;
using System.Security.Claims;
using System.Globalization;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using PRPO.Core.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc.Rendering;
using static PRPO.Controllers.RABController;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Authorization;
using QuestPDF.Fluent;
using System.Security.Cryptography;
using System.Text;

namespace PRPO.Controllers
{
    [Authorize]

    [Route("PemakaianBarang")]
    public class PemakaianBarangController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmployeeService _employeeService;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IWebHostEnvironment _env;
        private readonly IInfrastrukturRepository _repository;

        public PemakaianBarangController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper, IWebHostEnvironment env, IInfrastrukturRepository repository)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
            _documentNumberHelper = documentNumberHelper;
            _env = env;
            _repository = repository;
        }

        private string GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;


        private async Task<string> GenerateNextKategoriCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "PBBC")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }



        [HttpGet]
        public async Task<IActionResult> IndexAsync()
        {
            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            const string query = @"
    SELECT EmployeeCode AS Id, AccountName AS Nama, EmployeeLevel AS Jabatan
    FROM DA..HRD_Employee
    WHERE isAktif = 'Y'";

            var personList = new List<dynamic>();

            using var command = new SqlCommand(query, connection);
            using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                personList.Add(new
                {
                    Id = reader["Id"].ToString(),
                    Nama = reader["Nama"].ToString(),
                    Jabatan = reader["Jabatan"].ToString()
                });
            }

            ViewBag.PersonList = personList;

            ViewBag.Groups = await GetGroupsAsync(); 

            return View();
        }

        public async Task<List<SelectListItem>> GetGroupsAsync()
        {
            return await _context.LookupDetails
                .Where(x => x.Kode == "IPRDGR" && x.IsActive == true)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        [HttpGet("getdatapblist")]
        public async Task<IActionResult> GetList([FromQuery] string? start, [FromQuery] string? end, [FromQuery] Guid? kategoriId, [FromQuery] string? status)
        {
            var kodeProyek = User.FindFirst("KodeProyek")?.Value;

            DateTime? startDate = null, endDate = null;
            if (!string.IsNullOrWhiteSpace(start)
                && DateTime.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                          DateTimeStyles.None, out var s))
                startDate = s.Date;

            if (!string.IsNullOrWhiteSpace(end)
                && DateTime.TryParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                          DateTimeStyles.None, out var e))
                endDate = e.Date;

            var q = _context.TrPemakaianBarangHdrs
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrEmpty(kodeProyek))
                q = q.Where(h => h.KodeProyek == kodeProyek);

            if (startDate.HasValue)
                q = q.Where(h => h.TanggalPemakaian >= startDate.Value);

            if (endDate.HasValue)
            {
                var endExclusive = endDate.Value.AddDays(1);
                q = q.Where(h => h.TanggalPemakaian < endExclusive);
            }

            if (kategoriId.HasValue && kategoriId.Value != Guid.Empty)
                q = q.Where(h => h.KategoriId == kategoriId.Value);

            if (!string.IsNullOrWhiteSpace(status))
                q = q.Where(h => h.Status == status);

            // --- ambil dulu data mentah ---
            var rawData = await (
                from h in q
                join r0 in _context.Rabs.AsNoTracking() on h.NoRabId equals r0.Id into rj
                from r in rj.DefaultIfEmpty()
                join lb0 in _context.LookupDetails.AsNoTracking() on h.BlokId equals lb0.Id into lbj
                from lb in lbj.DefaultIfEmpty()
                join lk0 in _context.LookupDetails.AsNoTracking() on h.KategoriId equals lk0.Id into lkj
                from lk in lkj.DefaultIfEmpty()
                orderby h.DibuatTanggal descending
                select new
                {
                    h.Id,
                    h.Status,
                    h.NoPB,
                    NoRAB = r != null ? r.NoRAB : "-",
                    h.TanggalPemakaian,
                    h.NamaMandorPenerima,
                    h.Tahap,
                    h.TipePemakaian,
                    Blok = lb != null ? lb.DisplayLookup : "-",
                    Kategori = lk != null ? lk.DisplayLookup : "-",
                    h.DibuatOleh,
                    h.DibuatTanggal,
                    h.DiubahOleh,
                    h.DiubahTanggal,
                    h.NamaApproval,
                    h.WaktuApproval,
                    h.NamaRevision,
                    h.WaktuRevision,
                    h.KeteranganRevision,
                    h.NamaReject,
                    h.WaktuReject,
                    h.KeteranganReject
                }
            ).ToListAsync();

            // --- ambil semua kode user yang ada ---
            var employeeCodes = rawData
                .SelectMany(x => new[] { x.NamaMandorPenerima,  x.DibuatOleh, x.DiubahOleh, x.NamaApproval, x.NamaRevision, x.NamaReject })
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // --- mapping ke output final ---
            var data = rawData.Select(h => new
            {
                id = h.Id,
                status = h.Status,
                noPB = h.NoPB,
                noRAB = h.NoRAB,
                tanggalPemakaian = h.TanggalPemakaian.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                penerima = employees.GetValueOrDefault(h.NamaMandorPenerima ?? ""),
                tahap = h.Tahap,
                tipePB = h.TipePemakaian,
                blok = h.Blok,
                kategori = h.Kategori,
                userInput = employees.GetValueOrDefault(h.DibuatOleh ?? ""),
                timeInput = h.DibuatTanggal.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                userEdit = employees.GetValueOrDefault(h.DiubahOleh ?? ""),
                timeEdit = h.DiubahTanggal?.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                userApprove = employees.GetValueOrDefault(h.NamaApproval ?? ""),
                timeApprove = h.WaktuApproval?.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                userRevision = employees.GetValueOrDefault(h.NamaRevision ?? ""),
                timeRevision = h.WaktuRevision?.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                ketRevision = h.KeteranganRevision,
                userDecline = employees.GetValueOrDefault(h.NamaReject ?? ""),
                timeDecline = h.WaktuReject?.ToString("dd-MMM-yyyy HH:mm", new CultureInfo("id-ID")),
                ketDecline = h.KeteranganReject
            });

            return Json(data);
        }


        [HttpPut("Send/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(Guid id)
        {
            var po = await _context.TrPemakaianBarangHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (po == null) return NotFound(new { ok = false, message = "PO tidak ditemukan." });

            var current = (po.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah SMBT, anggap sukses
            if (current == "SMBT")
                return Ok(new { ok = true, already = true, message = "PO sudah dikirim sebelumnya." });

            // hanya NEW yang bisa di-send
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya PO berstatus NEW yang dapat dikirim." });

            po.Status = "SMBT";
            po.Approval = 0;
            po.DiubahOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            po.DiubahTanggal = DateTime.Now;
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
            var po = await _context.TrPemakaianBarangHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (po == null) return NotFound(new { ok = false, message = "PO tidak ditemukan." });

            var current = (po.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "PO sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya PO berstatus NEW yang dapat dihapus." });

            po.Status = "DEL";
            po.DiubahOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            po.DiubahTanggal = DateTime.Now;
            await _context.SaveChangesAsync();
            return Ok(new
            {
                success = true,
                message = "PO berhasil dihapus.",
                type = "success"
            });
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
                .Where(x => x.Kode == "PBBC" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(kategori);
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
                return Json(new { success = false, message = "Nama Blok tidak boleh kosong." });
            var newKodekg = await GenerateNextKategoriCode();

            var lookupDetail = new LookupDetail
            {
                Kode = "PBBC",
                KodeLookup = newKodekg,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Blok berhasil ditambahkan.", data = lookupDetail });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(PemakaianBarangCreateVM vm)
        {
            var tipe = (vm.TipePemakaianCode ?? "").Trim().ToUpperInvariant();

            var allowed = new HashSet<string> { "UNIT", "INFRA", "PERS", "OPER", "FASUM", "FASOS" };
            if (!allowed.Contains(tipe))
            {
                ModelState.AddModelError(nameof(vm.TipePemakaianCode), "Tipe Pemakaian tidak valid.");
            }

            bool hasKategori = vm.KategoriId.HasValue && vm.KategoriId.Value != Guid.Empty;
            bool hasBlok = vm.BlokId.HasValue && vm.BlokId.Value != Guid.Empty;
            bool hasTahap = vm.Tahap.HasValue && vm.Tahap.Value != 0;

            if (tipe == "UNIT")
            {
                if (hasKategori)
                    ModelState.AddModelError(nameof(vm.KategoriId), "Untuk tipe UNIT, Kategori harus kosong.");
            }
            else if (tipe == "INFRA" || tipe == "PERS" || tipe == "OPER")
            {
                if (hasTahap)
                    ModelState.AddModelError(nameof(vm.Tahap), "Untuk tipe INFRA/PERS/OPER, Tahap harus kosong.");
                if (hasBlok)
                    ModelState.AddModelError(nameof(vm.BlokId), "Untuk tipe INFRA/PERS/OPER, Blok harus kosong.");
            }
            else if (tipe == "FASUM" || tipe == "FASOS")
            {
                if (hasKategori)
                    ModelState.AddModelError(nameof(vm.KategoriId), "Untuk tipe FASUM/FASOS, Kategori harus kosong.");
                if (hasTahap)
                    ModelState.AddModelError(nameof(vm.Tahap), "Untuk tipe FASUM/FASOS, Tahap harus kosong.");
                if (hasBlok)
                    ModelState.AddModelError(nameof(vm.BlokId), "Untuk tipe FASUM/FASOS, Blok harus kosong.");
            }

            if (!ModelState.IsValid)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!",
                    string.Join(" ", ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage)));
                return RedirectToAction(nameof(Index));
            }

            if (tipe == "UNIT")
            {
                vm.KategoriId = null;
            }
            else if (tipe == "INFRA" || tipe == "PERS" || tipe == "OPER")
            {
                vm.Tahap = null;
                vm.BlokId = null;
            }
            else if (tipe == "FASUM" || tipe == "FASOS")
            {
                vm.KategoriId = null;
                vm.Tahap = null;
                vm.BlokId = null;
            }

            if (!ModelState.IsValid)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Input tidak valid.");
                return RedirectToAction(nameof(Index));
            }

            var tgl = vm.TanggalPemakaian.Date;
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            var buktiSerahTerima = await SaveFileAsync(vm.BuktiSerahTerima);
            var selfieIdCard = await SaveFileAsync(vm.SelfieIdCard);
            var fotoMaterial = await SaveFileAsync(vm.FotoMaterial);
            var fotoLainnya = await SaveFileAsync(vm.FotoLainnya);

            string noPB = "";
            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var kodeDivisi = GetKodeProyek();
                noPB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(
                            "PB", tanggal: tgl, kodeDivisi: kodeDivisi);

                if (string.IsNullOrWhiteSpace(noPB))
                    throw new InvalidOperationException("Gagal membuat nomor PB.");

                var hdr = new TrPemakaianBarangHdr
                {
                    Id = Guid.NewGuid(),
                    NoPB = noPB,
                    KodeProyek = kodeProyek,
                    NoRabId = vm.NoRabId,
                    TanggalPemakaian = tgl,
                    NamaMandorPenerima = vm.NamaMandorPenerima,
                    TipePemakaian = tipe,
                    Tahap = vm.Tahap,
                    KategoriId = vm.KategoriId,
                    BlokId = vm.BlokId,
                    Keterangan = vm.Keterangan,
                    BuktiSerahTerimaId = buktiSerahTerima?.Id,
                    SelfieIdCardId = selfieIdCard?.Id,
                    FotoMaterialId = fotoMaterial?.Id,
                    FotoLainnyaId = fotoLainnya?.Id,
                    Status = "NEW",
                    DibuatOleh = User.FindFirstValue(ClaimTypes.NameIdentifier),
                    DibuatTanggal = DateTime.Now
                };

                _context.TrPemakaianBarangHdrs.Add(hdr);
                if (buktiSerahTerima != null) _context.FileAttachments.Add(buktiSerahTerima);
                if (selfieIdCard != null) _context.FileAttachments.Add(selfieIdCard);
                if (fotoMaterial != null) _context.FileAttachments.Add(fotoMaterial);
                if (fotoLainnya != null) _context.FileAttachments.Add(fotoLainnya);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["NewHdrId"] = hdr.Id.ToString();
            });

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", $"PB {noPB} berhasil dibuat.");
            if (Guid.TryParse(TempData["NewHdrId"]?.ToString(), out var newHdrId))
                return RedirectToAction(nameof(AddDetail), new { id = newHdrId });

            return RedirectToAction(nameof(Index));
        }

        private async Task<FileAttachment?> SaveFileAsync(IFormFile file)
        {
            if (file == null || file.Length == 0) return null;

            // Validasi ukuran (max 5MB)
            if (file.Length > 5 * 1024 * 1024)
                return null;

            // Validasi MIME type (opsional, bisa dikembangkan)
            var allowedTypes = new[] { "image/jpeg", "image/png", "image/webp", "application/pdf" };
            var mimeType = file.ContentType.ToLower();
            if (!allowedTypes.Contains(mimeType))
                return null;

            var baseDir = Path.Combine(
                _env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                "uploads", "pemakaianbarang"
            );
            Directory.CreateDirectory(baseDir);

            var extension = Path.GetExtension(file.FileName);
            var storedName = $"{Guid.NewGuid():N}{extension}"; // contoh: abcdef123456789.pdf
            var filePath = Path.Combine(baseDir, storedName);
            var relativePath = $"/uploads/pemakaianbarang/{storedName}".Replace("\\", "/");

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return new FileAttachment
            {
                Id = Guid.NewGuid(),
                OriginalName = Path.GetFileNameWithoutExtension(file.FileName),
                StoredName = storedName,
                Size = file.Length,
                MimeType = mimeType,
                UploadPath = relativePath,
                SessionId = Guid.NewGuid().ToString(),
                UploadedAt = DateTime.Now
                // SessionId bisa diisi jika perlu (misal: User.Identity.Name)
            };
        }

        [HttpGet("Adddetail/{id}")]
        public async Task<IActionResult> AddDetail(Guid id)
        {
            var data = await _context.TrPemakaianBarangHdrs
                .Include(x => x.Rab)
                .Include(x => x.Kategori)
                .Include(x => x.Blok)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (data == null) return NotFound();

            // --- ambil semua kode user yang ada ---
            string? mandorCode = data.NamaMandorPenerima; // asumsinya disimpan dalam bentuk kode
            string? mandorName = mandorCode;

            if (!string.IsNullOrEmpty(mandorCode))
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(new List<string> { mandorCode });
                if (employees.TryGetValue(mandorCode, out var resolvedName))
                {
                    mandorName = resolvedName;
                }
            }

            string tipeDisplay;
            switch ((data.TipePemakaian ?? string.Empty).ToUpperInvariant())
            {
                case "UNIT": tipeDisplay = "Unit"; break;
                case "INFRA": tipeDisplay = "Infrastruktur"; break;
                case "PERS": tipeDisplay = "Persiapan"; break;
                case "OPER": tipeDisplay = "Operasional"; break;
                case "FASUM": tipeDisplay = "Fasilitas Umum"; break;
                case "FASOS": tipeDisplay = "Fasilitas Sosial"; break;
                default: tipeDisplay = data.TipePemakaian ?? "-"; break;
            }

            ViewBag.Id = data.Id;
            ViewBag.NoPB = data.NoPB;
            ViewBag.norab = data.Rab?.NoRAB ?? "-";
            ViewBag.NoRabId = data.NoRabId;
            ViewBag.TanggalPemakaian = data.TanggalPemakaian.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);

            // pakai nama hasil resolve
            ViewBag.NamaMandorPenerima = mandorName;

            ViewBag.TipePemakaian = tipeDisplay;
            ViewBag.Tahap = data.Tahap;
            ViewBag.Kategori = data.Kategori?.DisplayLookup ?? "-";
            ViewBag.Blok = data.Blok?.DisplayLookup ?? "-";
            ViewBag.Keterangan = data.Keterangan;

            ViewBag.BuktiSerahTerima = data.BuktiSerahTerimaId;
            ViewBag.SelfieIdCard = data.SelfieIdCardId;
            ViewBag.FotoMaterial = data.FotoMaterialId;
            ViewBag.FotoLainnya = data.FotoLainnyaId;

            return View();
        }

        [HttpPut("DeleteDetail/{detailId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDetail( Guid detailId)
        {
            if (detailId == Guid.Empty)
                return BadRequest(new { ok = false, message = "DetailId tidak valid." });

            // Ambil detail + header untuk validasi
            var dtl = await _context.Set<TrPemakaianBarangDtl>()
                        .Include(d => d.PemakaianBarangHdr) // asumsi navigation property ke header bernama Hdr
                        .FirstOrDefaultAsync(d => d.Id == detailId);

            if (dtl == null)
                return NotFound(new { ok = false, message = "Detail tidak ditemukan." });

            if (dtl.PemakaianBarangHdr == null)
                return BadRequest(new { ok = false, message = "Header detail tidak valid." });

            // Validasi status header
            if (!string.Equals(dtl.PemakaianBarangHdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { ok = false, message = $"PB berstatus {dtl.PemakaianBarangHdr.Status} tidak boleh diubah." });

            _context.Set<TrPemakaianBarangDtl>().Remove(dtl);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "PB Detail berhasil dihapus.",
                type = "success"
            });
        }

        [HttpGet("PreviewImage/{id:guid}")]
        public async Task<IActionResult> PreviewImage(Guid id)
        {
            var fa = await _context.FileAttachments
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new { x.UploadPath, x.MimeType })
                .FirstOrDefaultAsync();

            if (fa == null) return NotFound();

            // UploadPath sudah termasuk nama file
            var relativePath = (fa.UploadPath ?? string.Empty).Replace('\\', '/').TrimStart('/');

            // gabungkan dengan wwwroot
            var root = _env.WebRootPath ?? Directory.GetCurrentDirectory();
            var physicalPath = Path.Combine(root, relativePath);

            if (!System.IO.File.Exists(physicalPath))
                return NotFound();

            // Tentukan content-type
            var provider = new FileExtensionContentTypeProvider();
            if (!provider.TryGetContentType(physicalPath, out var contentType))
                contentType = string.IsNullOrWhiteSpace(fa.MimeType) ? "application/octet-stream" : fa.MimeType;

            var bytes = await System.IO.File.ReadAllBytesAsync(physicalPath);
            return File(bytes, contentType);
        }

        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            // 1) Ambil semua RAB Detail yang masih ada sisa (Volume RAB - total PB)
            var rows = await (
                from rd in _context.RabDetails
                where rd.Rabhdrid == id
                      && rd.Uraian_material != null
                      && rd.Jenis == "PO" // jika untuk PB ada flag lain, sesuaikan di sini
                                          // ⬇️ UBAH UTAMA: total pemakaian di PB berdasarkan kolom MaterialId (relasi ke TrRabDtl.Id)
                let totalPB = _context.TrPemakaianBarangDtls
                    .Where(pb => pb.MaterialId == rd.Id)
                    .Sum(pb => (decimal?)pb.Kuantitas) ?? 0m
                where totalPB < ((decimal?)rd.Volume ?? 0m)
                select new
                {
                    RabDetailId = rd.Id,
                    UraianMaterialId = rd.Uraian_material!.Value,
                    JenisMaterial = rd.tipe_material,
                    HargaSatuan = rd.Harga_Satuan,
                    Kuantitas = ((decimal?)rd.Volume ?? 0m) - totalPB // sisa
                }
            ).ToListAsync();

            // 2) Mapping per tipe material → ambil info master + label lookup
            var result = rows.SelectMany(x => x.JenisMaterial switch
            {
                "Ops" => _context.MsSewas
                    .Where(ms => ms.Id == x.UraianMaterialId)
                    .Select(ms => new
                    {
                        rabDetailId = x.RabDetailId,
                        Kode = ms.kodeItem,
                        NamaBarang = ms.namaItem,
                        GroupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == ms.GroupId && l.Kode == "SPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        SatuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == ms.SatuanId && l.Kode == "SSTUAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = "-",
                        MerkDisplay = "-",
                        Kuantitas = x.Kuantitas,
                        HargaSatuan = ms.HargaSatuan
                    }),

                "Bahan" => _context.MSInfrastrukturs
                    .Where(mi => mi.Id == x.UraianMaterialId)
                    .Select(mi => new
                    {
                        rabDetailId = x.RabDetailId,
                        Kode = mi.KodeBarang,
                        NamaBarang = mi.NamaBarang,
                        GroupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        SatuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        MerkDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        Kuantitas = x.Kuantitas,
                        HargaSatuan = mi.HargaSatuan
                    }),

                "Upah" => _context.MsUpahs
                    .Where(mu => mu.Id == x.UraianMaterialId)
                    .Select(mu => new
                    {
                        rabDetailId = x.RabDetailId,
                        Kode = mu.KodePekerjaan,
                        NamaBarang = mu.NamaPekerjaan,
                        GroupDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mu.GroupId && l.Kode == "UPRDGR")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        SatuanDisplay = _context.LookupDetails
                            .Where(l => l.KodeLookup == mu.SatuanId && l.Kode == "USTRAN")
                            .Select(l => l.DisplayLookup).FirstOrDefault(),
                        TipeDisplay = "-",
                        MerkDisplay = "-",
                        Kuantitas = x.Kuantitas,
                        HargaSatuan = mu.HargaSatuan
                    }),

                _ => Enumerable.Empty<object>().AsQueryable()
            }).ToList();

            return Json(new { data = result });
        }



        [HttpGet("getdetail/{id}")]
        public async Task<IActionResult> getdetail(Guid id)
        {
            var q =
                from d in _context.TrPemakaianBarangDtls.AsNoTracking()
                where d.PBHdrId == id

                // join ke RAB detail & filter Bahan
                join rd in _context.RabDetails.AsNoTracking()
                    on d.MaterialId equals rd.Id
                where rd.tipe_material == "Bahan"

                // join RAB header (NoRAB)
                join rh0 in _context.Rabs.AsNoTracking()
                    on rd.Rabhdrid equals rh0.Id into rhj
                from rh in rhj.DefaultIfEmpty()

                    // join master material Bahan
                join mi0 in _context.MSInfrastrukturs.AsNoTracking()
                    on rd.Uraian_material equals mi0.Id into mij
                from mi in mij.DefaultIfEmpty()

                    // join satuan (lookup kode "ISTUAN")
                join l0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.SatuanId, Kode = "ISTUAN" }
                    equals new { l0.KodeLookup, l0.Kode } into lj
                from l in lj.DefaultIfEmpty()
                    // join group (lookup kode "IGRUP")
                join g0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.GroupId, Kode = "IPRDGR" }
                    equals new { g0.KodeLookup, g0.Kode } into gj
                from g in gj.DefaultIfEmpty()

                    // join tipe (lookup kode "ITIPE")
                join t0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.TipeId, Kode = "TPRDTI" }
                    equals new { t0.KodeLookup, t0.Kode } into tj
                from t in tj.DefaultIfEmpty()


                select new
                {
                    id = d.Id,
                    uraianMaterial = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    kuantitas = d.Kuantitas,
                    tipe = t != null ? t.DisplayLookup : "",
                    grup = g != null ? g.DisplayLookup : "",


                };

            var list = await q.ToListAsync();
            return Json(new { data = list });
        }



        // ===== POST: simpan detail =====
        [HttpPost("savedetail/{d:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> savedetail([FromRoute] Guid d, [FromForm] AddDetailRequest req)
        {
            if (d == Guid.Empty)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "PBHdrId tidak valid.");
                return RedirectToAction(nameof(Index));
            }
            if (req.MaterialId == Guid.Empty)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Material belum dipilih.");
                return RedirectToAction("AddDetail", new { id = d });
            }
            if (req.Kuantitas <= 0)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Kuantitas harus > 0.");
                return RedirectToAction("AddDetail", new { id = d });
            }

            try
            {
                var hdr = await _context.TrPemakaianBarangHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == d);
                if (hdr == null)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Error", "PB Header tidak ditemukan.");
                    return RedirectToAction(nameof(Index));
                }

                if (!string.Equals(hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                {
                    NotificationHelper.SetNotification(TempData, "warning", "Warning", $"Tidak bisa menambah detail, status PB = {hdr.Status}");
                    return RedirectToAction("AddDetail", new { id = d });
                }

                // Ambil volume RAB
                var rabDtl = await _context.RabDetails
                    .AsNoTracking()
                    .Where(r => r.Id == req.MaterialId)
                    .Select(r => new { r.Id, r.Volume })
                    .FirstOrDefaultAsync();

                if (rabDtl == null)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Error", "RAB Detail tidak ditemukan.");
                    return RedirectToAction("AddDetail", new { id = d });
                }

                // Hitung total pemakaian yg sudah terpakai untuk MaterialId tsb (bisa difilter status header jika perlu)
                var totalTerpakai = await _context.TrPemakaianBarangDtls
                    .Where(pb => pb.MaterialId == req.MaterialId)
                    .SumAsync(pb => (decimal?)pb.Kuantitas) ?? 0m;

                var volumeRab = (rabDtl.Volume);
                var sisa = volumeRab - totalTerpakai;

                if (sisa <= 0)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Error",
                        $"Sisa kuantitas RAB sudah habis (Volume {volumeRab}, terpakai {totalTerpakai}).");
                    return RedirectToAction("AddDetail", new { id = d });
                }

                if (req.Kuantitas > sisa)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Error",
                        $"Jumlah {req.Kuantitas} melebihi sisa {sisa} (Volume RAB {volumeRab}, sudah dipakai {totalTerpakai}).");
                    return RedirectToAction("AddDetail", new { id = d });
                }

                // Simpan
                var entity = new TrPemakaianBarangDtl
                {
                    Id = Guid.NewGuid(),
                    PBHdrId = d,
                    MaterialId = req.MaterialId,
                    Kuantitas = req.Kuantitas
                };

                _context.TrPemakaianBarangDtls.Add(entity);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "Success", "Detail berhasil ditambahkan.");
                return RedirectToAction("AddDetail", new { id = d });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                NotificationHelper.SetNotification(TempData, "error", "Error", "Terjadi kesalahan internal.");
                return RedirectToAction(nameof(Index));
            }
        }

        public class AddDetailRequest
        {
            public Guid MaterialId { get; set; }
            public int Kuantitas { get; set; }
        }


        [HttpGet("detail/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var data = await _context.TrPemakaianBarangHdrs
                         .Include(x => x.Rab)
                         .Include(x => x.Kategori)
                         .Include(x => x.Blok)
                         .FirstOrDefaultAsync(x => x.Id == id);

            if (data == null) return NotFound();

            // --- ambil semua kode user yang ada ---
            string? mandorCode = data.NamaMandorPenerima; // asumsinya disimpan dalam bentuk kode
            string? mandorName = mandorCode;

            if (!string.IsNullOrEmpty(mandorCode))
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(new List<string> { mandorCode });
                if (employees.TryGetValue(mandorCode, out var resolvedName))
                {
                    mandorName = resolvedName;
                }
            }

            string tipeDisplay;
            switch ((data.TipePemakaian ?? string.Empty).ToUpperInvariant())
            {
                case "UNIT": tipeDisplay = "Unit"; break;
                case "INFRA": tipeDisplay = "Infrastruktur"; break;
                case "PERS": tipeDisplay = "Persiapan"; break;
                case "OPER": tipeDisplay = "Operasional"; break;
                case "FASUM": tipeDisplay = "Fasilitas Umum"; break;
                case "FASOS": tipeDisplay = "Fasilitas Sosial"; break;
                default: tipeDisplay = data.TipePemakaian ?? "-"; break;
            }

            ViewBag.Id = data.Id;
            ViewBag.NoPB = data.NoPB;
            ViewBag.norab = data.Rab?.NoRAB ?? "-";
            ViewBag.NoRabId = data.NoRabId;
            ViewBag.TanggalPemakaian = data.TanggalPemakaian.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
            ViewBag.NamaMandorPenerima = mandorName ?? "-";
            ViewBag.TipePemakaian = tipeDisplay;
            ViewBag.Tahap = data.Tahap;
            ViewBag.Kategori = data.Kategori?.DisplayLookup ?? "-";
            ViewBag.Blok = data.Blok?.DisplayLookup ?? "-";
            ViewBag.Keterangan = data.Keterangan;

            ViewBag.BuktiSerahTerima = data.BuktiSerahTerimaId;
            ViewBag.SelfieIdCard = data.SelfieIdCardId;
            ViewBag.FotoMaterial = data.FotoMaterialId;
            ViewBag.FotoLainnya = data.FotoLainnyaId;

            return View();
        }

        [HttpGet("Approval")]
        public IActionResult Approval()
        {
            return View();
        }


        [HttpGet("getdatapblistapproval")]
        public async Task<IActionResult> GetListappr(
       [FromQuery] string? start,
       [FromQuery] string? end,
       [FromQuery] Guid? kategoriId,
       [FromQuery] string? status)
        {
            var kodeProyek = User.FindFirst("KodeProyek")?.Value;

            // --- Parse tanggal (yyyy-MM-dd) ---
            DateTime? startDate = null, endDate = null;
            if (!string.IsNullOrWhiteSpace(start) &&
                DateTime.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var s))
                startDate = s.Date;

            if (!string.IsNullOrWhiteSpace(end) &&
                DateTime.TryParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e))
                endDate = e.Date;

            // --- Base query ---
            var q = _context.TrPemakaianBarangHdrs
                .AsNoTracking()
                .AsQueryable();

            // Wajib: KodeProyek
            if (!string.IsNullOrEmpty(kodeProyek))
                q = q.Where(h => h.KodeProyek == kodeProyek);

            // Default Status = SMBT (kecuali di-override)
            q = q.Where(h => h.Status == "SMBT");

            // Filter periode
            if (startDate.HasValue)
                q = q.Where(h => h.TanggalPemakaian >= startDate.Value);

            if (endDate.HasValue)
                q = q.Where(h => h.TanggalPemakaian < endDate.Value.AddDays(1));

            // Filter kategori
            if (kategoriId.HasValue && kategoriId.Value != Guid.Empty)
                q = q.Where(h => h.KategoriId == kategoriId.Value);

            // Override status jika diisi dan bukan SMBT
            if (!string.IsNullOrWhiteSpace(status) && status != "SMBT")
                q = q.Where(h => h.Status == status);

            // --- Ambil data mentah + simpan KODE user (bukan nama) ---
            var raw = await (
                from h in q
                join r0 in _context.Rabs.AsNoTracking() on h.NoRabId equals r0.Id into rj
                from r in rj.DefaultIfEmpty()
                join lb0 in _context.LookupDetails.AsNoTracking() on h.BlokId equals lb0.Id into lbj
                from lb in lbj.DefaultIfEmpty()
                join lk0 in _context.LookupDetails.AsNoTracking() on h.KategoriId equals lk0.Id into lkj
                from lk in lkj.DefaultIfEmpty()
                orderby h.DibuatTanggal descending
                select new
                {
                    h.Id,
                    h.Status,
                    h.NoPB,
                    NoRAB = r != null ? r.NoRAB : "-",
                    TanggalPemakaian = h.TanggalPemakaian,
                    Penerima = h.NamaMandorPenerima, // sudah nama; biarkan
                    h.Tahap,
                    TipePB = h.TipePemakaian,
                    Blok = lb != null ? lb.DisplayLookup : "-",
                    Kategori = lk != null ? lk.DisplayLookup : "-",

                    // simpan CODE user di sini
                    UserInputCode = h.DibuatOleh,
                    TimeInput = h.DibuatTanggal,

                    UserEditCode = h.DiubahOleh,
                    TimeEdit = h.DiubahTanggal,

                    UserApproveCode = h.NamaApproval,     // jika field ini berisi kode, akan terpetakan; kalau sudah nama, fallback tetap sama
                    TimeApprove = h.WaktuApproval,

                    UserRevisionCode = h.NamaRevision,
                    TimeRevision = h.WaktuRevision,
                    KetRevision = h.KeteranganRevision,

                    UserDeclineCode = h.NamaReject,
                    TimeDecline = h.WaktuReject,
                    KetDecline = h.KeteranganReject
                }
            ).ToListAsync();

            // --- Kumpulkan kode unik untuk dipetakan ke nama ---
            var employeeCodes = raw
                .SelectMany(x => new[]
                {
                    x.Penerima,
            x.UserInputCode,
            x.UserEditCode,
            x.UserApproveCode,
            x.UserRevisionCode,
            x.UserDeclineCode
                })
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // --- Ambil nama karyawan: Dictionary<string code, string fullName> ---
            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // Helper lokal untuk mapping code -> nama, fallback ke kode asli bila tidak ditemukan
            static string MapName(IReadOnlyDictionary<string, string> dict, string? code)
                => string.IsNullOrWhiteSpace(code)
                   ? "-"
                   : (dict.TryGetValue(code.Trim(), out var name) && !string.IsNullOrWhiteSpace(name))
                        ? name
                        : code.Trim();

            var idCulture = new CultureInfo("id-ID");

            var data = raw.Select(x => new
            {
                id = x.Id,
                status = x.Status,
                noPB = x.NoPB,
                noRAB = x.NoRAB,
                tanggalPemakaian = x.TanggalPemakaian.ToString("dd-MMM-yyyy", idCulture),
                penerima = MapName(employees, x.Penerima),
                tahap = x.Tahap,
                tipePB = x.TipePB,
                blok = x.Blok,
                kategori = x.Kategori,

                userInput = MapName(employees, x.UserInputCode),
                timeInput = x.TimeInput.ToString("dd-MMM-yyyy HH:mm", idCulture),

                userEdit = MapName(employees, x.UserEditCode),
                timeEdit = x.TimeEdit.HasValue ? x.TimeEdit.Value.ToString("dd-MMM-yyyy HH:mm", idCulture) : null,

                userApprove = MapName(employees, x.UserApproveCode),
                timeApprove = x.TimeApprove.HasValue ? x.TimeApprove.Value.ToString("dd-MMM-yyyy HH:mm", idCulture) : null,

                userRevision = MapName(employees, x.UserRevisionCode),
                timeRevision = x.TimeRevision.HasValue ? x.TimeRevision.Value.ToString("dd-MMM-yyyy HH:mm", idCulture) : null,
                ketRevision = x.KetRevision,

                userDecline = MapName(employees, x.UserDeclineCode),
                timeDecline = x.TimeDecline.HasValue ? x.TimeDecline.Value.ToString("dd-MMM-yyyy HH:mm", idCulture) : null,
                ketDecline = x.KetDecline
            });

            return Json(data);
        }


        [HttpGet("detailApproval/{id}")]
        public async Task<IActionResult> DetailAppr(Guid id)
        {
            var data = await _context.TrPemakaianBarangHdrs
                         .Include(x => x.Rab)
                         .Include(x => x.Kategori)
                         .Include(x => x.Blok)
                         .FirstOrDefaultAsync(x => x.Id == id);

            if (data == null) return NotFound();

            // --- ambil semua kode user yang ada ---
            string? mandorCode = data.NamaMandorPenerima; // asumsinya disimpan dalam bentuk kode
            string? mandorName = mandorCode;

            if (!string.IsNullOrEmpty(mandorCode))
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(new List<string> { mandorCode });
                if (employees.TryGetValue(mandorCode, out var resolvedName))
                {
                    mandorName = resolvedName;
                }
            }

            string tipeDisplay;
            switch ((data.TipePemakaian ?? string.Empty).ToUpperInvariant())
            {
                case "UNIT": tipeDisplay = "Unit"; break;
                case "INFRA": tipeDisplay = "Infrastruktur"; break;
                case "PERS": tipeDisplay = "Persiapan"; break;
                case "OPER": tipeDisplay = "Operasional"; break;
                case "FASUM": tipeDisplay = "Fasilitas Umum"; break;
                case "FASOS": tipeDisplay = "Fasilitas Sosial"; break;
                default: tipeDisplay = data.TipePemakaian ?? "-"; break;
            }

            ViewBag.Id = data.Id;
            ViewBag.NoPB = data.NoPB;
            ViewBag.norab = data.Rab?.NoRAB ?? "-";
            ViewBag.NoRabId = data.NoRabId;
            ViewBag.TanggalPemakaian = data.TanggalPemakaian.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
            ViewBag.NamaMandorPenerima = mandorName;
            ViewBag.TipePemakaian = tipeDisplay;
            ViewBag.Tahap = data.Tahap;
            ViewBag.Kategori = data.Kategori?.DisplayLookup ?? "-";
            ViewBag.Blok = data.Blok?.DisplayLookup ?? "-";
            ViewBag.Keterangan = data.Keterangan;

            ViewBag.BuktiSerahTerima = data.BuktiSerahTerimaId;
            ViewBag.SelfieIdCard = data.SelfieIdCardId;
            ViewBag.FotoMaterial = data.FotoMaterialId;
            ViewBag.FotoLainnya = data.FotoLainnyaId;

            return View();
        }


        [HttpGet("GetPinModalpb")]
        public IActionResult GetPinModalpb(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(nameof(ValidatePinpb)),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePinpb")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePinpb([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            bool isValidPin = await _employeeService.ValidatePinAsync(userId, req.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            var pr = await _context.TrPemakaianBarangHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });

            if (pr.Status != "SMBT")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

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
                    from d in _context.TrPemakaianBarangDtls.AsNoTracking()
                    where d.PBHdrId == pr.Id
                    join rd in _context.RabDetails.AsNoTracking()
                        on d.MaterialId equals rd.Id
                    join mi in _context.MSInfrastrukturs.AsNoTracking()
                        on rd.Uraian_material equals mi.Id
                    select new
                    {
                        MsInfraId = mi.Id,
                        Qty = d.Kuantitas
                    })
                    .Where(x => x.MsInfraId != Guid.Empty && x.Qty > 0)
                    .GroupBy(x => x.MsInfraId)
                    .Select(g => new { MsInfraId = g.Key, Qty = g.Sum(z => z.Qty) })
                    .ToListAsync();

                var noDokumen = pr.NoPB; 
                var userPemakai = string.IsNullOrWhiteSpace(pr.NamaMandorPenerima) ? pr.DibuatOleh : pr.NamaMandorPenerima;
                var waktuPerubahan = pr.WaktuApproval ?? DateTime.Now;

                foreach (var item in aggregates)
                {
                    var parms = new[]
                    {
                new SqlParameter("@MsInfraId",      item.MsInfraId),
                new SqlParameter("@Act",            "PB"),
                new SqlParameter("@QtySigned",      item.Qty), // SP akan treat sebagai JmlPakai
                new SqlParameter("@NoDokumen",      (object?)noDokumen ?? DBNull.Value),
                new SqlParameter("@UserPenerima",   DBNull.Value),
                new SqlParameter("@UserPemakai",    (object?)userPemakai ?? DBNull.Value),
                new SqlParameter("@WaktuPerubahan", waktuPerubahan)
            };

                    await _context.Database.ExecuteSqlRawAsync(
                        "EXEC dbo.sp_MSInfraSaldo_Insert @MsInfraId, @Act, @QtySigned, @NoDokumen, @UserPenerima, @UserPemakai, @WaktuPerubahan",
                        parms
                    );
                }
            }

            return Json(new { success = true, message = "Status berhasil diubah.", redirectUrl = Url.Action("Approval", "PemakaianBarang") });
        }



        // ======================== PRINT (Login) ========================
        [HttpGet("Print/{id:guid}")]
        public async Task<IActionResult> Print(Guid id)
        {
            var (pdf, fileName) = await BuildPbPdfAsync(id, forPreview: false);
            if (pdf == null) return NotFound();
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
            return File(pdf, "application/pdf");
        }

        [AllowAnonymous]
        [HttpGet("Preview/{id:guid}")]
        public async Task<IActionResult> Preview(Guid id, long t, string s)
        {
            // Validasi signature + kedaluwarsa
            var raw = $"{id}|{t}";
            var expected = Sign(raw);
            if (!string.Equals(expected, s, StringComparison.OrdinalIgnoreCase))
                return Unauthorized("Signature tidak valid.");

            var ts = DateTimeOffset.FromUnixTimeSeconds(t);
            if (DateTimeOffset.UtcNow - ts > TimeSpan.FromDays(3))
                return Unauthorized("Link sudah kedaluwarsa.");

            // URL ke endpoint PDF anonim
            var pdfUrl = Url.Action(
                action: "PreviewPdf",
                controller: "PemakaianBarang",
                values: new { id, t, s },
                protocol: Request.Scheme,
                host: Request.Host.Value
            );

            var html = $@"<!doctype html>
<html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Preview PB</title>
<style>
html,body,iframe {{ height:100%; width:100%; margin:0; padding:0; border:0 }}
.badge {{ position:fixed; top:10px; left:10px; background:#0ea5e9; color:#fff; padding:6px 10px; border-radius:6px;
         font:12px/1.2 sans-serif; z-index:2 }}
</style>
</head><body>
<div class='badge'>Dokumen valid • PRPO</div>
<iframe src=""{pdfUrl}#toolbar=1&navpanes=0&scrollbar=1"" allowfullscreen referrerpolicy=""no-referrer""></iframe>
</body></html>";

            return Content(html, "text/html");
        }

        [AllowAnonymous]
        [HttpGet("PreviewPdf/{id:guid}")]
        public async Task<IActionResult> PreviewPdf(Guid id, long t, string s)
        {
            // Validasi sama seperti Preview (jangan lepas validasi di endpoint raw PDF)
            var raw = $"{id}|{t}";
            var expected = Sign(raw);
            if (!string.Equals(expected, s, StringComparison.OrdinalIgnoreCase))
                return Unauthorized("Signature tidak valid.");

            var ts = DateTimeOffset.FromUnixTimeSeconds(t);
            if (DateTimeOffset.UtcNow - ts > TimeSpan.FromDays(3))
                return Unauthorized("Link sudah kedaluwarsa.");

            var (pdf, fileName) = await BuildPbPdfAsync(id, forPreview: true);
            if (pdf == null) return NotFound();

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
            return File(pdf, "application/pdf");
        }

        private async Task<(byte[]? Pdf, string FileName)> BuildPbPdfAsync(Guid id, bool forPreview)
        {
            // ----- HEADER -----
            var hdr = await _context.TrPemakaianBarangHdrs
                .AsNoTracking()
                .Include(h => h.Rab)   
                .Include(h => h.Kategori)   
                .Include(h => h.Blok) 
                .Include(h => h.Proyek) 
                .Where(h => h.Id == id)
                .Select(h => new
                {
                    h.Id,
                    NoPB = h.NoPB,
                    h.TanggalPemakaian,
                    h.NamaMandorPenerima,
                    h.TipePemakaian,
                    Kategori = h.Kategori.DisplayLookup,
                    h.Tahap,
                    Blok = h.Blok.DisplayLookup,
                    NoRAB = h.Rab != null ? h.Rab.NoRAB : null,
                    h.Keterangan,
                    h.KodeProyek,
                    h.Proyek.NamaProyek
                })
                .FirstOrDefaultAsync();

            if (hdr == null)
                return (null, $"PB_{id:N}.pdf");

            // ----- DETAIL (sesuai mapping yang kamu minta) -----
            var rawDtls = await
(
    from d in _context.TrPemakaianBarangDtls.AsNoTracking()
    where d.PBHdrId == id

    // d.MaterialId -> RabDetails.Id  (bisa Guid/int/string, dinormalisasi ke string)
    join r in _context.RabDetails.AsNoTracking()
        on d.MaterialId.ToString() equals r.Id.ToString() into rabJoin
    from r in rabJoin.DefaultIfEmpty()

        // RAB Detail -> MSInfrastruktur
        // KASUS 1 (umum): RabDetails punya UraianPekerjaanId (GUID) -> MSInfrastruktur.Id
    join infra1 in _context.MSInfrastrukturs.AsNoTracking()
        on r.Uraian_material.ToString() equals infra1.Id.ToString() into infraJoin1
    from infra1 in infraJoin1.DefaultIfEmpty()

 

    let infra = infra1 

    // Lookup Group (IPRDGR) via infra.GroupId
    join lg in _context.LookupDetails.AsNoTracking().Where(x => x.Kode == "IPRDGR"   )
        on infra.GroupId.ToString() equals lg.KodeLookup.ToString() into lgJoin
    from lg in lgJoin.DefaultIfEmpty()

        // Lookup Tipe (TPRDTI) via infra.TipeId
    join lt in _context.LookupDetails.AsNoTracking().Where(x => x.Kode == "TPRDTI")
        on infra.TipeId.ToString() equals lt.KodeLookup.ToString() into ltJoin
    from lt in ltJoin.DefaultIfEmpty()

        // Lookup Satuan (ISTUAN) via infra.SatuanId
    join ls in _context.LookupDetails.AsNoTracking().Where(x => x.Kode == "ISTUAN")
        on infra.SatuanId.ToString() equals ls.KodeLookup.ToString() into lsJoin
    from ls in lsJoin.DefaultIfEmpty()

    orderby d.Id
    select new
    {
        GroupName = lg.DisplayLookup,
        MaterialName = infra.NamaBarang,
        Tipe = lt.DisplayLookup,
        Satuan = ls.DisplayLookup,
        Qty = d.Kuantitas
    }
).ToListAsync();

            var items = rawDtls.Select(d => new PbItem
            {
                Group = string.IsNullOrWhiteSpace(d.GroupName) ? "-" : d.GroupName,
                Material = string.IsNullOrWhiteSpace(d.MaterialName) ? "-" : d.MaterialName,
                Tipe = string.IsNullOrWhiteSpace(d.Tipe) ? "-" : d.Tipe,
                Satuan = string.IsNullOrWhiteSpace(d.Satuan) ? "-" : d.Satuan,
                Kuantitas = Convert.ToDecimal(d.Qty).ToString("0.##", CultureInfo.InvariantCulture) // <- diubah
            }).ToList();
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var logoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png");
            byte[]? logoBytes = System.IO.File.Exists(logoPath)
                ? await System.IO.File.ReadAllBytesAsync(logoPath)
                : null;

            // ----- ViewModel -----
            var vm = new PbViewModel
            {
                Logo = logoBytes,
                NomorPB = hdr.NoPB ?? "-",
                NamaProyek = hdr.NamaProyek ?? User.FindFirst("NamaProyek")?.Value ?? "-",
                TanggalKeluar = hdr.TanggalPemakaian,
                NamaPenerima = hdr.NamaMandorPenerima ?? "-",
                NoRAB = hdr.NoRAB ?? "-",
                TipePemakaianBarang = hdr.TipePemakaian ?? "-",
                Kategori = hdr.Kategori ?? "-",
                Tahap = hdr.Tahap?.ToString() ?? "-",
                Blok = hdr.Blok ?? "-",
                Items = items,
                Keterangan = string.IsNullOrWhiteSpace(hdr.Keterangan)
                    ? $"Pemakaian Barang untuk Proyek {hdr.NamaProyek ?? "-"}"
                    : hdr.Keterangan
            };

            // URL preview untuk QR (pakai HMAC)
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload = $"{id}|{ts}";
            var sig = Sign(payload);
            vm.PreviewUrlForQr = Url.Action("Preview", "PemakaianBarang",
                values: new { id, t = ts, s = sig },
                protocol: Request.Scheme,
                host: Request.Host.Value);

            var doc = new PemakaianBarangDocument(vm);
            var pdf = doc.GeneratePdf();
            var fileName = $"PB_{vm.NomorPB?.Replace('/', '-')}.pdf";
            return (pdf, fileName);
        }

        // ---------- Utils ----------
        private string Sign(string input)
        {
            var secret = _configuration["App:PdfSignSecret"] ?? "CHANGE_ME_SECRET";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static byte[]? TryReadLogoBytes(string path)
        {
            try
            {
                if (System.IO.File.Exists(path))
                    return System.IO.File.ReadAllBytes(path);
            }
            catch { }
            return null;
        }

    }

}

