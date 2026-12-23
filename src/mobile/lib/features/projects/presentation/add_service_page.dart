import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/l10n/projects_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/application/service_selection.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_wizard_page.dart' show uploadFailureText;
import 'package:masar_client/features/projects/presentation/project_widgets.dart';
import 'package:masar_client/features/projects/presentation/services_editor.dart';

/// CM-06 Add services to an ACTIVE project. Each service is submitted at once (FR-27), so a confirmation dialog comes
/// before the first call. Designs are created first, so an implementation can link to a design added in the same
/// pass. A service that fails stays in the list with the message; the ones already sent are removed from it.
class AddServicePage extends ConsumerStatefulWidget {
  const AddServicePage({super.key, required this.projectId});

  final String projectId;

  @override
  ConsumerState<AddServicePage> createState() => _AddServicePageState();
}

class _AddServicePageState extends ConsumerState<AddServicePage> {
  List<ServiceSelection> _selections = const [];
  List<UploadOutcome> _failedUploads = const [];
  bool _busy = false;
  bool _showProblems = false;
  ApiException? _error;

  void _toggle(CatalogService service) => setState(() {
        final existing = _selections.where((s) => s.catalog.id == service.id).firstOrNull;
        _selections = existing == null
            ? [..._selections, ServiceSelection(catalog: service)]
            : [
                for (final s in _selections)
                  if (s.catalog.id != service.id)
                    s.linkedCatalogId == service.id ? s.copyWith(clearLink: true, source: DesignSource.none) : s,
              ];
      });

  void _change(ServiceSelection updated) => setState(() {
        _selections = [for (final s in _selections) s.catalog.id == updated.catalog.id ? updated : s];
      });

  Future<void> _uploadOwn(ServiceSelection selection) async {
    setState(() => _busy = true);
    final outcomes = await ref.read(fileUploaderProvider).pickAndUpload(purpose: FilePurposes.clientDesign);
    if (!mounted) return;
    setState(() {
      _busy = false;
      _failedUploads = outcomes.where((o) => !o.isOk).toList(growable: false);
      final files = [
        for (final o in outcomes)
          if (o.file != null) OwnFile(fileId: o.file!.id, name: o.file!.name),
      ];
      _selections = [
        for (final s in _selections)
          s.catalog.id == selection.catalog.id
              ? s.copyWith(source: DesignSource.own, ownFiles: [...s.ownFiles, ...files])
              : s,
      ];
    });
  }

  Future<void> _send(ProjectDetail project) async {
    final l10n = AppLocalizations.of(context);
    if (_selections.isEmpty || _selections.any((s) => s.problem != null)) {
      setState(() => _showProblems = true);
      return;
    }
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(l10n.pjAddConfirmTitle),
        content: Text(l10n.pjAddConfirmBody),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(false), child: Text(l10n.pjKeep)),
          TextButton(
            key: const Key('add-confirm'),
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(l10n.pjSend),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    final api = ref.read(projectsApiProvider);
    final created = <String, String>{}; // catalog id -> new service id
    final pending = [..._selections]..sort((a, b) => (a.catalog.isDesign ? 0 : 1).compareTo(b.catalog.isDesign ? 0 : 1));
    ApiException? failure;
    for (final sel in pending) {
      try {
        final result = await api.addService(
          widget.projectId,
          sel.toAddInput(resolvedLinkId: sel.linkedCatalogId == null ? null : created[sel.linkedCatalogId]),
          idempotencyKey: sel.idempotencyKey,
        );
        created[sel.catalog.id] = result.id;
      } on ApiException catch (e) {
        failure = e;
        break;
      }
    }
    if (!mounted) return;
    invalidateProjectData(ref, projectId: widget.projectId);
    if (failure == null) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.pjServicesAdded)));
      context.pop();
      return;
    }
    setState(() {
      _busy = false;
      _error = failure;
      // What was sent is no longer a pick; the rest stays so the client can fix it or try again.
      _selections = _selections.where((s) => !created.containsKey(s.catalog.id)).toList(growable: false);
    });
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final project = ref.watch(projectDetailProvider(widget.projectId));
    final catalog = ref.watch(catalogProvider);

    Widget body;
    if (project.hasError || catalog.hasError) {
      final error = (project.error ?? catalog.error);
      body = error is ApiException
          ? ErrorRetryView(
              error: error,
              onRetry: () {
                ref.invalidate(projectDetailProvider(widget.projectId));
                ref.invalidate(catalogProvider);
              },
            )
          : const SizedBox.shrink();
    } else if (!project.hasValue || !catalog.hasValue) {
      body = const Center(child: CircularProgressIndicator(key: Key('add-loading')));
    } else {
      final p = project.requireValue;
      if (!p.isActive) {
        // Drafts add services inside the wizard; closed projects take none (422 project_closed).
        body = Center(
          child: Padding(
            padding: const EdgeInsets.all(AppTokens.space6),
            child: Text(l10n.errProjectClosed, key: const Key('add-closed'), textAlign: TextAlign.center),
          ),
        );
      } else {
        final live = p.services.where((s) => s.status != ServiceStatuses.cancelled).toList();
        final requested = live.map((s) => s.catalogService.id).toSet();
        final everythingRequested = catalog.requireValue.every((c) => requested.contains(c.id));
        body = everythingRequested
            ? Center(child: Text(l10n.pjNothingToAdd, key: const Key('add-nothing'), textAlign: TextAlign.center))
            : SingleChildScrollView(
                padding: const EdgeInsets.all(AppTokens.space4),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(l10n.pjAddServiceInfo, style: const TextStyle(color: AppTokens.textSecondary)),
                    if (_error != null) ...[
                      const SizedBox(height: AppTokens.space3),
                      ErrorBanner(message: projectErrorText(l10n, _error!)),
                    ],
                    ServicesEditor(
                      catalog: catalog.requireValue,
                      selections: _selections,
                      language: language,
                      busy: _busy,
                      showProblems: _showProblems,
                      requestedCatalogIds: requested,
                      existingDesigns: live.where((s) => s.catalogService.isDesign).toList(growable: false),
                      onToggle: _toggle,
                      onChange: _change,
                      onUploadOwn: _uploadOwn,
                    ),
                    for (final failed in _failedUploads)
                      Padding(
                        padding: const EdgeInsets.only(top: AppTokens.space2),
                        child: Text(uploadFailureText(l10n, failed), style: const TextStyle(color: AppTokens.error)),
                      ),
                    const SizedBox(height: AppTokens.space4),
                    SubmitButton(
                      key: const Key('add-send'),
                      label: l10n.pjSend,
                      loading: _busy,
                      onPressed: _busy || _selections.isEmpty ? null : () => _send(p),
                    ),
                  ],
                ),
              );
      }
    }

    return Scaffold(appBar: AppBar(title: Text(l10n.pjAddServiceTitle)), body: SafeArea(child: body));
  }
}
