import 'dart:io';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';

import 'support/e2e_app.dart';

/// Part 1 / projects: empty state, wizard (validation, draft, resume, edit), uploads (accepted, refused), links.
/// Uses a fresh `qa-p8m6-mob-*` client; the picker is replaced by a fake that returns real temp files, because the
/// native file dialog cannot be driven from a test. Submitting a project with services is covered by the API tests
/// (manual-only on the device: B2-MOB-16..27, see docs/testing/b5-mobile-checklist.md).
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  late Directory tmp;
  late List<PickedFile> nextPick;

  setUpAll(() {
    tmp = Directory.systemTemp.createTempSync('qa-p8m6-mob-files');
  });
  tearDownAll(() {
    try {
      tmp.deleteSync(recursive: true);
    } catch (_) {}
  });

  PickedFile makeFile(String name, List<int> bytes) {
    final f = File('${tmp.path}/$name')..writeAsBytesSync(bytes);
    return PickedFile(name: name, path: f.path, size: bytes.length);
  }

  // A tiny valid PDF and a 1x1 PNG.
  final pdfBytes = Uint8List.fromList(
      '%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 10 10]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF'
          .codeUnits);
  final pngBytes = Uint8List.fromList(const [
    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, 0x00, 0x00, 0x00, 0x01,
    0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41,
    0x54, 0x78, 0x9C, 0x63, 0xF8, 0xFF, 0xFF, 0x3F, 0x00, 0x05, 0xFE, 0x02, 0xFE, 0xA7, 0x35, 0x81, 0x84, 0x00, 0x00, 0x00,
    0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
  ]);

  List<Override> overrides() => [filePickerProvider.overrideWithValue(_FakePicker(() => nextPick))];

  Future<void> chooseFirst(WidgetTester t, String key) async {
    await tapOn(t, byKey(key));
    await t.pump(const Duration(milliseconds: 500));
    // The first item the user can actually tap. (`.last` is below the menu's visible part on small phones; the
    // menu itself scrolls, so a real user reaches every item: UAT-13 was the test, not the app.)
    // Menu items = the DropdownMenuItems that are not inside the field itself (the field keeps hidden copies).
    final screen = t.view.physicalSize / t.view.devicePixelRatio;
    Offset? target;
    for (var i = 0; i < 20 && target == null; i++) {
      for (final e in find.byType(DropdownMenuItem<String>).evaluate()) {
        var insideField = false;
        e.visitAncestorElements((a) {
          if (a.widget.key == Key(key)) insideField = true;
          return !insideField;
        });
        final box = e.renderObject;
        if (insideField || box is! RenderBox || !box.attached || !box.hasSize) continue;
        final c = box.localToGlobal(box.size.center(Offset.zero));
        if (c.dx > 0 && c.dx < screen.width && c.dy > 0 && c.dy < screen.height) {
          target = c;
          break;
        }
      }
      if (target == null) await t.pump(const Duration(milliseconds: 250)); // the menu route is still opening
    }
    expect(target, isNotNull, reason: 'no dropdown item is on screen after opening $key');
    await t.tapAt(target!);
    await t.pump(const Duration(milliseconds: 500));
  }

  String stepLabel() => (byKey('wizard-step-label').evaluate().first.widget as Text).data ?? '';

  Future<void> goNext(WidgetTester t) async {
    final before = stepLabel();
    await tapOn(t, byKey('wizard-next'));
    final end = DateTime.now().add(const Duration(seconds: 30));
    while (DateTime.now().isBefore(end) && stepLabel() == before) {
      await t.pump(const Duration(milliseconds: 250));
    }
  }

  Future<void> signInFresh(WidgetTester t, String tag) async {
    await launchApp(t, overrides: overrides());
    final email = await createQaClient(tag);
    await signInWithEmail(t, email, qaPassword);
    await expectHome(t);
  }

  testWidgets('B2-MOB-07/08/09/10: empty list, wizard validation, draft saved and resumed, edit', (t) async {
    await signInFresh(t, 'wizard');
    await openTab(t, en.tabProjects);
    await pumpUntil(t, byKey('projects-empty'));
    await tapOn(t, byKey('projects-new'));
    await pumpUntil(t, byKey('wz-title'));

    // Step 1: Next with an empty title stays on the step and marks the title.
    final first = stepLabel();
    await tapOn(t, byKey('wizard-next'));
    await t.pump(const Duration(seconds: 1));
    expect(stepLabel(), first);
    expect(byKey('wizard-previous'), findsNothing);

    // Valid step 1 -> step 2 (the draft is created on this Next).
    await enterInto(t, byKey('wz-title'), 'qa-p8m6-mob wizard');
    await chooseFirst(t, 'wz-propertyTypeId');
    await chooseFirst(t, 'wz-cityId');
    await enterInto(t, byKey('wz-district'), 'Olaya');
    await goNext(t);
    expect(byKey('wizard-previous'), findsOneWidget);

    // Step 2: total area, one space (add), remove it again, add one back.
    await enterInto(t, byKey('wz-totalAreaM2'), '120');
    await tapOn(t, byKey('space-add'));
    expect(byKey('space-0'), findsOneWidget);
    await tapOn(t, byKey('space-0-remove'));
    expect(byKey('space-0'), findsNothing);
    await tapOn(t, byKey('space-add'));
    expect(byKey('space-0'), findsOneWidget);
    await goNext(t);

    // Step 3 needs, step 4 budget: from > to is refused (stays on step 4).
    await enterInto(t, byKey('wz-requirements'), 'Full interior design for a villa living area');
    await goNext(t);
    await enterInto(t, byKey('wz-budgetFromSar'), '500000');
    await enterInto(t, byKey('wz-budgetToSar'), '100000');
    final budgetStep = stepLabel();
    await tapOn(t, byKey('wizard-next'));
    await t.pump(const Duration(seconds: 3));
    expect(stepLabel(), budgetStep, reason: 'budget from > to must not advance');

    // Fix the budget, Save and exit: back on the list with the draft hint.
    await enterInto(t, byKey('wz-budgetToSar'), '900000');
    await tapOn(t, byKey('wizard-save-exit'));
    await pumpUntil(t, byKeyPrefix('draft-hint-'));
    expect(find.text(en.pjDraftHint), findsOneWidget);

    // Reopen the draft: it resumes with its values; edit the title and save again.
    await tapOn(t, byKeyPrefix('project-'));
    await pumpUntil(t, byKey('wz-title'), timeout: const Duration(seconds: 40));
    expect(find.text('qa-p8m6-mob wizard'), findsOneWidget);
    await enterInto(t, byKey('wz-title'), 'qa-p8m6-mob wizard edited');
    await tapOn(t, byKey('wizard-save-exit'));
    await pumpUntil(t, find.textContaining('wizard edited'));
  });

  testWidgets('B2-MOB-12/13/15: reference upload (PDF + photo), refused file type, https/http links', (t) async {
    await signInFresh(t, 'uploads');
    await openTab(t, en.tabProjects);
    await tapOn(t, byKey('projects-new'));
    await pumpUntil(t, byKey('wz-title'));
    await enterInto(t, byKey('wz-title'), 'qa-p8m6-mob refs');
    // Walk to the references step (step 5): each Next saves.
    for (var i = 0; i < 4; i++) {
      await goNext(t);
    }
    await pumpUntil(t, byKey('wz-upload'));

    // PDF + photo are uploaded and listed.
    nextPick = [makeFile('qa-p8m6-plan.pdf', pdfBytes), makeFile('qa-p8m6-photo.png', pngBytes)];
    await tapOn(t, byKey('wz-upload'));
    await pumpUntil(t, byKeyPrefix('ref-'), timeout: const Duration(seconds: 60));
    await pumpUntil(t, find.text('qa-p8m6-photo.png'), timeout: const Duration(seconds: 60));
    expect(byKeyPrefix('ref-'), findsNWidgets(2));
    expect(byKey('upload-failed'), findsNothing);

    // An .exe is refused on the device and never uploaded.
    nextPick = [makeFile('qa-p8m6-bad.exe', const [0x4D, 0x5A, 0x00, 0x00])];
    await tapOn(t, byKey('wz-upload'));
    await pumpUntil(t, byKey('upload-failed'));
    expect(byKeyPrefix('ref-'), findsNWidgets(2));

    // https link is added, http is refused.
    await enterInto(t, byKey('wz-link-url'), 'http://example.com');
    await tapOn(t, byKey('wz-link-add'));
    await t.pump(const Duration(seconds: 1));
    expect(byKeyPrefix('ref-'), findsNWidgets(2), reason: 'http link refused');
    await enterInto(t, byKey('wz-link-url'), 'https://example.com/x');
    await tapOn(t, byKey('wz-link-add'));
    final end = DateTime.now().add(const Duration(seconds: 30));
    while (DateTime.now().isBefore(end) && byKeyPrefix('ref-').evaluate().length < 3) {
      await t.pump(const Duration(milliseconds: 250));
    }
    expect(byKeyPrefix('ref-'), findsNWidgets(3));
  });
}

class _FakePicker implements FilePickerService {
  _FakePicker(this._next);
  final List<PickedFile> Function() _next;

  @override
  Future<List<PickedFile>> pick({bool multiple = true}) async => _next();
}
