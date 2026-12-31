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

/// What the screen needs when it is opened BEFORE a session exists (p8 M7): after an email sign-up or after a
/// sign-in that answered 403 `email_not_verified`. [password] stays in memory only; it is needed to change the email.
class VerifyEmailArgs {
  const VerifyEmailArgs({required this.email, required this.password, this.fromSignIn = false});

  final String email;
  final String password;

  /// Opened by a sign-in (the account already exists): shows the "not verified yet" note.
  final bool fromSignIn;
}

/// Confirms the email with the 6-digit code.
///
/// * With [args] (no session yet): the screen is **mandatory** (no skip). The right code signs the user in with the
///   token pair the API returns. Resend (60 s countdown) and "Wrong email? Change it" are offered.
/// * Without [args] (signed in with an unverified email, opened from the home card): as before, "Later" is available.
class VerifyEmailPage extends ConsumerStatefulWidget {
  const VerifyEmailPage({super.key, this.args});

  final VerifyEmailArgs? args;

  @override
  ConsumerState<VerifyEmailPage> createState() => _VerifyEmailPageState();
}

class _VerifyEmailPageState extends ConsumerState<VerifyEmailPage> {
  final _formKey = GlobalKey<FormState>();
  final _changeKey = GlobalKey<FormState>();
  final _code = TextEditingController();
  final _codeFocus = FocusNode();
  final _newEmail = TextEditingController();
  final _countdown = ResendCountdown();
  bool _submitting = false;
  bool _resending = false;
  bool _changing = false;
  bool _showChange = false;
  String? _error;
  String? _info;
  String? _emailOverride;

  /// The route's args, or (p8 M7) the email of a session whose refresh was refused with 403 `email_not_verified`
  /// (no password is known then: change email is not offered).
  VerifyEmailArgs? get _args {
    final given = widget.args;
    if (given != null) return given;
    final auth = ref.read(authControllerProvider);
    if (auth is AuthSignedOut && auth.unverifiedEmail != null) {
      return VerifyEmailArgs(email: auth.unverifiedEmail!, password: '', fromSignIn: true);
    }
    return null;
  }

  bool get _preSession => _args != null;

  @override
  void initState() {
    super.initState();
    // The API sends the first code with the registration; allow a resend after a minute (rate limit 60 s).
    _countdown.restart(60);
    if (!_preSession) return;
    // A sign-in that found the email unverified sent no new code yet: the user can resend at once.
    if (_args!.fromSignIn) _countdown.restart(0);
  }

  @override
  void dispose() {
    _code.dispose();
    _codeFocus.dispose();
    _newEmail.dispose();
    _countdown.dispose();
    super.dispose();
  }

  String get _email {
    if (_emailOverride != null) return _emailOverride!;
    final args = _args;
    if (args != null) return args.email;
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
      final api = ref.read(authApiProvider);
      final code = Validators.normalizeCode(_code.text);
      if (_preSession) {
        final tokens = await api.verifyEmailForSession(email: _email, code: code);
        await ref.read(authControllerProvider.notifier).startSession(tokens);
      } else {
        await api.verifyEmail(email: _email, code: code);
        await ref.read(authControllerProvider.notifier).refreshMe();
      }
      if (mounted) context.go(AppRoutes.home);
    } on ApiException catch (e) {
      // `otp_attempts_exceeded` (3 wrong tries): the code is dead; Resend is allowed at once (like the phone code).
      if (e.code == 'otp_attempts_exceeded') _countdown.restart(0);
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
      _retryFromScratch();
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  /// After a rejected code the field is disabled while sending and loses the keyboard (UAT-11: the next code
  /// typed or autofilled did not reach it and the old wrong code was sent again). Clear it and give it focus back
  /// once it is enabled again.
  void _retryFromScratch() {
    if (!mounted) return;
    _code.clear();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _codeFocus.requestFocus();
    });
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

  Future<void> _changeEmail() async {
    final args = _args;
    if (args == null || _changing || !(_changeKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    final newEmail = _newEmail.text.trim();
    setState(() {
      _changing = true;
      _error = null;
      _info = null;
    });
    try {
      await ref.read(authApiProvider).changeSignUpEmail(
            email: _email,
            password: args.password,
            newEmail: newEmail,
          );
      _countdown.restart(60);
      _newEmail.clear();
      if (mounted) {
        setState(() {
          _emailOverride = newEmail;
          _showChange = false;
          _info = l10n.changeEmailDone(newEmail);
        });
      }
      _retryFromScratch();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _changing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final auth = ref.watch(authControllerProvider); // rebuild when the session (and its email) is restored
    if (_preSession && auth is AuthSignedIn) {
      // Verified (or signed in some other way) while this screen was still open: nothing left to do here.
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) context.go(AppRoutes.home);
      });
    }
    return AuthFormScaffold(
      title: l10n.verifyEmailTitle,
      children: [
        if (_args?.fromSignIn ?? false) ...[
          InfoMessage(l10n.verifyEmailNotVerifiedNote),
          const SizedBox(height: AppTokens.space2),
        ],
        Text(l10n.verifyEmailBody(_email), key: const Key('verify-body'), style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _formKey,
          child: TextFormField(
            key: const Key('verify-code'),
            controller: _code,
            focusNode: _codeFocus,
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
        if (_preSession) ...[
          if ((_args?.password ?? '').isNotEmpty)
            TextButton(
              key: const Key('verify-change-email'),
              onPressed: () => setState(() => _showChange = !_showChange),
              child: Text(l10n.changeEmailLink),
            ),
          if (_showChange)
            Form(
              key: _changeKey,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  TextFormField(
                    key: const Key('verify-new-email'),
                    controller: _newEmail,
                    enabled: !_changing,
                    keyboardType: TextInputType.emailAddress,
                    textInputAction: TextInputAction.done,
                    textDirection: TextDirection.ltr,
                    autocorrect: false,
                    onFieldSubmitted: (_) => _changeEmail(),
                    decoration: InputDecoration(labelText: l10n.changeEmailLabel),
                    validator: fieldValidator(l10n, Validators.email),
                  ),
                  const SizedBox(height: AppTokens.space2),
                  SubmitButton(
                    key: const Key('verify-change-submit'),
                    label: l10n.changeEmailSubmit,
                    loading: _changing,
                    onPressed: _changeEmail,
                  ),
                ],
              ),
            ),
          TextButton(
            key: const Key('verify-back-sign-in'),
            onPressed: () {
              // Leaves a forced code screen (refresh refused) for good, so the router does not bring it back.
              ref.read(authControllerProvider.notifier).dismissUnverified();
              if (context.canPop()) {
                context.pop();
              } else {
                context.go(AppRoutes.signIn);
              }
            },
            child: Text(l10n.haveAccountLink),
          ),
        ] else
          TextButton(
            key: const Key('verify-later'),
            onPressed: () => context.go(AppRoutes.home),
            child: Text(l10n.actionSkip),
          ),
      ],
    );
  }
}
