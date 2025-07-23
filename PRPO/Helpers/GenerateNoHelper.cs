using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PRPO.Helpers
{
    public class DocumentNumberHelper
    {
        private readonly IConfiguration _configuration;
        private readonly AppDbContext _context;

        public DocumentNumberHelper(IConfiguration configuration, AppDbContext context)
        {
            _configuration = configuration;
            _context = context;
        }

        public async Task<string> GenerateAndUpdateDocumentNumberAsync(
     string kodeDokumen,
     string kodePerusahaan = null,
     DateTime? tanggal = null,
     string kodeDivisi = null,
     string kodeCabang = null)
        {
            if (string.IsNullOrEmpty(kodeDokumen))
            {
                throw new ArgumentException("Parameter 'kodeDokumen' wajib diisi");
            }

            var effectiveDate = tanggal ?? DateTime.Now;
            var bulanRomawi = ConvertToRoman(effectiveDate.Month);

            // Ambil setting dokumen
            var dokumenQuery = _context.MsDokumens.AsQueryable()
                .Where(x => x.KodeDokumen == kodeDokumen);

            if (!string.IsNullOrEmpty(kodePerusahaan))
            {
                dokumenQuery = dokumenQuery.Where(x => x.KodePerusahaan == kodePerusahaan);
            }

            var dokumen = await dokumenQuery.FirstOrDefaultAsync();

            if (dokumen == null)
            {
                throw new Exception($"Setting dokumen {kodeDokumen} tidak ditemukan");
            }

            // Tentukan periode
            var periode = await GetPeriodeAsync(effectiveDate, dokumen.ResetBy);

            // Gunakan nilai default jika parameter kosong
            var finalKodeCabang = string.IsNullOrEmpty(kodeCabang) ? dokumen.KodeCabang : kodeCabang;
            var finalKodeDivisi = string.IsNullOrEmpty(kodeDivisi) ? dokumen.KodeDivisi : kodeDivisi;
            var finalKodePerusahaan = string.IsNullOrEmpty(kodePerusahaan) ? dokumen.KodePerusahaan : kodePerusahaan;

            // Cari nomor urut terakhir
            var lastNoUrutQuery = _context.MsDokumenDetails.AsQueryable()
                .Where(x => x.KodeDokumen == kodeDokumen && x.Periode == periode);

            if (!string.IsNullOrEmpty(finalKodePerusahaan))
            {
                lastNoUrutQuery = lastNoUrutQuery.Where(x => x.KodePerusahaan == finalKodePerusahaan);
            }

            if (!string.IsNullOrEmpty(finalKodeDivisi))
            {
                lastNoUrutQuery = lastNoUrutQuery.Where(x => x.KodeDivisi == finalKodeDivisi);
            }

            var lastNoUrut = await lastNoUrutQuery.MaxAsync(x => (int?)x.NoUrut) ?? 0;
            var noUrut = lastNoUrut + 1;

            // Cek apakah sudah ada entri dengan kombinasi yang sama
            var existingEntry = await _context.MsDokumenDetails
                .Where(x =>
                    x.KodeDokumen == kodeDokumen &&
                    x.KodePerusahaan == finalKodePerusahaan &&
                    x.KodeCabang == finalKodeCabang &&
                    x.KodeDivisi == finalKodeDivisi &&
                    x.Periode == periode)
                .FirstOrDefaultAsync();

            if (existingEntry != null)
            {
                // Update NoUrut jika sudah ada
                existingEntry.NoUrut = noUrut;
                _context.MsDokumenDetails.Update(existingEntry);
            }
            else
            {
                // Tambahkan entri baru jika belum ada
                var newDocDetail = new MsDokumenDetail
                {
                    KodeDokumen = kodeDokumen,
                    KodePerusahaan = finalKodePerusahaan,
                    KodeCabang = finalKodeCabang,
                    KodeDivisi = finalKodeDivisi,
                    Periode = periode,
                    NoUrut = noUrut
                };

                _context.MsDokumenDetails.Add(newDocDetail);
            }

            await _context.SaveChangesAsync();

            // Format nomor dokumen
            var formatKey = $"DocumentFormats:{kodeDokumen}";
            var format = _configuration[formatKey];

            if (string.IsNullOrEmpty(format))
            {
                throw new Exception($"Format dokumen untuk {kodeDokumen} tidak ditemukan");
            }

            var replacements = new Dictionary<string, string>
            {
                ["{NoUrut}"] = format.Contains("{NoUrut}") ? noUrut.ToString().PadLeft(dokumen.PanjangNo ?? 3, '0') : "",
                ["{Prefix}"] = format.Contains("{Prefix}") ? dokumen.Prefix : "",
                ["{BulanRomawi}"] = format.Contains("{BulanRomawi}") ? bulanRomawi : "",
                ["{Periode}"] = format.Contains("{Periode}") ? periode : "",
                ["{Suffix}"] = format.Contains("{Suffix}") ? dokumen.Suffix : "",
                ["{Cabang}"] = format.Contains("{Cabang}") ? finalKodeCabang : "",
                ["{Divisi}"] = format.Contains("{Divisi}") ? finalKodeDivisi : ""
            };

            foreach (var key in replacements.Keys)
            {
                if (format.Contains(key))
                {
                    format = format.Replace(key, replacements[key]);
                }
            }

            return format;
        }

        private async Task<string> GetPeriodeAsync(DateTime tanggal, string resetBy)
        {
            resetBy = resetBy.ToLower();

            return resetBy switch
            {
                "tahun" => tanggal.Year.ToString(),
                "bulan" => $"{tanggal.Year}{tanggal.Month:D2}",
                _ => throw new Exception("Nilai ResetBy tidak valid")
            };
        }

        private string ConvertToRoman(int month)
        {
            string[] romanNumerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };

            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month), "Bulan harus antara 1-12");
            }

            return romanNumerals[month - 1];
        }

        public async Task UpdateMsDokumenDtlAsync(
            string kodeDokumen,
            string periode,
            int noUrut, // Changed to non-nullable int to match entity
            string kodePerusahaan = null,
            string kodeCabang = null,
            string kodeDivisi = null)
        {
            var existingDoc = await _context.MsDokumenDetails
                .Where(x => x.KodeDokumen == kodeDokumen && x.Periode == periode)
                .FirstOrDefaultAsync();

            if (existingDoc != null)
            {
                // Update existing
                existingDoc.NoUrut = noUrut;
                existingDoc.KodeCabang = kodeCabang ?? existingDoc.KodeCabang;
                existingDoc.KodeDivisi = kodeDivisi ?? existingDoc.KodeDivisi;
            }
            else
            {
                // Insert new
                var newDocDetail = new MsDokumenDetail
                {
                    KodeDokumen = kodeDokumen,
                    KodePerusahaan = kodePerusahaan ?? string.Empty,
                    KodeCabang = kodeCabang ?? string.Empty,
                    KodeDivisi = kodeDivisi ?? string.Empty,
                    Periode = periode,
                    NoUrut = noUrut
                };

                _context.MsDokumenDetails.Add(newDocDetail);
            }

            await _context.SaveChangesAsync();
        }
    }
}