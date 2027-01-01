import 'dart:convert';
import 'dart:io';

/// Values for the on-device e2e tests. They come from `--dart-define` only; nothing is hard-coded or stored in the
/// repo. `scripts/mobile-e2e.ps1` passes them on the command line.
abstract final class E2eEnv {
  /// Staging API as the device sees it, e.g. `http://100.123.153.8:5300` (Android emulator can use the same address).
  static const String apiBaseUrl = String.fromEnvironment('API_BASE_URL');

  /// Value of the staging `X-Test-Support-Key` header (`docs/operations/environments.md` §9a).
  static const String testSupportKey = String.fromEnvironment('TEST_SUPPORT_KEY');

  /// A `uat-*@dsr.local` client account (email + password sign-in).
  static const String clientEmail = String.fromEnvironment('E2E_CLIENT_EMAIL');
  static const String clientPassword = String.fromEnvironment('E2E_CLIENT_PASSWORD');

  /// Optional: an E.164 phone listed in staging `TestSupport:AllowedPhones`. Empty = the OTP test is skipped.
  static const String clientPhone = String.fromEnvironment('E2E_CLIENT_PHONE');

  /// Optional second phone (same rules, its own account). The re-auth lock test signs in with it, because the re-auth
  /// code goes to the signed-in account's own number and every number has a cap of 5 codes a day and 1 per 60 s.
  static const String clientPhone2 = String.fromEnvironment('E2E_CLIENT_PHONE_2');

  static String? get missing {
    if (apiBaseUrl.isEmpty) return 'API_BASE_URL';
    if (clientEmail.isEmpty) return 'E2E_CLIENT_EMAIL';
    if (clientPassword.isEmpty) return 'E2E_CLIENT_PASSWORD';
    return null;
  }
}

/// Reads the newest code the staging dev senders "sent" (`GET /api/test-support/outbox/latest`).
class TestSupportClient {
  TestSupportClient({String? baseUrl, String? key})
      : _baseUrl = baseUrl ?? E2eEnv.apiBaseUrl,
        _key = key ?? E2eEnv.testSupportKey;

  final String _baseUrl;
  final String _key;

  /// [kind] is `otp` (SMS files) or `email`. Polls up to [timeout] for a code newer than [after].
  Future<String> latestCode(
    String to, {
    String kind = 'otp',
    DateTime? after,
    Duration timeout = const Duration(seconds: 20),
  }) async {
    if (_key.isEmpty) throw StateError('TEST_SUPPORT_KEY was not passed with --dart-define');
    final client = HttpClient();
    final deadline = DateTime.now().add(timeout);
    try {
      while (true) {
        final uri = Uri.parse('$_baseUrl/api/test-support/outbox/latest')
            .replace(queryParameters: {'to': to, 'kind': kind});
        final req = await client.getUrl(uri);
        req.headers.set('X-Test-Support-Key', _key);
        final res = await req.close();
        final body = await res.transform(utf8.decoder).join();
        if (res.statusCode == 200) {
          final json = jsonDecode(body) as Map<String, dynamic>;
          final sentAt = DateTime.tryParse('${json['sentAt']}');
          final code = json['code'] as String?;
          if (code != null && code.isNotEmpty && (after == null || sentAt == null || sentAt.isAfter(after))) {
            return code;
          }
        }
        if (DateTime.now().isAfter(deadline)) {
          throw StateError('No $kind code for the test recipient within ${timeout.inSeconds}s (last status ${res.statusCode})');
        }
        await Future<void>.delayed(const Duration(seconds: 1));
      }
    } finally {
      client.close(force: true);
    }
  }
}
