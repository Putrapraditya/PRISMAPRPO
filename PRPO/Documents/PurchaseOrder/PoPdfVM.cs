using System;
using System.Collections.Generic;

namespace PRPO.Web.Documents.PurchaseOrder
{
    public class PoItemVM
    {
        public int No { get; set; }
        public string Material { get; set; } = "";
        public string Satuan { get; set; } = "";
        public decimal Qty { get; set; }
        public decimal HargaSatuan { get; set; }
        public decimal DiskonPersen { get; set; }
        public decimal HargaDiskon { get; set; }
        public decimal Total { get; set; }
    }

    public class PoPdfVM
    {
        // Header
        public string NomorPO { get; set; } = "-";
        public string NamaProyek { get; set; } = "-";
        public string NomorRAB { get; set; } = "-";
        public DateTime Tanggal { get; set; }

        // Bank
        public string AccountNumber { get; set; } = "-";
        public string AccountName { get; set; } = "-";
        public string BankCode { get; set; } = "-";
        public string BankName { get; set; } = "-";

        // Info RAB
        public string TipeRAB { get; set; } = "-";
        public string KategoriRab { get; set; } = "-";
        public string Tahap { get; set; } = "-";
        public string TipeUnit { get; set; } = "-";
        public string UraianPekerjaan { get; set; } = "-";

        // Items
        public List<PoItemVM> Items { get; set; } = new();

        // Summary
        public decimal PpnPersen { get; set; }
        public decimal JumlahBiaya { get; set; }
        public decimal BiayaPPN { get; set; }
        public decimal Ongkir { get; set; }
        public decimal SubTotal { get; set; }
        public string Terbilang { get; set; } = "";

        // Row 4
        public string? VendorPenerima { get; set; }
        public string? AlamatPengirim { get; set; }
    }

    public class EmployeeBankInfo
    {
        public string? BankCode { get; set; }
        public string? BankName { get; set; }
        public string? AccountNumber { get; set; }
        public string? AccountName { get; set; }
    }
}
