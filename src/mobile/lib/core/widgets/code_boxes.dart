import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:masar_client/core/autofill/sms_code_source.dart';
import 'package:masar_client/core/validation/validators.dart';

/// One rounded box per digit for every verification code (p14 / CR-6): SMS sign-in, re-auth, email verification.
///
/// How it works: ONE real, invisible [TextFormField] lies over the boxes and holds the text in [controller]. So the
/// keyboard, paste, the iOS one-time-code suggestion (`AutofillHints.oneTimeCode`) and tests all talk to a normal
/// field, while the boxes only draw [controller]'s text. Because the controller is the single source of truth, a
/// code cannot look "filled" while the field is empty (p11 bug L-1).
///
/// * [length] boxes (4 or 6; callers pass 6 when the server gave no length).
/// * [onCompleted] fires once when the last digit arrives (typing, paste, auto-fill), never while [enabled] is false.
/// * After the controller is cleared (wrong code, Resend) focus goes back to the first box as soon as the field is
///   enabled again.
/// * The row is always left-to-right, so digits keep their order in Arabic.
/// * Android: while [listenForSms] is true the SMS User Consent prompt is armed through [smsSource].
class CodeBoxes extends StatefulWidget {
  const CodeBoxes({
    super.key,
    required this.controller,
    required this.length,
    required this.onCompleted,
    required this.label,
    this.fieldKey,
    this.focusNode,
    this.enabled = true,
    this.hasError = false,
    this.validator,
    this.smsSource,
    this.listenForSms = false,
    this.autofocus = false,
  });

  final TextEditingController controller;
  final int length;
  final ValueChanged<String> onCompleted;

  /// Accessible name of the whole input (also read with the digits typed so far).
  final String label;

  /// Key of the real input (`TextFormField`), the one tests and integration tests find.
  final Key? fieldKey;
  final FocusNode? focusNode;
  final bool enabled;
  final bool hasError;
  final String? Function(String?)? validator;
  final SmsCodeSource? smsSource;
  final bool listenForSms;
  final bool autofocus;

  static const int defaultLength = 6;

  /// 4-8 as sent by the API, anything else (null) = 6.
  static int lengthOrDefault(int? serverLength) =>
      (serverLength != null && serverLength >= Validators.minOtpLength && serverLength <= Validators.maxOtpLength)
          ? serverLength
          : defaultLength;

  @override
  State<CodeBoxes> createState() => _CodeBoxesState();
}

class _CodeBoxesState extends State<CodeBoxes> {
  FocusNode? _ownFocus;
  FocusNode get _focus => widget.focusNode ?? (_ownFocus ??= FocusNode());
  String _last = '';
  String _submitted = ''; // the full code already handed to onCompleted (no second submit for the same text)
  bool _needsFocus = false;
  String? _errorText;
  int _smsRun = 0; // bumps on every (re)start so an old listener's answer is ignored

  @override
  void initState() {
    super.initState();
    _last = widget.controller.text;
    widget.controller.addListener(_onController);
    _focus.addListener(_rebuild);
    if (widget.autofocus) _needsFocus = true;
    _maybeFocus();
    if (widget.listenForSms) _startSms();
  }

  @override
  void didUpdateWidget(CodeBoxes old) {
    super.didUpdateWidget(old);
    if (old.controller != widget.controller) {
      old.controller.removeListener(_onController);
      widget.controller.addListener(_onController);
      _last = widget.controller.text;
    }
    if (old.focusNode != widget.focusNode) {
      (old.focusNode ?? _ownFocus)?.removeListener(_rebuild);
      _focus.addListener(_rebuild);
    }
    if (widget.enabled && !old.enabled) _maybeFocus();
    if (widget.listenForSms && (!old.listenForSms || old.length != widget.length)) _startSms();
    if (!widget.listenForSms && old.listenForSms) _stopSms();
  }

  @override
  void dispose() {
    widget.controller.removeListener(_onController);
    _focus.removeListener(_rebuild);
    _stopSms();
    _ownFocus?.dispose();
    super.dispose();
  }

  void _rebuild() {
    if (mounted) setState(() {});
  }

  void _onController() {
    final text = widget.controller.text;
    if (text.isEmpty && _last.isNotEmpty) {
      // Cleared (wrong code, Resend, lockout): the next code starts in the first box.
      _needsFocus = true;
      _maybeFocus();
      if (widget.listenForSms) _startSms();
    }
    _last = text;
    if (text.length < widget.length) _submitted = ''; // a shorter code can be completed (and submitted) again
    if (mounted) setState(() {});
  }

  void _maybeFocus() {
    if (!_needsFocus || !widget.enabled) return;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || !widget.enabled || !_needsFocus) return;
      _needsFocus = false;
      _focus.requestFocus();
    });
  }

  void _startSms() {
    final source = widget.smsSource;
    if (source == null) return;
    final run = ++_smsRun;
    unawaited(source.stop());
    source.waitForCode(widget.length).then((code) {
      if (!mounted || run != _smsRun || code == null || !widget.enabled) return;
      widget.controller.text = code;
      widget.controller.selection = TextSelection.collapsed(offset: code.length);
      _complete(code);
    });
  }

  void _stopSms() {
    _smsRun++;
    final source = widget.smsSource;
    if (source != null) unawaited(source.stop());
  }

  void _complete(String code) {
    _needsFocus = true; // if the code is refused and cleared, focus returns to the first box
    _submitted = code;
    widget.onCompleted(code);
  }

  void _onChanged(String value) {
    if (_errorText != null) setState(() => _errorText = null);
    // (The controller listener has already run: [_last] is not usable here, [_submitted] is.)
    if (value.length == widget.length && value != _submitted && widget.enabled) _complete(value);
  }

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final text = widget.controller.text;
    final focused = _focus.hasFocus && widget.enabled;
    final active = text.length < widget.length ? text.length : widget.length - 1;
    final boxes = Directionality(
      textDirection: TextDirection.ltr,
      child: Stack(
        alignment: Alignment.center,
        children: [
          ExcludeSemantics(
            child: Row(
              mainAxisAlignment: MainAxisAlignment.center,
              mainAxisSize: MainAxisSize.min,
              children: [
                for (var i = 0; i < widget.length; i++)
                  Padding(
                    padding: EdgeInsets.only(left: i == 0 ? 0 : 8),
                    child: _Box(
                      key: Key('code-box-$i'),
                      digit: i < text.length ? text[i] : '',
                      highlighted: focused && i == active,
                      error: widget.hasError || _errorText != null,
                      enabled: widget.enabled,
                    ),
                  ),
              ],
            ),
          ),
          Positioned.fill(
            child: MergeSemantics(
              child: Semantics(
                label: widget.label,
                value: text.split('').join(' '),
                child: Theme(
                  data: Theme.of(context).copyWith(
                    textSelectionTheme: const TextSelectionThemeData(
                      cursorColor: Colors.transparent,
                      selectionColor: Colors.transparent,
                      selectionHandleColor: Colors.transparent,
                    ),
                  ),
                  child: TextFormField(
                    key: widget.fieldKey,
                    controller: widget.controller,
                    focusNode: _focus,
                    enabled: widget.enabled,
                    autofocus: false,
                    keyboardType: TextInputType.number,
                    textInputAction: TextInputAction.done,
                    textDirection: TextDirection.ltr,
                    autofillHints: const [AutofillHints.oneTimeCode],
                    showCursor: false,
                    style: const TextStyle(color: Colors.transparent, fontSize: 1),
                    inputFormatters: [_DigitsFormatter(widget.length)],
                    onChanged: _onChanged,
                    onFieldSubmitted: (v) {
                      if (v.length == widget.length && widget.enabled) widget.onCompleted(v);
                    },
                    validator: (v) {
                      final e = widget.validator?.call(v);
                      if (e != _errorText) {
                        WidgetsBinding.instance.addPostFrameCallback((_) {
                          if (mounted) setState(() => _errorText = e);
                        });
                      }
                      return e == null ? null : '';
                    },
                    decoration: const InputDecoration(
                      border: InputBorder.none,
                      enabledBorder: InputBorder.none,
                      disabledBorder: InputBorder.none,
                      focusedBorder: InputBorder.none,
                      errorBorder: InputBorder.none,
                      focusedErrorBorder: InputBorder.none,
                      filled: false,
                      isCollapsed: true,
                      counterText: '',
                      errorStyle: TextStyle(fontSize: 0, height: 0),
                      contentPadding: EdgeInsets.zero,
                    ),
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        boxes,
        if (_errorText != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Semantics(
              liveRegion: true,
              child: Text(
                _errorText!,
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.bodySmall?.copyWith(color: scheme.error),
              ),
            ),
          ),
      ],
    );
  }
}

class _Box extends StatelessWidget {
  const _Box({
    super.key,
    required this.digit,
    required this.highlighted,
    required this.error,
    required this.enabled,
  });

  final String digit;
  final bool highlighted;
  final bool error;
  final bool enabled;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final border = error
        ? scheme.error
        : highlighted
            ? scheme.primary
            : scheme.outline;
    return Opacity(
      opacity: enabled ? 1 : 0.4,
      child: Container(
        width: 44,
        height: 52,
        alignment: Alignment.center,
        decoration: BoxDecoration(
          color: scheme.surface,
          borderRadius: BorderRadius.circular(10),
          border: Border.all(color: border, width: highlighted || error ? 2 : 1),
        ),
        child: Text(
          digit,
          textDirection: TextDirection.ltr,
          style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w600),
        ),
      ),
    );
  }
}

/// Keeps digits only (Arabic-Indic and Persian become 0-9) and at most [length] of them. A pasted text with more digits
/// than fit keeps the first [length] ("Your code 123456, valid 5 min" -> 123456).
class _DigitsFormatter extends TextInputFormatter {
  _DigitsFormatter(this.length);

  final int length;

  @override
  TextEditingValue formatEditUpdate(TextEditingValue oldValue, TextEditingValue newValue) {
    var digits = Validators.normalizeDigits(newValue.text).replaceAll(RegExp(r'\D'), '');
    if (digits.length > length) digits = digits.substring(0, length);
    return TextEditingValue(
      text: digits,
      selection: TextSelection.collapsed(offset: digits.length),
    );
  }
}
