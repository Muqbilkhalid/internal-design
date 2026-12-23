import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/shell/presentation/language_switch_button.dart';

/// Shown to signed-in users without the Client role (freelancers, admins): they use the web app.
class WrongRolePage extends ConsumerWidget {
  const WrongRolePage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(actions: const [LanguageSwitchButton()]),
      body: Center(
        child: Padding(
          padding: const EdgeInsetsDirectional.all(AppTokens.space6),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(
                Icons.desktop_windows_outlined,
                size: 48,
                color: AppTokens.textTertiary,
              ),
              const SizedBox(height: AppTokens.space4),
              Text(
                l10n.wrongRoleTitle,
                textAlign: TextAlign.center,
                style: theme.textTheme.titleLarge,
              ),
              const SizedBox(height: AppTokens.space2),
              Text(
                l10n.wrongRoleBody,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodyMedium?.copyWith(
                  color: AppTokens.textSecondary,
                ),
              ),
              const SizedBox(height: AppTokens.space6),
              FilledButton(
                onPressed: () =>
                    ref.read(authControllerProvider.notifier).signOut(),
                child: Text(l10n.signOut),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
