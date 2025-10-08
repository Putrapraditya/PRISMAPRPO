using System.Text;

namespace PRPO.Helpers
{
    public static class StringSanitizer
    {
        public static string NormalizeText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (!char.IsWhiteSpace(ch))
                {
                    builder.Append(char.ToUpperInvariant(ch));
                }
            }

            return builder.ToString();
        }

        public static string NormalizeKey(params string?[] values)
        {
            if (values == null || values.Length == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append('|');
                }

                builder.Append(NormalizeText(values[i]));
            }

            return builder.ToString();
        }
    }
}
