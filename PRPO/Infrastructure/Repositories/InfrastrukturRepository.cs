
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using PRPO.Helpers;
using PRPO.Middlewares;

namespace PRPO.Infrastructure.Repositories
{
    public class InfrastrukturRepository : IInfrastrukturRepository
    {
        private readonly AppDbContext _context;
        private readonly ErrorHandlerMiddleware _errorHandler;

        public InfrastrukturRepository(AppDbContext context, ErrorHandlerMiddleware errorHandler)
        {
            _context = context;
            _errorHandler = errorHandler;
        }



     #region Barang
        public async Task<List<SelectListItem>> GetGroupsAsync()
        {
            return await _context.LookupDetails
                .Where(x => x.Kode == "IPRDGR")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        public async Task<List<SelectListItem>> GetUnitsAsync()
        {
            return await _context.LookupDetails
                .Where(x => x.Kode == "ISTUAN")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        public async Task<List<SelectListItem>> GetTipeAsync()
        {
            return await _context.LookupDetails
                .Where(x => x.Kode == "TPRDTI")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        public async Task<List<SelectListItem>> GetMerkAsync()
        {
            return await _context.LookupDetails
                .Where(x => x.Kode == "IPRDMR")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();
        }

        public async Task<string> GenerateNextKodeBarangAsync()
        {
            try
            {
                var lastRecord = await _context.MSInfrastrukturs
                    .OrderByDescending(x => x.WaktuDibuat)
                    .FirstOrDefaultAsync();

                if (lastRecord == null) return "I00001";

                int nextNumber = 1;
                if (lastRecord.KodeBarang.StartsWith("I") &&
                    int.TryParse(lastRecord.KodeBarang.Substring(1), out int lastCode))
                {
                    nextNumber = lastCode + 1;
                }

                return "I" + nextNumber.ToString("D5");
            }
            catch
            {
                return "NotFound";
            }
        }

        public async Task<bool> CreateBarangAsync(MSInfrastruktur barang, IFormFile gambarFile, string wwwRootPath, string user)
        {
            barang.Id = Guid.NewGuid();
            barang.IsActive = true;
            barang.WaktuDibuat = DateTime.Now;
            barang.DibuatOleh = user;
            //barang.KodeProyek = kodeproyek;
            barang.KodeBarang = await GenerateNextKodeBarangAsync();

            int groupNumber = ExtractNumber(barang.GroupId);
            int pekerjaanNumber = ExtractNumber(barang.KodeBarang);
            barang.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

            if (gambarFile != null && gambarFile.Length > 0)
            {
                var result = await FileUploadHelper.UploadFileAsync(gambarFile, wwwRootPath, "uploads/Infrastruktur");
                if (result.Success)
                {
                    barang.gambarInfrastruktur = result.FilePath;
                }
            }

            await _context.MSInfrastrukturs.AddAsync(barang);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<MSInfrastruktur?> GetBarangByKodeAsync(string kode)
        {
            return await _context.MSInfrastrukturs.FirstOrDefaultAsync(p => p.KodeBarang == kode);
        }

        public async Task<bool> UpdateBarangAsync(MSInfrastruktur model, IFormFile? gambarFile, string wwwRootPath, string user)
        {
            var existing = await _context.MSInfrastrukturs.FindAsync(model.Id);
            if (existing == null) return false;

            existing.NamaBarang = model.NamaBarang;
            existing.GroupId = model.GroupId;
            existing.TipeId = model.TipeId;
            existing.MerkId = model.MerkId;
            existing.SatuanId = model.SatuanId;
            existing.HargaSatuan = model.HargaSatuan;
            existing.Jenis = model.Jenis;
            int groupNumber = ExtractNumber(model.GroupId);
            int pekerjaanNumber = ExtractNumber(model.KodeBarang);
            existing.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

            if (gambarFile != null && gambarFile.Length > 0)
            {
                if (!string.IsNullOrEmpty(existing.gambarInfrastruktur))
                {
                    var oldPath = Path.Combine(wwwRootPath, existing.gambarInfrastruktur.TrimStart('/'));
                    if (System.IO.File.Exists(oldPath)) System.IO.File.Delete(oldPath);
                }

                var result = await FileUploadHelper.UploadFileAsync(gambarFile, wwwRootPath, "uploads/Infrastruktur");
                if (result.Success)
                {
                    existing.gambarInfrastruktur = result.FilePath;
                }
            }

            existing.DiubahOleh = user;
            existing.WaktuDiubah = DateTime.Now;

            _context.MSInfrastrukturs.Update(existing);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<(bool Success, string Message)> UpdateStatusBarangAsync(Guid id, bool isActive)
        {
            var barang = await _context.MSInfrastrukturs.FirstOrDefaultAsync(x => x.Id == id);
            if (barang == null)
                return (false, "Data tidak ditemukan.");

            barang.IsActive = !isActive;
            barang.WaktuDiubah = DateTime.Now;
            _context.MSInfrastrukturs.Update(barang);
            await _context.SaveChangesAsync();

            return (true, "Status berhasil diperbarui.");
        }

        public async Task<object> GetAllBarangDetailsAsync()
        {
            return await _context.MSInfrastrukturs
                .Select(x => new
                {
                    Id = x.Id,
                    kode = x.KodeBarang,
                    kodeCoa = x.KodeCoa,
                    NamaBarang = x.NamaBarang,
                    groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.GroupId && l.Kode == "IPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    TipeDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.TipeId && l.Kode == "TPRDTI")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    merkDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.MerkId && l.Kode == "IPRDMR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.SatuanId && l.Kode == "ISTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),
                    HargaSatuan = x.HargaSatuan,
                    isActive = x.IsActive,

                    // === kolom baru: stok (saldo akhir terakhir) ===
                    Stok = _context.MSInfrastruktursaldos
                        .Where(s => s.MsInfraId == x.Id)
                        .OrderByDescending(s => s.WaktuPerubahan)
                        .ThenByDescending(s => s.Id)
                        .Select(s => s.SaldoAkhir)
                        .FirstOrDefault() ?? 0
                })
                .ToListAsync();
        }

        private int ExtractNumber(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return 0;

            var digitsOnly = new string(input.Where(char.IsDigit).ToArray());

            if (int.TryParse(digitsOnly, out int result))
                return result;

            return 0;
        }
        #endregion

     

    }
}