import 'package:flutter/material.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/shell/presentation/language_switch_button.dart';

/// Placeholder for tabs built in later releases. [title] resolves the localized tab name.
class ComingSoonPage extends StatelessWidget {
  const ComingSoonPage({required this.icon, required this.title, super.key});

  final IconData icon;
  final String Function(AppLocalizations l10n) title;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(title(l10n)),
        actions: const [LanguageSwitchButton()],
      ),
      body: Center(
        child: Padding(
          padding: const EdgeInsetsDirectional.all(AppTokens.space6),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(icon, size: 48, color: AppTokens.textTertiary),
              const SizedBox(height: AppTokens.space4),
              Text(l10n.comingSoonTitle, style: theme.textTheme.titleLarge),
              const SizedBox(height: AppTokens.space2),
              Text(
                l10n.comingSoonBody,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodyMedium?.copyWith(
                  color: AppTokens.textSecondary,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
