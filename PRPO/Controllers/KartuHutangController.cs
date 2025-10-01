using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.AspNetCore.Mvc;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using Microsoft.AspNetCore.Authorization;
using System.Data;



namespace PRPO.Controllers
{
    [Authorize]
    [Route("[controller]")]
    public class KartuHutangController : Controller
    {

        private readonly AppDbContext _db; 
        public KartuHutangController(AppDbContext db) => _db = db;

        private string GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

        [HttpGet("")]
        public IActionResult Index() => View();

        [HttpGet("GetKategori")]
        public IActionResult GetKategori() => Json(Array.Empty<object>());

        [HttpGet("GetData")]
        public async Task<IActionResult> GetData(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            var targetStatus = string.IsNullOrWhiteSpace(status) ? "APPR" : status;

            var q = _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Vendors)
                .Include(h => h.Details)
                .Where(h => h.Status == targetStatus && h.KodeProyek == GetKodeProyek());

            if (start.HasValue)
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue).Date >= start.Value.Date);
            if (end.HasValue)
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue).Date <= end.Value.Date);

            var poRows = await q
                .Select(h => new
                {
                    VendorId = h.Vendor,
                    VendorName = h.Vendors != null ? h.Vendors.NameVendor : "(Tanpa Vendor)",
                    TotalDetail =
                        h.Details.Sum(d =>
                            (decimal?)(
                                ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                                (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
                            )
                        ) ?? 0m,
                    PPN = h.PPN ?? 0,
                    Ongkir = h.Ongkir ?? 0m
                })
                .ToListAsync();

            var perPO = poRows.Select(h =>
            {
                var ppnHeader = h.PPN > 0 ? (h.TotalDetail * (h.PPN / 100m)) : 0m;
                var nilaiTagihan = h.TotalDetail + ppnHeader + h.Ongkir;
                return new { h.VendorId, h.VendorName, NilaiTagihan = decimal.Round(nilaiTagihan, 2) };
            });

            var grouped = perPO
                .GroupBy(x => new { x.VendorId, x.VendorName })
                .Select(g => new
                {
                    vendorId = g.Key.VendorId,
                    vendorName = g.Key.VendorName,
                    totalPO = g.Count(),
                    totalHutang = g.Sum(x => x.NilaiTagihan),
                    sisaHutang = g.Sum(x => x.NilaiTagihan),
                    status = targetStatus
                })
                .OrderBy(x => x.vendorName)
                .ToList();

            return Json(new { data = grouped });
        }

        [HttpGet("VendorDetail/{vendorId:guid}")]
        public async Task<IActionResult> VendorDetail(Guid vendorId)
        {
            var vendor = await _db.Set<MSVendor>().AsNoTracking().FirstOrDefaultAsync(v => v.Id == vendorId);
            if (vendor == null) return NotFound();

            // Semua PO Approved milik vendor
            var poList = await _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Details)
                .Where(h => h.Vendor == vendorId && h.Status == "APPR")
                .ToListAsync();

            // Total hutang (PO)
            decimal totalHutang = 0m;
            foreach (var h in poList)
            {
                var totalDetail = h.Details.Sum(d =>
                    ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                    (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
                );
                var ppnHeader = (h.PPN ?? 0) > 0 ? totalDetail * ((h.PPN ?? 0) / 100m) : 0m;
                totalHutang += totalDetail + ppnHeader + (h.Ongkir ?? 0m);
            }

            // Total terbayar dari tabel payment
            var totalTerbayar = await _db.Set<TrPOPayment>()
                .AsNoTracking()
                .Where(p => p.VendorId == vendorId)
                .Select(p => (decimal?)p.TotalBayar).SumAsync() ?? 0m;

            var vm = new VendorSummaryVM
            {
                VendorId = vendorId,
                VendorName = vendor.NameVendor,
                BankName = vendor.BankName,
                AccountName = vendor.NameRek,
                AccountNumber = vendor.NoRek,
                TotalPO = poList.Count,
                TotalHutang = totalHutang,
                TotalTerbayar = totalTerbayar,
                TotalSisa = totalHutang - totalTerbayar
            };

            return View("VendorDetail", vm);
        }

        [HttpPost("VendorDetail")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> VendorDetailPost(Guid vendorId) => VendorDetail(vendorId);

        [HttpGet("GetVendorPOs")]
        public async Task<IActionResult> GetVendorPOs(Guid vendorId)
        {
            var payments = _db.Set<TrPOPayment>().AsNoTracking();

            // Ambil header PO + agregasi pembayaran (sum, last date, last method)
            var rowsRaw = await _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Details)
                .Where(h => h.Vendor == vendorId && h.Status == "APPR")
                .OrderBy(h => h.DibuatTanggal)
                .Select(h => new
                {
                    Po = h,
                    Hutang =
                        h.Details.Sum(d =>
                            (decimal?)(
                                ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                                (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
                            )
                        ) ?? 0m,
                    TotalBayar = payments.Where(p => p.PoId == h.Id).Select(p => (decimal?)p.TotalBayar).Sum() ?? 0m,
                    TanggalBayarTerakhir = payments.Where(p => p.PoId == h.Id).Select(p => (DateTime?)p.TanggalBayar).Max(),
                    MetodeTerakhir = payments.Where(p => p.PoId == h.Id)
                                             .OrderByDescending(p => p.TanggalBayar)
                                             .Select(p => p.Metode)
                                             .FirstOrDefault()
                })
                .ToListAsync();

            var today = DateTime.Today;

            var rows = rowsRaw.Select(x =>
            {
                // hitung hutang final per PO: detail + ppn + ongkir
                var ppnHeader = (x.Po.PPN ?? 0) > 0 ? x.Hutang * ((x.Po.PPN ?? 0) / 100m) : 0m;
                var hutangFinal = x.Hutang + ppnHeader + (x.Po.Ongkir ?? 0m);

                var tempo = x.Po.DibuatTanggal.HasValue ? x.Po.DibuatTanggal.Value.AddDays(15) : (DateTime?)null;

                string status;
                if (x.TotalBayar >= hutangFinal && hutangFinal > 0)
                    status = "Paid";
                else if (x.TotalBayar > 0 && x.TotalBayar < hutangFinal)
                    status = (tempo.HasValue && today > tempo.Value.Date) ? "Overdue (Partial)" : "Partial";
                else
                    status = (tempo.HasValue && today > tempo.Value.Date) ? "Overdue" : "Pending";

                return new
                {
                    poId = x.Po.Id,
                    kodePO = x.Po.NoPO ?? "-",
                    tanggalPO = x.Po.DibuatTanggal,
                    tanggalTempo = tempo,
                    hutang = hutangFinal,
                    statusBayar = status,
                    tanggalBayar = x.TanggalBayarTerakhir,
                    totalBayar = x.TotalBayar == 0 ? (decimal?)null : x.TotalBayar,
                    metode = string.IsNullOrEmpty(x.MetodeTerakhir) ? "-" : x.MetodeTerakhir
                };
            }).ToList();

            return Json(new { data = rows });
        }

        [HttpGet("PoDetailModal")]
        public async Task<IActionResult> PoDetailModal(Guid poId)
        {
            var hdr = await _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Vendors)
                .Include(h => h.Details)
                .FirstOrDefaultAsync(h => h.Id == poId);

            if (hdr == null)
                return Content("PO tidak ditemukan.", "text/plain", Encoding.UTF8);

            var items = hdr.Details.Select((d, idx) => new PoDetailItemVM
            {
                No = idx + 1,
                Material = $"MAT-{d.Uraian_Material}", // TODO: join ke master material
                Kuantitas = d.Kuantitas ?? 0,
                Satuan = "PCS",                       // TODO: from lookup
                HargaSatuan = d.HargaSatuanActual ?? 0m,
                TotalHarga = (d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m) * (1m - ((d.Diskon ?? 0) / 100m))
            }).ToList();

            var vm = new PoDetailVM
            {
                PoId = poId,
                KodePO = hdr.NoPO ?? "-",
                VendorName = hdr.Vendors?.NameVendor ?? "-",
                TanggalPO = hdr.DibuatTanggal,
                TotalHargaPO = items.Sum(x => x.TotalHarga),
                Items = items
            };

            return PartialView("_PoDetailModal", vm);
        }

        [HttpGet("PaidModal")]
        public async Task<IActionResult> PaidModal(Guid vendorId, Guid poId)
        {
            var hdr = await _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Vendors)
                .Include(h => h.Details)
                .FirstOrDefaultAsync(h => h.Id == poId && h.Vendor == vendorId);

            if (hdr == null)
                return Content("PO tidak ditemukan.", "text/plain", Encoding.UTF8);

            var hutang = hdr.Details.Sum(d =>
                ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
            );
            var ppnHeader = (hdr.PPN ?? 0) > 0 ? hutang * ((hdr.PPN ?? 0) / 100m) : 0m;
            hutang = hutang + ppnHeader + (hdr.Ongkir ?? 0m);

            // === Tanggal Tempo untuk modal Paid ===
            DateTime? tempo = hdr.DibuatTanggal.HasValue ? hdr.DibuatTanggal.Value.AddDays(15) : (DateTime?)null;

            var vm = new PayFormVM
            {
                VendorId = vendorId,
                PoId = poId,
                VendorName = hdr.Vendors?.NameVendor ?? "-",
                TanggalPO = hdr.DibuatTanggal,
                TanggalTempo = tempo,
                Hutang = hutang,
                TotalBayar = 0m,
                Metode = "Transfer",
                StatusBayar = "Paid"
            };

            return PartialView("_PaidModal", vm);
        }

        [HttpPost("SubmitPayment")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitPayment(PayFormPost req, IFormFile? bukti, [FromServices] IWebHostEnvironment env)
        {
            if (!ModelState.IsValid)
            {
                var errs = ModelState
                    .Where(kv => kv.Value?.Errors?.Count > 0)
                    .Select(kv => $"{kv.Key}: {string.Join("; ", kv.Value!.Errors.Select(e => e.ErrorMessage))}")
                    .ToList();
                return Json(new { success = false, message = "Form tidak valid.", errors = errs });
            }

            try
            {
                var hdr = await _db.Set<TrPOHdr>()
                    .Include(h => h.Details)
                    .FirstOrDefaultAsync(h => h.Id == req.PoId && h.Vendor == req.VendorId);

                if (hdr == null)
                    return Json(new { success = false, message = "PO/Vendor tidak ditemukan." });

                decimal totalDetail = hdr.Details.Sum(d =>
                    ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                    (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
                );
                decimal ppnHeader = (hdr.PPN ?? 0) > 0 ? totalDetail * ((hdr.PPN ?? 0) / 100m) : 0m;
                decimal hutangPO = totalDetail + ppnHeader + (hdr.Ongkir ?? 0m);

                decimal sudahBayar = await _db.Set<TrPOPayment>()
                    .Where(p => p.PoId == req.PoId && p.VendorId == req.VendorId)
                    .Select(p => (decimal?)p.TotalBayar).SumAsync() ?? 0m;

                if (req.TotalBayar <= 0)
                    return Json(new { success = false, message = "Jumlah bayar harus > 0." });

                if (sudahBayar + req.TotalBayar > hutangPO)
                    return Json(new { success = false, message = "Jumlah bayar melebihi sisa hutang." });

                string? buktiPath = null;
                if (bukti != null && bukti.Length > 0)
                {
                    string root = env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    string folder = Path.Combine(root, "uploads", "payments", req.PoId.ToString("N"));
                    Directory.CreateDirectory(folder);

                    string ext = Path.GetExtension(bukti.FileName);
                    string fileNameOnly = Path.GetFileNameWithoutExtension(bukti.FileName);
                    string safeName = MakeSafeFileName(fileNameOnly);
                    string fileName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{safeName}{ext}";
                    string fullPath = Path.Combine(folder, fileName);

                    using (var fs = System.IO.File.Create(fullPath))
                        await bukti.CopyToAsync(fs);

                    buktiPath = $"/uploads/payments/{req.PoId:N}/{fileName}";
                }

                var pay = new TrPOPayment
                {
                    Id = Guid.NewGuid(),
                    PoId = req.PoId,
                    VendorId = req.VendorId,
                    TanggalBayar = req.TanggalBayar ?? DateTime.Today,
                    TotalBayar = req.TotalBayar,
                    Metode = req.Metode ?? "Transfer",
                    StatusBayar = string.IsNullOrWhiteSpace(req.StatusBayar) ? "Paid" : req.StatusBayar,
                    BuktiFilePath = buktiPath,
                    DibuatOleh = User?.Identity?.Name,
                    DibuatTanggal = DateTime.Now
                };

                _db.Set<TrPOPayment>().Add(pay);
                var affected = await _db.SaveChangesAsync();

                if (affected <= 0)
                    return Json(new { success = false, message = "Tidak ada data yang tersimpan (affected rows = 0)." });

                decimal newSudahBayar = sudahBayar + req.TotalBayar;
                decimal sisa = hutangPO - newSudahBayar;
                string keterangan =
                    sisa == 0m ? "Lunas" :
                    newSudahBayar > 0 ? "Partial" : "Pending";

                return Json(new
                {
                    success = true,
                    message = "Pembayaran tersimpan.",
                    data = new
                    {
                        poId = req.PoId,
                        vendorId = req.VendorId,
                        totalHutang = hutangPO,
                        totalTerbayar = newSudahBayar,
                        sisaHutang = sisa,
                        status = keterangan,
                        bukti = buktiPath
                    }
                });
            }
            catch (DbUpdateException ex)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw;         
            }
        }

        private static string MakeSafeFileName(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in name)
                sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.' ? ch : '_');
            var safe = sb.ToString().Trim('_');
            return string.IsNullOrWhiteSpace(safe) ? "file" : (safe.Length <= 80 ? safe : safe[..80]);
        }

        [HttpGet("ExportExcel")]
        public async Task<IActionResult> ExportExcel(Guid vendorId)
        {
            var vendor = await _db.Set<MSVendor>().AsNoTracking().FirstOrDefaultAsync(v => v.Id == vendorId);
            if (vendor == null) return BadRequest("Vendor tidak ditemukan.");

            var pos = await _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Details)
                .Where(h => h.Vendor == vendorId && h.Status == "APPR")
                .OrderBy(h => h.DibuatTanggal)
                .ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add(vendor.NameVendor ?? "Vendor");

            int r = 2;
            ws.Cell(r++, 1).Value = "PT. PRISMA INTI PROPERTINDO";
            ws.Cell(r++, 1).Value = "KARTU HUTANG SUPLIER";
            r++;
            ws.Cell(r, 1).Value = "NAMA SUPPLIER"; ws.Cell(r, 2).Value = vendor.NameVendor; r++;
            ws.Cell(r, 1).Value = "PROYEK"; ws.Cell(r, 2).Value = "-"; r++;
            r++;

            int headerRow = r;
            ws.Cell(headerRow, 1).Value = "PURCHASE ORDER";
            ws.Range(headerRow, 1, headerRow, 8).Merge().Style.Fill.SetBackgroundColor(XLColor.LightGreen);
            ws.Cell(headerRow, 9).Value = "PAYMENT";
            ws.Range(headerRow, 9, headerRow, 11).Merge().Style.Fill.SetBackgroundColor(XLColor.LightGreen);
            ws.Cell(headerRow, 12).Value = "SISA HUTANG";
            ws.Cell(headerRow, 13).Value = "TEMPO";
            ws.Range(headerRow, 12, headerRow, 13).Style.Fill.SetBackgroundColor(XLColor.LightGreen);
            r++;

            ws.Cell(r, 1).Value = "NO";
            ws.Cell(r, 2).Value = "TANGGAL";
            ws.Cell(r, 3).Value = "JENIS BARANG";
            ws.Cell(r, 4).Value = "KUANTITAS";
            ws.Cell(r, 5).Value = "SATUAN";
            ws.Cell(r, 6).Value = "HARGA SATUAN";
            ws.Cell(r, 7).Value = "TOTAL HARGA";
            ws.Cell(r, 8).Value = "";
            ws.Cell(r, 9).Value = "TANGGAL";
            ws.Cell(r, 10).Value = "NILAI";
            ws.Cell(r, 11).Value = "VIA";
            ws.Cell(r, 12).Value = "";
            ws.Cell(r, 13).Value = "TEMPO";
            ws.Row(r).Style.Fill.SetBackgroundColor(XLColor.LightGreen);
            r++;

            decimal grandSisa = 0m;

            foreach (var h in pos)
            {
                // Tempo = DibuatTanggal + 15 hari
                var tempo = h.DibuatTanggal.HasValue ? h.DibuatTanggal.Value.AddDays(15) : (DateTime?)null;

                var items = h.Details.Select(d => new
                {
                    Nama = $"MAT-{d.Uraian_Material}",
                    Qty = d.Kuantitas ?? 0,
                    Satuan = "PCS",
                    Harga = d.HargaSatuanActual ?? 0m,
                    Diskon = d.Diskon ?? 0
                })
                .Select(x => new
                {
                    x.Nama,
                    x.Qty,
                    x.Satuan,
                    x.Harga,
                    Total = x.Qty * x.Harga * (1m - (x.Diskon / 100m))
                })
                .ToList();

                var totalDetail = items.Sum(i => i.Total);
                var ppnHeader = (h.PPN ?? 0) > 0 ? totalDetail * ((h.PPN ?? 0) / 100m) : 0m;
                var hutangPO = totalDetail + ppnHeader + (h.Ongkir ?? 0m);

                decimal totalBayarPO = 0m; // TODO: ambil dari tabel pembayaran
                decimal sisaPO = hutangPO - totalBayarPO;
                grandSisa += sisaPO;

                foreach (var it in items)
                {
                    ws.Cell(r, 1).Value = $"PO{h.NoPO ?? ""}";
                    ws.Cell(r, 2).Value = h.DibuatTanggal?.ToString("dd MMM yyyy", new CultureInfo("id-ID"));
                    ws.Cell(r, 3).Value = it.Nama;
                    ws.Cell(r, 4).Value = it.Qty;
                    ws.Cell(r, 5).Value = it.Satuan;
                    ws.Cell(r, 6).Value = it.Harga;
                    ws.Cell(r, 7).Value = it.Total;

                    // Payment (placeholder)
                    ws.Cell(r, 9).Value = "";
                    ws.Cell(r, 10).Value = "";
                    ws.Cell(r, 11).Value = "";

                    ws.Cell(r, 12).Value = sisaPO;
                    ws.Cell(r, 13).Value = tempo?.ToString("dd MMM yyyy", new CultureInfo("id-ID")) ?? "-";
                    r++;
                }
                r++; // spacer
            }

            ws.Cell(r, 1).Value = "SISA HUTANG";
            ws.Range(r, 1, r, 11).Merge();
            ws.Cell(r, 12).Value = grandSisa;
            ws.Range(r, 1, r, 13).Style.Fill.SetBackgroundColor(XLColor.Yellow);
            ws.Range(headerRow, 1, r, 13).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            ws.Range(headerRow, 1, r, 13).Style.Border.InsideBorder = XLBorderStyleValues.Hair;

            ws.Columns(6, 7).Style.NumberFormat.Format = "\"Rp\" #,##0";
            ws.Column(12).Style.NumberFormat.Format = "\"Rp\" #,##0";
            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            stream.Position = 0;

            var fname = $"KartuHutang_{(vendor.NameVendor ?? "Vendor").Replace(" ", "_")}_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fname);
        }

        [HttpPost("ExportExcel")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ExportExcelPost(Guid vendorId) => ExportExcel(vendorId);

        [HttpGet("ExportCsv")]
        public async Task<IActionResult> ExportCsv(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            var targetStatus = string.IsNullOrWhiteSpace(status) ? "APPR" : status;

            var q = _db.Set<TrPOHdr>()
                .AsNoTracking()
                .Include(h => h.Vendors)
                .Include(h => h.Details)
                .Where(h => h.Status == targetStatus);

            if (start.HasValue)
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue).Date >= start.Value.Date);
            if (end.HasValue)
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue).Date <= end.Value.Date);

            var poRows = await q
                .Select(h => new
                {
                    VendorName = h.Vendors != null ? h.Vendors.NameVendor : "(Tanpa Vendor)",
                    TotalDetail =
                        h.Details.Sum(d =>
                            (decimal?)(
                                ((decimal)(d.Kuantitas ?? 0) * (d.HargaSatuanActual ?? 0m)) *
                                (1m - (((decimal)(d.Diskon ?? 0)) / 100m))
                            )
                        ) ?? 0m,
                    PPN = h.PPN ?? 0,
                    Ongkir = h.Ongkir ?? 0m
                })
                .ToListAsync();

            var perPO = poRows.Select(h =>
            {
                var ppnHeader = h.PPN > 0 ? (h.TotalDetail * (h.PPN / 100m)) : 0m;
                var nilaiTagihan = h.TotalDetail + ppnHeader + h.Ongkir;
                return new { h.VendorName, NilaiTagihan = decimal.Round(nilaiTagihan, 2) };
            });

            var grouped = perPO
                .GroupBy(x => x.VendorName)
                .Select(g => new
                {
                    VendorName = g.Key,
                    TotalPO = g.Count(),
                    TotalHutang = g.Sum(x => x.NilaiTagihan),
                    SisaHutang = g.Sum(x => x.NilaiTagihan),
                    Status = targetStatus
                })
                .OrderBy(x => x.VendorName)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine("Vendor,Total PO,Total Hutang,Sisa Hutang,Status");
            foreach (var row in grouped)
            {
                var totalHutangStr = row.TotalHutang.ToString("N2", new CultureInfo("id-ID"));
                var sisaStr = row.SisaHutang.ToString("N2", new CultureInfo("id-ID"));
                sb.AppendLine($"{EscapeCsv(row.VendorName)},{row.TotalPO},{EscapeCsv(totalHutangStr)},{EscapeCsv(sisaStr)},{row.Status}");
            }

            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "text/csv", $"kartu-hutang-{DateTime.Now:yyyyMMddHHmmss}.csv");
        }

        [HttpPost("ExportCsv")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ExportCsvPost(DateTime? start, DateTime? end, string? kategori, string? status)
            => ExportCsv(start, end, kategori, status);

        private static string EscapeCsv(string? s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n'))
                return $"\"{s.Replace("\"", "\"\"")}\"";
            return s;
        }
    }

    public class VendorSummaryVM
    {
        public Guid VendorId { get; set; }
        public string? VendorName { get; set; }
        public string? BankName { get; set; }
        public string? AccountName { get; set; }
        public string? AccountNumber { get; set; }
        public int TotalPO { get; set; }
        public decimal TotalHutang { get; set; }
        public decimal TotalTerbayar { get; set; }
        public decimal TotalSisa { get; set; }
    }

    public class PoDetailVM
    {
        public Guid PoId { get; set; }
        public string KodePO { get; set; } = "-";
        public string VendorName { get; set; } = "-";
        public DateTime? TanggalPO { get; set; }
        public decimal TotalHargaPO { get; set; }
        public List<PoDetailItemVM> Items { get; set; } = new();
    }

    public class PoDetailItemVM
    {
        public int No { get; set; }
        public string Material { get; set; } = "-";
        public int Kuantitas { get; set; }
        public string Satuan { get; set; } = "-";
        public decimal HargaSatuan { get; set; }
        public decimal TotalHarga { get; set; }
    }

    public class PayFormVM
    {
        public Guid VendorId { get; set; }
        public Guid PoId { get; set; }
        public string VendorName { get; set; } = "-";
        public DateTime? TanggalPO { get; set; }
        public DateTime? TanggalTempo { get; set; }   // diisi dari DibuatTanggal + 15
        public decimal Hutang { get; set; }
        public decimal TotalBayar { get; set; }
        public string Metode { get; set; } = "Transfer";
        public string StatusBayar { get; set; } = "Paid";
    }

    public class PayFormPost
    {
        public Guid VendorId { get; set; }
        public Guid PoId { get; set; }
        public DateTime? TanggalBayar { get; set; }
        public decimal TotalBayar { get; set; }
        public string Metode { get; set; } = "";
        public string StatusBayar { get; set; } = "Paid";
    }
}
