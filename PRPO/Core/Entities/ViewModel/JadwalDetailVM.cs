using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;


public class JadwalDetailVM
{
    public Guid Id { get; set; }
    public string NomorJadwal { get; set; } = "";
    public string NamaProyek { get; set; } = "";
    public string? SiteManagerName { get; set; }
    public int? Tahap { get; set; }
    public string? Kategori { get; set; }
    public string? SkemaPembayaran { get; set; }
    public bool IsBorongan => string.Equals(SkemaPembayaran, "borongan", StringComparison.OrdinalIgnoreCase);

    // Header dates
    public DateTime? TglMulai { get; set; }
    public DateTime? TglSelesai { get; set; }
    public int? JumlahHari { get; set; }
    public string TglMulaiDisp => TglMulai?.ToString("dd-MMM-yyyy HH:mm") ?? "-";
    public string TglSelesaiDisp => TglSelesai?.ToString("dd-MMM-yyyy HH:mm") ?? "-";

    // Non-Unit header fields
    public string? UraianGlobalId { get; set; }
    public string? UraianGlobalName { get; set; }
    public decimal? BobotGlobal { get; set; }

    public List<JadwalDetailTermVM> Terms { get; set; } = new();
}

public class JadwalDetailTermVM
{
    public int TermIndex { get; set; }
    public Guid? TerminId { get; set; }
    public string? TerminName { get; set; }
    public decimal? Bobot { get; set; }

    public Guid? NoRabId { get; set; }
    public string? NoRAB { get; set; }

    public List<JadwalDetailItemVM> Items { get; set; } = new();
}

public class JadwalDetailItemVM
{
    public Guid Id { get; set; }               // MsJadwalDtl.Id
    public string? NamaPekerjaan { get; set; }
    public int? Hari { get; set; }
    [DataType(DataType.Date)] public DateTime? StartDate { get; set; }
    [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
}

