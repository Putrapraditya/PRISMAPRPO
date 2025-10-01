using System.Text;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Drawing.Processing; // DrawText
using SixLabors.ImageSharp.Processing;         // Mutate

namespace PRPO.Web.Services
{
    public class CaptchaService : ICaptchaService
    {
        public (string text, byte[] png) Generate(int length = 6)
        {
            // Generate angka
            var rand = new Random();
            var sb = new StringBuilder();
            for (int i = 0; i < length; i++) sb.Append(rand.Next(0, 10));
            var text = sb.ToString();

            // Kanvas
            using var image = new Image<Rgba32>(160, 60, Color.White);

            // Font (pilih font yang ada di server; Arial biasanya tersedia, kalau tidak ganti)
            var font = SystemFonts.CreateFont("Arial", 28, FontStyle.Bold);

            // Gambar teks
            image.Mutate(ctx =>
            {
                ctx.DrawText(text, font, Color.Black, new PointF(20, 10));
            });

            // PNG output
            using var ms = new MemoryStream();
            image.SaveAsPng(ms);
            return (text, ms.ToArray());
        }
    }
}
