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
