using System.Collections.Generic;
using System.Linq;

namespace PRPO.Core.Entities.ViewModel
{
    public class InfraImportRowResult
    {
        public int RowNumber { get; set; }
        public string NamaBarang { get; set; } = string.Empty;
        public string Group { get; set; } = string.Empty;
        public string Tipe { get; set; } = string.Empty;
        public string Merk { get; set; } = string.Empty;
        public string Satuan { get; set; } = string.Empty;
        public decimal? Harga { get; set; }
        public string Stock { get; set; } = string.Empty;
        public int? StockAwal { get; set; }
        public bool Inserted { get; set; }
        public bool IsDuplicate { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class InfraImportResultViewModel
    {
        public List<InfraImportRowResult> Rows { get; set; } = new();
        public string? ErrorMessage { get; set; }
        public bool HasResult => Rows.Count > 0 || !string.IsNullOrEmpty(ErrorMessage);
        public int InsertedCount => Rows.Count(r => r.Inserted);
        public int DuplicateCount => Rows.Count(r => r.IsDuplicate);
    }

    public class UpahImportRowResult
    {
        public int RowNumber { get; set; }
        public string NamaPekerjaan { get; set; } = string.Empty;
        public string Group { get; set; } = string.Empty;
        public string Satuan { get; set; } = string.Empty;
        public decimal? Harga { get; set; }
        public bool Inserted { get; set; }
        public bool IsDuplicate { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class UpahImportResultViewModel
    {
        public List<UpahImportRowResult> Rows { get; set; } = new();
        public string? ErrorMessage { get; set; }
        public bool HasResult => Rows.Count > 0 || !string.IsNullOrEmpty(ErrorMessage);
        public int InsertedCount => Rows.Count(r => r.Inserted);
        public int DuplicateCount => Rows.Count(r => r.IsDuplicate);
    }

    public class SewaImportRowResult
    {
        public int RowNumber { get; set; }
        public string NamaSewa { get; set; } = string.Empty;
        public string Group { get; set; } = string.Empty;
        public string Satuan { get; set; } = string.Empty;
        public decimal? Harga { get; set; }
        public bool Inserted { get; set; }
        public bool IsDuplicate { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class SewaImportResultViewModel
    {
        public List<SewaImportRowResult> Rows { get; set; } = new();
        public string? ErrorMessage { get; set; }
        public bool HasResult => Rows.Count > 0 || !string.IsNullOrEmpty(ErrorMessage);
        public int InsertedCount => Rows.Count(r => r.Inserted);
        public int DuplicateCount => Rows.Count(r => r.IsDuplicate);
    }
}
