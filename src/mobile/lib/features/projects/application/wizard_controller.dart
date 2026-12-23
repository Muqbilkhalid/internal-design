import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/application/service_selection.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';

/// Wizard steps (CM-04, same order as the web wizard).
enum WizardStep { property, spaces, needs, budget, references, services, review }

class SpaceDraft {
  const SpaceDraft({required this.spaceTypeId, this.count = 1, this.areaText = ''});
  final String spaceTypeId;
  final int count;
  final String areaText;

  SpaceDraft copyWith({String? spaceTypeId, int? count, String? areaText}) => SpaceDraft(
        spaceTypeId: spaceTypeId ?? this.spaceTypeId,
        count: count ?? this.count,
        areaText: areaText ?? this.areaText,
      );
}

/// Everything the wizard shows. Mutable on purpose: the controller always edits a copy ([copy]) and assigns it, so
/// listeners are notified, and the form needs about thirty fields.
class WizardState {
  WizardState();

  WizardStep step = WizardStep.property;
  bool loading = false;
  ApiException? loadError;

  /// The project exists but is not a draft any more (opened from a stale link).
  bool notDraft = false;
  bool saving = false;
  bool submitting = false;
  bool uploading = false;
  String? projectId;
  DateTime? savedAt;

  String title = '';
  String? propertyTypeId;
  String? cityId;
  String district = '';
  String address = '';
  String totalAreaText = '';
  String floorsText = '';
  List<SpaceDraft> spaces = const [];
  String requirements = '';
  List<String> styleIds = const [];
  String styleNotes = '';
  String productNotes = '';
  String budgetFromText = '';
  String budgetToText = '';
  DateTime? expectedDate;

  List<ProjectReference> references = const [];
  List<ServiceSelection> selections = const [];
  List<String> removedServerIds = const [];

  /// The last failed call and the field messages of a 400 (`spaces[0].areaM2`, `title`...). Values are API codes.
  ApiException? error;
  Map<String, String> fieldErrors = const {};

  /// Upload problems of the last pick (shown once).
  List<UploadOutcome> failedUploads = const [];

  WizardState copy() => WizardState()
    ..step = step
    ..loading = loading
    ..loadError = loadError
    ..notDraft = notDraft
    ..saving = saving
    ..submitting = submitting
    ..uploading = uploading
    ..projectId = projectId
    ..savedAt = savedAt
    ..title = title
    ..propertyTypeId = propertyTypeId
    ..cityId = cityId
    ..district = district
    ..address = address
    ..totalAreaText = totalAreaText
    ..floorsText = floorsText
    ..spaces = spaces
    ..requirements = requirements
    ..styleIds = styleIds
    ..styleNotes = styleNotes
    ..productNotes = productNotes
    ..budgetFromText = budgetFromText
    ..budgetToText = budgetToText
    ..expectedDate = expectedDate
    ..references = references
    ..selections = selections
    ..removedServerIds = removedServerIds
    ..error = error
    ..fieldErrors = fieldErrors
    ..failedUploads = failedUploads;

  bool get busy => saving || submitting || uploading;
}

/// Western digits, `.` decimal, no grouping: accepts Arabic-Indic digits and the Arabic separators a keyboard gives.
String normalizeNumberText(String text) {
  const arabic = '٠١٢٣٤٥٦٧٨٩';
  const persian = '۰۱۲۳۴۵۶۷۸۹';
  final buffer = StringBuffer();
  for (final unit in text.trim().runes) {
    final ch = String.fromCharCode(unit);
    final a = arabic.indexOf(ch);
    final p = persian.indexOf(ch);
    if (a >= 0) {
      buffer.write(a);
    } else if (p >= 0) {
      buffer.write(p);
    } else if (ch == '٫' || ch == '،') {
      buffer.write('.');
    } else if (ch == ',' || ch == '٬' || ch == ' ') {
      continue;
    } else {
      buffer.write(ch);
    }
  }
  return buffer.toString();
}

double? parseDecimal(String text) {
  final t = normalizeNumberText(text);
  return t.isEmpty ? null : double.tryParse(t);
}

int? parseWhole(String text) {
  final t = normalizeNumberText(text);
  return t.isEmpty ? null : int.tryParse(t);
}

String? _blankToNull(String s) => s.trim().isEmpty ? null : s.trim();

/// `ProjectRequest` from the form (empty text becomes null; numbers parsed tolerantly).
ProjectInput wizardInput(WizardState s) => ProjectInput(
      title: s.title,
      propertyTypeId: s.propertyTypeId,
      cityId: s.cityId,
      district: _blankToNull(s.district),
      addressText: _blankToNull(s.address),
      totalAreaM2: parseDecimal(s.totalAreaText),
      floors: parseWhole(s.floorsText),
      requirements: _blankToNull(s.requirements),
      styleNotes: _blankToNull(s.styleNotes),
      productNotes: _blankToNull(s.productNotes),
      budgetFromSar: parseDecimal(s.budgetFromText),
      budgetToSar: parseDecimal(s.budgetToText),
      expectedCompletionDate: s.expectedDate,
      spaces: [
        for (final sp in s.spaces)
          SpaceInput(spaceTypeId: sp.spaceTypeId, count: sp.count, areaM2: parseDecimal(sp.areaText)),
      ],
      styleIds: s.styleIds,
    );

/// What a project still lacks before it can be submitted (FR-23: property type, city, total area, requirements,
/// at least one complete service). Keys match the API field names so one display path serves both.
Map<String, String> missingForSubmit(WizardState s) => {
      if (s.title.trim().isEmpty) 'title': 'required',
      if (s.propertyTypeId == null) 'propertyTypeId': 'required',
      if (s.cityId == null) 'cityId': 'required',
      if (parseDecimal(s.totalAreaText) == null) 'totalAreaM2': 'required',
      if (s.requirements.trim().isEmpty) 'requirements': 'required',
    };

/// The step that shows [field] (for jumping to the first problem).
WizardStep stepOfField(String field) {
  if (field.startsWith('spaces') || field == 'totalAreaM2' || field == 'floors') return WizardStep.spaces;
  if (const {'requirements', 'styleIds', 'styleNotes', 'productNotes'}.contains(field)) return WizardStep.needs;
  if (const {'budgetFromSar', 'budgetToSar', 'expectedCompletionDate'}.contains(field)) return WizardStep.budget;
  return WizardStep.property;
}

final projectWizardProvider =
    NotifierProvider.autoDispose.family<ProjectWizardController, WizardState, String?>(ProjectWizardController.new);

/// Controller of the project wizard. The argument is the draft id to resume, or null for a new project.
/// Saving creates the draft on the first save (`POST /projects`) and then replaces it (`PUT /projects/{id}`).
class ProjectWizardController extends AutoDisposeFamilyNotifier<WizardState, String?> {
  var _disposed = false;
  String? _submitKey;

  ProjectsApi get _api => ref.read(projectsApiProvider);

  @override
  WizardState build(String? arg) {
    ref.onDispose(() => _disposed = true);
    final initial = WizardState()..projectId = arg;
    if (arg != null) {
      initial.loading = true;
      Future<void>.microtask(() => load(arg));
    }
    return initial;
  }

  /// Applies [change] to a copy and publishes it (ignored after the screen is gone).
  void edit(void Function(WizardState s) change) {
    if (_disposed) return;
    final next = state.copy();
    change(next);
    state = next;
  }

  // ------------------------------------------------------------ loading a draft

  Future<void> load(String id) async {
    edit((s) {
      s.loading = true;
      s.loadError = null;
    });
    try {
      final project = await _api.getProject(id);
      final catalog = await _api.catalogServices();
      edit((s) {
        s.loading = false;
        s.notDraft = !project.isDraft;
        s.projectId = project.id;
        s.title = project.title;
        s.propertyTypeId = project.propertyTypeId;
        s.cityId = project.cityId;
        s.district = project.district ?? '';
        s.address = project.addressText ?? '';
        s.totalAreaText = _text(project.totalAreaM2);
        s.floorsText = project.floors?.toString() ?? '';
        s.spaces = [
          for (final sp in project.spaces)
            SpaceDraft(spaceTypeId: sp.spaceTypeId, count: sp.count, areaText: _text(sp.areaM2)),
        ];
        s.requirements = project.requirements ?? '';
        s.styleIds = project.styleIds;
        s.styleNotes = project.styleNotes ?? '';
        s.productNotes = project.productNotes ?? '';
        s.budgetFromText = _text(project.budgetFromSar);
        s.budgetToText = _text(project.budgetToSar);
        s.expectedDate = project.expectedCompletionDate;
        s.references = project.references.where((r) => !r.isClientDesign).toList(growable: false);
        s.selections = [
          for (final svc in project.services)
            if (catalog.where((c) => c.id == svc.catalogService.id).firstOrNull case final c?)
              ServiceSelection(
                catalog: c,
                note: svc.note ?? '',
                serverId: svc.id,
                source: svc.linkedDesignServiceId != null
                    ? DesignSource.link
                    : (project.ownDesignsOf(svc.id).isNotEmpty ? DesignSource.own : DesignSource.none),
                linkedServiceId: svc.linkedDesignServiceId,
                ownFiles: [
                  for (final r in project.ownDesignsOf(svc.id))
                    if (r.fileId != null) OwnFile(fileId: r.fileId!, name: r.fileName ?? r.title ?? ''),
                ],
              ),
        ];
      });
    } on ApiException catch (e) {
      edit((s) {
        s.loading = false;
        s.loadError = e;
      });
    }
  }

  String _text(num? v) => v == null ? '' : (v == v.roundToDouble() ? v.toInt().toString() : v.toString());

  // ------------------------------------------------------------ navigation

  void goTo(WizardStep step) => edit((s) {
        s.step = step;
        s.error = null;
      });

  /// Saves the draft (and the new services after the services step), then shows the next step.
  Future<bool> next() async {
    final step = state.step;
    if (!await saveDraft(syncServices: step.index >= WizardStep.services.index)) return false;
    if (step != WizardStep.review) goTo(WizardStep.values[step.index + 1]);
    return true;
  }

  void previous() {
    if (state.step.index > 0) goTo(WizardStep.values[state.step.index - 1]);
  }

  // ------------------------------------------------------------ saving

  /// `POST /projects` or `PUT /projects/{id}`. Only the title is needed for a draft. False on failure; the error and
  /// the field messages are in the state.
  Future<bool> save() async {
    if (state.saving) return false;
    if (state.title.trim().isEmpty) {
      edit((s) {
        s.step = WizardStep.property;
        s.fieldErrors = const {'title': 'required'};
      });
      return false;
    }
    edit((s) {
      s.saving = true;
      s.error = null;
      s.fieldErrors = const {};
    });
    try {
      final input = wizardInput(state);
      final id = state.projectId;
      final project = id == null ? await _api.createProject(input) : await _api.updateProject(id, input);
      edit((s) {
        s.saving = false;
        s.projectId = project.id;
        s.savedAt = DateTime.now();
      });
      return true;
    } on ApiException catch (e) {
      _fail(e, saving: true);
      return false;
    }
  }

  /// Saves the form and, when [syncServices] is true, creates the picked services on the server.
  Future<bool> saveDraft({bool syncServices = true}) async {
    if (!await save()) return false;
    return syncServices ? this.syncServices() : true;
  }

  void _fail(ApiException e, {bool saving = false, bool submitting = false}) => edit((s) {
        if (saving) s.saving = false;
        if (submitting) s.submitting = false;
        s.error = e;
        s.fieldErrors = projectFieldErrors(e);
      });

  // ------------------------------------------------------------ services

  void toggleCatalog(CatalogService service) => edit((s) {
        final existing = s.selections.where((x) => x.catalog.id == service.id).firstOrNull;
        if (existing == null) {
          s.selections = [...s.selections, ServiceSelection(catalog: service)];
        } else {
          _remove(s, existing);
        }
      });

  void updateSelection(ServiceSelection updated) => edit((s) {
        s.selections = [for (final x in s.selections) x.catalog.id == updated.catalog.id ? updated : x];
      });

  void removeSelection(ServiceSelection selection) => edit((s) => _remove(s, selection));

  void _remove(WizardState s, ServiceSelection selection) {
    if (selection.serverId != null) s.removedServerIds = [...s.removedServerIds, selection.serverId!];
    s.selections = [
      for (final x in s.selections)
        if (x.catalog.id != selection.catalog.id)
          // Another service that pointed at the removed design loses its link.
          x.linkedCatalogId == selection.catalog.id ? x.copyWith(clearLink: true, source: DesignSource.none) : x,
    ];
  }

  /// Removes deleted drafts from the server and creates the new, complete services (designs first, so an
  /// implementation can be linked to the id of a design created in the same pass).
  Future<bool> syncServices() async {
    final projectId = state.projectId;
    if (projectId == null) return false;
    try {
      for (final id in List.of(state.removedServerIds)) {
        await _api.removeService(projectId, id);
        edit((s) => s.removedServerIds = s.removedServerIds.where((x) => x != id).toList(growable: false));
      }
      final pending = state.selections.where((x) => x.isNew && x.problem == null).toList();
      pending.sort((a, b) => (a.catalog.isDesign ? 0 : 1).compareTo(b.catalog.isDesign ? 0 : 1));
      for (final sel in pending) {
        final linkTarget = sel.linkedCatalogId == null
            ? null
            : state.selections.where((x) => x.catalog.id == sel.linkedCatalogId).firstOrNull?.serverId;
        if (sel.source == DesignSource.link && sel.linkedServiceId == null && linkTarget == null) continue;
        final created = await _api.addService(
          projectId,
          sel.toAddInput(resolvedLinkId: linkTarget),
          idempotencyKey: sel.idempotencyKey,
        );
        edit((s) => s.selections = [
              for (final x in s.selections)
                x.catalog.id == sel.catalog.id ? x.copyWith(serverId: created.id) : x,
            ]);
      }
      return true;
    } on ApiException catch (e) {
      _fail(e);
      return false;
    }
  }

  /// Picks and uploads the client's own design files (purpose CLIENT_DESIGN) for [selection]. They are attached
  /// when the service is created.
  Future<List<UploadOutcome>> uploadOwnDesign(ServiceSelection selection) async {
    edit((s) => s.uploading = true);
    final outcomes = await ref.read(fileUploaderProvider).pickAndUpload(purpose: FilePurposes.clientDesign);
    final files = [
      for (final o in outcomes)
        if (o.file != null) OwnFile(fileId: o.file!.id, name: o.file!.name),
    ];
    edit((s) {
      s.uploading = false;
      s.failedUploads = outcomes.where((o) => !o.isOk).toList(growable: false);
      s.selections = [
        for (final x in s.selections)
          x.catalog.id == selection.catalog.id
              ? x.copyWith(source: DesignSource.own, ownFiles: [...x.ownFiles, ...files])
              : x,
      ];
    });
    return outcomes;
  }

  // ------------------------------------------------------------ references

  /// Saves the draft if needed, picks files, uploads them (`POST /files`) and attaches each one
  /// (`POST /projects/{id}/references`). A file that fails is reported in `failedUploads`; the others stay.
  Future<void> uploadReferences() async {
    if (state.projectId == null && !await save()) return;
    final projectId = state.projectId!;
    edit((s) {
      s.uploading = true;
      s.failedUploads = const [];
    });
    final outcomes = await ref.read(fileUploaderProvider).pickAndUpload(purpose: FilePurposes.projectReference);
    final added = <ProjectReference>[];
    final failed = <UploadOutcome>[];
    for (final o in outcomes) {
      if (o.file == null) {
        failed.add(o);
        continue;
      }
      try {
        added.add(await _api.addReference(projectId, ReferenceInput(fileId: o.file!.id, title: o.name)));
      } on ApiException catch (e) {
        failed.add(UploadOutcome.apiError(o.name, e));
      }
    }
    edit((s) {
      s.uploading = false;
      s.references = [...s.references, ...added];
      s.failedUploads = failed;
    });
  }

  /// Adds an https link as a reference. Returns false (with `fieldErrors['url']`) when it is not valid.
  Future<bool> addLink({required String url, String? title}) async {
    final trimmed = url.trim();
    if (!trimmed.toLowerCase().startsWith('https://') || trimmed.length < 12) {
      edit((s) => s.fieldErrors = {...s.fieldErrors, 'url': 'https_url'});
      return false;
    }
    if (state.projectId == null && !await save()) return false;
    try {
      final reference = await _api.addReference(
        state.projectId!,
        ReferenceInput(url: trimmed, title: _blankToNull(title ?? '')),
      );
      edit((s) {
        s.references = [...s.references, reference];
        s.fieldErrors = const {};
        s.error = null;
      });
      return true;
    } on ApiException catch (e) {
      _fail(e);
      return false;
    }
  }

  Future<void> removeReference(ProjectReference reference) async {
    final id = state.projectId;
    if (id == null) return;
    try {
      await _api.removeReference(id, reference.id);
      edit((s) => s.references = s.references.where((r) => r.id != reference.id).toList(growable: false));
    } on ApiException catch (e) {
      _fail(e);
    }
  }

  // ------------------------------------------------------------ submit

  /// Saves, creates the services, checks what a submitted project needs and calls `POST /projects/{id}/submit`.
  /// Returns the submitted project, or null (the reason is in `error` / `fieldErrors`, and the wizard moves to the
  /// first step with a problem).
  Future<ProjectDetail?> submit() async {
    if (state.busy) return null;
    final missing = missingForSubmit(state);
    final serviceProblem = state.selections.isEmpty || state.selections.any((x) => x.problem != null);
    if (missing.isNotEmpty || serviceProblem) {
      edit((s) {
        s.fieldErrors = {...missing, if (serviceProblem) 'services': 'required'};
        s.error = null;
        s.step = missing.isNotEmpty ? stepOfField(missing.keys.first) : WizardStep.services;
      });
      return null;
    }
    if (!await saveDraft()) return null;
    edit((s) {
      s.submitting = true;
      s.error = null;
    });
    _submitKey ??= newIdempotencyKey();
    try {
      final project = await _api.submitProject(state.projectId!, idempotencyKey: _submitKey);
      _submitKey = null;
      edit((s) => s.submitting = false);
      return project;
    } on ApiException catch (e) {
      if (!e.isConnectivity) _submitKey = null; // a connectivity failure retries with the same key
      _fail(e, submitting: true);
      final first = state.fieldErrors.keys.firstOrNull;
      if (first != null) edit((s) => s.step = stepOfField(first));
      return null;
    }
  }
}
