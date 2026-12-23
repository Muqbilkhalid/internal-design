import 'package:flutter/material.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/projects/application/service_selection.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

/// Service picker shared by the wizard (step 6) and "Add services" (CM-06).
///
/// - Design services and implementation services are listed in two groups; picking one adds a form below it.
/// - An implementation says where its design comes from: a design service of the project (picked here or already in
///   the project), or the client's own files; `Required` catalog entries cannot stay without a design.
/// - A service already requested in the project (not cancelled) is disabled ([requestedCatalogIds]); a service already
///   saved on the server ([ServiceSelection.serverId]) shows no form and can only be removed.
class ServicesEditor extends StatelessWidget {
  const ServicesEditor({
    super.key,
    required this.catalog,
    required this.selections,
    required this.language,
    required this.onToggle,
    required this.onChange,
    required this.onUploadOwn,
    this.existingDesigns = const [],
    this.requestedCatalogIds = const {},
    this.showProblems = false,
    this.busy = false,
  });

  final List<CatalogService> catalog;
  final List<ServiceSelection> selections;
  final String language;
  final void Function(CatalogService) onToggle;
  final void Function(ServiceSelection) onChange;
  final void Function(ServiceSelection) onUploadOwn;

  /// Design services that already exist in the project (usable as a link target), not cancelled.
  final List<ServiceSummary> existingDesigns;
  final Set<String> requestedCatalogIds;
  final bool showProblems;
  final bool busy;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final designs = catalog.where((c) => c.isDesign).toList()..sort((a, b) => a.displayOrder.compareTo(b.displayOrder));
    final implementations = catalog.where((c) => c.isImplementation).toList()
      ..sort((a, b) => a.displayOrder.compareTo(b.displayOrder));
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _group(context, l10n.wzDesign, designs),
        _group(context, l10n.wzImplementation, implementations),
      ],
    );
  }

  Widget _group(BuildContext context, String title, List<CatalogService> items) {
    if (items.isEmpty) return const SizedBox.shrink();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Padding(
          padding: const EdgeInsets.only(top: AppTokens.space4, bottom: AppTokens.space1),
          child: Text(title, style: Theme.of(context).textTheme.titleSmall),
        ),
        for (final service in items) _tile(context, service),
      ],
    );
  }

  Widget _tile(BuildContext context, CatalogService service) {
    final l10n = AppLocalizations.of(context);
    final selection = selections.where((s) => s.catalog.id == service.id).firstOrNull;
    final alreadyIn = selection == null && requestedCatalogIds.contains(service.id);
    final subtitle = <String>[
      if (service.isImplementation && service.requiresDesign) l10n.wzRequiresDesign,
      if (service.isImplementation && service.designOptional) l10n.wzDesignOptional,
      if (alreadyIn) l10n.wzAlreadyIn,
    ].join(' · ');
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        CheckboxListTile(
          key: Key('service-${service.code}'),
          contentPadding: EdgeInsets.zero,
          controlAffinity: ListTileControlAffinity.leading,
          value: selection != null,
          onChanged: busy || alreadyIn ? null : (_) => onToggle(service),
          title: Text(service.name(language)),
          subtitle: subtitle.isEmpty ? null : Text(subtitle),
        ),
        if (selection != null) _form(context, selection),
      ],
    );
  }

  Widget _form(BuildContext context, ServiceSelection selection) {
    final l10n = AppLocalizations.of(context);
    if (!selection.isNew) {
      return Padding(
        padding: const EdgeInsetsDirectional.only(start: AppTokens.space10, bottom: AppTokens.space2),
        child: Text(l10n.wzOnServer, style: const TextStyle(color: AppTokens.textSecondary)),
      );
    }
    final problem = showProblems ? selection.problem : null;
    return Padding(
      padding: const EdgeInsetsDirectional.only(start: AppTokens.space10, bottom: AppTokens.space3),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          TextFormField(
            key: Key('note-${selection.catalog.code}'),
            initialValue: selection.note,
            maxLines: 2,
            maxLength: 1000,
            enabled: !busy,
            decoration: InputDecoration(labelText: l10n.wzServiceNote),
            onChanged: (v) => onChange(selection.copyWith(note: v)),
          ),
          if (selection.catalog.isImplementation) ..._designSource(context, selection, problem),
        ],
      ),
    );
  }

  List<Widget> _designSource(BuildContext context, ServiceSelection selection, SelectionProblem? problem) {
    final l10n = AppLocalizations.of(context);
    final targets = _linkTargets(selection);
    final linkValue = selection.linkedCatalogId != null
        ? 'sel:${selection.linkedCatalogId}'
        : (selection.linkedServiceId != null ? 'svc:${selection.linkedServiceId}' : null);
    return [
      const SizedBox(height: AppTokens.space2),
      SegmentedButton<DesignSource>(
        key: Key('source-${selection.catalog.code}'),
        emptySelectionAllowed: true,
        showSelectedIcon: false,
        segments: [
          if (!selection.catalog.requiresDesign)
            ButtonSegment(value: DesignSource.none, label: Text(l10n.wzLinkNone)),
          if (targets.isNotEmpty) ButtonSegment(value: DesignSource.link, label: Text(l10n.wzLinkTo)),
          ButtonSegment(value: DesignSource.own, label: Text(l10n.wzLinkOwn)),
        ],
        selected: {if (_isOffered(selection, targets)) selection.source},
        onSelectionChanged: busy
            ? null
            : (set) => onChange(selection.copyWith(
                  source: set.isEmpty ? DesignSource.none : set.first,
                  clearLink: set.isEmpty || set.first != DesignSource.link,
                )),
      ),
      if (selection.source == DesignSource.link && targets.isNotEmpty)
        Padding(
          padding: const EdgeInsets.only(top: AppTokens.space2),
          child: DropdownButtonFormField<String>(
            key: Key('link-${selection.catalog.code}'),
            // `value` (not `initialValue`): the pinned Flutter 3.32 has no `initialValue` on this widget.
            value: targets.any((t) => t.value == linkValue) ? linkValue : null,
            decoration: InputDecoration(labelText: l10n.wzPickDesign),
            items: [for (final t in targets) DropdownMenuItem(value: t.value, child: Text(t.label))],
            onChanged: busy
                ? null
                : (v) {
                    if (v == null) return;
                    final isSelection = v.startsWith('sel:');
                    final id = v.substring(4);
                    onChange(ServiceSelection(
                      catalog: selection.catalog,
                      note: selection.note,
                      source: DesignSource.link,
                      linkedCatalogId: isSelection ? id : null,
                      linkedServiceId: isSelection ? null : id,
                      ownFiles: selection.ownFiles,
                      serverId: selection.serverId,
                      idempotencyKey: selection.idempotencyKey,
                    ));
                  },
          ),
        ),
      if (selection.source == DesignSource.own) ...[
        const SizedBox(height: AppTokens.space2),
        Text(l10n.wzOwnFiles, style: Theme.of(context).textTheme.labelLarge),
        for (final f in selection.ownFiles)
          ListTile(
            key: Key('own-${f.fileId}'),
            dense: true,
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.insert_drive_file_outlined),
            title: Text(f.name, overflow: TextOverflow.ellipsis),
            trailing: IconButton(
              tooltip: l10n.wzRemove,
              icon: const Icon(Icons.close),
              onPressed: busy
                  ? null
                  : () => onChange(selection.copyWith(
                        ownFiles: selection.ownFiles.where((x) => x.fileId != f.fileId).toList(growable: false),
                      )),
            ),
          ),
        OutlinedButton.icon(
          key: Key('attach-${selection.catalog.code}'),
          onPressed: busy ? null : () => onUploadOwn(selection),
          icon: const Icon(Icons.attach_file),
          label: Text(l10n.wzAttachFile),
        ),
      ],
      if (selection.source != DesignSource.none || selection.catalog.requiresDesign)
        Padding(
          padding: const EdgeInsets.only(top: AppTokens.space1),
          child: Text(l10n.wzWaits, style: const TextStyle(color: AppTokens.textSecondary)),
        ),
      if (problem != null)
        Padding(
          padding: const EdgeInsets.only(top: AppTokens.space1),
          child: Text(
            problem == SelectionProblem.needsOwnFiles ? l10n.wzOwnFilesNeeded : l10n.wzLinkRequired,
            key: Key('problem-${selection.catalog.code}'),
            style: const TextStyle(color: AppTokens.error),
          ),
        ),
    ];
  }

  bool _isOffered(ServiceSelection s, List<_Target> targets) => switch (s.source) {
        DesignSource.none => !s.catalog.requiresDesign,
        DesignSource.link => targets.isNotEmpty,
        DesignSource.own => true,
      };

  /// Design services a new implementation can link to: those picked in this form and those already in the project.
  List<_Target> _linkTargets(ServiceSelection self) => [
        for (final s in selections)
          if (s.catalog.isDesign && s.catalog.id != self.catalog.id)
            _Target('sel:${s.catalog.id}', s.catalog.name(language)),
        for (final e in existingDesigns)
          if (!selections.any((s) => s.serverId == e.id) && e.catalogService.isDesign)
            _Target('svc:${e.id}', e.catalogService.name(language)),
      ];
}

class _Target {
  const _Target(this.value, this.label);
  final String value;
  final String label;
}
