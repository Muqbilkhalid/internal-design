import 'dart:async';
import 'dart:io' show Platform;

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:smart_auth/smart_auth.dart';

/// Gives the code of an incoming SMS to the code boxes (p14 / CR-6).
///
/// Android: the SMS User Consent API. The system asks the user once to share ONE message; no app hash is needed, so
/// it works with the plain Msegat text `Pin Code is: xxxx`. iOS has no such API: the keyboard offers the code through
/// `AutofillHints.oneTimeCode` on the boxes' input. Behind this interface so widget tests can fake it.
abstract class SmsCodeSource {
  /// Starts waiting for one SMS. Completes with the digits found in it, or null (user said no, timeout, stopped).
  Future<String?> waitForCode(int length);

  /// Stops waiting (screen closed or code typed by hand).
  Future<void> stop();
}

/// Never delivers anything (iOS, tests, platforms without the API).
class NoSmsCodeSource implements SmsCodeSource {
  const NoSmsCodeSource();

  @override
  Future<String?> waitForCode(int length) => Completer<String?>().future;

  @override
  Future<void> stop() async {}
}

/// Android SMS User Consent through the `smart_auth` plugin.
class AndroidSmsUserConsentSource implements SmsCodeSource {
  AndroidSmsUserConsentSource([SmartAuth? auth]) : _auth = auth ?? SmartAuth.instance;

  final SmartAuth _auth;

  @override
  Future<String?> waitForCode(int length) async {
    try {
      final result = await _auth.getSmsWithUserConsentApi();
      final sms = result.data?.sms; // data is null unless the user agreed and a message came
      if (sms == null) return null;
      return extractCode(sms, length); // our own matcher: exactly [length] digits, not the plugin's guess
    } catch (_) {
      return null; // auto-fill is a convenience: never break the screen
    }
  }

  @override
  Future<void> stop() async {
    try {
      await _auth.removeUserConsentApiListener();
    } catch (_) {}
  }

  /// The first run of exactly [length] digits in [sms] (`Pin Code is: 1234` -> 1234), else null.
  @visibleForTesting
  static String? extractCode(String sms, int length) {
    final match = RegExp('(?<!\\d)\\d{$length}(?!\\d)').firstMatch(sms);
    return match?.group(0);
  }
}

final smsCodeSourceProvider = Provider<SmsCodeSource>((ref) {
  if (!kIsWeb && Platform.isAndroid) return AndroidSmsUserConsentSource();
  return const NoSmsCodeSource();
});
