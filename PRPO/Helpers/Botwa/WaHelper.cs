public static class WaHelper
{
    /// Normalisasi nomor Indonesia: "0812..." -> "62812...", hapus spasi/tanda baca.
    public static string NormalizePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = new string(raw.Where(char.IsDigit).ToArray()); // keep digits only
        if (s.StartsWith("0")) s = "62" + s.Substring(1);
        if (s.StartsWith("62")) return s;
        // Kalau sudah internasional tanpa plus (mis. 628xxxxxxxxx) biarkan.
        // Kalau pakai +62 dan di-strip jadi 62..., sudah aman.
        return s;
    }

    /// Bangun body pesan WA sesuai template yang kamu minta.
    public static string BuildPoMessage(string noPo)
    {
        return
$@"Dear Bapak/Ibu

Dengan Hormat,
Berikut kami kirimkan *Purchase Order* dengan Nomor *{noPo}*.

Mohon untuk *segera diproses* sesuai dengan ketentuan yang berlaku.

*Catatan penting* :
• Mohon cantumkan nomor PO pada setiap dokumen pengiriman dan invoice
• Pastikan barang yang dikirim sesuai dengan spesifikasi yang tertera pada PO
• Konfirmasi ketersediaan barang dan estimasi waktu pengiriman

Terima kasih atas perhatian dan kerjasamanya.

Best regards,  
*PT. Prisma Properties*

Pesan ini dikirim secara otomatis oleh *sistem*. Mohon jangan membalas pesan ini.";
    }
}
