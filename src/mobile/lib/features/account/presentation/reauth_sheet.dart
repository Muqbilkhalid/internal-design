import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/account/account_api.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/autofill/sms_code_source.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/core/widgets/code_boxes.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Asks the user to prove who they are (password, SMS code or a linked provider) and returns the short-lived
/// re-auth token for `X-Reauth-Token`, or null when dismissed. Used before unlinking a login and deleting the
/// account (contract G9, §11.5.5).
Future<String?> requestReauthToken(BuildContext context, LoginMethods methods) {
  return showModalBottomSheet<String>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    builder: (context) => ReauthSheet(methods: methods),
  );
}

enum _Mode { password, code }

class ReauthSheet extends ConsumerStatefulWidget {
  const ReauthSheet({super.key, required this.methods});

  final LoginMethods methods;

  @override
  ConsumerState<ReauthSheet> createState() => _ReauthSheetState();
}

class _ReauthSheetState extends ConsumerState<ReauthSheet> {
  final _formKey = GlobalKey<FormState>();
  final _password = TextEditingController();
  final _code = TextEditingController();
  late _Mode? _mode = widget.methods.hasPassword
      ? _Mode.password
      : (widget.methods.canReauthWithOtp ? _Mode.code : null);
  bool _busy = false;
  bool _codeSent = false;
  int? _codeLength; // from the last `codeLength` answer; null = accept 4-8 digits
  bool _locked = false; // `otp_attempts_exceeded`: ask for a new code
  final _sendFocus = FocusNode();
  final _countdown = ResendCountdown(); // p11 m3: the API refuses a new code within 60 s, lockout included
  String? _error;
  String? _info;

  @override
  void dispose() {
    _password.dispose();
    _code.dispose();
    _sendFocus.dispose();
    _countdown.dispose();
    super.dispose();
  }

  /// After a lockout, focus moves to "Send code" once it is enabled (at once, or when the countdown ends).
  void _focusSendWhenReady() {
    void focusNow() => WidgetsBinding.instance.addPostFrameCallback((_) {
          if (mounted && _locked) _sendFocus.requestFocus();
        });
    if (_countdown.canResend) {
      focusNow();
      return;
    }
    void listener() {
      if (!_countdown.canResend) return;
      _countdown.removeListener(listener);
      focusNow();
    }

    _countdown.addListener(listener);
  }

  /// A rejected proof answers 400/401/403 (not `reauth_required`): say "couldn't confirm", don't sign out.
  String _message(AppLocalizations l10n, ApiException e) {
    if (e.code == 'otp_attempts_exceeded') return l10n.errorOtpAttemptsExceeded;
    final proofRejected = e.status == 400 || e.status == 401;
    return (proofRejected && e.code != 'rate_limited')
        ? l10n.errorReauthInvalid
        : apiErrorText(l10n, e);
  }

  Future<void> _run(Future<String> Function() prove) async {
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final token = await prove();
      if (mounted) Navigator.of(context).pop(token);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _error = _message(l10n, e);
          if (e.code == 'otp_attempts_exceeded') _locked = true;
          // A refused code is cleared (boxes empty, focus back on the first one); a network failure keeps it.
          if (_mode == _Mode.code && (_locked || e.kind == ApiFailureKind.http)) _code.clear();
        });
      }
    } on ExternalSignInException {
      if (mounted) setState(() => _error = l10n.providerFailed);
    } finally {
      if (mounted) {
        setState(() => _busy = false);
        if (_locked) _focusSendWhenReady();
      }
    }
  }

  Future<void> _confirm() async {
    if (_busy || !(_formKey.currentState?.validate() ?? false)) return;
    final api = ref.read(accountApiProvider);
    await _run(() => api.reauth(
          _mode == _Mode.password
              ? PasswordProof(_password.text)
              : OtpProof(Validators.normalizeCode(_code.text)),
        ));
  }

  Future<void> _sendCode() async {
    if (_busy) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busy = true;
      _error = null;
      _info = null;
      _code.clear(); // L-1: clear at the press, not when the answer arrives
    });
    try {
      final sent = await ref.read(accountApiProvider).requestReauthOtp();
      _countdown.restart(sent.resendAfterSeconds);
      if (mounted) {
        setState(() {
          _codeSent = true;
          _locked = false;
          _codeLength = sent.codeLength;
          _info = l10n.reauthCodeSent;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _withProvider(ExternalIdentityProvider provider) async {
    if (_busy) return;
    final api = ref.read(accountApiProvider);
    await _run(() async {
      final credential = await provider.authenticate();
      if (credential == null) throw const _Cancelled();
      return api.reauth(ProviderProof(
        provider: credential.provider,
        idToken: credential.idToken,
        nonce: credential.nonce,
      ));
    }).catchError((Object _) {});
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final providers = ref
        .watch(externalProvidersProvider)
        .values
        .where((p) =>
            p.isSupportedOnPlatform &&
            p.isConfigured &&
            widget.methods.login(p.id) != null)
        .toList();
    final hasOptions = _mode != null || providers.isNotEmpty;
    return Padding(
      padding: EdgeInsetsDirectional.only(
        start: AppTokens.space6,
        end: AppTokens.space6,
        bottom: MediaQuery.of(context).viewInsets.bottom + AppTokens.space6,
      ),
      child: SingleChildScrollView(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.reauthTitle, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: AppTokens.space2),
            Text(l10n.reauthBody),
            const SizedBox(height: AppTokens.space4),
            if (!hasOptions) Text(l10n.reauthNoMethod),
            if (widget.methods.hasPassword && widget.methods.canReauthWithOtp)
              SegmentedButton<_Mode>(
                key: const Key('reauth-mode'),
                segments: [
                  ButtonSegment(value: _Mode.password, label: Text(l10n.reauthPasswordTab)),
                  ButtonSegment(value: _Mode.code, label: Text(l10n.reauthCodeTab)),
                ],
                selected: {_mode!},
                onSelectionChanged: _busy
                    ? null
                    : (s) => setState(() {
                          _mode = s.first;
                          _error = null;
                        }),
              ),
            if (_mode != null) ...[
              const SizedBox(height: AppTokens.space4),
              Form(
                key: _formKey,
                child: _mode == _Mode.password
                    ? PasswordField(
                        key: const Key('reauth-password'),
                        controller: _password,
                        label: l10n.passwordLabel,
                        enabled: !_busy,
                        textInputAction: TextInputAction.done,
                        onSubmitted: _confirm,
                        validator: (v) =>
                            (v == null || v.isEmpty) ? l10n.passwordRequired : null,
                      )
                    : Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          ListenableBuilder(
                            listenable: _countdown,
                            builder: (context, _) => OutlinedButton(
                              key: const Key('reauth-send-code'),
                              focusNode: _sendFocus,
                              onPressed: (_busy || !_countdown.canResend) ? null : _sendCode,
                              child: Text(_countdown.canResend
                                  ? l10n.reauthSendCode
                                  : l10n.resendIn(_countdown.remaining)),
                            ),
                          ),
                          const SizedBox(height: AppTokens.space3),
                          CodeBoxes(
                            fieldKey: const Key('reauth-code'),
                            controller: _code,
                            length: CodeBoxes.lengthOrDefault(_codeLength),
                            label: l10n.codeLabel,
                            enabled: !_busy && _codeSent && !_locked,
                            hasError: _error != null,
                            listenForSms: _codeSent,
                            smsSource: ref.read(smsCodeSourceProvider),
                            onCompleted: (_) => _confirm(),
                            validator: fieldValidator(l10n,
                                (v) => Validators.otpCode(v, CodeBoxes.lengthOrDefault(_codeLength))),
                          ),
                        ],
                      ),
              ),
            ],
            InfoMessage(_info),
            ErrorMessage(_error),
            if (_mode != null) ...[
              const SizedBox(height: AppTokens.space4),
              SubmitButton(
                label: l10n.reauthConfirm,
                loading: _busy,
                onPressed:
                    (_mode == _Mode.code && (!_codeSent || _locked)) ? null : _confirm,
              ),
            ],
            for (final p in providers) ...[
              const SizedBox(height: AppTokens.space3),
              OutlinedButton(
                key: Key('reauth-${p.id}'),
                style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                onPressed: _busy ? null : () => _withProvider(p),
                child: Text(
                  p.id == Providers.apple
                      ? l10n.continueWithApple
                      : l10n.continueWithGoogle,
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

/// The user closed the provider's sign-in: nothing to show.
class _Cancelled implements Exception {
  const _Cancelled();
}
