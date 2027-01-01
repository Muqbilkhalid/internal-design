import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/autofill/sms_code_source.dart';
import 'package:masar_client/core/widgets/code_boxes.dart';

class _FakeSms implements SmsCodeSource {
  final List<Completer<String?>> waits = [];
  int stops = 0;

  @override
  Future<String?> waitForCode(int length) {
    final c = Completer<String?>();
    waits.add(c);
    return c.future;
  }

  @override
  Future<void> stop() async => stops++;
}

class _Host extends StatefulWidget {
  const _Host({this.length = 6, this.rtl = false, this.sms, this.listen = false, this.enabled = true});

  final int length;
  final bool rtl;
  final SmsCodeSource? sms;
  final bool listen;
  final bool enabled;

  @override
  State<_Host> createState() => _HostState();
}

class _HostState extends State<_Host> {
  final controller = TextEditingController();
  final completed = <String>[];
  late bool enabled = widget.enabled;

  @override
  void dispose() {
    controller.dispose();
    super.dispose();
  }

  void setEnabled(bool v) => setState(() => enabled = v);

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      home: Directionality(
        textDirection: widget.rtl ? TextDirection.rtl : TextDirection.ltr,
        child: Scaffold(
          body: Center(
            child: CodeBoxes(
              fieldKey: const Key('code'),
              controller: controller,
              length: widget.length,
              label: 'Verification code',
              enabled: enabled,
              smsSource: widget.sms,
              listenForSms: widget.listen,
              onCompleted: completed.add,
            ),
          ),
        ),
      ),
    );
  }
}

_HostState _host(WidgetTester t) => t.state<_HostState>(find.byType(_Host));

Finder get _field => find.byKey(const Key('code'));

bool _hasFocus(WidgetTester t) =>
    t.widget<EditableText>(find.descendant(of: _field, matching: find.byType(EditableText))).focusNode.hasFocus;

void main() {
  testWidgets('draws as many boxes as the length (4 and 6)', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    expect(find.byKey(const Key('code-box-3')), findsOneWidget);
    expect(find.byKey(const Key('code-box-4')), findsNothing);
    await t.pumpWidget(const _Host(length: 6));
    await t.pump();
    expect(find.byKey(const Key('code-box-5')), findsOneWidget);
  });

  test('lengthOrDefault: server length 4-8, anything else 6', () {
    expect(CodeBoxes.lengthOrDefault(4), 4);
    expect(CodeBoxes.lengthOrDefault(6), 6);
    expect(CodeBoxes.lengthOrDefault(null), 6);
    expect(CodeBoxes.lengthOrDefault(2), 6);
    expect(CodeBoxes.lengthOrDefault(12), 6);
  });

  testWidgets('typing fills the boxes and auto-submits once on the last digit', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    await t.enterText(_field, '12');
    await t.pump();
    expect(_host(t).completed, isEmpty);
    expect(find.descendant(of: find.byKey(const Key('code-box-0')), matching: find.text('1')), findsOneWidget);
    await t.enterText(_field, '1234');
    await t.pump();
    expect(_host(t).completed, ['1234']);
    // Same text again (keyboard echo) is not a second completion.
    await t.enterText(_field, '1234');
    await t.pump();
    expect(_host(t).completed, ['1234']);
  });

  testWidgets('a paste fills every box; digits only; Arabic-Indic digits become Western', (t) async {
    await t.pumpWidget(const _Host(length: 6));
    await t.enterText(_field, '١٢٣-٤٥٦');
    await t.pump();
    expect(_host(t).controller.text, '123456');
    expect(_host(t).completed, ['123456']);
  });

  testWidgets('more digits than boxes: the first ones are kept, letters dropped', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    await t.enterText(_field, 'Pin Code is: 123456');
    await t.pump();
    expect(_host(t).controller.text, '1234');
    expect(_host(t).completed, ['1234']);
  });

  testWidgets('never submits while disabled', (t) async {
    await t.pumpWidget(const _Host(length: 4, enabled: false));
    _host(t).controller.text = '1234';
    await t.pump();
    expect(_host(t).completed, isEmpty);
  });

  testWidgets('cleared after a wrong code: focus returns to the first box once enabled again', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    await t.tap(_field);
    await t.enterText(_field, '1111');
    await t.pump();
    expect(_host(t).completed, ['1111']);
    // The screen disables the field while the request runs, then clears it (wrong code) and enables it.
    _host(t).setEnabled(false);
    await t.pump();
    _host(t).controller.clear();
    await t.pump();
    _host(t).setEnabled(true);
    await t.pump();
    await t.pump();
    expect(_host(t).controller.text, isEmpty);
    expect(_hasFocus(t), isTrue);
    // L-1: after the clear every box is empty, nothing looks filled.
    for (var i = 0; i < 4; i++) {
      final box = find.byKey(Key('code-box-$i'));
      expect(find.descendant(of: box, matching: find.text('')), findsOneWidget);
    }
    // A new code completes again.
    await t.enterText(_field, '2222');
    await t.pump();
    expect(_host(t).completed, ['1111', '2222']);
  });

  testWidgets('clearing while the field is disabled (Resend pressed) still ends with focus on it', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    await t.enterText(_field, '12');
    await t.pump();
    _host(t).setEnabled(false);
    await t.pump();
    _host(t).controller.clear();
    await t.pump();
    _host(t).setEnabled(true);
    await t.pump();
    await t.pump();
    expect(_hasFocus(t), isTrue);
  });

  testWidgets('RTL page: the boxes stay left-to-right (first digit in the left-most box)', (t) async {
    await t.pumpWidget(const _Host(length: 4, rtl: true));
    await t.enterText(_field, '1234');
    await t.pump();
    final first = t.getTopLeft(find.byKey(const Key('code-box-0'))).dx;
    final last = t.getTopLeft(find.byKey(const Key('code-box-3'))).dx;
    expect(first, lessThan(last));
    expect(find.descendant(of: find.byKey(const Key('code-box-0')), matching: find.text('1')), findsOneWidget);
    expect(find.descendant(of: find.byKey(const Key('code-box-3')), matching: find.text('4')), findsOneWidget);
  });

  testWidgets('semantics: one labelled input, digits read one by one', (t) async {
    final handle = t.ensureSemantics();
    await t.pumpWidget(const _Host(length: 4));
    await t.enterText(_field, '1234');
    await t.pump();
    expect(find.bySemanticsLabel('Verification code'), findsOneWidget);
    final node = t.getSemantics(find.bySemanticsLabel('Verification code'));
    expect(node.value, contains('1 2 3 4'));
    handle.dispose();
  });

  testWidgets('the input asks the system for the one-time code (iOS suggestion)', (t) async {
    await t.pumpWidget(const _Host(length: 4));
    final field = t.widget<TextField>(find.descendant(of: _field, matching: find.byType(TextField)));
    expect(field.autofillHints, contains(AutofillHints.oneTimeCode));
    expect(field.keyboardType, TextInputType.number);
  });

  group('SMS auto-fill', () {
    testWidgets('a code from the SMS fills the boxes and submits once', (t) async {
      final sms = _FakeSms();
      await t.pumpWidget(_Host(length: 4, sms: sms, listen: true));
      expect(sms.waits, hasLength(1));
      sms.waits.single.complete('4821');
      await t.pump();
      expect(_host(t).controller.text, '4821');
      expect(_host(t).completed, ['4821']);
    });

    testWidgets('no listening while listenForSms is false; stops on dispose', (t) async {
      final sms = _FakeSms();
      await t.pumpWidget(_Host(length: 4, sms: sms));
      expect(sms.waits, isEmpty);
      await t.pumpWidget(_Host(length: 4, sms: sms, listen: true));
      await t.pumpWidget(const SizedBox());
      expect(sms.stops, greaterThan(0));
    });

    testWidgets('clearing the code arms the listener again (Resend)', (t) async {
      final sms = _FakeSms();
      await t.pumpWidget(_Host(length: 4, sms: sms, listen: true));
      await t.enterText(_field, '1234');
      await t.pump();
      _host(t).controller.clear();
      await t.pump();
      expect(sms.waits, hasLength(2));
      // The old wait's late answer is ignored; the new one is used.
      sms.waits.first.complete('9999');
      await t.pump();
      expect(_host(t).controller.text, isEmpty);
      sms.waits.last.complete('5678');
      await t.pump();
      expect(_host(t).controller.text, '5678');
    });

    testWidgets('a declined or empty answer changes nothing', (t) async {
      final sms = _FakeSms();
      await t.pumpWidget(_Host(length: 4, sms: sms, listen: true));
      sms.waits.single.complete(null);
      await t.pump();
      expect(_host(t).controller.text, isEmpty);
      expect(_host(t).completed, isEmpty);
    });
  });

  group('AndroidSmsUserConsentSource.extractCode', () {
    test('finds the code of the Msegat text and ignores other numbers', () {
      expect(AndroidSmsUserConsentSource.extractCode('Pin Code is: 1234', 4), '1234');
      expect(AndroidSmsUserConsentSource.extractCode('Your code 482913 expires in 5 minutes', 6), '482913');
      expect(AndroidSmsUserConsentSource.extractCode('Call 0501234567 code 4821', 4), '4821');
      expect(AndroidSmsUserConsentSource.extractCode('no digits', 4), isNull);
      expect(AndroidSmsUserConsentSource.extractCode('12345', 4), isNull);
    });
  });
}
