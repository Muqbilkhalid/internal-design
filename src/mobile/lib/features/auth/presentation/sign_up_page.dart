import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/features/auth/presentation/verify_email_page.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/auth/presentation/external_sign_in_buttons.dart';

/// Email sign-up (name, email, password, consent). On success the API sends a code and NO tokens (p8 M7): the
/// mandatory verify-email screen opens, and the right code signs the user in.
class SignUpPage extends ConsumerStatefulWidget {
  const SignUpPage({super.key});

  @override
  ConsumerState<SignUpPage> createState() => _SignUpPageState();
}

class _SignUpPageState extends ConsumerState<SignUpPage> {
  final _formKey = GlobalKey<FormState>();
  final _consent = ConsentFormController();
  final _email = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _submitting = false;
  ApiException? _error;

  @override
  void dispose() {
    _consent.dispose();
    _email.dispose();
    _password.dispose();
    _confirm.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_submitting) return;
    final formOk = _formKey.currentState?.validate() ?? false;
    final consentOk = _consent.validateConsent();
    if (!formOk || !consentOk) return;
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final language = ref.read(localeControllerProvider).languageCode;
      final email = await ref.read(authApiProvider).register(
            email: _email.text.trim(),
            password: _password.text,
            consent: _consent.toInput(language),
          );
      // p8 M7: no session yet. The email must be confirmed with the code first (mandatory screen).
      if (mounted) {
        unawaited(context.push<void>(
          AppRoutes.verifyEmail,
          extra: VerifyEmailArgs(email: email, password: _password.text),
        ));
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return AuthFormScaffold(
      title: l10n.signUpTitle,
      children: [
        Form(
          key: _formKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(l10n.signUpSubtitle, style: Theme.of(context).textTheme.bodyLarge),
              const SizedBox(height: AppTokens.space6),
              TextFormField(
                key: const Key('signup-name'),
                controller: _consent.name,
                enabled: !_submitting,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.name],
                decoration: InputDecoration(labelText: l10n.fullNameLabel),
                validator: fieldValidator(l10n, Validators.fullName),
              ),
              const SizedBox(height: AppTokens.space4),
              TextFormField(
                key: const Key('signup-email'),
                controller: _email,
                enabled: !_submitting,
                keyboardType: TextInputType.emailAddress,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.email],
                textDirection: TextDirection.ltr,
                autocorrect: false,
                decoration: InputDecoration(labelText: l10n.emailLabel),
                validator: fieldValidator(l10n, Validators.email),
              ),
              const SizedBox(height: AppTokens.space4),
              PasswordField(
                key: const Key('signup-password'),
                controller: _password,
                label: l10n.passwordLabel,
                enabled: !_submitting,
                autofillHint: AutofillHints.newPassword,
                validator: fieldValidator(l10n, Validators.newPassword),
              ),
              Padding(
                padding: const EdgeInsetsDirectional.only(top: AppTokens.space1),
                child: Text(l10n.passwordHint, style: Theme.of(context).textTheme.bodySmall),
              ),
              const SizedBox(height: AppTokens.space4),
              PasswordField(
                key: const Key('signup-confirm'),
                controller: _confirm,
                label: l10n.confirmPasswordLabel,
                enabled: !_submitting,
                autofillHint: AutofillHints.newPassword,
                textInputAction: TextInputAction.done,
                validator: fieldValidator(
                  l10n,
                  (v) => Validators.confirmPassword(v, _password.text),
                ),
              ),
              const SizedBox(height: AppTokens.space4),
              ConsentFormFields(
                controller: _consent,
                includeName: false,
                enabled: !_submitting,
              ),
              if (_error != null) ErrorMessage(apiErrorText(l10n, _error!)),
              const SizedBox(height: AppTokens.space6),
              SubmitButton(
                label: l10n.signUpSubmit,
                loading: _submitting,
                onPressed: _submit,
              ),
            ],
          ),
        ),
        const SizedBox(height: AppTokens.space4),
        Center(child: Text(l10n.orDivider, style: Theme.of(context).textTheme.bodySmall)),
        const SizedBox(height: AppTokens.space4),
        const ExternalSignInButtons(),
        TextButton(
          key: const Key('link-sign-in'),
          onPressed: () => context.canPop() ? context.pop() : context.go('/sign-in'),
          child: Text(l10n.haveAccountLink),
        ),
      ],
    );
  }
}
