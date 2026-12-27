import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/app.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:shared_preferences/shared_preferences.dart';

Future<void> main() async {
  AppConfig.assertSecureForBuild(); // a release build refuses a non-https API_BASE_URL
  WidgetsFlutterBinding.ensureInitialized();
  final prefs = await SharedPreferences.getInstance();
  runApp(
    ProviderScope(
      overrides: [sharedPreferencesProvider.overrideWithValue(prefs)],
      child: const MasarApp(),
    ),
  );
}
