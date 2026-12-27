import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/application/wizard_controller.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_wizard_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;
  late FakeFilePicker picker;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    picker = FakeFilePicker(const []);
    when(() => projects.lookups(LookupTypes.cities)).thenAnswer((_) async => [testLookup('city1', 'Riyadh', ar: 'الرياض')]);
    when(() => projects.lookups(LookupTypes.propertyTypes)).thenAnswer((_) async => [testLookup('pt1', 'Villa', ar: 'فيلا')]);
    when(() => projects.lookups(LookupTypes.spaceTypes)).thenAnswer((_) async => [testLookup('st1', 'Living room')]);
    when(() => projects.lookups(LookupTypes.styles)).thenAnswer((_) async => [testLookup('y1', 'Modern')]);
  });

  Future<ProviderContainer> open(WidgetTester tester, {String? draftId, Locale locale = const Locale('en')}) => pumpPage(
        tester,
        ProjectWizardPage(draftId: draftId),
        storage: storage,
        api: auth,
        projects: projects,
        picker: picker,
        locale: locale,
        extraRoutes: [
          GoRoute(path: '/projects', builder: (_, __) => const Scaffold(body: Text('route:/projects'))),
          GoRoute(path: '/projects/:id', builder: (_, s) => Scaffold(body: Text('route:${s.uri.path}'))),
        ],
      );

  void stubCreate() => when(() => projects.createProject(any())).thenAnswer((_) async => testProject(status: 'DRAFT'));

  testWidgets('starts on the property step with a progress label', (tester) async {
    await open(tester);

    expect(find.text('Step 1 of 7: Property'), findsOneWidget);
    expect(find.byKey(const Key('wz-title')), findsOneWidget);
    expect(find.byKey(const Key('wizard-previous')), findsNothing);
  });

  testWidgets('Next without a title shows the required error and sends nothing', (tester) async {
    await open(tester);

    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();

    expect(find.text('This field is required.'), findsOneWidget);
    verifyNever(() => projects.createProject(any()));
  });

  testWidgets('Next saves the draft and shows the next step; Previous goes back', (tester) async {
    stubCreate();
    await open(tester);

    await tester.enterText(find.byKey(const Key('wz-title')), 'Villa Riyadh');
    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();

    verify(() => projects.createProject(any(that: isA<ProjectInput>().having((p) => p.title, 'title', 'Villa Riyadh')))).called(1);
    expect(find.text('Step 2 of 7: Spaces'), findsOneWidget);

    await tester.tap(find.byKey(const Key('wizard-previous')));
    await tester.pumpAndSettle();
    expect(find.text('Step 1 of 7: Property'), findsOneWidget);
    expect(find.text('Villa Riyadh'), findsOneWidget);
  });

  testWidgets('a 400 shows the message on the field and keeps the step', (tester) async {
    when(() => projects.createProject(any())).thenThrow(const ApiException(
      kind: ApiFailureKind.http,
      status: 400,
      code: 'validation_failed',
      fieldErrors: {'Title': ['max_150']},
    ));
    await open(tester);

    await tester.enterText(find.byKey(const Key('wz-title')), 'x');
    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();

    expect(find.text('The text is longer than 150 characters.'), findsOneWidget);
    expect(find.text('Check the highlighted fields and try again.'), findsOneWidget);
    expect(find.text('Step 1 of 7: Property'), findsOneWidget);
  });

  testWidgets('a network failure shows the connection message and Next can be tapped again', (tester) async {
    var calls = 0;
    when(() => projects.createProject(any())).thenAnswer((_) async {
      calls++;
      if (calls == 1) throw const ApiException(kind: ApiFailureKind.network);
      return testProject(status: 'DRAFT');
    });
    await open(tester);
    await tester.enterText(find.byKey(const Key('wz-title')), 'Villa');

    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('error-banner')), findsOneWidget);

    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();
    expect(find.text('Step 2 of 7: Spaces'), findsOneWidget);
    expect(find.byKey(const Key('error-banner')), findsNothing);
  });

  testWidgets('Save and exit saves the draft and leaves the wizard', (tester) async {
    stubCreate();
    await open(tester);

    await tester.enterText(find.byKey(const Key('wz-title')), 'Villa');
    await tester.tap(find.byKey(const Key('wizard-save-exit')));
    await tester.pumpAndSettle();

    verify(() => projects.createProject(any())).called(1);
    expect(find.text('route:/projects'), findsOneWidget);
  });

  testWidgets('a draft is resumed with its saved values', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT', title: 'Saved draft'));
    when(() => projects.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
    await open(tester, draftId: 'p1');

    expect(find.text('Saved draft'), findsOneWidget);
    await tester.tap(find.byKey(const Key('wizard-next')));
    await tester.pumpAndSettle();
    verify(() => projects.updateProject('p1', any())).called(1);
    verifyNever(() => projects.createProject(any()));
  });

  testWidgets('a project that is no longer a draft cannot be edited here', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'ACTIVE'));
    await open(tester, draftId: 'p1');

    expect(find.byKey(const Key('wizard-not-draft')), findsOneWidget);
    expect(find.byKey(const Key('wizard-next')), findsNothing);
  });

  testWidgets('a draft that cannot be loaded offers Retry', (tester) async {
    var calls = 0;
    when(() => projects.getProject('p1')).thenAnswer((_) async {
      calls++;
      if (calls == 1) throw const ApiException(kind: ApiFailureKind.network);
      return testProject(status: 'DRAFT', title: 'Back again');
    });
    await open(tester, draftId: 'p1');
    expect(find.byKey(const Key('error-retry')), findsOneWidget);

    await tester.tap(find.byKey(const Key('error-retry')));
    await tester.pumpAndSettle();
    expect(find.text('Back again'), findsOneWidget);
  });

  testWidgets('spaces step: add a space, fill it and remove it', (tester) async {
    stubCreate();
    final container = await open(tester);
    container.read(projectWizardProvider(null).notifier).goTo(WizardStep.spaces);
    await tester.pumpAndSettle();
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('space-add')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('space-0')), findsOneWidget);
    await tester.enterText(find.byKey(const Key('wz-space-0-area')), '30');
    expect(container.read(projectWizardProvider(null)).spaces.single.areaText, '30');

    await tester.tap(find.byKey(const Key('space-0-remove')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('space-0')), findsNothing);
  });

  testWidgets('references step: upload a file, add a link, remove a reference', (tester) async {
    stubCreate();
    picker.files = [const PickedFile(name: 'plan.pdf', path: '/tmp/plan.pdf', size: 100)];
    when(() => projects.uploadFilePath(any(),
        fileName: any(named: 'fileName'),
        purpose: any(named: 'purpose'),
        contentType: any(named: 'contentType'),
        onProgress: any(named: 'onProgress'))).thenAnswer((_) async => testFile());
    when(() => projects.addReference(any(), any(that: isA<ReferenceInput>().having((r) => r.fileId, 'fileId', 'f1'))))
        .thenAnswer((_) async => testReferenceFile());
    when(() => projects.addReference(any(), any(that: isA<ReferenceInput>().having((r) => r.url, 'url', 'https://example.com/a'))))
        .thenAnswer((_) async => testReferenceLink());
    when(() => projects.removeReference('p1', 'r1')).thenAnswer((_) async {});
    final container = await open(tester);
    container.read(projectWizardProvider(null).notifier)
      ..edit((s) => s.title = 'Villa')
      ..goTo(WizardStep.references);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('wz-no-refs')), findsOneWidget);

    await tester.tap(find.byKey(const Key('wz-upload')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('ref-r2')), findsOneWidget);

    await tester.enterText(find.byKey(const Key('wz-link-url')), 'http://insecure.test/x');
    await tester.tap(find.byKey(const Key('wz-link-add')));
    await tester.pumpAndSettle();
    expect(find.text('Enter a valid link starting with https://'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('wz-link-url')), 'https://example.com/a');
    await tester.tap(find.byKey(const Key('wz-link-add')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('ref-r1')), findsOneWidget);

    final removeButton = find.descendant(of: find.byKey(const Key('ref-r1')), matching: find.byType(IconButton));
    await tester.ensureVisible(removeButton);
    await tester.pumpAndSettle();
    await tester.tap(removeButton);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('ref-r1')), findsNothing);
  });

  testWidgets('references step: a file that is too large is reported and not uploaded', (tester) async {
    stubCreate();
    picker.files = [const PickedFile(name: 'huge.zip', path: '/tmp/huge.zip', size: 80 * 1024 * 1024)];
    final container = await open(tester);
    container.read(projectWizardProvider(null).notifier)
      ..edit((s) => s.title = 'Villa')
      ..goTo(WizardStep.references);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('wz-upload')));
    await tester.pumpAndSettle();

    expect(find.text('huge.zip: the file is larger than 50 MB'), findsOneWidget);
  });

  testWidgets('services step: pick services; an implementation that needs a design asks for one', (tester) async {
    final container = await open(tester);
    final c = container.read(projectWizardProvider(null).notifier);
    c.goTo(WizardStep.services);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('service-D-01')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('service-I-01')));
    await tester.tap(find.byKey(const Key('service-I-01')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('source-I-01')), findsOneWidget);
    expect(find.text('Requires a design'), findsOneWidget);

    // Choosing the design picked above links the implementation to it.
    final linkOption = find.descendant(of: find.byKey(const Key('source-I-01')), matching: find.text('Link to a design service in this project'));
    await tester.ensureVisible(linkOption);
    await tester.pumpAndSettle();
    await tester.tap(linkOption);
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('link-I-01')), findsOneWidget);

    final selections = container.read(projectWizardProvider(null)).selections;
    expect(selections.map((s) => s.catalog.code), ['D-01', 'I-01']);
  });

  testWidgets('review: submitting with details missing sends nothing and points at the step', (tester) async {
    final container = await open(tester);
    container.read(projectWizardProvider(null).notifier)
      ..edit((s) => s.title = 'Villa')
      ..goTo(WizardStep.review);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('wizard-submit')));
    await tester.pumpAndSettle();

    verifyNever(() => projects.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey')));
    // Back on the first step with the missing field marked.
    expect(find.text('Step 1 of 7: Property'), findsOneWidget);
    expect(find.text('This field is required.'), findsWidgets);
  });

  testWidgets('review: a complete project is submitted and its page opens', (tester) async {
    stubCreate();
    when(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')))
        .thenAnswer((_) async => ServiceSummary.fromJson(serviceJson(id: 'new')));
    when(() => projects.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey')))
        .thenAnswer((_) async => testProject(status: 'ACTIVE'));
    final container = await open(tester);
    final c = container.read(projectWizardProvider(null).notifier);
    c.edit((s) {
      s.title = 'Villa';
      s.propertyTypeId = 'pt1';
      s.cityId = 'city1';
      s.totalAreaText = '250';
      s.requirements = 'Modern';
    });
    c.toggleCatalog(testCatalog());
    c.goTo(WizardStep.review);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('wizard-submit')));
    await tester.pumpAndSettle();

    verify(() => projects.submitProject('p1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
    expect(find.text('route:/projects/p1'), findsOneWidget);
  });

  testWidgets('Arabic wizard is RTL with Arabic step names', (tester) async {
    await open(tester, locale: const Locale('ar'));

    expect(currentDirection(tester), TextDirection.rtl);
    expect(find.text('الخطوة 1 من 7: العقار'), findsOneWidget);
    expect(find.text('التالي'), findsOneWidget);
  });
}
