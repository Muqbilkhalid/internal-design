import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/account/presentation/reauth_sheet.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Delete account (CM-15, FR-10): warning, a confirmation checkbox, re-authentication, then `DELETE /me` with
/// `X-Reauth-Token`. On success the stored tokens are cleared and the app returns to sign-in (the session is
/// already closed by the server, so no logout call). 409 `account_has_active_services` is shown as "blocked".
class DeleteAccountPage extends ConsumerStatefulWidget {
  const DeleteAccountPage({super.key});

  @override
  ConsumerState<DeleteAccountPage> createState() => _DeleteAccountPageState();
}

class _DeleteAccountPageState extends ConsumerState<DeleteAccountPage> {
  bool _confirmed = false;
  bool _busy = false;
  String? _error;
  bool _blocked = false;

  Future<void> _delete() async {
    if (_busy || !_confirmed) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
      _blocked = false;
    });
    try {
      final api = ref.read(accountApiProvider);
      final methods = await api.loginMethods();
      if (!mounted) return;
      final token = await requestReauthToken(context, methods);
      if (token == null) return;
      await api.deleteAccount(reauthToken: token);
      // Closed on the server: clear the device and go to sign-in (the router redirects on the state change).
      await ref.read(authControllerProvider.notifier).clearLocalSession();
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _blocked = e.code == 'account_has_active_services';
          _error = apiErrorText(l10n, e);
        });
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.deleteTitle),
        leading: BackButton(onPressed: () => context.pop()),
      ),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsetsDirectional.all(AppTokens.space6),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  const Icon(Icons.warning_amber_rounded, color: AppTokens.actionDanger),
                  const SizedBox(width: AppTokens.space2),
                  Expanded(
                    child: Text(l10n.deleteWarningTitle, style: theme.textTheme.titleMedium),
                  ),
                ],
              ),
              const SizedBox(height: AppTokens.space3),
              Text(l10n.deleteWarningBody),
              const SizedBox(height: AppTokens.space2),
              Text(l10n.deleteKeptNote, style: theme.textTheme.bodySmall),
              const SizedBox(height: AppTokens.space4),
              CheckboxListTile(
                key: const Key('delete-confirm'),
                contentPadding: EdgeInsets.zero,
                controlAffinity: ListTileControlAffinity.leading,
                value: _confirmed,
                onChanged: _busy ? null : (v) => setState(() => _confirmed = v ?? false),
                title: Text(l10n.deleteConfirmCheck),
              ),
              if (_blocked)
                Padding(
                  padding: const EdgeInsetsDirectional.only(top: AppTokens.space2),
                  child: Text(
                    l10n.deleteBlockedTitle,
                    key: const Key('delete-blocked'),
                    style: theme.textTheme.titleSmall,
                  ),
                ),
              ErrorMessage(_error),
              const SizedBox(height: AppTokens.space6),
              SubmitButton(
                label: l10n.deleteSubmit,
                loading: _busy,
                danger: true,
                onPressed: _confirmed ? _delete : null,
              ),
              TextButton(
                onPressed: _busy ? null : () => context.pop(),
                child: Text(l10n.actionCancel),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
