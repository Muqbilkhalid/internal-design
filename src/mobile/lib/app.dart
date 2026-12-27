import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/layout/app_frame.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/router/app_router.dart';
import 'package:masar_client/core/theme/app_theme.dart';
import 'package:masar_client/features/notifications/application/pending_link.dart';

class MasarApp extends ConsumerWidget {
  const MasarApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final locale = ref.watch(localeControllerProvider);
    final router = ref.watch(appRouterProvider);
    ref.watch(pendingLinkCaptureProvider); // keeps push taps made while signed out (p7 M7)
    return MaterialApp.router(
      onGenerateTitle: (context) => AppLocalizations.of(context).appName,
      debugShowCheckedModeBanner: false,
      // Light theme only in release 1 (decision 2026-12-18).
      theme: buildAppTheme(locale),
      // Text direction follows the locale: ar = RTL, en = LTR.
      locale: locale,
      supportedLocales: AppLocalizations.supportedLocales,
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      // One place for the text-scale clamp and the maximum content width (MOB-SZ-01/02).
      builder: (context, child) => AppFrame(child: child ?? const SizedBox.shrink()),
      routerConfig: router,
    );
  }
}
