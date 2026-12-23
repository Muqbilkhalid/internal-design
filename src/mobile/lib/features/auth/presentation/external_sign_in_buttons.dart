import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// "Continue with Google / Apple". A provider whose dart-define ID is empty shows a disabled button with the
/// "not set up in this build" note (no crash, no dead tap). Apple is hidden where the platform can't do it.
///
/// Flow: provider token -> `POST /auth/external/{provider}` without consent (existing account signs in). If the
/// API answers 400 `validation_failed` the account is new: a sheet asks for name + consent, and the call is
/// repeated with them (the web does the same).
class ExternalSignInButtons extends ConsumerStatefulWidget {
  const ExternalSignInButtons({super.key});

  @override
  ConsumerState<ExternalSignInButtons> createState() => _ExternalSignInButtonsState();
}

class _ExternalSignInButtonsState extends ConsumerState<ExternalSignInButtons> {
  String? _busyProvider;
  String? _error;

  Future<void> _start(ExternalIdentityProvider provider) async {
    if (_busyProvider != null) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busyProvider = provider.id;
      _error = null;
    });
    try {
      final credential = await provider.authenticate();
      if (credential == null) return; // cancelled
      final api = ref.read(authApiProvider);
      final controller = ref.read(authControllerProvider.notifier);
      try {
        await controller.startSession(
          await api.signInExternal(
            provider: credential.provider,
            idToken: credential.idToken,
            nonce: credential.nonce,
          ),
        );
      } on ApiException catch (e) {
        if (e.code != 'validation_failed') rethrow;
        if (!mounted) return;
        final consent = await showNewAccountSheet(
          context,
          initialName: credential.fullName ?? '',
          languageCode: ref.read(localeControllerProvider).languageCode,
        );
        if (consent == null) return;
        await controller.startSession(
          await api.signInExternal(
            provider: credential.provider,
            idToken: credential.idToken,
            nonce: credential.nonce,
            consent: consent,
          ),
        );
      }
    } on ExternalSignInException catch (e) {
      if (mounted) {
        setState(() => _error = switch (e.failure) {
              ExternalFailure.notConfigured => l10n.providerNotConfigured,
              ExternalFailure.noToken => l10n.providerNoToken,
              ExternalFailure.failed => l10n.providerFailed,
            });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busyProvider = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final providers = ref
        .watch(externalProvidersProvider)
        .values
        .where((p) => p.isSupportedOnPlatform)
        .toList();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        for (final p in providers) ...[
          OutlinedButton.icon(
            key: Key('external-${p.id}'),
            style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: (p.isConfigured && _busyProvider == null) ? () => _start(p) : null,
            icon: _busyProvider == p.id
                ? const SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : Icon(p.id == Providers.apple ? Icons.apple : Icons.g_mobiledata),
            label: Text(
              p.id == Providers.apple ? l10n.continueWithApple : l10n.continueWithGoogle,
            ),
          ),
          if (!p.isConfigured)
            Padding(
              padding: const EdgeInsetsDirectional.only(
                top: AppTokens.space1,
                bottom: AppTokens.space2,
              ),
              child: Text(
                key: Key('external-${p.id}-not-configured'),
                l10n.providerNotConfigured,
                style: Theme.of(context).textTheme.bodySmall,
              ),
            ),
          const SizedBox(height: AppTokens.space2),
        ],
        ErrorMessage(_error),
      ],
    );
  }
}

/// Name + consent for a first provider sign-in. Returns null when dismissed.
Future<ConsentInput?> showNewAccountSheet(
  BuildContext context, {
  required String initialName,
  required String languageCode,
}) {
  return showModalBottomSheet<ConsentInput>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    builder: (context) => _NewAccountSheet(
      initialName: initialName,
      languageCode: languageCode,
    ),
  );
}

class _NewAccountSheet extends StatefulWidget {
  const _NewAccountSheet({required this.initialName, required this.languageCode});

  final String initialName;
  final String languageCode;

  @override
  State<_NewAccountSheet> createState() => _NewAccountSheetState();
}

class _NewAccountSheetState extends State<_NewAccountSheet> {
  final _formKey = GlobalKey<FormState>();
  late final ConsentFormController _consent =
      ConsentFormController(initialName: widget.initialName);

  @override
  void dispose() {
    _consent.dispose();
    super.dispose();
  }

  void _submit() {
    final formOk = _formKey.currentState?.validate() ?? false;
    final consentOk = _consent.validateConsent();
    if (formOk && consentOk) {
      Navigator.of(context).pop(_consent.toInput(widget.languageCode));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Padding(
      padding: EdgeInsetsDirectional.only(
        start: AppTokens.space6,
        end: AppTokens.space6,
        bottom: MediaQuery.of(context).viewInsets.bottom + AppTokens.space6,
      ),
      child: SingleChildScrollView(
        child: Form(
          key: _formKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                l10n.providerNewAccountTitle,
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: AppTokens.space2),
              Text(l10n.providerNewAccountBody),
              const SizedBox(height: AppTokens.space4),
              ConsentFormFields(controller: _consent),
              const SizedBox(height: AppTokens.space4),
              SubmitButton(label: l10n.actionContinue, onPressed: _submit),
            ],
          ),
        ),
      ),
    );
  }
}
