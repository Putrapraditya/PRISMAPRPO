using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Data;
using PRPO.Helpers;

namespace PRPO.Controllers

{
    [Route("BiayaOperasional")]

    public class BiayaOperasionalController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;

        public BiayaOperasionalController(AppDbContext context, DocumentNumberHelper documentNumberHelper)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
        }
        public IActionResult Index()
        {
            return View();
        }

        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {
            // Ambil semua Id dari Rabs untuk join dengan RabDetails
            var rabHeaders = await _context.Rabs
                .Where(r => r.Status == "APPR")
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    r.Kategori,
                    r.Tahap,
                    r.TipeUnit,
                    r.Total_Unit
                })
                .ToListAsync();

            var rabHdrIds = rabHeaders.Select(r => r.Id).ToList();

            // Hitung total biaya actual dari RabDetails
            var rabDetailTotals = await _context.RabDetails
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid))
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    TotalBiayaActual = g.Sum(x => x.Volume * x.Harga_Satuan_Actual)
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => x.TotalBiayaActual);

            // Gabungkan data header dengan total biaya actual
            var result = rabHeaders.Select(r => new
            {
                Id = r.Id,
                NoRAB = r.NoRAB,
                Kategori = r.Kategori,
                Tahap = r.Tahap,
                TipeUnit = r.TipeUnit,
                Total_Unit = r.Total_Unit,
                TotalBiayaActual = rabDetailTotals.TryGetValue(r.Id, out var total) ? total : 0 // default 0 jika tidak ada detail
            }).ToList();

            return Json(new { data = result });
        }

        [HttpGet("CreateBOP")]
        public IActionResult Create()
        {
            return View();
        }


        //[HttpPost("CreateBOP")]
        //public IActionResult Create( model)
        //{
        //    string documentCode = "BOP";
        //    var kodeRAB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
        //    return View();
        //}


    }
}
