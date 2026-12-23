namespace Platform.Modules.Identity.Application;

/// <summary>Normalizes Saudi mobile numbers to E.164 <c>+9665XXXXXXXX</c> (FR-02). Anything else is rejected.</summary>
public static class SaudiMobile
{
    /// <summary>Accepts +9665…, 009665…, 9665…, 05… and 5… with spaces, dashes, brackets and Arabic-Indic digits.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var digits = new System.Text.StringBuilder(input.Length);
        foreach (var c in input.Trim())
        {
            if (c is >= '0' and <= '9')
            {
                digits.Append(c);
            }
            else if (c is >= '٠' and <= '٩')
            {
                digits.Append((char)('0' + (c - '٠')));
            }
            else if (c is >= '۰' and <= '۹')
            {
                digits.Append((char)('0' + (c - '۰')));
            }
            else if (c is ' ' or '-' or '(' or ')' or '.' or '+')
            {
                // separators and the plus sign are ignored (a plus anywhere else is checked by the length rules below)
            }
            else
            {
                return null;
            }
        }

        var number = digits.ToString();
        if (number.StartsWith("00966", StringComparison.Ordinal))
        {
            number = number[5..];
        }
        else if (number.StartsWith("966", StringComparison.Ordinal))
        {
            number = number[3..];
        }
        else if (number.StartsWith('0'))
        {
            number = number[1..];
        }

        // National significant number: 5 followed by 8 digits.
        return number.Length == 9 && number[0] == '5' ? "+966" + number : null;
    }

    /// <summary>Masks all but the last three digits: <c>+966•••••678</c>.</summary>
    public static string Mask(string e164) => e164.Length > 7 ? e164[..4] + new string('•', e164.Length - 7) + e164[^3..] : e164;
}
