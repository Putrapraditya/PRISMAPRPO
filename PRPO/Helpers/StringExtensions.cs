using System;
using System.Text.RegularExpressions;


    public static class StringExtensions
    {
        /// <summary>
        /// Hilangkan semua nol di depan pada bagian numerik string.
        /// Contoh:
        ///     "GRP001" → "GRP1"
        ///     "U00003" → "3"
        /// </summary>
        public static string RemoveLeadingZeros(this string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            // Pisahkan prefix dan nomor
            int i = 0;
            while (i < input.Length && !char.IsDigit(input[i]))
                i++;

            if (i >= input.Length)
                return input;

            string prefix = input.Substring(0, i);
            string numberPart = input.Substring(i);

            if (int.TryParse(numberPart, out int numericValue))
            {
                return prefix + numericValue.ToString(); // GRP001 → GRP1
            }

            return input; // Jika tidak bisa parse, kembalikan asli
        }

        /// <summary>
        /// Ambil angka murni dari string dengan menghilangkan nol di depan.
        /// Contoh:
        ///     "GRP001" → 1
        ///     "U00003" → 3
        /// </summary>
        public static int ExtractNumber(this string input)
        {
            if (string.IsNullOrEmpty(input))
                return 0;

            int i = 0;
            while (i < input.Length && !char.IsDigit(input[i]))
                i++;

            if (i >= input.Length)
                return 0;

            string numberPart = input.Substring(i);

            if (int.TryParse(numberPart, out int numericValue))
            {
                return numericValue; // U00003 → 3
            }

            return 0;
        }
    }
