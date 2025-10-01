using System.ComponentModel.DataAnnotations;

public class NotificationOutbox
{
    public Guid Id { get; set; }
    public string Type { get; set; } = default!;
    public string Payload { get; set; } = default!;
    public byte Status { get; set; }
    public int Attempt { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }
    public string? LastError { get; set; }

    [Timestamp]                   // ⬅️ penting
    public byte[] RowVersion { get; set; } = null!;  // ⬅️ JANGAN di-inisialisasi ke byte[] {}
}

public class Notification
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = default!;
    public string Title { get; set; } = default!;
    public string? Message { get; set; }
    public string? Url { get; set; }
    public byte Severity { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadAtUtc { get; set; }
    public string? Metadata { get; set; }

    [Timestamp]                   // ⬅️ penting
    public byte[] RowVersion { get; set; } = null!;  // ⬅️ JANGAN di-inisialisasi
}



public record NotificationPayload(
    string UserId,
    string Title,
    string Message,
    string? Url = null,
    byte Severity = 1
);