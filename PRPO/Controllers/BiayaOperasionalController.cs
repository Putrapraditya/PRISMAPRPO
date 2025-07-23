using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Core.Entities;
using static PRPO.Controllers.RABController;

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
            var result = rabHeaders.Select(r => {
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

        [HttpGet("CreateBOP")]
        public IActionResult Create()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var NamaProyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            ViewBag.KodeProyek = kodeProyek;
            ViewBag.NamaProyek = NamaProyek;

            return View();
        }

        [HttpGet("tesnumber")]
        public async Task<IActionResult> tesnumber()
        {
            string documentCode = "BOP";
            var kodeRAB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
            return Json(new { data = kodeRAB });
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
