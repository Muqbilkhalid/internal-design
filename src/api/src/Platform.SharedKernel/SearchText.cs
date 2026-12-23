using System.Text;

namespace Platform.SharedKernel;

/// <summary>
/// Same rule as the SQL function <c>app.normalize_search</c> (ERD 3.8, review M2-1): alef forms to alef, U+0649 to ya,
/// ta marbuta to ha, Arabic-Indic and Persian digits to 0-9, tatweel and tashkeel removed, lower case.
/// Use it on every search term before comparing with the generated search columns.
/// </summary>
public static class SearchText
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case 'أ' or 'إ' or 'آ' or 'ٱ':
                    builder.Append('ا');
                    break;
                case 'ى':
                    builder.Append('ي');
                    break;
                case 'ة':
                    builder.Append('ه');
                    break;
                case >= '٠' and <= '٩':
                    builder.Append((char)('0' + (c - '٠')));
                    break;
                case >= '۰' and <= '۹':
                    builder.Append((char)('0' + (c - '۰')));
                    break;
                case 'ـ' or (>= 'ً' and <= 'ٟ') or 'ٰ':
                    break;
                default:
                    builder.Append(char.ToLowerInvariant(c));
                    break;
            }
        }

        return builder.ToString();
    }
}
