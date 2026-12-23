import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Forgot password in two steps: email -> (the API always answers 202, no account enumeration) -> the token
/// from the email + a new password. Mobile asks the user to paste the token from the email; the email's web link
/// (`/auth/reset-password?token=`) carries the same value. Resetting ends every session of the account (server).
class ForgotPasswordPage extends ConsumerStatefulWidget {
  const ForgotPasswordPage({super.key});

  @override
  ConsumerState<ForgotPasswordPage> createState() => _ForgotPasswordPageState();
}

class _ForgotPasswordPageState extends ConsumerState<ForgotPasswordPage> {
  final _emailKey = GlobalKey<FormState>();
  final _resetKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _token = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _resetStep = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _email.dispose();
    _token.dispose();
    _password.dispose();
    _confirm.dispose();
    super.dispose();
  }

  Future<void> _sendCode() async {
    if (_busy || !(_emailKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(authApiProvider).forgotPassword(_email.text);
      if (mounted) setState(() => _resetStep = true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _reset() async {
    if (_busy || !(_resetKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(authApiProvider).resetPassword(
            token: _token.text,
            newPassword: _password.text,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.resetDone)));
      context.go(AppRoutes.signIn);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return AuthFormScaffold(
      title: _resetStep ? l10n.resetTitle : l10n.forgotTitle,
      children: _resetStep ? _resetChildren(l10n) : _emailChildren(l10n),
    );
  }

  List<Widget> _emailChildren(AppLocalizations l10n) => [
        Text(l10n.forgotSubtitle, style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _emailKey,
          child: TextFormField(
            key: const Key('forgot-email'),
            controller: _email,
            enabled: !_busy,
            keyboardType: TextInputType.emailAddress,
            textInputAction: TextInputAction.done,
            textDirection: TextDirection.ltr,
            autofillHints: const [AutofillHints.email],
            autocorrect: false,
            onFieldSubmitted: (_) => _sendCode(),
            decoration: InputDecoration(labelText: l10n.emailLabel),
            validator: fieldValidator(l10n, Validators.email),
          ),
        ),
        ErrorMessage(_error),
        const SizedBox(height: AppTokens.space6),
        SubmitButton(label: l10n.forgotSend, loading: _busy, onPressed: _sendCode),
        TextButton(
          key: const Key('forgot-have-code'),
          onPressed: _busy ? null : () => setState(() => _resetStep = true),
          child: Text(l10n.resetTokenLabel),
        ),
      ];

  List<Widget> _resetChildren(AppLocalizations l10n) => [
        Text(l10n.resetSubtitle, style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _resetKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                key: const Key('reset-token'),
                controller: _token,
                enabled: !_busy,
                textInputAction: TextInputAction.next,
                textDirection: TextDirection.ltr,
                autocorrect: false,
                enableSuggestions: false,
                decoration: InputDecoration(labelText: l10n.resetTokenLabel),
                validator: fieldValidator(l10n, Validators.requiredText),
              ),
              const SizedBox(height: AppTokens.space4),
              PasswordField(
                key: const Key('reset-password'),
                controller: _password,
                label: l10n.newPasswordLabel,
                enabled: !_busy,
                autofillHint: AutofillHints.newPassword,
                validator: fieldValidator(l10n, Validators.newPassword),
              ),
              Padding(
                padding: const EdgeInsetsDirectional.only(top: AppTokens.space1),
                child: Text(l10n.passwordHint, style: Theme.of(context).textTheme.bodySmall),
              ),
              const SizedBox(height: AppTokens.space4),
              PasswordField(
                key: const Key('reset-confirm'),
                controller: _confirm,
                label: l10n.confirmPasswordLabel,
                enabled: !_busy,
                autofillHint: AutofillHints.newPassword,
                textInputAction: TextInputAction.done,
                onSubmitted: _reset,
                validator: fieldValidator(
                  l10n,
                  (v) => Validators.confirmPassword(v, _password.text),
                ),
              ),
            ],
          ),
        ),
        ErrorMessage(_error),
        const SizedBox(height: AppTokens.space6),
        SubmitButton(label: l10n.resetSubmit, loading: _busy, onPressed: _reset),
        TextButton(
          key: const Key('forgot-back'),
          onPressed: _busy ? null : () => setState(() => _resetStep = false),
          child: Text(l10n.actionBack),
        ),
      ];
}
