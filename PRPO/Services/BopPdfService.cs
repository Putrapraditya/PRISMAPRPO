using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PRPO.Services
{
    public interface IBopPdfService
    {
        byte[] Generate(BOPPdfViewModel vm);
    }

    public class BopPdfService : IBopPdfService
    {
        private readonly IWebHostEnvironment _env;
        private readonly CultureInfo _id = new("id-ID");

        public BopPdfService(IWebHostEnvironment env)
        {
            _env = env;
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public byte[] Generate(BOPPdfViewModel vm)
        {
            // ---- Helpers ----
            byte[]? LoadImage(string? path)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(path)) return null;
                    var full = Path.IsPathRooted(path)
                        ? path
                        : Path.Combine(_env.ContentRootPath, path);
                    if (!File.Exists(full)) return null;
                    var bytes = File.ReadAllBytes(full);
                    return (bytes?.Length ?? 0) > 0 ? bytes : null;
                }
                catch { return null; }
            }

            // Generate QR as PNG bytes (no System.Drawing)
            byte[] GenerateQr(string payload, int pixelsPerModule = 5)
            {
                using var gen = new QRCodeGenerator();
                var data = gen.CreateQrCode(payload ?? "-", QRCodeGenerator.ECCLevel.Q);
                var png = new PngByteQRCode(data);
                return png.GetGraphic(pixelsPerModule);
            }

            string DateId(DateTime d) => d.ToString("dd MMM yyyy", _id);

            // Load logo; QR will be generated from data (not file)
            var logo = LoadImage(vm.LogoPath);
            var qrBytes = vm.QRcodeBytes ?? LoadImage(vm.QRcode);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(30);
                    page.DefaultTextStyle(t => t.FontSize(10));

                    // ============ HEADER ============
                    page.Header().Column(col =>
                    {
                        col.Item().Row(row =>
                        {
                            // Logo ATAS, teks DI BAWAH logo (tidak ada "PRISMA PROPERTIES", sesuai permintaan)
                            row.RelativeItem().Column(c2 =>
                            {
                                c2.Item()
                                  .Width(160).Height(80)
                                  .Padding(1)
                                  .AlignCenter().AlignMiddle()
                                  .Element(e =>
                                  {
                                      if (logo != null && logo.Length > 0)
                                          e.Image(logo).FitArea();
                                      else
                                          e.Text("LOGO").SemiBold().FontSize(10);
                                  });

                                c2.Item().PaddingTop(5)
                                  .Text("BIAYA OPERASIONAL")
                                  .FontColor(Colors.Blue.Medium).Bold().FontSize(14)
                                  .AlignLeft();

                                c2.Item().Text($"No. {vm.NomorBOP}")
                                  .FontColor(Colors.Blue.Medium).Bold().AlignLeft();
                            });
                        });

                        col.Item().PaddingTop(8).LineHorizontal(0.5f);
                    });

                    // ============ BODY ============
                    page.Content().Column(col =>
                    {
                        // ---- Row 1: Kiri BORDER, Kanan TANPA border ----
                        col.Item().PaddingTop(8).Row(row =>
                        {
                            const int LabelWidth = 110;  // lebar label tetap biar sejajar
                            const int SepWidth = 8;    // lebar ":" tetap

                            // helper field 1 baris
                            static void Field(IContainer parent, string label, string? value, int labelW, int sepW)
                            {
                                parent.Row(r =>
                                {
                                    r.ConstantItem(labelW)
                                     .AlignLeft()
                                     .Text(label).SemiBold();

                                    r.ConstantItem(sepW)
                                     .AlignCenter()
                                     .Text(":");

                                    r.RelativeItem()
                                     .Text(value ?? "-");
                                });
                            }

                            // KIRI: ada border
                            row.RelativeItem().Border(0.5f).Padding(8).Column(c =>
                            {
                                Field(c.Item(), "Nama Proyek", vm.NamaProyek, LabelWidth, SepWidth);
                                Field(c.Item(), "BOP Kategori", vm.KategoriBOP, LabelWidth, SepWidth);
                                Field(c.Item(), "RAB No", vm.NomorRAB, LabelWidth, SepWidth);
                            });

                            // KANAN: tanpa border
                            row.RelativeItem().Padding(8).Column(c =>
                            {
                                Field(c.Item(), "Tanggal", DateId(vm.Tanggal), LabelWidth, SepWidth);
                                Field(c.Item(), "Site Manager (SM)", vm.Sitemanager, LabelWidth, SepWidth);
                                Field(c.Item(), "No. Rek SM", vm.NorekSM, LabelWidth, SepWidth);
                                Field(c.Item(), "Bank Code", vm.BankCode, LabelWidth, SepWidth);
                                Field(c.Item(), "Bank Name", vm.BankName, LabelWidth, SepWidth);
                            });
                        });

                        // --- ROW 2: satu border; kiri-kanan, lalu "Uraian Pekerjaan" full width ---
                        col.Item().PaddingTop(8).Border(0.5f).Padding(8).Column(c =>
                        {
                            const int LabelW = 100;   // lebar label tetap
                            const int SepW = 8;     // lebar ":" tetap

                            // helper baris field (label : value)
                            static void Field(IContainer parent, string label, string? value, int labelW, int sepW)
                            {
                                parent.Row(r =>
                                {
                                    r.ConstantItem(labelW).AlignLeft().Text(label).SemiBold(); // judul di kiri
                                    r.ConstantItem(sepW).AlignCenter().Text(":");              // titik dua
                                    r.RelativeItem().Text(value ?? "-");                       // nilai (wrap otomatis)
                                });
                            }

                            // Baris atas: 2 sisi
                            c.Item().Row(r =>
                            {
                                // Kiri: Tipe RAB, Kategori RAB
                                r.RelativeItem().Column(left =>
                                {
                                    Field(left.Item(), "Tipe RAB", vm.TipeRAB, LabelW, SepW);
                                    Field(left.Item(), "Kategori RAB", vm.KategoriRab, LabelW, SepW);
                                });

                                // Kanan: Tahap, Tipe Unit
                                r.RelativeItem().Column(right =>
                                {
                                    Field(right.Item(), "Tahap", vm.Tahap, LabelW, SepW);
                                    Field(right.Item(), "Tipe Unit", vm.TipeUnit, LabelW, SepW);
                                });
                            });

                            // Full width: Uraian Pekerjaan (nilai bisa panjang)
                            c.Item().PaddingTop(6).Element(e =>
                            {
                                Field(e, "Uraian Pekerjaan", vm.UraianPekerjaan, LabelW, SepW);
                            });
                        });
                        // ---- Row 3: Tabel TANPA prefix "Rp", tetap format Indonesia ----
                        col.Item().PaddingTop(10).Element(container2 =>
                        {
                            container2.Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.ConstantColumn(22);      // No
                                    cols.RelativeColumn(1.2f);    // Material
                                    cols.RelativeColumn(1.2f);    // Item
                                    cols.ConstantColumn(35);      // Qty
                                    cols.ConstantColumn(45);      // Satuan
                                    cols.RelativeColumn(1.0f);    // Harga Satuan
                                    cols.ConstantColumn(45);      // Diskon
                                    cols.RelativeColumn(1.0f);    // Harga Diskon
                                    cols.ConstantColumn(35);      // PPN
                                    cols.RelativeColumn(1.0f);    // Harga PPN
                                    cols.RelativeColumn(1.2f);    // Total
                                });

                                table.Header(h =>
                                {
                                    string[] headers =
                                    {
                                        "No","Material","Item","Qty","Satuan",
                                        "Harga Satuan","Diskon","Harga Diskon","PPN","Harga PPN","Total Biaya"
                                    };
                                    foreach (var header in headers)
                                        h.Cell().Element(HeaderCell).Text(header);

                                    static IContainer HeaderCell(IContainer c) =>
                                        c.Border(0.5f).Background(Colors.Grey.Lighten3).Padding(4)
                                         .DefaultTextStyle(x => x.SemiBold());
                                });

                                int no = 1;
                                foreach (var d in vm.DetailBOP ?? new())
                                {
                                    table.Cell().Element(BodyCell).Text(no++.ToString());
                                    table.Cell().Element(BodyCell).Text(d.Material ?? "-");
                                    table.Cell().Element(BodyCell).Text(d.Item ?? "-");
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.Kuantitas.ToString("N0", _id));
                                    table.Cell().Element(BodyCell).Text(d.Satuan ?? "-");
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.HargaSatuan.ToString("N0", _id));
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.Diskon ?? "0%");
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.HargaDiskon.ToString("N0", _id));
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.PPN ?? "0%");
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.HargaPPN.ToString("N0", _id));
                                    table.Cell().Element(BodyCell).AlignRight().Text(d.Total.ToString("N0", _id));

                                    static IContainer BodyCell(IContainer c) =>
                                        c.Border(0.5f).Padding(4);
                                }

                                // Footer tabel: Terbilang + Total
                                table.Footer(f =>
                                {
                                    // Terbilang (kiri)
                                    f.Cell().ColumnSpan(6).Element(c =>
                                        c.Border(0.5f).Padding(6)
                                         .Text(t => { t.Span("Terbilang: ").SemiBold(); t.Span(vm.Terbilang ?? "-"); })
                                    );

                                    // Total (Rp) - tengah
                                    f.Cell().ColumnSpan(4).Element(c =>
                                        c.Border(0.5f).Padding(6).AlignCenter()
                                         .Text("Total (Rp)").SemiBold()
                                    );

                                    // TotalHarga - kanan
                                    f.Cell().ColumnSpan(1).Element(c =>
                                        c.Border(0.5f).Padding(6).AlignRight()
                                         .Text(vm.TotalHarga.ToString("N0", _id)).SemiBold()
                                    );
                                });
                            });
                        });

                        // ---- Row 4: Tanpa "Dibuat Oleh" & "Mengetahui" (hanya QR + PT) ----
                        col.Item().PaddingTop(14).Padding(10).Column(c =>
                        {
                            c.Item().Text("PENGESAHAN").Bold().AlignCenter();
                            c.Item().PaddingTop(6).Text("Telah diperiksa kebenarannya dan sesuai dengan aslinya.")
                              .AlignCenter();

                            c.Item().PaddingTop(10)
                              .AlignCenter().Width(100).Height(100)  // area untuk QR
                              .Element(e => e.Image(qrBytes).FitArea());

                            c.Item().PaddingTop(10).Text("PT. Prisma Properties").Bold().AlignCenter();
                        });
                    });

                });
            });

            return doc.GeneratePdf();
        }
    }
}
