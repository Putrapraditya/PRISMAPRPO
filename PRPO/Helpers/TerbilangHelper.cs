public static class TerbilangHelper
{
    private static readonly string[] Satuan =
    {
        "", "satu", "dua", "tiga", "empat", "lima",
        "enam", "tujuh", "delapan", "sembilan", "sepuluh", "sebelas"
    };

    public static string ToTerbilang(decimal number)
    {
        if (number == 0)
            return "nol rupiah";

        if (number < 0)
            return "minus " + ToTerbilang(Math.Abs(number));

        // Bulatkan ke 2 desimal agar decimalPart akurat
        number = Math.Round(number, 2, MidpointRounding.AwayFromZero);

        long integerPart = (long)number;
        int decimalPart = (int)((number - integerPart) * 100);

        var kalimat = IntegerToTerbilang(integerPart).Trim();
        if (string.IsNullOrWhiteSpace(kalimat))
            kalimat = "nol";

        string result = kalimat + " rupiah";

        if (decimalPart > 0)
        {
            result += " koma " + IntegerToTerbilang(decimalPart).Trim();
        }

        // Rapikan spasi ganda yang mungkin muncul
        return System.Text.RegularExpressions.Regex.Replace(result, @"\s+", " ").Trim();
    }

    private static string IntegerToTerbilang(long number)
    {
        if (number == 0) return "";

        if (number < 12)
            return Satuan[number];

        if (number < 20)
            return Satuan[number - 10] + " belas";

        if (number < 100)
        {
            var puluh = Satuan[number / 10] + " puluh";
            var satuan = number % 10 == 0 ? "" : " " + Satuan[number % 10];
            return puluh + satuan;
        }

        if (number < 200)
            return "seratus" + (number == 100 ? "" : " " + IntegerToTerbilang(number - 100));

        if (number < 1000)
        {
            var ratus = Satuan[number / 100] + " ratus";
            var sisa = number % 100 == 0 ? "" : " " + IntegerToTerbilang(number % 100);
            return ratus + sisa;
        }

        if (number < 2000)
            return "seribu" + (number == 1000 ? "" : " " + IntegerToTerbilang(number - 1000));

        if (number < 1_000_000)
        {
            var ribu = IntegerToTerbilang(number / 1000) + " ribu";
            var sisa = number % 1000 == 0 ? "" : " " + IntegerToTerbilang(number % 1000);
            return ribu + sisa;
        }

        if (number < 1_000_000_000)
        {
            var juta = IntegerToTerbilang(number / 1_000_000) + " juta";
            var sisa = number % 1_000_000 == 0 ? "" : " " + IntegerToTerbilang(number % 1_000_000);
            return juta + sisa;
        }

        if (number < 1_000_000_000_000)
        {
            var miliar = IntegerToTerbilang(number / 1_000_000_000) + " miliar"; // ejaan baku
            var sisa = number % 1_000_000_000 == 0 ? "" : " " + IntegerToTerbilang(number % 1_000_000_000);
            return miliar + sisa;
        }

        {
            var triliun = IntegerToTerbilang(number / 1_000_000_000_000) + " triliun"; // ejaan baku
            var sisa = number % 1_000_000_000_000 == 0 ? "" : " " + IntegerToTerbilang(number % 1_000_000_000_000);
            return triliun + sisa;
        }
    }
}
