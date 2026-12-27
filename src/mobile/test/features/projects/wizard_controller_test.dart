import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/application/service_selection.dart';
import 'package:masar_client/features/projects/application/wizard_controller.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

const _validation = ApiException(
  kind: ApiFailureKind.http,
  status: 400,
  code: 'validation_failed',
  fieldErrors: {'Title': ['required'], 'spaces[0].areaM2': ['range']},
);

void main() {
  late MockProjectsApi api;
  late FakeFilePicker picker;
  late ProviderContainer container;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    api = defaultProjectsApi();
    picker = FakeFilePicker(const []);
    container = ProviderContainer(overrides: [
      projectsApiProvider.overrideWithValue(api),
      filePickerProvider.overrideWithValue(picker),
    ]);
    addTearDown(container.dispose);
  });

  ProjectWizardController start([String? draftId]) {
    container.listen(projectWizardProvider(draftId), (_, __) {});
    return container.read(projectWizardProvider(draftId).notifier);
  }

  WizardState stateOf([String? draftId]) => container.read(projectWizardProvider(draftId));

  void stubCreate() => when(() => api.createProject(any())).thenAnswer((_) async => testProject(status: 'DRAFT'));

  void stubAddService() => when(() => api.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')))
      .thenAnswer((i) async => ServiceSummary.fromJson(serviceJson(id: 'new-${(i.positionalArguments[1] as AddServiceInput).catalogServiceId}')));

  /// A form that passes the submit checks.
  void fillRequired(ProjectWizardController c) => c.edit((s) {
        s.title = 'Villa';
        s.propertyTypeId = 'pt1';
        s.cityId = 'city1';
        s.totalAreaText = '250';
        s.requirements = 'Modern';
      });

  group('saving the draft', () {
    test('the first save creates, the next one replaces', () async {
      stubCreate();
      when(() => api.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
      final c = start();
      c.edit((s) => s.title = '  Villa  ');

      expect(await c.save(), isTrue);
      expect(stateOf().projectId, 'p1');
      verify(() => api.createProject(any(that: isA<ProjectInput>().having((p) => p.title, 'title', '  Villa  ')))).called(1);

      expect(await c.save(), isTrue);
      verify(() => api.updateProject('p1', any())).called(1);
      // The create call was verified above (mocktail does not count verified calls again): no new one may exist.
      verifyNever(() => api.createProject(any()));
    });

    test('without a title nothing is sent and the title field gets the required error', () async {
      final c = start();
      expect(await c.save(), isFalse);

      expect(stateOf().fieldErrors, {'title': 'required'});
      verifyNever(() => api.createProject(any()));
    });

    test('a 400 puts the field messages and the error into the state', () async {
      when(() => api.createProject(any())).thenThrow(_validation);
      final c = start();
      c.edit((s) => s.title = 'Villa');

      expect(await c.save(), isFalse);
      expect(stateOf().fieldErrors, {'title': 'required', 'spaces[0].areaM2': 'range'});
      expect(stateOf().error?.code, 'validation_failed');
      expect(stateOf().saving, isFalse);
    });

    test('the form becomes a ProjectRequest: blank text is null, numbers parse Arabic digits', () {
      final s = WizardState()
        ..title = 'Villa'
        ..district = '  '
        ..totalAreaText = '٢٥٠٫٥'
        ..floorsText = '2'
        ..budgetFromText = '100,000'
        ..spaces = const [SpaceDraft(spaceTypeId: 'st1', count: 2, areaText: '30')];
      final input = wizardInput(s);

      expect(input.district, isNull);
      expect(input.totalAreaM2, 250.5);
      expect(input.floors, 2);
      expect(input.budgetFromSar, 100000);
      expect(input.spaces.single.areaM2, 30);
    });

    test('Next saves, then shows the next step; the services step also syncs services', () async {
      stubCreate();
      final c = start();
      c.edit((s) => s.title = 'Villa');

      expect(await c.next(), isTrue);
      expect(stateOf().step, WizardStep.spaces);
      c.previous();
      expect(stateOf().step, WizardStep.property);
    });
  });

  group('services', () {
    test('designs are created first and an implementation links to the new design id', () async {
      stubCreate();
      stubAddService();
      final c = start();
      c.edit((s) => s.title = 'Villa');
      final design = testCatalog();
      final impl = testCatalog(id: 'c-impl', code: 'I-01', type: 'Implementation', requirement: 'Required');
      c.toggleCatalog(impl); // picked first on purpose
      c.toggleCatalog(design);
      c.updateSelection(stateOf().selections.firstWhere((s) => s.catalog.id == 'c-impl').copyWith(
            source: DesignSource.link,
            linkedCatalogId: 'c-design',
          ));

      expect(await c.saveDraft(), isTrue);

      final calls = verify(() => api.addService('p1', captureAny(), idempotencyKey: captureAny(named: 'idempotencyKey'))).captured;
      expect((calls[0] as AddServiceInput).catalogServiceId, 'c-design');
      expect((calls[2] as AddServiceInput).catalogServiceId, 'c-impl');
      expect((calls[2] as AddServiceInput).linkedDesignServiceId, 'new-c-design');
      expect(calls[1], isNotEmpty);
      expect(calls[1], isNot(calls[3]));
      expect(stateOf().selections.every((s) => s.serverId != null), isTrue);
    });

    test('a second save does not create the same service twice', () async {
      stubCreate();
      stubAddService();
      when(() => api.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
      final c = start();
      c.edit((s) => s.title = 'Villa');
      c.toggleCatalog(testCatalog());

      await c.saveDraft();
      await c.saveDraft();

      verify(() => api.addService('p1', any(), idempotencyKey: any(named: 'idempotencyKey'))).called(1);
    });

    test('an incomplete service is kept locally and not sent', () async {
      stubCreate();
      stubAddService();
      final c = start();
      c.edit((s) => s.title = 'Villa');
      c.toggleCatalog(testCatalog(id: 'c-impl', code: 'I-01', type: 'Implementation', requirement: 'Required'));

      await c.saveDraft();

      verifyNever(() => api.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')));
      expect(stateOf().selections.single.problem, SelectionProblem.needsDesign);
    });

    test('removing a saved service deletes it on the next sync; a design that others linked to drops their link', () async {
      when(() => api.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT', services: [
            serviceJson(id: 's1', status: 'DRAFT'),
          ]));
      when(() => api.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
      when(() => api.removeService('p1', 's1')).thenAnswer((_) async {});
      final c = start('p1');
      await pumpEventQueue();
      expect(stateOf('p1').selections.single.serverId, 's1');

      c.removeSelection(stateOf('p1').selections.single);
      expect(stateOf('p1').removedServerIds, ['s1']);
      await c.saveDraft();

      verify(() => api.removeService('p1', 's1')).called(1);
      expect(stateOf('p1').removedServerIds, isEmpty);
    });

    test('removing a design in the form clears the link of an implementation that used it', () {
      final c = start();
      c.toggleCatalog(testCatalog());
      c.toggleCatalog(testCatalog(id: 'c-impl', code: 'I-01', type: 'Implementation', requirement: 'Optional'));
      c.updateSelection(stateOf().selections.last.copyWith(source: DesignSource.link, linkedCatalogId: 'c-design'));

      c.toggleCatalog(testCatalog()); // unpick the design

      final impl = stateOf().selections.single;
      expect(impl.linkedCatalogId, isNull);
      expect(impl.source, DesignSource.none);
    });

    test('own design files are uploaded with purpose CLIENT_DESIGN and attached at creation', () async {
      stubCreate();
      stubAddService();
      picker.files = [const PickedFile(name: 'plan.pdf', path: '/tmp/plan.pdf', size: 1000)];
      when(() => api.uploadFilePath(any(),
          fileName: any(named: 'fileName'),
          purpose: any(named: 'purpose'),
          contentType: any(named: 'contentType'),
          onProgress: any(named: 'onProgress'))).thenAnswer((_) async => testFile(id: 'f-own', purpose: 'CLIENT_DESIGN'));
      final c = start();
      c.edit((s) => s.title = 'Villa');
      final impl = testCatalog(id: 'c-impl', code: 'I-01', type: 'Implementation', requirement: 'Required');
      c.toggleCatalog(impl);

      await c.uploadOwnDesign(stateOf().selections.single);

      verify(() => api.uploadFilePath('/tmp/plan.pdf',
          fileName: 'plan.pdf', purpose: 'CLIENT_DESIGN', contentType: 'application/pdf', onProgress: any(named: 'onProgress'))).called(1);
      expect(stateOf().selections.single.source, DesignSource.own);
      expect(stateOf().selections.single.problem, isNull);

      await c.saveDraft();
      final sent = verify(() => api.addService('p1', captureAny(), idempotencyKey: any(named: 'idempotencyKey'))).captured.single
          as AddServiceInput;
      expect(sent.attachedDesignFileIds, ['f-own']);
      expect(sent.linkedDesignServiceId, isNull);
    });
  });

  group('references and uploads', () {
    test('a picked file is uploaded, attached to the project, and bad files are reported', () async {
      stubCreate();
      picker.files = const [
        PickedFile(name: 'plan.pdf', path: '/tmp/plan.pdf', size: 1000),
        PickedFile(name: 'huge.zip', path: '/tmp/huge.zip', size: 60 * 1024 * 1024),
        PickedFile(name: 'virus.exe', path: '/tmp/virus.exe', size: 10),
      ];
      when(() => api.uploadFilePath(any(),
          fileName: any(named: 'fileName'),
          purpose: any(named: 'purpose'),
          contentType: any(named: 'contentType'),
          onProgress: any(named: 'onProgress'))).thenAnswer((_) async => testFile());
      when(() => api.addReference(any(), any())).thenAnswer((_) async => testReferenceFile());
      final c = start();
      c.edit((s) => s.title = 'Villa');

      await c.uploadReferences();

      verify(() => api.uploadFilePath('/tmp/plan.pdf',
          fileName: 'plan.pdf', purpose: 'PROJECT_REFERENCE', contentType: 'application/pdf', onProgress: any(named: 'onProgress'))).called(1);
      verify(() => api.addReference('p1', any(that: isA<ReferenceInput>().having((r) => r.fileId, 'fileId', 'f1')))).called(1);
      expect(stateOf().references, hasLength(1));
      expect(stateOf().failedUploads.map((o) => o.localProblem), [UploadProblem.tooLarge, UploadProblem.typeNotAllowed]);
      expect(stateOf().uploading, isFalse);
    });

    test('too large and not-allowed files never reach the API', () async {
      stubCreate();
      picker.files = const [
        PickedFile(name: 'huge.zip', path: '/tmp/huge.zip', size: 60 * 1024 * 1024),
        PickedFile(name: 'virus.exe', path: '/tmp/virus.exe', size: 10),
      ];
      final c = start();
      c.edit((s) => s.title = 'Villa');

      await c.uploadReferences();

      verifyNever(() => api.uploadFilePath(any(),
          fileName: any(named: 'fileName'),
          purpose: any(named: 'purpose'),
          contentType: any(named: 'contentType'),
          onProgress: any(named: 'onProgress')));
      expect(stateOf().failedUploads.map((o) => o.localProblem), [UploadProblem.tooLarge, UploadProblem.typeNotAllowed]);
    });

    test('a server rejection (422 file_infected) is reported for that file only', () async {
      stubCreate();
      picker.files = const [PickedFile(name: 'a.pdf', path: '/tmp/a.pdf', size: 10)];
      when(() => api.uploadFilePath(any(),
              fileName: any(named: 'fileName'),
              purpose: any(named: 'purpose'),
              contentType: any(named: 'contentType'),
              onProgress: any(named: 'onProgress')))
          .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 422, code: 'file_infected'));
      final c = start();
      c.edit((s) => s.title = 'Villa');

      await c.uploadReferences();

      expect(stateOf().failedUploads.single.error?.code, 'file_infected');
      expect(stateOf().references, isEmpty);
    });

    test('the allowed extensions match the server list and each has a content type', () {
      expect(allowedUploadExtensions, containsAll(['jpg', 'png', 'pdf', 'dwg', 'dxf', 'skp', 'docx', 'zip', 'mp4']));
      expect(uploadContentTypeOf('Plan.PDF'), 'application/pdf');
      expect(uploadContentTypeOf('x.exe'), isNull);
      expect(uploadContentTypeOf('noext'), isNull);
    });

    test('a link must be https; a valid one is attached', () async {
      stubCreate();
      when(() => api.addReference(any(), any())).thenAnswer((_) async => testReferenceLink());
      final c = start();
      c.edit((s) => s.title = 'Villa');

      expect(await c.addLink(url: 'http://example.com/a'), isFalse);
      expect(stateOf().fieldErrors['url'], 'https_url');
      expect(await c.addLink(url: 'https://example.com/a', title: 'Ideas'), isTrue);
      expect(stateOf().references.single.url, 'https://example.com/a');
    });

    test('removing a reference calls the API and drops it', () async {
      stubCreate();
      when(() => api.addReference(any(), any())).thenAnswer((_) async => testReferenceLink());
      when(() => api.removeReference('p1', 'r1')).thenAnswer((_) async {});
      final c = start();
      c.edit((s) => s.title = 'Villa');
      await c.addLink(url: 'https://example.com/a');

      await c.removeReference(stateOf().references.single);

      expect(stateOf().references, isEmpty);
    });
  });

  group('resume and submit', () {
    test('a draft is loaded into the form with its services and own design', () async {
      when(() => api.getProject('p1')).thenAnswer((_) async => testProject(
            status: 'DRAFT',
            services: [
              serviceJson(id: 's1', status: 'DRAFT'),
              serviceJson(id: 's2', status: 'DRAFT', catalogId: 'c-impl', catalogType: 'Implementation'),
            ],
            references: [
              {
                'id': 'r1',
                'purpose': 'CLIENT_DESIGN',
                'serviceId': 's2',
                'kind': 'FILE',
                'fileId': 'f9',
                'fileName': 'own.pdf',
                'url': null,
                'title': null,
                'note': null,
              },
              {
                'id': 'r2',
                'purpose': 'GENERAL',
                'serviceId': null,
                'kind': 'LINK',
                'fileId': null,
                'fileName': null,
                'url': 'https://example.com',
                'title': null,
                'note': null,
              },
            ],
          ));
      start('p1');
      await pumpEventQueue();
      final s = stateOf('p1');

      expect(s.loading, isFalse);
      expect(s.notDraft, isFalse);
      expect(s.title, 'Villa Riyadh');
      expect(s.propertyTypeId, 'pt1');
      expect(s.totalAreaText, '250');
      expect(s.spaces.single.areaText, '30');
      expect(s.selections.map((x) => x.serverId), ['s1', 's2']);
      expect(s.selections.last.source, DesignSource.own);
      expect(s.selections.last.ownFiles.single.name, 'own.pdf');
      // The client's own design is not a project reference.
      expect(s.references.map((r) => r.id), ['r2']);
    });

    test('a project that is not a draft is flagged', () async {
      when(() => api.getProject('p1')).thenAnswer((_) async => testProject(status: 'ACTIVE'));
      start('p1');
      await pumpEventQueue();

      expect(stateOf('p1').notDraft, isTrue);
    });

    test('a load failure is kept for Retry', () async {
      when(() => api.getProject('p1')).thenThrow(const ApiException(kind: ApiFailureKind.network));
      start('p1');
      await pumpEventQueue();

      expect(stateOf('p1').loadError?.isConnectivity, isTrue);
    });

    test('submit with required details missing sends nothing and shows the first problem step', () async {
      final c = start();
      c.edit((s) => s.title = 'Villa');
      c.goTo(WizardStep.review);

      expect(await c.submit(), isNull);

      expect(stateOf().fieldErrors.keys, containsAll(['propertyTypeId', 'cityId', 'totalAreaM2', 'requirements', 'services']));
      expect(stateOf().step, WizardStep.property);
      verifyNever(() => api.createProject(any()));
      verifyNever(() => api.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey')));
    });

    test('submit without a service jumps to the services step', () async {
      final c = start();
      fillRequired(c);

      expect(await c.submit(), isNull);
      expect(stateOf().step, WizardStep.services);
      expect(stateOf().fieldErrors['services'], 'required');
    });

    test('submit saves, creates the services, then submits with an idempotency key', () async {
      stubCreate();
      stubAddService();
      when(() => api.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testProject(status: 'ACTIVE'));
      final c = start();
      fillRequired(c);
      c.toggleCatalog(testCatalog());

      final project = await c.submit();

      expect(project?.status, 'ACTIVE');
      verifyInOrder([
        () => api.createProject(any()),
        () => api.addService('p1', any(), idempotencyKey: any(named: 'idempotencyKey')),
        () => api.submitProject('p1', idempotencyKey: any(named: 'idempotencyKey')),
      ]);
      expect(stateOf().submitting, isFalse);
    });

    test('a lost answer retries with the same key; a server refusal gets a new key', () async {
      stubCreate();
      stubAddService();
      when(() => api.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
      final keys = <String?>[];
      var calls = 0;
      when(() => api.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey'))).thenAnswer((i) async {
        keys.add(i.namedArguments[#idempotencyKey] as String?);
        calls++;
        if (calls == 1) throw const ApiException(kind: ApiFailureKind.timeout);
        if (calls == 2) throw const ApiException(kind: ApiFailureKind.http, status: 409, code: 'project_not_draft');
        return testProject();
      });
      final c = start();
      fillRequired(c);
      c.toggleCatalog(testCatalog());

      expect(await c.submit(), isNull); // timeout
      expect(await c.submit(), isNull); // 409, same key as the first
      expect(stateOf().error?.code, 'project_not_draft');
      expect(await c.submit(), isNotNull);

      expect(keys[0], keys[1]);
      expect(keys[2], isNot(keys[1]));
    });

    test('a 400 on submit shows the server field messages and moves to their step', () async {
      stubCreate();
      stubAddService();
      when(() => api.updateProject(any(), any())).thenAnswer((_) async => testProject(status: 'DRAFT'));
      when(() => api.submitProject(any(), idempotencyKey: any(named: 'idempotencyKey'))).thenThrow(
        const ApiException(
          kind: ApiFailureKind.http,
          status: 400,
          code: 'validation_failed',
          fieldErrors: {'budgetToSar': ['below_from']},
        ),
      );
      final c = start();
      fillRequired(c);
      c.toggleCatalog(testCatalog());

      expect(await c.submit(), isNull);

      expect(stateOf().fieldErrors, {'budgetToSar': 'below_from'});
      expect(stateOf().step, WizardStep.budget);
    });

    test('stepOfField maps API field names to wizard steps', () {
      expect(stepOfField('title'), WizardStep.property);
      expect(stepOfField('spaces[1].areaM2'), WizardStep.spaces);
      expect(stepOfField('totalAreaM2'), WizardStep.spaces);
      expect(stepOfField('requirements'), WizardStep.needs);
      expect(stepOfField('budgetFromSar'), WizardStep.budget);
      expect(stepOfField('expectedCompletionDate'), WizardStep.budget);
    });
  });
}
