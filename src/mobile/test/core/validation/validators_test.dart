import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/validation/validators.dart';

void main() {
  group('email', () {
    test('required and format', () {
      expect(Validators.email(''), FieldError.required);
      expect(Validators.email('  '), FieldError.required);
      expect(Validators.email('a@b'), FieldError.emailInvalid);
      expect(Validators.email('a b@c.com'), FieldError.emailInvalid);
      expect(Validators.email(' a@b.co '), isNull);
    });
  });

  group('new password', () {
    test('length, letter and digit', () {
      expect(Validators.newPassword(''), FieldError.required);
      expect(Validators.newPassword('abc123'), FieldError.passwordShort);
      expect(Validators.newPassword('abcdefgh'), FieldError.passwordWeak);
      expect(Validators.newPassword('12345678'), FieldError.passwordWeak);
      expect(Validators.newPassword('abcd1234'), isNull);
      expect(Validators.newPassword('كلمةسر12'), isNull);
    });

    test('confirmation must match', () {
      expect(Validators.confirmPassword('', 'abcd1234'), FieldError.required);
      expect(Validators.confirmPassword('abcd1235', 'abcd1234'), FieldError.passwordMismatch);
      expect(Validators.confirmPassword('abcd1234', 'abcd1234'), isNull);
    });
  });

  group('code', () {
    test('six digits, Arabic-Indic digits accepted', () {
      expect(Validators.code(''), FieldError.required);
      expect(Validators.code('12345'), FieldError.codeInvalid);
      expect(Validators.code('12a456'), FieldError.codeInvalid);
      expect(Validators.code('123456'), isNull);
      expect(Validators.code('١٢٣٤٥٦'), isNull);
    });

    test('otpCode follows the length from the API (4-8), any 4-8 digits when unknown', () {
      expect(Validators.otpCode('', 4), FieldError.required);
      expect(Validators.otpCode('1234', 4), isNull);
      expect(Validators.otpCode('123456', 4), FieldError.otpCodeInvalid);
      expect(Validators.otpCode('123456', 6), isNull);
      expect(Validators.otpCode('1234', 6), FieldError.otpCodeInvalid);
      expect(Validators.otpCode('١٢٣٤', 4), isNull);
      expect(Validators.otpCode('12a4', 4), FieldError.otpCodeInvalid);
      expect(Validators.otpCode('1234', null), isNull);
      expect(Validators.otpCode('12345678', null), isNull);
      expect(Validators.otpCode('123', null), FieldError.otpCodeInvalid);
      expect(Validators.otpCode('123456789', null), FieldError.otpCodeInvalid);
      expect(Validators.otpCode('1234', 99), isNull, reason: 'out-of-range length is ignored');
      expect(Validators.otpMaxLength(4), 4);
      expect(Validators.otpMaxLength(null), 8);
      expect(Validators.otpMaxLength(2), 8);
    });

    test('normalizeCode trims and converts Arabic-Indic digits', () {
      expect(Validators.normalizeCode(' ١٢٣٤٥٦ '), '123456');
    });
  });

  group('Saudi mobile', () {
    test('accepted forms normalize to +9665xxxxxxxx', () {
      for (final input in [
        '0512345678',
        '512345678',
        '+966512345678',
        '00966512345678',
        '966512345678',
        '05 1234 5678',
        '٠٥١٢٣٤٥٦٧٨',
        '(051) 234-5678',
      ]) {
        expect(Validators.normalizeSaMobile(input), '+966512345678', reason: input);
      }
    });

    test('rejected forms', () {
      for (final input in ['', '0412345678', '05123', '+971512345678', 'abc', '05123456789']) {
        expect(Validators.normalizeSaMobile(input), isNull, reason: input);
      }
      expect(Validators.saMobile(''), FieldError.required);
      expect(Validators.saMobile('0412345678'), FieldError.mobileInvalid);
      expect(Validators.saMobile('0512345678'), isNull);
    });
  });

  group('names', () {
    test('full name needs 2+ characters', () {
      expect(Validators.fullName(''), FieldError.required);
      expect(Validators.fullName('A'), FieldError.nameShort);
      expect(Validators.fullName('سارة'), isNull);
    });
  });
}
