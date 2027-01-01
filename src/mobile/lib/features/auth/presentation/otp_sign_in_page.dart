import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/autofill/sms_code_source.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/core/widgets/code_boxes.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Mobile-number sign-in in two steps on one screen: number -> SMS code. A number with no account needs
/// "I'm new here" (name + consent), because the API answers 400 for a new number without them.
class OtpSignInPage extends ConsumerStatefulWidget {
  const OtpSignInPage({super.key});

  @override
  ConsumerState<OtpSignInPage> createState() => _OtpSignInPageState();
}

class _OtpSignInPageState extends ConsumerState<OtpSignInPage> {
  final _mobileKey = GlobalKey<FormState>();
  final _codeKey = GlobalKey<FormState>();
  final _mobile = TextEditingController();
  final _code = TextEditingController();
  final _consent = ConsentFormController();
  final _countdown = ResendCountdown();
  final _resendFocus = FocusNode();
  String? _normalizedMobile;
  int? _codeLength; // from the last `codeLength` answer; null = accept 4-8 digits
  bool _locked = false; // `otp_attempts_exceeded`: the code is dead, a new one is needed
  bool _codeStep = false;
  bool _isNew = false;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _mobile.dispose();
    _code.dispose();
    _consent.dispose();
    _countdown.dispose();
    _resendFocus.dispose();
    super.dispose();
  }

  Future<void> _sendCode() async {
    if (_busy) return;
    if (!_codeStep && !(_mobileKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    final mobile = _normalizedMobile ?? Validators.normalizeSaMobile(_mobile.text);
    if (mobile == null) return;
    setState(() {
      _busy = true;
      _error = null;
      // L-1 (p11 m3): the old code is cleared when Resend is pressed, NOT when the answer arrives, so a code the user
      // (or a test) types after the answer can never be wiped by a late setState.
      _code.clear();
    });
    try {
      final language = ref.read(localeControllerProvider).languageCode;
      final result = await ref
          .read(authApiProvider)
          .requestOtp(mobile: mobile, languageCode: language);
      _countdown.restart(result.resendAfterSeconds);
      if (mounted) {
        setState(() {
          _normalizedMobile = mobile;
          _codeStep = true;
          _codeLength = result.codeLength;
          _locked = false;
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _verify() async {
    if (_busy) return;
    final l10n = AppLocalizations.of(context);
    final codeOk = _codeKey.currentState?.validate() ?? false;
    final consentOk = !_isNew || _consent.validateConsent();
    if (!codeOk || !consentOk) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final language = ref.read(localeControllerProvider).languageCode;
      final tokens = await ref.read(authApiProvider).verifyOtp(
            mobile: _normalizedMobile!,
            code: Validators.normalizeCode(_code.text),
            consent: _isNew ? _consent.toInput(language) : null,
          );
      await ref.read(authControllerProvider.notifier).startSession(tokens);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          if (e.code == 'otp_attempts_exceeded') _locked = true;
          // A refused code is gone: boxes empty again, focus on the first one (CR-6). Exceptions: a new number (400)
          // keeps its code until "I'm new here" is on, and a network failure keeps it so Verify can be pressed again.
          final keepCode = (e.code == 'validation_failed' && !_isNew) || e.kind != ApiFailureKind.http;
          if (_locked || !keepCode) _code.clear();
          // 400 for a number without an account: point to the "I'm new here" switch.
          _error = (e.code == 'validation_failed' && !_isNew)
              ? l10n.otpNewHereHint
              : apiErrorText(l10n, e);
        });
      }
    } finally {
      if (mounted) {
        setState(() => _busy = false);
        if (_locked) _focusResendWhenReady();
      }
    }
  }

  /// After a lockout, focus moves to Resend as soon as it is enabled: at once when the countdown is over, otherwise
  /// when it reaches zero (a disabled button can't take focus).
  void _focusResendWhenReady() {
    void focusNow() => WidgetsBinding.instance.addPostFrameCallback((_) {
          if (mounted && _locked) _resendFocus.requestFocus();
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

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return AuthFormScaffold(
      title: l10n.otpTitle,
      children: _codeStep ? _codeChildren(l10n) : _mobileChildren(l10n),
    );
  }

  List<Widget> _mobileChildren(AppLocalizations l10n) => [
        Text(l10n.otpSubtitle, style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _mobileKey,
          child: TextFormField(
            key: const Key('otp-mobile'),
            controller: _mobile,
            enabled: !_busy,
            keyboardType: TextInputType.phone,
            textInputAction: TextInputAction.done,
            textDirection: TextDirection.ltr,
            autofillHints: const [AutofillHints.telephoneNumber],
            onFieldSubmitted: (_) => _sendCode(),
            decoration: InputDecoration(
              labelText: l10n.mobileLabel,
              hintText: l10n.mobileHint,
            ),
            validator: fieldValidator(l10n, Validators.saMobile),
          ),
        ),
        ErrorMessage(_error),
        const SizedBox(height: AppTokens.space6),
        SubmitButton(label: l10n.otpSend, loading: _busy, onPressed: _sendCode),
      ];

  List<Widget> _codeChildren(AppLocalizations l10n) => [
        Text(
          l10n.otpSentTo(_normalizedMobile ?? ''),
          style: Theme.of(context).textTheme.bodyLarge,
          textDirection: Directionality.of(context),
        ),
        const SizedBox(height: AppTokens.space6),
        Form(
          key: _codeKey,
          child: CodeBoxes(
            fieldKey: const Key('otp-code'),
            controller: _code,
            length: CodeBoxes.lengthOrDefault(_codeLength),
            label: l10n.codeLabel,
            enabled: !_busy && !_locked,
            hasError: _error != null,
            autofocus: true,
            listenForSms: true,
            smsSource: ref.read(smsCodeSourceProvider),
            onCompleted: (_) => _verify(),
            validator: fieldValidator(
                l10n, (v) => Validators.otpCode(v, CodeBoxes.lengthOrDefault(_codeLength))),
          ),
        ),
        SwitchListTile(
          key: const Key('otp-new'),
          contentPadding: EdgeInsets.zero,
          value: _isNew,
          onChanged: _busy ? null : (v) => setState(() => _isNew = v),
          title: Text(l10n.otpNewHere),
          subtitle: Text(l10n.otpNewHereHint),
        ),
        if (_isNew)
          Form(
            child: ConsentFormFields(controller: _consent, enabled: !_busy),
          ),
        ErrorMessage(_error),
        const SizedBox(height: AppTokens.space6),
        SubmitButton(
          label: l10n.otpVerify,
          loading: _busy,
          onPressed: _locked ? null : _verify,
        ),
        const SizedBox(height: AppTokens.space2),
        ListenableBuilder(
          listenable: _countdown,
          builder: (context, _) => TextButton(
            key: const Key('otp-resend'),
            focusNode: _resendFocus,
            // p11 m3: the API keeps its 60 s resend gap after a lockout too (PM decision), so Resend follows the
            // countdown in every state; after 3 wrong tries it shows "Resend in N s" until the server accepts.
            onPressed: (_countdown.canResend && !_busy) ? _sendCode : null,
            child: Text(
              _countdown.canResend
                  ? l10n.actionResend
                  : l10n.resendIn(_countdown.remaining),
            ),
          ),
        ),
        TextButton(
          key: const Key('otp-change'),
          onPressed: _busy
              ? null
              : () => setState(() {
                    _codeStep = false;
                    _code.clear();
                    _error = null;
                  }),
          child: Text(l10n.otpChangeNumber),
        ),
      ];
}
