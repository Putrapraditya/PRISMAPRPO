using System;
using System.Collections.Generic;
using System.IO;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using QuestPDF.Helpers;
using QRCoder;

public class PbViewModel
{
    public byte[]? Logo { get; set; }

    // Header
    public string NomorPB { get; set; } = "-";

    // Row 1 (box kiri)
    public string NamaProyek { get; set; } = "-";
    public DateTime? TanggalKeluar { get; set; } = null;
    public string NamaPenerima { get; set; } = "-";
    public string NoRAB { get; set; } = "-";

    // Row 2 (box 2 kolom)
    public string TipePemakaianBarang { get; set; } = "-";
    public string Kategori { get; set; } = "-";
    public string Tahap { get; set; } = "-";
    public string Blok { get; set; } = "-";

    // Row 3 (tabel)
    public List<PbItem> Items { get; set; } = new();

    // Keterangan & QR
    public string? Keterangan { get; set; }
    public string? PreviewUrlForQr { get; set; }
}

public class PbItem
{
    public string Group { get; set; } = "-";
    public string Material { get; set; } = "-";
    public string Tipe { get; set; } = "-";
    public string Satuan { get; set; } = "-";
    public string Kuantitas { get; set; } = "-"; // simpan string agar fleksibel (angka + satuan)
}

public class PemakaianBarangDocument : IDocument
{
    private readonly PbViewModel vm;
    private readonly byte[]? qrBytes;

    public PemakaianBarangDocument(PbViewModel vm)
    {
        this.vm = vm;
        qrBytes = GenerateQr(vm.PreviewUrlForQr);
    }

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(25);
            page.DefaultTextStyle(x => x.FontSize(10));
            page.Content().Column(col =>
            {
                // ===== HEADER (pakai pola yang kamu berikan) =====
                col.Item().Column(hcol =>
                {
                    hcol.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c2 =>
                        {
                            var logo = vm.Logo;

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
                              .Text("PEMAKAIAN BARANG")
                              .FontColor(Colors.Blue.Medium).Bold().FontSize(14)
                              .AlignLeft();

                            c2.Item()
                              .Text($"No. {vm.NomorPB}")
                              .FontColor(Colors.Blue.Medium).Bold().AlignLeft();
                        });
                    });

                    hcol.Item().PaddingTop(8).LineHorizontal(0.5f);
                });

                col.Spacing(10);

                // ===== ROW 1: 2 kolom, hanya kolom kiri yang boxed (4 baris) =====
                col.Item().Row(row =>
                {
                    row.RelativeItem(2).Element(BoxRow1);
                    row.RelativeItem(1); // kolom kanan kosong (tanpa border)
                });

                // ===== ROW 2: Boxed 2 kolom x 2 baris =====
                col.Item().Row(row =>
                {
                    row.RelativeItem().Element(BoxRow2Left);
                    row.RelativeItem().Element(BoxRow2Right);
                });

                // ===== ROW 3: Tabel =====
                col.Item().Element(ItemsTable);

                // ===== Keterangan + PENGESAHAN + QR =====
                col.Item().Row(row =>
                {
                    row.RelativeItem(2).Element(KeteranganBox);
                    row.RelativeItem(1).Element(PengesahanBox);
                });
            });

            page.Footer().AlignRight().Text($"Dicetak: {DateTime.Now:dd MMMM yyyy HH:mm}");
        });
    }

    // ----- Helpers UI -----

    void BoxRow1(IContainer container)
    {
        container.Border(1).Padding(8).Column(c =>
        {
            KeyValue(c, "Nama Proyek", vm.NamaProyek);
            KeyValue(c, "Tanggal Keluar", vm.TanggalKeluar?.ToString("dd MMMM yyyy") ?? "-");
            KeyValue(c, "Nama Penerima", vm.NamaPenerima);
            KeyValue(c, "No RAB", vm.NoRAB);
        });
    }

    void BoxRow2Left(IContainer container)
    {
        container.Border(1).Padding(8).Column(c =>
        {
            KeyValue(c, "Tipe Pemakaian Barang", vm.TipePemakaianBarang);
            KeyValue(c, "Kategori", vm.Kategori);
        });
    }

    void BoxRow2Right(IContainer container)
    {
        container.Border(1).Padding(8).Column(c =>
        {
            KeyValue(c, "Tahap", vm.Tahap);
            KeyValue(c, "Blok", vm.Blok);
        });
    }

    void ItemsTable(IContainer container)
    {
        // gaya header & body pakai Element(Func<IContainer, IContainer>)
        Func<IContainer, IContainer> headerStyle = c =>
            c.Border(0.5f).Background(Colors.Grey.Lighten3).Padding(6).AlignCenter();

        Func<IContainer, IContainer> bodyStyle = c =>
            c.Border(0.5f).PaddingVertical(4).PaddingHorizontal(6).AlignCenter();

        container.Table(table =>
        {
            table.ColumnsDefinition(cols =>
            {
                cols.ConstantColumn(27);   // No
                cols.RelativeColumn(2);    // Grup
                cols.RelativeColumn(3);    // Material
                cols.RelativeColumn(2);    // Tipe
                cols.RelativeColumn(2);    // Satuan
                cols.RelativeColumn(2);    // Kuantitas
            });

            // HEADER
            table.Header(h =>
            {
                h.Cell().Element(headerStyle).Text("No").SemiBold();
                h.Cell().Element(headerStyle).Text("Grup").SemiBold();
                h.Cell().Element(headerStyle).Text("Material").SemiBold();
                h.Cell().Element(headerStyle).Text("Tipe").SemiBold();
                h.Cell().Element(headerStyle).Text("Satuan").SemiBold();
                h.Cell().Element(headerStyle).Text("Kuantitas").SemiBold();
            });

            // ROWS
            var no = 1;
            foreach (var it in vm.Items)
            {
                table.Cell().Element(bodyStyle).MinHeight(18).Text(no.ToString());
                table.Cell().Element(bodyStyle).Text(it.Group);
                table.Cell().Element(bodyStyle).Text(it.Material);
                table.Cell().Element(bodyStyle).Text(it.Tipe);
                table.Cell().Element(bodyStyle).Text(it.Satuan);
                table.Cell().Element(bodyStyle).AlignRight().Text(it.Kuantitas);
                no++;
            }

            // Bila kosong
            if (vm.Items.Count == 0)
            {
                table.Cell().ColumnSpan(6).Border(0.5f).Padding(8)
                     .Text("Tidak ada data.").Italic().FontColor(Colors.Grey.Darken1);
            }
        });
    }

    void KeteranganBox(IContainer container)
    {
        container.Border(1).Padding(8).Column(c =>
        {
            c.Item().Text("Keterangan :").SemiBold();
            c.Item().Text(string.IsNullOrWhiteSpace(vm.Keterangan) ? "-" : vm.Keterangan);
        });
    }

    void PengesahanBox(IContainer container)
    {
        container.Column(c =>
        {
            c.Item().AlignCenter().Text("PENGESAHAN").Bold();
            c.Item().PaddingTop(2).AlignCenter()
                    .Text("Telah diperiksa kebenarannya dan sesuai dengan aslinya");
            c.Item().PaddingTop(6).AlignCenter().Width(90).Height(90).Element(e =>
            {
                if (qrBytes != null && qrBytes.Length > 0)
                    e.Image(qrBytes).FitArea();
                else
                    e.Placeholder();
            });
            c.Item().PaddingTop(2).AlignCenter().Text("PT. Prisma Properties").SemiBold();
        });
    }

    void KeyValue(ColumnDescriptor col, string key, string value)
    {
        col.Item().Row(r =>
        {
            r.ConstantItem(140).Text(key).SemiBold();
            r.RelativeItem().Text($": {value}");
        });
    }

    static byte[]? GenerateQr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        using var qrGen = new QRCodeGenerator();
        using var data = qrGen.CreateQrCode(value, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(6);
    }
}

