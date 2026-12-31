import 'dart:async';

import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/shell/presentation/language_switch_button.dart';
import 'package:url_launcher/url_launcher.dart';

/// Page frame of the signed-out screens: app bar (with the language switch), safe area, scrolling padded column.
class AuthFormScaffold extends StatelessWidget {
  const AuthFormScaffold({
    super.key,
    required this.title,
    required this.children,
    this.showLanguageSwitch = true,
    this.leading,
  });

  final String title;
  final List<Widget> children;
  final bool showLanguageSwitch;
  final Widget? leading;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text(title),
        leading: leading,
        actions: [if (showLanguageSwitch) const LanguageSwitchButton()],
      ),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsetsDirectional.all(AppTokens.space6),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: children,
          ),
        ),
      ),
    );
  }
}

/// Filled button that shows a spinner while [loading] and ignores taps then.
class SubmitButton extends StatelessWidget {
  const SubmitButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.loading = false,
    this.danger = false,
  });

  final String label;
  final VoidCallback? onPressed;
  final bool loading;
  final bool danger;

  @override
  Widget build(BuildContext context) {
    return FilledButton(
      style: danger
          ? FilledButton.styleFrom(backgroundColor: AppTokens.actionDanger)
          : null,
      onPressed: (loading || onPressed == null) ? null : onPressed,
      child: loading
          ? const SizedBox(
              width: 20,
              height: 20,
              child: CircularProgressIndicator(strokeWidth: 2),
            )
          : Text(label),
    );
  }
}

/// Error text announced to screen readers (live region).
class ErrorMessage extends StatefulWidget {
  const ErrorMessage(this.message, {super.key});

  final String? message;

  /// Only the locked-account message (p11) carries an email address; it becomes a tappable `mailto:` link.
  static final RegExp emailPattern = RegExp(r'[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}');

  @override
  State<ErrorMessage> createState() => _ErrorMessageState();
}

class _ErrorMessageState extends State<ErrorMessage> {
  TapGestureRecognizer? _tap;

  @override
  void dispose() {
    _tap?.dispose();
    super.dispose();
  }

  Future<void> _mail(String email) async {
    try {
      await launchUrl(Uri(scheme: 'mailto', path: email));
    } catch (_) {
      // No mail app: the address stays visible and selectable.
    }
  }

  @override
  Widget build(BuildContext context) {
    final text = widget.message;
    if (text == null) return const SizedBox.shrink();
    final style =
        Theme.of(context).textTheme.bodyMedium?.copyWith(color: AppTokens.error);
    final match = ErrorMessage.emailPattern.firstMatch(text);
    _tap?.dispose();
    _tap = null;
    final Widget body;
    if (match == null) {
      body = Text(text, style: style);
    } else {
      final email = match.group(0)!;
      final tap = TapGestureRecognizer()..onTap = () => _mail(email);
      _tap = tap;
      body = Text.rich(
        TextSpan(
          style: style,
          children: [
            TextSpan(text: text.substring(0, match.start)),
            TextSpan(
              text: email,
              recognizer: tap,
              style: style?.copyWith(decoration: TextDecoration.underline),
            ),
            TextSpan(text: text.substring(match.end)),
          ],
        ),
      );
    }
    return Padding(
      padding: const EdgeInsetsDirectional.only(top: AppTokens.space4),
      child: Semantics(liveRegion: true, child: body),
    );
  }
}

/// Positive confirmation (saved, code sent).
class InfoMessage extends StatelessWidget {
  const InfoMessage(this.message, {super.key});

  final String? message;

  @override
  Widget build(BuildContext context) {
    final text = message;
    if (text == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsetsDirectional.only(top: AppTokens.space4),
      child: Semantics(
        liveRegion: true,
        child: Text(
          text,
          style: Theme.of(context)
              .textTheme
              .bodyMedium
              ?.copyWith(color: AppTokens.success),
        ),
      ),
    );
  }
}

/// Password field with a show/hide toggle. Always left-to-right (passwords are Latin text).
class PasswordField extends StatefulWidget {
  const PasswordField({
    super.key,
    required this.controller,
    required this.label,
    required this.validator,
    this.enabled = true,
    this.textInputAction = TextInputAction.next,
    this.onSubmitted,
    this.autofillHint = AutofillHints.password,
  });

  final TextEditingController controller;
  final String label;
  final String? Function(String?) validator;
  final bool enabled;
  final TextInputAction textInputAction;
  final VoidCallback? onSubmitted;
  final String autofillHint;

  @override
  State<PasswordField> createState() => _PasswordFieldState();
}

class _PasswordFieldState extends State<PasswordField> {
  bool _obscure = true;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return TextFormField(
      controller: widget.controller,
      enabled: widget.enabled,
      obscureText: _obscure,
      textInputAction: widget.textInputAction,
      autofillHints: [widget.autofillHint],
      textDirection: TextDirection.ltr,
      onFieldSubmitted: widget.onSubmitted == null ? null : (_) => widget.onSubmitted!(),
      decoration: InputDecoration(
        labelText: widget.label,
        suffixIcon: IconButton(
          tooltip: _obscure ? l10n.showPassword : l10n.hidePassword,
          icon: Icon(
            _obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined,
          ),
          onPressed: () => setState(() => _obscure = !_obscure),
        ),
      ),
      validator: widget.validator,
    );
  }
}

/// Maps a [FieldError] (or null) to its localized message for a `TextFormField.validator`.
String? Function(String?) fieldValidator(
  AppLocalizations l10n,
  FieldError? Function(String?) check,
) =>
    (value) {
      final error = check(value);
      return error == null ? null : l10n.fieldError(error);
    };

/// Values of the consent block (terms, privacy, optional marketing) and, optionally, the name.
class ConsentFormController extends ChangeNotifier {
  ConsentFormController({String initialName = ''})
      : name = TextEditingController(text: initialName);

  final TextEditingController name;
  bool acceptTerms = false;
  bool acceptPrivacy = false;
  bool marketingOptIn = false;
  bool showConsentError = false;

  bool get accepted => acceptTerms && acceptPrivacy;

  /// Call on submit: shows the missing-consent message and returns whether the consent is complete.
  bool validateConsent() {
    showConsentError = !accepted;
    notifyListeners();
    return accepted;
  }

  void setTerms(bool v) {
    acceptTerms = v;
    notifyListeners();
  }

  void setPrivacy(bool v) {
    acceptPrivacy = v;
    notifyListeners();
  }

  void setMarketing(bool v) {
    marketingOptIn = v;
    notifyListeners();
  }

  ConsentInput toInput(String languageCode) => ConsentInput(
        fullName: name.text,
        languageCode: languageCode,
        acceptTerms: acceptTerms,
        acceptPrivacy: acceptPrivacy,
        marketingOptIn: marketingOptIn,
      );

  @override
  void dispose() {
    name.dispose();
    super.dispose();
  }
}

/// Name (optional) + terms + privacy + marketing checkboxes.
class ConsentFormFields extends StatelessWidget {
  const ConsentFormFields({
    super.key,
    required this.controller,
    this.includeName = true,
    this.enabled = true,
  });

  final ConsentFormController controller;
  final bool includeName;
  final bool enabled;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return ListenableBuilder(
      listenable: controller,
      builder: (context, _) {
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (includeName) ...[
              TextFormField(
                controller: controller.name,
                enabled: enabled,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.name],
                decoration: InputDecoration(labelText: l10n.fullNameLabel),
                validator: fieldValidator(l10n, Validators.fullName),
              ),
              const SizedBox(height: AppTokens.space4),
            ],
            CheckboxListTile(
              key: const Key('consent-terms'),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              value: controller.acceptTerms,
              onChanged: enabled ? (v) => controller.setTerms(v ?? false) : null,
              title: Text(l10n.acceptTermsLabel),
            ),
            CheckboxListTile(
              key: const Key('consent-privacy'),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              value: controller.acceptPrivacy,
              onChanged: enabled ? (v) => controller.setPrivacy(v ?? false) : null,
              title: Text(l10n.acceptPrivacyLabel),
            ),
            CheckboxListTile(
              key: const Key('consent-marketing'),
              contentPadding: EdgeInsets.zero,
              controlAffinity: ListTileControlAffinity.leading,
              value: controller.marketingOptIn,
              onChanged: enabled ? (v) => controller.setMarketing(v ?? false) : null,
              title: Text(l10n.marketingOptInLabel),
            ),
            if (controller.showConsentError && !controller.accepted)
              ErrorMessage(l10n.consentRequired),
          ],
        );
      },
    );
  }
}

/// Seconds left until a resend is allowed; ticks every second. [restart] sets a new wait.
class ResendCountdown extends ChangeNotifier {
  int _remaining = 0;
  Timer? _timer;

  int get remaining => _remaining;
  bool get canResend => _remaining <= 0;

  void restart(int seconds) {
    _timer?.cancel();
    _remaining = seconds;
    notifyListeners();
    if (seconds <= 0) return;
    _timer = Timer.periodic(const Duration(seconds: 1), (timer) {
      _remaining--;
      if (_remaining <= 0) timer.cancel();
      notifyListeners();
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }
}
