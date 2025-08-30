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
                .Where(x => x.Kode == "IPRDGR")
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        [HttpGet("getdatapblist")]
        public async Task<IActionResult> GetList([FromQuery] string? start, [FromQuery] string? end, [FromQuery] Guid? kategoriId, [FromQuery] string? status )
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

            var query =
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
                    id = h.Id,
                    status = h.Status,
                    noPB = h.NoPB,
                    noRAB = r != null ? r.NoRAB : "-",
                    tanggalPemakaian = h.TanggalPemakaian.ToString("yyyy-MM-dd"),
                    penerima = h.NamaMandorPenerima,
                    tahap = h.Tahap,
                    tipePB = h.TipePemakaian,
                    blok = lb != null ? lb.DisplayLookup : "-",
                    kategori = lk != null ? lk.DisplayLookup : "-",
                    userInput = h.DibuatOleh,
                    timeInput = h.DibuatTanggal.ToString("yyyy-MM-dd HH:mm"),
                    userEdit = h.DiubahOleh,
                    timeEdit = h.DiubahTanggal != null ? h.DiubahTanggal.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    userApprove = h.NamaApproval,
                    timeApprove = h.WaktuApproval != null ? h.WaktuApproval.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    userRevision = h.NamaRevision,
                    timeRevision = h.WaktuRevision != null ? h.WaktuRevision.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    ketRevision = h.KeteranganRevision,
                    userDecline = h.NamaReject,
                    timeDecline = h.WaktuReject != null ? h.WaktuReject.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    ketDecline = h.KeteranganReject
                };

            var data = await query.ToListAsync();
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
            var kodeProyek = User.FindFirst("KodeProyek")?.Value ?? "DEFAULT";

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
            ViewBag.NamaMandorPenerima = data.NamaMandorPenerima;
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
            var rows = await (
                from rd in _context.RabDetails
                where rd.Rabhdrid == id
                      && rd.Uraian_material != null
                      && rd.Jenis == "PO"
                // ⬇️ UBAH: akumulasi kuantitas dari TrPODtls (bukan trPRDtls)
                let totalPO = _context.TrPODtls
                    .Where(po => po.Uraian_Material == rd.Id)
                    .Sum(po => (decimal?)po.Kuantitas) ?? 0m

                // sisa = volume RAB - total di PO
                where totalPO < ((decimal?)rd.Volume ?? 0m)
                select new
                {
                    RabDetailId = rd.Id,
                    UraianMaterialId = rd.Uraian_material!.Value,
                    JenisMaterial = rd.tipe_material,
                    HargaSatuan = rd.Harga_Satuan,
                    Kuantitas = ((decimal?)rd.Volume ?? 0m) - totalPO
                }
            ).ToListAsync();

            var result = rows.SelectMany(x => x.JenisMaterial switch
            {
                "Ops" => _context.MsSewas.Where(ms => ms.Id == x.UraianMaterialId).Select(ms => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = ms.kodeItem,
                    NamaBarang = ms.namaItem,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == ms.GroupId && l.Kode == "SPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == ms.SatuanId && l.Kode == "SSTUAN").Select(l => l.DisplayLookup).FirstOrDefault(),
                    TipeDisplay = "-",
                    MerkDisplay = "-",
                    Kuantitas = x.Kuantitas,
                    HargaSatuan = ms.HargaSatuan
                }),
                "Bahan" => _context.MSInfrastrukturs.Where(mi => mi.Id == x.UraianMaterialId).Select(mi => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = mi.KodeBarang,
                    NamaBarang = mi.NamaBarang,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN").Select(l => l.DisplayLookup).FirstOrDefault(),
                    TipeDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI").Select(l => l.DisplayLookup).FirstOrDefault(),
                    MerkDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    Kuantitas = x.Kuantitas,
                    HargaSatuan = mi.HargaSatuan
                }),
                "Upah" => _context.MsUpahs.Where(mu => mu.Id == x.UraianMaterialId).Select(mu => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = mu.KodePekerjaan,
                    NamaBarang = mu.NamaPekerjaan,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mu.GroupId && l.Kode == "UPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mu.SatuanId && l.Kode == "USTRAN").Select(l => l.DisplayLookup).FirstOrDefault(),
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
                    aksi = "",
                    uraianMaterial = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    kuantitas = d.Kuantitas,
                    tipe = t != null ? t.DisplayLookup : "",
                    grup = g != null ? g.DisplayLookup : "",


                };

            var list = await q.ToListAsync();
            return Json(new { data = list });
        }

        [HttpDelete("delete-detail/{id:guid}")]
        [ValidateAntiForgeryToken] 
        public async Task<IActionResult> DeleteDetail(Guid id)
        {
            try
            {
                var row = await _context.TrPemakaianBarangDtls
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (row == null)
                    return NotFound(new { ok = false, message = "Detail tidak ditemukan." });

                _context.TrPemakaianBarangDtls.Remove(row);
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    ok = true,
                    message = "Detail berhasil dihapus.",
                    type = "success"
                });
            }
            catch (DbUpdateException ex)
            {
                // Biasanya terjadi karena FK/constraint
                return BadRequest(new
                {
                    ok = false,
                    message = "Tidak dapat menghapus data karena masih dipakai (constraint).",
                    detail = ex.GetBaseException().Message
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    ok = false,
                    message = "Terjadi kesalahan saat menghapus data.",
                    detail = ex.Message
                });
            }
        }

        [HttpPost("savedetail/{d}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> savedetail([FromRoute] Guid d, [FromForm] AddDetailRequest req)
        {
            if (d == Guid.Empty)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "PBHdrId tidak valid.");
                return RedirectToAction(nameof(Index));
            }
            if (req.MaterialId == Guid.Empty)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Material belum dipilih.");
                return RedirectToAction(nameof(Index));
            }
            if (req.Kuantitas <= 0)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Kuantitas harus > 0.");
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var hdr = await _context.TrPemakaianBarangHdrs
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == d);

                if (hdr == null)
                {
                    NotificationHelper.SetNotification(TempData, "error", "error", "PB Header tidak ditemukan.");
                    return RedirectToAction(nameof(Index));
                }

                if (!string.Equals(hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                {
                    NotificationHelper.SetNotification(TempData, "warning", "warning", $"Tidak bisa menambah detail, status PB = {hdr.Status}");
                    return RedirectToAction(nameof(Index));
                }

                var entity = new TrPemakaianBarangDtl
                {
                    Id = Guid.NewGuid(),
                    PBHdrId = d,
                    MaterialId = req.MaterialId,
                    Kuantitas = req.Kuantitas
                };

                _context.TrPemakaianBarangDtls.Add(entity);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "success", "Detail berhasil ditambahkan.");
                return RedirectToAction(nameof(Index), new { id = d });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                NotificationHelper.SetNotification(TempData, "error", "error", "Terjadi kesalahan internal.");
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
            ViewBag.NamaMandorPenerima = data.NamaMandorPenerima;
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
        public async Task<IActionResult> GetListappr([FromQuery] string? start,[FromQuery] string? end,[FromQuery] Guid? kategoriId,[FromQuery] string? status)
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

            // Base query
            var q = _context.TrPemakaianBarangHdrs
                .AsNoTracking()
                .AsQueryable();

            // Default filter KodeProyek (wajib)
            if (!string.IsNullOrEmpty(kodeProyek))
                q = q.Where(h => h.KodeProyek == kodeProyek);

            // Default filter Status = SMBT
            q = q.Where(h => h.Status == "SMBT");

            // Filter periode
            if (startDate.HasValue)
                q = q.Where(h => h.TanggalPemakaian >= startDate.Value);

            if (endDate.HasValue)
            {
                var endExclusive = endDate.Value.AddDays(1);
                q = q.Where(h => h.TanggalPemakaian < endExclusive);
            }

            // Filter kategori
            if (kategoriId.HasValue && kategoriId.Value != Guid.Empty)
                q = q.Where(h => h.KategoriId == kategoriId.Value);

            // Kalau mau override status selain SMBT (misalnya query string isi "APPR")
            if (!string.IsNullOrWhiteSpace(status) && status != "SMBT")
                q = q.Where(h => h.Status == status);

            var query =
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
                    id = h.Id,
                    status = h.Status,
                    noPB = h.NoPB,
                    noRAB = r != null ? r.NoRAB : "-",
                    tanggalPemakaian = h.TanggalPemakaian.ToString("yyyy-MM-dd"),
                    penerima = h.NamaMandorPenerima,
                    tahap = h.Tahap,
                    tipePB = h.TipePemakaian,
                    blok = lb != null ? lb.DisplayLookup : "-",
                    kategori = lk != null ? lk.DisplayLookup : "-",
                    userInput = h.DibuatOleh,
                    timeInput = h.DibuatTanggal.ToString("yyyy-MM-dd HH:mm"),
                    userEdit = h.DiubahOleh,
                    timeEdit = h.DiubahTanggal != null ? h.DiubahTanggal.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    userApprove = h.NamaApproval,
                    timeApprove = h.WaktuApproval != null ? h.WaktuApproval.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    userRevision = h.NamaRevision,
                    timeRevision = h.WaktuRevision != null ? h.WaktuRevision.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    ketRevision = h.KeteranganRevision,
                    userDecline = h.NamaReject,
                    timeDecline = h.WaktuReject != null ? h.WaktuReject.Value.ToString("yyyy-MM-dd HH:mm") : null,
                    ketDecline = h.KeteranganReject
                };

            var data = await query.ToListAsync();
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
            ViewBag.NamaMandorPenerima = data.NamaMandorPenerima;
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

            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
            {
                NotificationHelper.SetNotification(TempData, "error", "error!", "PIN salah");
                return RedirectToAction("Approval", "pemakaianBarang");
            }

            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            var pr = await _context.TrPemakaianBarangHdrs.FindAsync(Guid.Parse(req.ItemId));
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

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return Json(new { success = true, redirectUrl = Url.Action("Approval") });
        }


    }

}

