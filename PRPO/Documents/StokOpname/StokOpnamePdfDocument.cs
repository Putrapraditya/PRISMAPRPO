using System;
using System.Collections.Generic;
using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;

namespace PRPO.Documents.StokOpname
{
    public sealed class StokOpnamePdfVm
    {
        public string NomorSO { get; set; } = "-";
        public DateTime? TanggalSO { get; set; }
        public string NamaProyek { get; set; } = "-";
        public string NamaGudang { get; set; } = "-";
        public string? CompanyName { get; set; } = "PT. Prisma Properties";
        public string? QrPayload { get; set; }
        public string PengesahanNote { get; set; } =
            "Telah diperiksa kebenarannya dan sesuai dengan aslinya.";
        public IReadOnlyList<StokOpnamePdfItem> Items { get; set; } = Array.Empty<StokOpnamePdfItem>();
    }

    public sealed class StokOpnamePdfItem
    {
        public string Material { get; set; } = "-";
        public string Tipe { get; set; } = "-";
        public string Satuan { get; set; } = "-";
        public int StockSystem { get; set; }
        public int StockActual { get; set; }
        public int Selisih { get; set; }
        public string? Keterangan { get; set; }
    }

    public sealed class StokOpnameDocument : IDocument
    {
        private static readonly CultureInfo Id = new("id-ID");

        private readonly StokOpnamePdfVm _vm;
        private readonly byte[]? _logo;
        private readonly byte[]? _qr;

        public StokOpnameDocument(StokOpnamePdfVm vm, byte[]? logoBytes, byte[]? qrBytes = null)
        {
            _vm = vm;
            _logo = logoBytes;
            _qr = qrBytes ?? GenerateQr(vm.QrPayload ?? vm.NomorSO ?? "-");
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public DocumentMetadata GetMetadata() =>
            new DocumentMetadata { Title = $"SO {_vm.NomorSO}" };

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Margin(25);
                page.Size(PageSizes.A4);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Content().Column(col =>
                {
                    col.Item().Element(Header);
                    col.Item().PaddingTop(12).Element(HeaderInfoBox);
                    col.Item().PaddingTop(10).Element(ItemsTable);
                    col.Item().PaddingTop(18).Element(PengesahanSection);
                });

                page.Footer().AlignRight()
                    .Text(text => text.Span($"Dicetak: {DateTime.Now:dd MMMM yyyy HH:mm}").FontSize(8));
            });
        }

        private void Header(IContainer container)
        {
            container.Column(col =>
            {
                col.Item().Row(row =>
                {
                    row.ConstantItem(140).Element(LogoBlock);
                    row.RelativeItem().Column(info =>
                    {
                        info.Item().Text(_vm.CompanyName ?? "PRISMA PROPERTIES")
                            .SemiBold()
                            .FontSize(12)
                            .FontColor(Colors.Grey.Darken2);
                        info.Item().PaddingTop(4).Text("STOCK OPNAME")
                            .Bold()
                            .FontColor(Colors.Blue.Medium)
                            .FontSize(18);
                        info.Item().Text($"No. {_vm.NomorSO}")
                            .Bold()
                            .FontColor(Colors.Blue.Medium)
                            .FontSize(12);
                    });
                });

                col.Item().PaddingTop(8).LineHorizontal(1);
            });
        }

        private void LogoBlock(IContainer container)
        {
            container.Padding(2)
                .Border(0.5f)
                .BorderColor(Colors.Grey.Lighten2)
                .Width(120)
                .Height(70)
                .AlignCenter()
                .AlignMiddle()
                .Element(e =>
                {
                    if (_logo != null && _logo.Length > 0)
                    {
                        e.Image(_logo).FitArea();
                    }
                    else
                    {
                        e.Text("LOGO")
                            .Bold()
                            .FontSize(12)
                            .FontColor(Colors.Grey.Darken2);
                    }
                });
        }

        private void HeaderInfoBox(IContainer container)
        {
            container.Border(1)
                .BorderColor(Colors.Grey.Lighten1)
                .Padding(10)
                .Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            KeyValue(c.Item(), "Nama Proyek", _vm.NamaProyek);
                            KeyValue(c.Item(), "Gudang", _vm.NamaGudang);
                        });

                        row.RelativeItem().Column(c =>
                        {
                            var tgl = _vm.TanggalSO?.ToString("dd MMMM yyyy", Id) ?? "-";
                            KeyValue(c.Item(), "Tanggal SO", tgl);
                        });
                    });
                });
        }

        private void ItemsTable(IContainer container)
        {
            var items = _vm.Items ?? Array.Empty<StokOpnamePdfItem>();

            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(28);   // No
                    columns.RelativeColumn(3);    // Material
                    columns.RelativeColumn(2);    // Tipe
                    columns.RelativeColumn(2);    // Satuan
                    columns.RelativeColumn(2);    // Stock Sistem
                    columns.RelativeColumn(2);    // Stock Actual
                    columns.RelativeColumn(2);    // Selisih
                    columns.RelativeColumn(3);    // Keterangan
                });

                table.Header(header =>
                {
                    void H(string text) =>
                        header.Cell()
                            .Element(HeadCell)
                            .Text(text)
                            .SemiBold()
                            .FontColor(Colors.Grey.Darken3);

                    H("No");
                    H("Material");
                    H("Tipe");
                    H("Satuan");
                    H("Stock Sistem");
                    H("Stock Actual");
                    H("Selisih");
                    H("Keterangan");
                });

                var index = 1;
                foreach (var item in items)
                {
                    table.Cell().Element(BodyCell).AlignCenter().Text(index++.ToString());
                    table.Cell().Element(BodyCell).AlignLeft().Text(item.Material ?? "-");
                    table.Cell().Element(BodyCell).AlignLeft().Text(item.Tipe ?? "-");
                    table.Cell().Element(BodyCell).AlignLeft().Text(item.Satuan ?? "-");
                    table.Cell().Element(BodyCell).AlignRight().Text(Num(item.StockSystem));
                    table.Cell().Element(BodyCell).AlignRight().Text(Num(item.StockActual));
                    var selisihCell = table.Cell().Element(BodyCell).AlignRight();
                    selisihCell.Text(text =>
                    {
                        var span = text.Span(Num(item.Selisih));
                        if (item.Selisih < 0)
                        {
                            span.FontColor(Colors.Red.Medium);
                        }
                        else if (item.Selisih > 0)
                        {
                            span.FontColor(Colors.Green.Darken2);
                        }
                    });
                    table.Cell().Element(BodyCell).AlignLeft()
                        .Text(string.IsNullOrWhiteSpace(item.Keterangan) ? "-" : item.Keterangan);
                }

                if (index == 1)
                {
                    table.Cell().ColumnSpan(8).Element(BodyCell)
                        .AlignCenter()
                        .Text("Tidak ada data.")
                        .FontColor(Colors.Grey.Darken1);
                }
            });

            static IContainer HeadCell(IContainer container) =>
                container.Border(0.5f)
                    .Background(Colors.Grey.Lighten4)
                    .PaddingVertical(6)
                    .PaddingHorizontal(8);

            static IContainer BodyCell(IContainer container) =>
                container.Border(0.5f)
                    .PaddingVertical(5)
                    .PaddingHorizontal(8);
        }

        private void PengesahanSection(IContainer container)
        {
            container.Column(col =>
            {
                col.Item().AlignCenter().Text("PENGESAHAN")
                    .Bold()
                    .FontSize(12)
                    .FontColor(Colors.Grey.Darken2);

                col.Item().PaddingTop(6).AlignCenter()
                    .Text(_vm.PengesahanNote ?? string.Empty)
                    .FontSize(10);

                col.Item().PaddingTop(10).AlignCenter().Element(e =>
                {
                    if (_qr != null && _qr.Length > 0)
                    {
                        e.Height(110).Width(110).Image(_qr).FitArea();
                    }
                    else
                    {
                        e.Height(110).Width(110).Border(0.8f).AlignCenter().AlignMiddle()
                            .Text("QR")
                            .FontColor(Colors.Grey.Lighten1);
                    }
                });

                col.Item().PaddingTop(6).AlignCenter()
                    .Text(_vm.CompanyName ?? string.Empty)
                    .Bold()
                    .FontSize(11);
            });
        }

        private static void KeyValue(IContainer container, string label, string value)
        {
            container.Row(row =>
            {
                row.ConstantItem(90).AlignLeft().Text(label).SemiBold();
                row.ConstantItem(8).AlignCenter().Text(":");
                row.RelativeItem().Text(value ?? "-");
            });
        }

        private static string Num(int value) => value.ToString("N0", Id);

        private static byte[]? GenerateQr(string payload)
        {
            if (string.IsNullOrWhiteSpace(payload))
                return null;

            using var generator = new QRCodeGenerator();
            var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
            using var qrCode = new PngByteQRCode(data);
            return qrCode.GetGraphic(5);
        }
    }
}
