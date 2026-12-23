namespace Platform.Modules.Identity.Application;

/// <summary>Password policy for email sign-up: 8-128 characters with at least one letter and one digit.</summary>
public static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    /// <summary>Returns the broken rules (empty when the password is acceptable).</summary>
    public static IReadOnlyList<string> Check(string? password)
    {
        var problems = new List<string>();
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
        {
            problems.Add("too_short");
        }
        else if (password.Length > MaxLength)
        {
            problems.Add("too_long");
        }

        if (!string.IsNullOrEmpty(password))
        {
            if (!password.Any(char.IsLetter))
            {
                problems.Add("needs_letter");
            }

            if (!password.Any(char.IsDigit))
            {
                problems.Add("needs_digit");
            }
        }

        return problems;
    }
}
