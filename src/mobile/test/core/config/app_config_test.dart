import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/config/app_config.dart';

void main() {
  test('a release build refuses a non-https API URL', () {
    expect(
      () => AppConfig.assertSecureForBuild(url: 'http://100.123.153.8:5300', release: true),
      throwsA(isA<StateError>()),
    );
  });

  test('a release build accepts https; debug and profile builds accept http', () {
    expect(() => AppConfig.assertSecureForBuild(url: 'https://api.example.com', release: true), returnsNormally);
    expect(() => AppConfig.assertSecureForBuild(url: 'http://100.123.153.8:5300', release: false), returnsNormally);
  });
}
