public static class TerbilangHelper
{
    private static readonly string[] Satuan = { "", "satu", "dua", "tiga", "empat", "lima", "enam", "tujuh", "delapan", "sembilan", "sepuluh", "sebelas" };

    public static string ToTerbilang(decimal number)
    {
        if (number < 0)
            return "minus " + ToTerbilang(Math.Abs(number));

        long integerPart = (long)number;
        int decimalPart = (int)((number - integerPart) * 100);

        string result = IntegerToTerbilang(integerPart) + " rupiah";

        if (decimalPart > 0)
        {
            result += " koma " + IntegerToTerbilang(decimalPart);
        }

        return result;
    }

    private static string IntegerToTerbilang(long number)
    {
        if (number < 12)
            return Satuan[number];
        if (number < 20)
            return Satuan[number - 10] + " belas";
        if (number < 100)
            return Satuan[number / 10] + " puluh " + Satuan[number % 10];
        if (number < 200)
            return "seratus " + IntegerToTerbilang(number - 100);
        if (number < 1000)
            return Satuan[number / 100] + " ratus " + IntegerToTerbilang(number % 100);
        if (number < 2000)
            return "seribu " + IntegerToTerbilang(number - 1000);
        if (number < 1000000)
            return IntegerToTerbilang(number / 1000) + " ribu " + IntegerToTerbilang(number % 1000);
        if (number < 1000000000)
            return IntegerToTerbilang(number / 1000000) + " juta " + IntegerToTerbilang(number % 1000000);
        if (number < 1000000000000)
            return IntegerToTerbilang(number / 1000000000) + " milyar " + IntegerToTerbilang(number % 1000000000);

        return IntegerToTerbilang(number / 1000000000000) + " trilyun " + IntegerToTerbilang(number % 1000000000000);
    }
}