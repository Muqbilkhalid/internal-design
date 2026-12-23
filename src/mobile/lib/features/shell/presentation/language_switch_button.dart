import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/features/account/application/language_sync.dart';

/// Temporary AR/EN switch in app bars (moves to the Account tab later). Min touch target 48 dp.
class LanguageSwitchButton extends ConsumerWidget {
  const LanguageSwitchButton({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return Tooltip(
      message: l10n.languageSwitchTooltip,
      child: TextButton(
        style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
        // Signed in: also saves the language in the account (best effort); signed out: device only.
        onPressed: () => ref.read(languageSyncProvider).toggle(),
        child: Text(l10n.languageSwitchLabel),
      ),
    );
  }
}
