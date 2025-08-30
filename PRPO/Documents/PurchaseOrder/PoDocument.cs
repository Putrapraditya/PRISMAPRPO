using System;
using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using PRPO.Web.Documents.PurchaseOrder;

namespace PRPO.Web.Documents.PurchaseOrder
{
    /// <summary>
    /// Kelas khusus untuk LAYOUT PDF PO. Controller cukup bikin VM dan memanggil GeneratePdf().
    /// </summary>
    public sealed class PoDocument : IDocument
    {
        private readonly PoPdfVM vm;
        private readonly byte[]? logo;
        private readonly byte[]? qr;
        private static readonly CultureInfo Id = new("id-ID");

        public PoDocument(PoPdfVM vm, byte[]? logoBytes, byte[]? qrBytes)
        {
            this.vm = vm;
            logo = logoBytes;
            qr = qrBytes;
        }

        public DocumentMetadata GetMetadata() => new DocumentMetadata { Title = $"PO {vm.NomorPO}" };

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Margin(20);
                page.Size(PageSizes.A4);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Content().Column(col =>
                {
                    // ============ HEADER ============
                    col.Item().Column(hcol =>
                    {
                        hcol.Item().Row(row =>
                        {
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
                                  .Text("PURCHASE ORDER")
                                  .FontColor(Colors.Blue.Medium).Bold().FontSize(14)
                                  .AlignLeft();

                                c2.Item().Text($"No. {vm.NomorPO}")
                                  .FontColor(Colors.Blue.Medium).Bold().AlignLeft();
                            });
                        });

                        hcol.Item().PaddingTop(8).LineHorizontal(0.5f);
                    });

                    // ============ ROW 1 (Info Proyek & Bank) ============
                    col.Item().PaddingTop(8).Row(row =>
                    {
                        const int LabelWidth = 110;
                        const int SepWidth = 8;

                        static void Field(IContainer parent, string label, string? value, int labelW, int sepW)
                        {
                            parent.Row(r =>
                            {
                                r.ConstantItem(labelW).AlignLeft().Text(label).SemiBold();
                                r.ConstantItem(sepW).AlignCenter().Text(":");
                                r.RelativeItem().Text(value ?? "-");
                            });
                        }

                        row.RelativeItem().Border(0.5f).Padding(8).Column(c =>
                        {
                            Field(c.Item(), "Nama Proyek", vm.NamaProyek, LabelWidth, SepWidth);
                            Field(c.Item(), "RAB No", vm.NomorRAB, LabelWidth, SepWidth);
                        });

                        row.RelativeItem().Padding(8).Column(c =>
                        {
                            Field(c.Item(), "Tanggal", DateId(vm.Tanggal), LabelWidth, SepWidth);
                            Field(c.Item(), "Account Number", vm.AccountNumber, LabelWidth, SepWidth);
                            Field(c.Item(), "Account Name", vm.AccountName, LabelWidth, SepWidth);
                            Field(c.Item(), "Bank Code", vm.BankCode, LabelWidth, SepWidth);
                            Field(c.Item(), "Bank Name", vm.BankName, LabelWidth, SepWidth);
                        });
                    });

                    // ============ ROW 2 (Tipe/Kategori/Tahap/TipeUnit + Uraian) ============
                    col.Item().PaddingTop(8).Border(0.5f).Padding(8).Column(c =>
                    {
                        const int LabelW = 100;
                        const int SepW = 8;

                        static void Field(IContainer parent, string label, string? value, int labelW, int sepW)
                        {
                            parent.Row(r =>
                            {
                                r.ConstantItem(labelW).AlignLeft().Text(label).SemiBold();
                                r.ConstantItem(sepW).AlignCenter().Text(":");
                                r.RelativeItem().Text(value ?? "-");
                            });
                        }

                        c.Item().Row(r =>
                        {
                            r.RelativeItem().Column(left =>
                            {
                                Field(left.Item(), "Tipe", vm.TipeRAB, LabelW, SepW);
                                Field(left.Item(), "Kategori", vm.KategoriRab, LabelW, SepW);
                            });

                            r.RelativeItem().Column(right =>
                            {
                                Field(right.Item(), "Tahap", vm.Tahap, LabelW, SepW);
                                Field(right.Item(), "Tipe Unit", vm.TipeUnit, LabelW, SepW);
                            });
                        });

                        c.Item().PaddingTop(6).Element(e =>
                        {
                            Field(e, "Uraian Pekerjaan", vm.UraianPekerjaan, LabelW, SepW);
                        });
                    });

                    // ============ ROW 3 (Tabel Item + Ringkasan satu grid) ============
                    col.Item().PaddingTop(8).Element(e =>
                    {
                        e.Table(table =>
                        {
                            // 8 kolom: No, Material, Qty, Satuan, Harga Satuan, Diskon, Harga Diskon, Total
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(25);   // No
                                c.RelativeColumn(3);    // Material
                                c.RelativeColumn(1);    // Qty
                                c.RelativeColumn(1);    // Satuan  << terlalu sempit
                                c.RelativeColumn(2);    // Harga Satuan
                                c.RelativeColumn(1);    // Diskon
                                c.RelativeColumn(2);    // Harga Diskon
                                c.RelativeColumn(2);    // Total
                            });

                            // ===== Header
                            void H(string t) =>
                                table.Cell()
                                     .Border(0.5f).Background(Colors.Grey.Lighten3)
                                     .Padding(4).AlignCenter()
                                     .Text(t).SemiBold().FontSize(9);

                            table.Header(_ =>
                            {
                                H("No");
                                H("Material");
                                H("Qty");
                                H("Satuan");
                                H("Harga Satuan (Rp)");
                                H("Diskon");
                                H("Harga Diskon (Rp)");
                                H("Total Biaya (Rp)");
                            });

                            // ===== Body helpers
                            void CellCenter(string text) =>
                                table.Cell().Border(0.5f).Padding(4).AlignCenter().Text(text);

                            void CellRight(string text) =>
                                table.Cell().Border(0.5f).Padding(4).AlignRight().Text(text);

                            // ===== Baris Item
                            if (vm.Items != null && vm.Items.Count > 0)
                            {
                                foreach (var it in vm.Items)
                                {
                                    CellCenter(it.No.ToString());
                                    CellCenter(it.Material);
                                    CellCenter(Num(it.Qty));
                                    CellCenter(it.Satuan);
                                    CellRight(Rp(it.HargaSatuan));                        // harga → kanan
                                    CellCenter(it.DiskonPersen.ToString("N0", Id) + " %");
                                    CellRight(Rp(it.HargaDiskon));                        // harga → kanan
                                    CellRight(Rp(it.Total));                              // harga → kanan
                                }
                            }
                            else
                            {
                                // Jika tidak ada item, tetap render satu baris kosong biar gridnya terlihat
                                for (int i = 0; i < 8; i++)
                                    table.Cell().Border(0.5f).Padding(12).Text("");
                            }

                            // ===== Ringkasan: kiri span 6 kolom (kosong / Terbilang), kanan 2 kolom isi
                            // JUMLAH BIAYA
                            table.Cell().ColumnSpan(5).Border(0.5f).Padding(4).Text("");   // area kiri kosong
                            table.Cell().ColumnSpan(2).Border(0.5f).Padding(4).AlignLeft().Text("JUMLAH BIAYA (Rp)").SemiBold();
                            table.Cell().Border(0.5f).Padding(4).AlignRight().Text(Rp(vm.JumlahBiaya));

                            // BIAYA PPN
                            table.Cell().ColumnSpan(5).Border(0.5f).Padding(4).Text("");
                            table.Cell().ColumnSpan(2).Border(0.5f).Padding(4).AlignLeft().Text($"BIAYA PPN (Rp)").SemiBold();
                            table.Cell().Border(0.5f).Padding(4).AlignRight().Text(Rp(vm.BiayaPPN));

                            // ONGKOS KIRIM
                            table.Cell().ColumnSpan(5).Border(0.5f).Padding(4).Text("");
                            table.Cell().ColumnSpan(2).Border(0.5f).Padding(4).AlignLeft().Text("ONGKOS KIRIM (Rp)").SemiBold();
                            table.Cell().Border(0.5f).Padding(4).AlignRight().Text(Rp(vm.Ongkir));

                            // SUB TOTAL (biru) + Terbilang sejajar
                            table.Cell().ColumnSpan(5).Border(0.5f).Padding(6).Text(t =>
                            {
                                t.Span("Terbilang :  ").SemiBold();
                                t.Span(vm.Terbilang).SemiBold();
                            });
                            table.Cell().ColumnSpan(2).Border(0.5f).Padding(6).AlignLeft()
                                .Text("SUB TOTAL (Rp)").Bold().FontColor(Colors.Blue.Medium);
                            table.Cell().Border(0.5f).Padding(6).AlignRight()
                                .Text(Rp(vm.SubTotal)).Bold().FontColor(Colors.Blue.Medium);
                        });
                    });

                    // ============ ROW 4 (Term & Condition, Penerima, Alamat) ============
                    col.Item().PaddingTop(8).Column(c =>
                    {
                        c.Item().Text("Term and Condition :").SemiBold();

                        const int LabelWidth = 120;
                        const int SepWidth = 10;

                        static void Field(IContainer parent, string label, string? value, int labelW, int sepW)
                        {
                            parent.Row(r =>
                            {
                                r.ConstantItem(labelW).AlignLeft().Text(label).SemiBold();
                                r.ConstantItem(sepW).AlignCenter().Text(":");
                                r.RelativeItem().Text(value ?? "-");
                            });
                        }

                        // Penerima
                        Field(c.Item(), "Penerima", vm.VendorPenerima, LabelWidth, SepWidth);

                        // Alamat Pengiriman
                        Field(c.Item(), "Alamat Pengiriman", vm.AlamatPengirim, LabelWidth, SepWidth);
                    });

                    // ============ ROW 5 (Pengesahan + QR) ============
                    col.Item().PaddingTop(12).Column(cc =>
                    {
                        cc.Item().Text("PENGESAHAN").SemiBold().AlignCenter();
                        cc.Item().Text("Telah diperiksa kebenarannya dan sesuai dengan aslinya.")
                                .AlignCenter();

                        if (qr is not null && qr.Length > 0)
                            cc.Item().PaddingTop(8).Row(r =>
                            {
                                r.RelativeItem()
 .AlignCenter().AlignMiddle()
 .Height(90)               
 .Image(qr)
 .FitHeight();
                            });

                        cc.Item().PaddingTop(6).AlignCenter().Text("PT. Prisma Properties").SemiBold();
                    });
                });

                page.Footer()
      .AlignCenter()
      .Text($"Dokumen ini dibuat otomatis oleh sistem • {DateTime.Now:dd/MM/yyyy HH:mm}",
             TextStyle.Default.FontSize(8).FontColor(Colors.Grey.Darken2));
            });
        }

        // ===== Helpers khusus layout =====
        private static string DateId(DateTime? dt) =>
            dt == null ? "-" : dt.Value.ToString("dd MMMM yyyy", Id);

        private static string Rp(decimal v) => v.ToString("N0", Id);
        private static string Num(decimal v) => v.ToString("N0", Id);
    }
}
