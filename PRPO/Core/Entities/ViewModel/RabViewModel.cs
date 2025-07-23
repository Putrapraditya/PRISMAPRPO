using PRPO.Core.Entities;

public class RabViewModel
{
    public Guid? IdRAB { get; set; }
    public int? Tahap { get; set; }
    public string? TipeUnit { get; set; }
    public string? Tipe { get; set; }
    public string? Kategori { get; set; }
}

public class PekerjaanViewModel
{
    public Guid? Id { get; set; }
    public string? KodePekerjaan { get; set; }
    public string? NamaPekerjaan { get; set; }
    public string? GroupId { get; set; }
    public string? SatuanId { get; set; }
}

public class MaterialViewModel
{
    public Guid? Id { get; set; }
    public string? KodeBarang { get; set; }
    public string? NamaBarang { get; set; }
    public string? GroupId { get; set; }
    public string? SatuanId { get; set; }
    public string? TipeId { get; set; }
    public string? MerkId { get; set; }
}

public class AddDetailRabViewModel
{
    // Untuk menampilkan informasi header RAB
    public RabViewModel? RabHeader { get; set; }

    // Untuk form input detail RAB
    public RabDetail? RabDetail { get; set; }

    public RabViewModel? RabData { get; set; }
    public List<PekerjaanViewModel>? PekerjaanList { get; set; }
    public List<MaterialViewModel>? MaterialList { get; set; }
}
