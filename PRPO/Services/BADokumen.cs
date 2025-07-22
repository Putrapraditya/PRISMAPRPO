using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;

public class PdfGeneratorService
{
    public byte[] GenerateBeritaAcaraPdf(BeritaAcaraPdfViewModel model)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                #region page setting
                page.Size(PageSizes.A4);
                page.Margin(1, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(12));
                #endregion

                #region Page header
                // Header
                page.Header()
                    .Height(40)
                    .Row(row =>
                    {
                        row.RelativeItem(1)
                            .Border(1)
                            .BorderColor("#000000")
                            .MinHeight(30)
                            .Padding(5)
                            .AlignCenter()
                            .Image("wwwroot/Image/LOGO-04-e1703403815364-1536x444.png")
                            .FitHeight();

                        row.RelativeItem(1)
                            .Border(1)
                            .BorderColor("#000000")
                            .MinHeight(30)
                            .Padding(5)
                            .AlignMiddle()
                            .AlignCenter()
                            .Text("BERITA ACARA")
                            .FontSize(14)
                            .Bold();
                    });
                #endregion

                page.Content().Column(column =>
                {
                    column.Item().PaddingVertical(5);

                    #region colom keternagna proyek
                    //Colom keternagna proyek
                    column.Item().Row(row =>
                    {
                        // Grid Kiri (dengan Border)
                        row.RelativeItem(1).Element(element => element
                        .Border(1)
                        .BorderColor("#000000")
                        .Padding(8))
                        .Grid(grid =>
                        {
                            grid.Columns(2); // 3 Kolom: Label | Titik dua | Value
                            grid.Spacing(6);
                            // Nama Proyek
                            grid.Item().Text("Nama Proyek").Bold();
                            grid.Item().Text(":" + model.NamaProyek);

                            // Nomor BA
                            grid.Item().Text("Nomor BA").Bold();
                            grid.Item().Text(":" + model.NomorBA);

                            // Kategori BA
                            grid.Item().Text("Kategori BA").Bold();
                            grid.Item().Text(":" + model.KategoriBA);
                        });

                        // Grid Kanan (tanpa Border)
                        row.RelativeItem(1)
                        .Padding(8)
                        .Grid(grid =>
                        {
                            grid.Columns(2); // 3 Kolom: Label | Titik dua | Value
                            grid.Spacing(6);

                            // Site Manager
                            grid.Item().Text("Site Manager").Bold();
                            grid.Item().Text(":" + model.SiteManager);

                            // Logistik
                            grid.Item().Text("Logistik").Bold();
                            grid.Item().Text(":" + model.Logistik);

                            // Tanggal
                            grid.Item().Text("Tanggal").Bold();
                            grid.Item().Text(":" + model.Tanggal.ToString("dd MMMM yyyy", new CultureInfo("id-ID")));
                        });
                    });
                    #endregion

                    #region colom kronologi
                    // colom kronologi
                    column.Item()
                        .PaddingVertical(10)
                        .Container()
                        .Border(1)
                        .BorderColor("#000000")
                        .Padding(10)
                        .Background(Colors.White)
                        .Column(containerColumn =>
                        {
                            containerColumn.Spacing(5);
                            containerColumn.Item()
                                         .Text("Kronologi Kejadian:")
                                         .Bold()
                                         .FontSize(12);
                            containerColumn.Item()
                                         .Text(model.Kronologi)
                                         .FontSize(11);
                        });
                    #endregion

                    #region Table Material
                    // Tabel Material
                    column.Item().Table(table =>
                    {
                        // Definisi Tabel
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(30); // No
                            columns.RelativeColumn(1);  // Jenis Material
                            columns.ConstantColumn(62); // Kuantitas
                            columns.ConstantColumn(60); // Satuan
                            columns.ConstantColumn(80); // Harga Satuan
                            columns.ConstantColumn(85); // Harga Satuan Aktual
                            columns.ConstantColumn(85); // Total
                        });

                        // Header Tabel
                        table.Header(header =>
                        {
                            header.Cell().Element(CellStyleHeader).Text("No");
                            header.Cell().Element(CellStyleHeader).Text("Jenis Material");
                            header.Cell().Element(CellStyleHeader).Text("Kuantitas");
                            header.Cell().Element(CellStyleHeader).Text("Satuan");
                            header.Cell().Element(CellStyleHeader).Text("Harga Satuan (Rp)");
                            header.Cell().Element(CellStyleHeader).Text("Harga Satuan Aktual (Rp)");
                            header.Cell().Element(CellStyleHeader).Text("Total Biaya (Rp)");
                        });

                        // Body Tabel
                        int no = 1;
                        foreach (var item in model.Materials)
                        {
                            table.Cell().Element(CellStyleMiddle).Text(no++.ToString()).FontSize(12);
                            table.Cell().Element(CellStyleMiddle).Text(item.NamaMaterial).FontSize(12);
                            table.Cell().Element(CellStyleMiddle).Text(item.Kuantitas.ToString()).FontSize(12);
                            table.Cell().Element(CellStyleMiddle).Text(item.Satuan);
                            table.Cell().Element(CellStyle).AlignRight().Text(item.HargaSatuan.ToString("N0")).FontSize(12);
                            table.Cell().Element(CellStyle).AlignRight().Text(item.HargaAktual.ToString("N0")).FontSize(12).Bold();
                            table.Cell().Element(CellStyle).AlignRight().Text(item.Total.ToString("N0")).FontSize(12).Bold();
                        }

                        // Footer Tabel
                        table.Footer(footer =>
                        {
                            // Cell 1 - Terbilang (Gabung beberapa kolom)
                            footer.Cell()
                                .ColumnSpan(5)
                                .Element(CellStyleFooter)
                                .Column(terbilangColumn =>
                                {
                                    terbilangColumn.Spacing(5);
                                    terbilangColumn.Item()
                                        .Text("Terbilang:")
                                        .Bold()
                                        .FontSize(12);
                                    terbilangColumn.Item()
                                        .Text(model.Terbilang ?? "N/A")
                                        .FontSize(11);
                                });

                            // Cell 2 - Label Total:
                            footer.Cell()
                                .Element(CellStyleFooter)
                                .AlignRight()
                                .Text("Total (Rp)")
                                .Bold();

                            // Cell 3 - Nilai Total
                            footer.Cell()
                                .Element(CellStyleFooter)
                                .AlignRight()
                                .Text(model.Materials.Sum(m => m.Total).ToString("N0"))
                                .Bold();
                        });
                    });

                    #endregion

                    #region Dokumentasi Material
                    column.Item()
                    .Border(1)
                    .BorderColor("#000000")
                    .PaddingVertical(10)
                    .Text("Dokumentasi Material")
                    .FontSize(14)
                    .Bold()
                    .AlignCenter();

                    foreach (var item in model.Materials)
                    {
                        column.Item().Stack(stack =>
                        {
                            stack.Item()
                                .Border(1)
                                .BorderColor("#000000")
                                .Text($"Dokumentasi {item.NamaMaterial}")
                                .FontSize(14).Bold().AlignCenter();
                            stack.Item().Grid(grid =>
                            {
                                grid.Columns(2);
                                grid.Item()
                                    .Container()
                                    .Border(1)
                                    .BorderColor("#000000")
                                    .AlignCenter()
                                    .Width(180)
                                    .Height(120)
                                    .Background("#f9f9f9")
                                    .Element(element =>
                                    {
                                        if (!string.IsNullOrEmpty(item.Gambar1))
                                            element
                                            .Width(180)
                                            .Height(120)
                                            .Image(item.Gambar1)
                                            .FitArea();
                                        else
                                            element.Text("Gambar Tidak Ada").FontSize(10);
                                    });

                                grid.Item()
                                    .Container()
                                    .Border(1)
                                    .BorderColor("#000000")
                                    .AlignCenter()
                                    .Width(180)
                                    .Height(120)
                                    .Background("#f9f9f9")
                                    .Element(element =>
                                    {
                                        if (!string.IsNullOrEmpty(item.Gambar2))
                                            element
                                            .Width(180)
                                            .Height(120)
                                            .Image(item.Gambar2)
                                            .FitArea();
                                        else
                                            element.Text("Gambar Tidak Ada").FontSize(10);
                                    });
                            });
                        });
                    }
                    #endregion

                    #region Tanda Tangan
                    column.Item().Container().PaddingTop(30).Grid(grid =>
                    {
                        grid.Columns(2);
                        grid.Item().Text($"Dibuat Oleh:\n\n{model.DibuatOleh}");
                        grid.Item().Text($"Mengetahui:\n\n{model.Mengetahui}");
                    });
                    #endregion
                });
            });
        });

        return document.GeneratePdf();
    }

    #region Cell Style
    private IContainer CellStyle(IContainer container) =>
        container
        .Border(1)
        .Padding(5)
        .AlignMiddle();
    #endregion

    #region Cell Style Middle
    private IContainer CellStyleMiddle(IContainer container) =>
        container
        .Border(1)
        .Padding(5)
        .AlignMiddle()
        .AlignCenter();
    #endregion

    #region Cell Style Footer
    private IContainer CellStyleFooter(IContainer container) =>
        container
         .Border(1)
        .Padding(4)
        .AlignLeft();
    #endregion

    #region Cell Style Header
    private IContainer CellStyleHeader(IContainer container) =>
        container
        .Border(1)
        .Background(Colors.Grey.Lighten3)
        .AlignCenter()
        .AlignMiddle()
        .Padding(5)
        .DefaultTextStyle(x => x.Bold());
    #endregion
}