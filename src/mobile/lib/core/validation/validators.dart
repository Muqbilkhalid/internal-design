/// Pure validators and normalizers for the account forms. They return a key of the error (or null), never text:
/// screens map the key to a localized message. The server stays the authority; these only save a round trip.
enum FieldError {
  required,
  emailInvalid,
  passwordShort,
  passwordWeak,
  passwordMismatch,
  mobileInvalid,
  codeInvalid,
  otpCodeInvalid,
  nameShort,
}

abstract final class Validators {
  static final RegExp _email = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  /// Policy assumption (same as the web sign-up): at least 8 characters with a letter and a digit.
  static const int minPasswordLength = 8;

  static FieldError? email(String? value) {
    final text = value?.trim() ?? '';
    if (text.isEmpty) return FieldError.required;
    return _email.hasMatch(text) ? null : FieldError.emailInvalid;
  }

  static FieldError? requiredText(String? value) =>
      (value == null || value.trim().isEmpty) ? FieldError.required : null;

  static FieldError? fullName(String? value) {
    final text = value?.trim() ?? '';
    if (text.isEmpty) return FieldError.required;
    return text.length < 2 ? FieldError.nameShort : null;
  }

  /// New password: length and mix. (Sign-in only checks "not empty", the server decides.)
  static FieldError? newPassword(String? value) {
    final text = value ?? '';
    if (text.isEmpty) return FieldError.required;
    if (text.length < minPasswordLength) return FieldError.passwordShort;
    final hasLetter = text.contains(RegExp(r'\p{L}', unicode: true));
    final hasDigit = text.contains(RegExp(r'\d'));
    return (hasLetter && hasDigit) ? null : FieldError.passwordWeak;
  }

  static FieldError? confirmPassword(String? value, String original) {
    if (value == null || value.isEmpty) return FieldError.required;
    return value == original ? null : FieldError.passwordMismatch;
  }

  /// A 6-digit code (email code, SMS code). Arabic-Indic digits are accepted and normalized.
  static FieldError? code(String? value) {
    final text = normalizeDigits(value ?? '').trim();
    if (text.isEmpty) return FieldError.required;
    return RegExp(r'^\d{6}$').hasMatch(text) ? null : FieldError.codeInvalid;
  }

  /// An SMS code whose length comes from the API (`codeLength`, 4-8). With no known length (not received yet)
  /// any 4-8 digits pass; the server decides.
  static FieldError? otpCode(String? value, int? length) {
    final text = normalizeDigits(value ?? '').trim();
    if (text.isEmpty) return FieldError.required;
    final ok = (length != null && length >= minOtpLength && length <= maxOtpLength)
        ? RegExp('^\\d{$length}\$').hasMatch(text)
        : RegExp('^\\d{$minOtpLength,$maxOtpLength}\$').hasMatch(text);
    return ok ? null : FieldError.otpCodeInvalid;
  }

  static const int minOtpLength = 4;
  static const int maxOtpLength = 8;

  /// Max characters of the SMS code field for a given [length] (null = the largest allowed).
  static int otpMaxLength(int? length) =>
      (length != null && length >= minOtpLength && length <= maxOtpLength) ? length : maxOtpLength;

  /// Saudi mobile: see [normalizeSaMobile].
  static FieldError? saMobile(String? value) {
    if ((value ?? '').trim().isEmpty) return FieldError.required;
    return normalizeSaMobile(value!) == null ? FieldError.mobileInvalid : null;
  }

  /// Turns Arabic-Indic (٠-٩) and Persian digits into 0-9.
  static String normalizeDigits(String input) {
    final buffer = StringBuffer();
    for (final unit in input.runes) {
      if (unit >= 0x0660 && unit <= 0x0669) {
        buffer.writeCharCode(unit - 0x0660 + 0x30);
      } else if (unit >= 0x06F0 && unit <= 0x06F9) {
        buffer.writeCharCode(unit - 0x06F0 + 0x30);
      } else {
        buffer.writeCharCode(unit);
      }
    }
    return buffer.toString();
  }

  /// `05xxxxxxxx`, `5xxxxxxxx`, `+9665xxxxxxxx`, `009665xxxxxxxx` or `9665xxxxxxxx` -> `+9665xxxxxxxx`;
  /// null when it is not a Saudi mobile number. Assumption: Phase 1 numbers are Saudi (+966) only.
  static String? normalizeSaMobile(String input) {
    var digits = normalizeDigits(input).replaceAll(RegExp(r'[\s\-().]'), '');
    if (digits.startsWith('+')) digits = digits.substring(1);
    if (digits.startsWith('00')) digits = digits.substring(2);
    if (digits.startsWith('966')) {
      digits = digits.substring(3);
    } else if (digits.startsWith('0')) {
      digits = digits.substring(1);
    }
    return RegExp(r'^5\d{8}$').hasMatch(digits) ? '+966$digits' : null;
  }

  static String normalizeCode(String input) => normalizeDigits(input).trim();
}
