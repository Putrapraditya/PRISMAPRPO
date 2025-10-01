using System;
using System.Collections.Generic;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuestPDF.Drawing;

public class TtbViewModel
{
    // Header
    public string NomorTTB { get; set; } = "";
    public byte[]? Logo { get; set; }

    // Row 1
    public string NamaProyek { get; set; } = "-";
    public string PoNomor { get; set; } = "-";
    public string Gudang { get; set; } = "-";
    public DateTime TanggalTtb { get; set; } = DateTime.Today;

    // Row 2
    public string Tipe { get; set; } = "-";
    public string Kategori { get; set; } = "-";
    public string UraianPekerjaan { get; set; } = "-";
    public string Tahap { get; set; } = "-";
    public string Vendor { get; set; } = "-";

    // Row 3 (table)
    public List<TtbItem> Items { get; set; } = new();

    // Footer
    public string Keterangan { get; set; } = "-";
    public byte[]? QrImage { get; set; }
}

public class TtbItem
{
    public int No { get; set; }
    public string Material { get; set; } = "";
    public string Satuan { get; set; } = "";
    public decimal Terima { get; set; }
    public string Keterangan { get; set; } = "";
}

public class TtbDocument : IDocument
{
    private readonly TtbViewModel vm;
    public TtbDocument(TtbViewModel vm) => this.vm = vm;

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

    public void Compose(IDocumentContainer container)
    {
        container
            .Page(page =>
            {
                page.Margin(30);
                page.Size(PageSizes.A4);
                page.DefaultTextStyle(x => x.FontSize(10));
                page.Content().Column(col =>
                {
                    // ===== HEADER (sesuai snippet kamu) =====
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
                                      var logo = vm.Logo;
                                      if (logo != null && logo.Length > 0)
                                          e.Image(logo).FitArea();
                                      else
                                          e.Text("LOGO").SemiBold().FontSize(10);
                                  });

                                c2.Item().PaddingTop(5)
                                  .Text("TANDA TERIMA BARANG")
                                  .FontColor(Colors.Blue.Medium).Bold().FontSize(14)
                                  .AlignLeft();

                                c2.Item().Text($"No. {vm.NomorTTB}")
                                  .FontColor(Colors.Blue.Medium).Bold().AlignLeft();
                            });
                        });

                        hcol.Item().PaddingTop(8).LineHorizontal(0.5f);
                    });

                    // ===== ROW 1: kotak 2 kolom x 2 baris =====
                    col.Item().PaddingTop(8).Border(1).BorderColor(Colors.Grey.Lighten2)
                        .Padding(8)
                        .Grid(grid =>
                        {
                            grid.Columns(2);

                            // Kolom kiri
                            grid.Item().Column(c =>
                            {
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Nama Proyek").SemiBold();
                                    r.RelativeItem().Text($": {vm.NamaProyek}");
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("PO No").SemiBold();
                                    r.RelativeItem().Text($": {vm.PoNomor}");
                                });
                            });

                            // Kolom kanan
                            grid.Item().Column(c =>
                            {
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Gudang").SemiBold();
                                    r.RelativeItem().Text($": {vm.Gudang}");
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Tanggal TTB").SemiBold();
                                    r.RelativeItem().Text($": {vm.TanggalTtb:dd MMMM yyyy}");
                                });
                            });
                        });

                    // ===== ROW 2: kotak 2 kolom x 3 baris =====
                    col.Item().PaddingTop(6).Border(1).BorderColor(Colors.Grey.Lighten2)
                        .Padding(8)
                        .Grid(grid =>
                        {
                            grid.Columns(2);

                            // Kiri: Tipe, Kategori, Uraian Pekerjaan
                            grid.Item().Column(c =>
                            {
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Tipe").SemiBold();
                                    r.RelativeItem().Text($": {vm.Tipe}");
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Kategori").SemiBold();
                                    r.RelativeItem().Text($": {vm.Kategori}");
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Uraian Pekerjaan").SemiBold();
                                    r.RelativeItem().Text($": {vm.UraianPekerjaan}");
                                });
                            });

                            // Kanan: Tahap, Vendor
                            grid.Item().Column(c =>
                            {
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Tahap").SemiBold();
                                    r.RelativeItem().Text($": {vm.Tahap}");
                                });
                                c.Item().Row(r =>
                                {
                                    r.ConstantItem(110).Text("Vendor").SemiBold();
                                    r.RelativeItem().Text($": {vm.Vendor}");
                                });
                                // spacer agar tinggi seimbang
                                c.Item().Text("");
                            });
                        });

                    // ===== ROW 3: TABEL =====
                    col.Item().PaddingTop(8).Element(BuildItemsTable);

                    // ===== FOOTER: Keterangan + QR + Pengesahan =====
                    col.Item().PaddingTop(8).Row(row =>
                    {
                        // kotak Keterangan
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2)
                           .Padding(8).Column(c =>
                           {
                               c.Item().Text("Keterangan :").SemiBold();
                               c.Item().Text(vm.Keterangan);
                           });

                        row.ConstantItem(220).Column(c =>
                        {
                            c.Item().Text("PENGESAHAN").Bold().AlignCenter();
                            c.Item().Text("Telah diperiksa kebenarannya dan sesuai dengan aslinya.")
                                    .AlignCenter();

                            c.Item().PaddingTop(6).AlignCenter().Element(e =>
                            {
                                e.Width(110).Height(110).AlignCenter().AlignMiddle()
                                 .Element(img =>
                                 {
                                     if (vm.QrImage != null && vm.QrImage.Length > 0)
                                         img.Image(vm.QrImage).FitArea();   // benar → panggil di container dalam
                                     else
                                         img.Border(1).BorderColor(Colors.Grey.Lighten2)
                                            .AlignCenter().AlignMiddle()
                                            .Text("QR").SemiBold();
                                 });
                            });

                            c.Item().PaddingTop(4).Text("PT. Prisma Properties").Bold().AlignCenter();
                        });
                    });
                });

                // optional footer nomor halaman
                page.Footer().AlignRight().Text(txt =>
                {
                    txt.Span("Hal. ").Light();
                    txt.CurrentPageNumber();
                    txt.Span(" / ").Light();
                    txt.TotalPages();
                });
            });
    }

    private void BuildItemsTable(IContainer container)
    {
        container.Table(table =>
        {
            // kolom: No | Material | Satuan | Terima | Keterangan
            table.ColumnsDefinition(cols =>
            {
                cols.ConstantColumn(30);           // No
                cols.RelativeColumn(2);            // Material
                cols.ConstantColumn(70);           // Satuan
                cols.ConstantColumn(60);           // Terima
                cols.RelativeColumn(3);            // Keterangan
            });

            void H(string t) =>
                            table.Cell()
                                 .Border(0.5f).Background(Colors.Grey.Lighten3)
                                 .Padding(4).AlignCenter()
                                 .Text(t).SemiBold().FontSize(9);

            // Header
            table.Header(header =>
            {
                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("No").SemiBold().AlignCenter();
                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Material").SemiBold().AlignCenter();
                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Satuan").SemiBold().AlignCenter();
                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Terima").SemiBold().AlignCenter();
                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Keterangan Material").SemiBold();

            });

            // Rows
            var alt = false;
            foreach (var it in vm.Items)
            {
                var bg = (alt = !alt) ? Colors.Grey.Lighten5 : Colors.White;

                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                    .PaddingVertical(4).AlignCenter().Text(it.No.ToString());

                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                    .PaddingVertical(4).AlignCenter().Text(it.Material);

                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                    .PaddingVertical(4).AlignCenter().Text(it.Satuan);

                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                    .PaddingVertical(4).AlignCenter().Text(it.Terima.ToString("0"));

                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                    .PaddingVertical(4).Text(it.Keterangan);
            }

            // garis bawah akhir tabel
        });
    }
}
