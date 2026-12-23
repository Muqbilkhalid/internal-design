import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Confirms the email with the 6-digit code. Signed-in screen: the email comes from the session.
/// "Later" leaves it for later (the home screen keeps a reminder).
class VerifyEmailPage extends ConsumerStatefulWidget {
  const VerifyEmailPage({super.key});

  @override
  ConsumerState<VerifyEmailPage> createState() => _VerifyEmailPageState();
}

class _VerifyEmailPageState extends ConsumerState<VerifyEmailPage> {
  final _formKey = GlobalKey<FormState>();
  final _code = TextEditingController();
  final _countdown = ResendCountdown();
  bool _submitting = false;
  bool _resending = false;
  String? _error;
  String? _info;

  @override
  void initState() {
    super.initState();
    // The API sends the first code with the registration; allow a resend after a minute (rate limit 60 s).
    _countdown.restart(60);
  }

  @override
  void dispose() {
    _code.dispose();
    _countdown.dispose();
    super.dispose();
  }

  String get _email {
    final auth = ref.read(authControllerProvider);
    return switch (auth) {
      AuthSignedIn(:final me) => me.email ?? '',
      _ => '',
    };
  }

  Future<void> _submit() async {
    if (_submitting || !(_formKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _submitting = true;
      _error = null;
      _info = null;
    });
    try {
      await ref.read(authApiProvider).verifyEmail(
            email: _email,
            code: Validators.normalizeCode(_code.text),
          );
      await ref.read(authControllerProvider.notifier).refreshMe();
      if (mounted) context.go(AppRoutes.home);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  Future<void> _resend() async {
    if (_resending || !_countdown.canResend) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _resending = true;
      _error = null;
      _info = null;
    });
    try {
      await ref.read(authApiProvider).resendVerification(_email);
      _countdown.restart(60);
      if (mounted) setState(() => _info = l10n.verifyEmailResent);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _resending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    ref.watch(authControllerProvider); // rebuild when the session (and its email) is restored
    return AuthFormScaffold(
      title: l10n.verifyEmailTitle,
      children: [
        Text(l10n.verifyEmailBody(_email), style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _formKey,
          child: TextFormField(
            key: const Key('verify-code'),
            controller: _code,
            enabled: !_submitting,
            keyboardType: TextInputType.number,
            textInputAction: TextInputAction.done,
            textDirection: TextDirection.ltr,
            autofillHints: const [AutofillHints.oneTimeCode],
            maxLength: 6,
            onFieldSubmitted: (_) => _submit(),
            decoration: InputDecoration(labelText: l10n.codeLabel, counterText: ''),
            validator: fieldValidator(l10n, Validators.code),
          ),
        ),
        ErrorMessage(_error),
        InfoMessage(_info),
        const SizedBox(height: AppTokens.space6),
        SubmitButton(
          label: l10n.verifyEmailSubmit,
          loading: _submitting,
          onPressed: _submit,
        ),
        const SizedBox(height: AppTokens.space2),
        ListenableBuilder(
          listenable: _countdown,
          builder: (context, _) => TextButton(
            key: const Key('verify-resend'),
            onPressed: (_countdown.canResend && !_resending) ? _resend : null,
            child: Text(
              _countdown.canResend
                  ? l10n.actionResend
                  : l10n.resendIn(_countdown.remaining),
            ),
          ),
        ),
        TextButton(
          key: const Key('verify-later'),
          onPressed: () => context.go(AppRoutes.home),
          child: Text(l10n.actionSkip),
        ),
      ],
    );
  }
}
