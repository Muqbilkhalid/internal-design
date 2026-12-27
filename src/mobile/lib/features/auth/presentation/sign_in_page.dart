import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/auth/presentation/external_sign_in_buttons.dart';
import 'package:masar_client/features/auth/presentation/verify_email_page.dart';

/// Email + password sign-in, with links to mobile-OTP sign-in, sign-up and password reset, and the Google /
/// Apple buttons. On success the router redirect moves to /home (or the verify-email / wrong-role screen).
class SignInPage extends ConsumerStatefulWidget {
  const SignInPage({super.key});

  @override
  ConsumerState<SignInPage> createState() => _SignInPageState();
}

class _SignInPageState extends ConsumerState<SignInPage> {
  final _formKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _submitting = false;
  ApiException? _error;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_submitting || !(_formKey.currentState?.validate() ?? false)) return;
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      await ref
          .read(authControllerProvider.notifier)
          .signIn(_email.text.trim(), _password.text);
    } on ApiException catch (e) {
      if (e.status == 403 && e.code == 'email_not_verified') {
        // p8 M7: right password, email not confirmed yet -> the code screen (resend + change email are there).
        if (mounted) {
          unawaited(context.push<void>(
            AppRoutes.verifyEmail,
            extra: VerifyEmailArgs(email: _email.text.trim(), password: _password.text, fromSignIn: true),
          ));
        }
      } else if (mounted) {
        setState(() => _error = e);
      }
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final error = _error;
    return AuthFormScaffold(
      title: l10n.signInTitle,
      children: [
        Form(
          key: _formKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(l10n.signInSubtitle, style: theme.textTheme.bodyLarge),
              const SizedBox(height: AppTokens.space6),
              TextFormField(
                controller: _email,
                enabled: !_submitting,
                keyboardType: TextInputType.emailAddress,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.email],
                textDirection: TextDirection.ltr,
                autocorrect: false,
                decoration: InputDecoration(labelText: l10n.emailLabel),
                validator: (v) => Validators.email(v) == FieldError.required
                    ? l10n.emailRequired
                    : fieldValidator(l10n, Validators.email)(v),
              ),
              const SizedBox(height: AppTokens.space4),
              PasswordField(
                controller: _password,
                label: l10n.passwordLabel,
                enabled: !_submitting,
                textInputAction: TextInputAction.done,
                onSubmitted: _submit,
                validator: (v) =>
                    (v == null || v.isEmpty) ? l10n.passwordRequired : null,
              ),
              if (error != null) ErrorMessage(authErrorText(l10n, error)),
              const SizedBox(height: AppTokens.space6),
              SubmitButton(
                label: l10n.signInSubmit,
                loading: _submitting,
                onPressed: _submit,
              ),
            ],
          ),
        ),
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: TextButton(
            key: const Key('link-forgot'),
            onPressed: () => context.push(AppRoutes.forgotPassword),
            child: Text(l10n.forgotPasswordLink),
          ),
        ),
        const SizedBox(height: AppTokens.space2),
        OutlinedButton(
          key: const Key('link-mobile'),
          style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: () => context.push(AppRoutes.signInMobile),
          child: Text(l10n.signInWithMobile),
        ),
        const SizedBox(height: AppTokens.space4),
        Center(child: Text(l10n.orDivider, style: theme.textTheme.bodySmall)),
        const SizedBox(height: AppTokens.space4),
        const ExternalSignInButtons(),
        TextButton(
          key: const Key('link-sign-up'),
          onPressed: () => context.push(AppRoutes.signUp),
          child: Text(l10n.createAccountLink),
        ),
      ],
    );
  }
}
