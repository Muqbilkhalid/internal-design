import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/application/wizard_controller.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';
import 'package:masar_client/features/projects/presentation/services_editor.dart';

/// CM-04 Project wizard: 7 steps (property, spaces, needs, budget, references, services, review).
/// Every Next saves the draft (`POST/PUT /projects`); the services step also creates the picked services and the
/// references step uploads files (`POST /files`) and attaches them. "Save and exit" keeps the draft; opening a draft
/// from the list resumes here. Submit creates nothing new: it calls `POST /projects/{id}/submit`.
class ProjectWizardPage extends ConsumerWidget {
  const ProjectWizardPage({super.key, this.draftId});

  /// The draft to resume, or null for a new project.
  final String? draftId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final provider = projectWizardProvider(draftId);
    final state = ref.watch(provider);
    final controller = ref.read(provider.notifier);

    Widget body;
    if (state.loading) {
      body = const Center(child: CircularProgressIndicator(key: Key('wizard-loading')));
    } else if (state.loadError != null) {
      body = ErrorRetryView(error: state.loadError!, onRetry: () => controller.load(draftId!));
    } else if (state.notDraft) {
      body = Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTokens.space6),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(l10n.wzNotDraft, key: const Key('wizard-not-draft'), textAlign: TextAlign.center),
              const SizedBox(height: AppTokens.space4),
              FilledButton(
                onPressed: () => context.go(AppRoutes.projectDetail(state.projectId!)),
                child: Text(l10n.wzOpenProject),
              ),
            ],
          ),
        ),
      );
    } else {
      body = _WizardBody(draftId: draftId);
    }

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.wzTitleNew),
        bottom: state.loading || state.loadError != null || state.notDraft
            ? null
            : PreferredSize(
                preferredSize: const Size.fromHeight(28),
                child: Padding(
                  padding: const EdgeInsets.only(bottom: AppTokens.space2),
                  child: Text(
                    '${l10n.wzStepOf(state.step.index + 1, WizardStep.values.length)}: ${l10n.wzStepName(state.step.index)}',
                    key: const Key('wizard-step-label'),
                  ),
                ),
              ),
      ),
      body: SafeArea(child: body),
    );
  }
}

class _WizardBody extends ConsumerWidget {
  const _WizardBody({required this.draftId});

  final String? draftId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final provider = projectWizardProvider(draftId);
    final state = ref.watch(provider);
    final controller = ref.read(provider.notifier);
    final isReview = state.step == WizardStep.review;

    Future<void> saveExit() async {
      if (!await controller.saveDraft()) return;
      unawaited(ref.read(projectsListProvider.notifier).refresh());
      if (!context.mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.wzSaved)));
      context.canPop() ? context.pop() : context.go(AppRoutes.projects);
    }

    Future<void> submit() async {
      final project = await controller.submit();
      if (project == null || !context.mounted) return;
      unawaited(ref.read(projectsListProvider.notifier).refresh());
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.wzSubmitted)));
      context.go(AppRoutes.projectDetail(project.id));
    }

    return Column(
      children: [
        LinearProgressIndicator(value: (state.step.index + 1) / WizardStep.values.length),
        Expanded(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(AppTokens.space4),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (state.error != null) ErrorBanner(message: projectErrorText(l10n, state.error!)),
                if (state.fieldErrors.isNotEmpty && state.error == null && isReview)
                  ErrorBanner(message: l10n.wzMissing),
                _step(context, ref, state, controller),
              ],
            ),
          ),
        ),
        const Divider(height: 1),
        Padding(
          padding: const EdgeInsets.all(AppTokens.space3),
          child: Row(
            children: [
              if (state.step.index > 0)
                TextButton(
                  key: const Key('wizard-previous'),
                  onPressed: state.busy ? null : controller.previous,
                  child: Text(l10n.wzPrevious),
                ),
              const Spacer(),
              // Flexible + minimum width (not fixed): large text wraps instead of overflowing the bar.
              Flexible(
                child: OutlinedButton(
                  key: const Key('wizard-save-exit'),
                  onPressed: state.busy ? null : saveExit,
                  child: Text(state.saving ? l10n.wzSaving : l10n.wzSaveExit),
                ),
              ),
              const SizedBox(width: AppTokens.space2),
              ConstrainedBox(
                constraints: const BoxConstraints(minWidth: 150),
                child: isReview
                    ? SubmitButton(
                        key: const Key('wizard-submit'),
                        label: state.submitting ? l10n.wzSubmitting : l10n.wzSubmit,
                        loading: state.submitting,
                        onPressed: state.busy ? null : submit,
                      )
                    : SubmitButton(
                        key: const Key('wizard-next'),
                        label: l10n.wzNext,
                        loading: state.saving,
                        onPressed: state.busy ? null : controller.next,
                      ),
              ),
            ],
          ),
        ),
      ],
    );
  }

  Widget _step(BuildContext context, WidgetRef ref, WizardState state, ProjectWizardController c) {
    switch (state.step) {
      case WizardStep.property:
        return _PropertyStep(state: state, controller: c);
      case WizardStep.spaces:
        return _SpacesStep(state: state, controller: c);
      case WizardStep.needs:
        return _NeedsStep(state: state, controller: c);
      case WizardStep.budget:
        return _BudgetStep(state: state, controller: c);
      case WizardStep.references:
        return _ReferencesStep(state: state, controller: c);
      case WizardStep.services:
        return _ServicesStep(state: state, controller: c);
      case WizardStep.review:
        return _ReviewStep(state: state, controller: c);
    }
  }
}

// ---------------------------------------------------------------- field helpers

String? _fieldError(BuildContext context, WizardState state, String key) {
  final code = state.fieldErrors[key];
  return code == null ? null : AppLocalizations.of(context).wizardFieldError(code);
}

Widget _textField(
  BuildContext context,
  WizardState state, {
  required String fieldKey,
  required String label,
  required String initial,
  required void Function(WizardState s, String v) apply,
  required ProjectWizardController controller,
  String? errorKey,
  int? maxLength,
  int maxLines = 1,
  TextInputType? keyboard,
  String? helper,
}) =>
    Padding(
      padding: const EdgeInsets.only(bottom: AppTokens.space4),
      child: TextFormField(
        key: Key('wz-$fieldKey'),
        initialValue: initial,
        maxLength: maxLength,
        maxLines: maxLines,
        keyboardType: keyboard,
        decoration: InputDecoration(
          labelText: label,
          helperText: helper,
          helperMaxLines: 3,
          errorText: _fieldError(context, state, errorKey ?? fieldKey),
        ),
        onChanged: (v) => controller.edit((s) => apply(s, v)),
      ),
    );

/// A dropdown fed by `GET /lookups/{type}`; shows a retry when the list cannot load.
class _LookupDropdown extends ConsumerWidget {
  const _LookupDropdown({
    required this.fieldKey,
    required this.type,
    required this.label,
    required this.value,
    required this.onChanged,
    this.errorText,
  });

  final String fieldKey;
  final String type;
  final String label;
  final String? value;
  final ValueChanged<String?> onChanged;
  final String? errorText;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final lookups = ref.watch(lookupProvider(type));
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTokens.space4),
      child: lookups.when(
        loading: () => const LinearProgressIndicator(),
        error: (_, __) => Row(children: [
          Expanded(child: Text(label)),
          TextButton(
            key: Key('wz-$fieldKey-retry'),
            onPressed: () => ref.invalidate(lookupProvider(type)),
            child: Text(l10n.pjRetry),
          ),
        ]),
        data: (items) {
          final sorted = [...items]..sort((a, b) => a.displayOrder.compareTo(b.displayOrder));
          return DropdownButtonFormField<String>(
            key: Key('wz-$fieldKey'),
            initialValue: sorted.any((i) => i.id == value) ? value : null,
            isExpanded: true,
            decoration: InputDecoration(labelText: label, errorText: errorText),
            hint: Text(l10n.wzChoose),
            items: [for (final i in sorted) DropdownMenuItem(value: i.id, child: Text(i.name(language)))],
            onChanged: onChanged,
          );
        },
      ),
    );
  }
}

// ---------------------------------------------------------------- steps

class _PropertyStep extends StatelessWidget {
  const _PropertyStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _textField(context, state,
            fieldKey: 'title',
            label: l10n.wzProjectTitle,
            initial: state.title,
            maxLength: 150,
            controller: controller,
            apply: (s, v) => s.title = v),
        _LookupDropdown(
          fieldKey: 'propertyTypeId',
          type: LookupTypes.propertyTypes,
          label: l10n.wzPropertyType,
          value: state.propertyTypeId,
          errorText: _fieldError(context, state, 'propertyTypeId'),
          onChanged: (v) => controller.edit((s) => s.propertyTypeId = v),
        ),
        _LookupDropdown(
          fieldKey: 'cityId',
          type: LookupTypes.cities,
          label: l10n.wzCity,
          value: state.cityId,
          errorText: _fieldError(context, state, 'cityId'),
          onChanged: (v) => controller.edit((s) => s.cityId = v),
        ),
        _textField(context, state,
            fieldKey: 'district',
            label: l10n.wzDistrict,
            initial: state.district,
            maxLength: 100,
            controller: controller,
            apply: (s, v) => s.district = v),
        _textField(context, state,
            fieldKey: 'address',
            errorKey: 'addressText',
            label: l10n.wzAddress,
            helper: l10n.wzAddressHint,
            initial: state.address,
            maxLength: 500,
            maxLines: 2,
            controller: controller,
            apply: (s, v) => s.address = v),
      ],
    );
  }
}

class _SpacesStep extends ConsumerWidget {
  const _SpacesStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    void replace(int i, SpaceDraft Function(SpaceDraft) change) => controller.edit(
          (s) => s.spaces = [for (var k = 0; k < s.spaces.length; k++) k == i ? change(s.spaces[k]) : s.spaces[k]],
        );
    final spaceTypes = ref.watch(lookupProvider(LookupTypes.spaceTypes)).valueOrNull ?? const <Lookup>[];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _textField(context, state,
            fieldKey: 'totalAreaM2',
            label: l10n.wzTotalArea,
            initial: state.totalAreaText,
            keyboard: const TextInputType.numberWithOptions(decimal: true),
            controller: controller,
            apply: (s, v) => s.totalAreaText = v),
        _textField(context, state,
            fieldKey: 'floors',
            label: l10n.wzFloors,
            initial: state.floorsText,
            keyboard: TextInputType.number,
            controller: controller,
            apply: (s, v) => s.floorsText = v),
        Text(l10n.wzSpaces, style: Theme.of(context).textTheme.titleMedium),
        if (state.spaces.isEmpty)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: AppTokens.space2),
            child: Text(l10n.wzNoSpaces, style: const TextStyle(color: AppTokens.textSecondary)),
          ),
        for (var i = 0; i < state.spaces.length; i++)
          Card(
            key: Key('space-$i'),
            child: Padding(
              padding: const EdgeInsets.all(AppTokens.space3),
              child: Column(
                children: [
                  _LookupDropdown(
                    fieldKey: 'space-$i-type',
                    type: LookupTypes.spaceTypes,
                    label: l10n.wzSpaceType,
                    value: state.spaces[i].spaceTypeId,
                    errorText: _fieldError(context, state, 'spaces[$i].spaceTypeId'),
                    onChanged: (v) => replace(i, (sp) => sp.copyWith(spaceTypeId: v)),
                  ),
                  Row(
                    children: [
                      Expanded(
                        child: TextFormField(
                          key: Key('wz-space-$i-count'),
                          initialValue: '${state.spaces[i].count}',
                          keyboardType: TextInputType.number,
                          decoration: InputDecoration(
                            labelText: l10n.wzCount,
                            errorText: _fieldError(context, state, 'spaces[$i].count'),
                          ),
                          onChanged: (v) => replace(i, (sp) => sp.copyWith(count: parseWhole(v) ?? 1)),
                        ),
                      ),
                      const SizedBox(width: AppTokens.space3),
                      Expanded(
                        child: TextFormField(
                          key: Key('wz-space-$i-area'),
                          initialValue: state.spaces[i].areaText,
                          keyboardType: const TextInputType.numberWithOptions(decimal: true),
                          decoration: InputDecoration(
                            labelText: l10n.wzSpaceArea,
                            errorText: _fieldError(context, state, 'spaces[$i].areaM2'),
                          ),
                          onChanged: (v) => replace(i, (sp) => sp.copyWith(areaText: v)),
                        ),
                      ),
                    ],
                  ),
                  Align(
                    alignment: AlignmentDirectional.centerEnd,
                    child: TextButton.icon(
                      key: Key('space-$i-remove'),
                      onPressed: () => controller.edit(
                        (s) => s.spaces = [for (var k = 0; k < s.spaces.length; k++) if (k != i) s.spaces[k]],
                      ),
                      icon: const Icon(Icons.delete_outline),
                      label: Text(l10n.wzRemove),
                    ),
                  ),
                ],
              ),
            ),
          ),
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: TextButton.icon(
            key: const Key('space-add'),
            onPressed: spaceTypes.isEmpty
                ? null
                : () => controller.edit(
                      (s) => s.spaces = [...s.spaces, SpaceDraft(spaceTypeId: spaceTypes.first.id)],
                    ),
            icon: const Icon(Icons.add),
            label: Text(l10n.wzAddSpace),
          ),
        ),
      ],
    );
  }
}

class _NeedsStep extends ConsumerWidget {
  const _NeedsStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final styles = ref.watch(lookupProvider(LookupTypes.styles)).valueOrNull ?? const <Lookup>[];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _textField(context, state,
            fieldKey: 'requirements',
            label: l10n.wzRequirements,
            helper: l10n.wzRequirementsHint,
            initial: state.requirements,
            maxLength: 5000,
            maxLines: 6,
            controller: controller,
            apply: (s, v) => s.requirements = v),
        Text(l10n.wzStyles, style: Theme.of(context).textTheme.titleSmall),
        Wrap(
          spacing: AppTokens.space2,
          children: [
            for (final style in styles)
              FilterChip(
                key: Key('style-${style.code}'),
                label: Text(style.name(language)),
                selected: state.styleIds.contains(style.id),
                onSelected: (on) => controller.edit(
                  (s) => s.styleIds = on ? [...s.styleIds, style.id] : s.styleIds.where((x) => x != style.id).toList(),
                ),
              ),
          ],
        ),
        const SizedBox(height: AppTokens.space4),
        _textField(context, state,
            fieldKey: 'styleNotes',
            label: l10n.wzStyleNotes,
            initial: state.styleNotes,
            maxLength: 1000,
            maxLines: 3,
            controller: controller,
            apply: (s, v) => s.styleNotes = v),
        _textField(context, state,
            fieldKey: 'productNotes',
            label: l10n.wzProductNotes,
            initial: state.productNotes,
            maxLength: 2000,
            maxLines: 3,
            controller: controller,
            apply: (s, v) => s.productNotes = v),
      ],
    );
  }
}

class _BudgetStep extends StatelessWidget {
  const _BudgetStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final date = state.expectedDate;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(l10n.wzBudgetInfo, style: const TextStyle(color: AppTokens.textSecondary)),
        const SizedBox(height: AppTokens.space4),
        _textField(context, state,
            fieldKey: 'budgetFromSar',
            label: l10n.wzBudgetFrom,
            initial: state.budgetFromText,
            keyboard: const TextInputType.numberWithOptions(decimal: true),
            controller: controller,
            apply: (s, v) => s.budgetFromText = v),
        _textField(context, state,
            fieldKey: 'budgetToSar',
            label: l10n.wzBudgetTo,
            initial: state.budgetToText,
            keyboard: const TextInputType.numberWithOptions(decimal: true),
            controller: controller,
            apply: (s, v) => s.budgetToText = v),
        ListTile(
          key: const Key('wz-date'),
          contentPadding: EdgeInsets.zero,
          title: Text(l10n.wzDate),
          subtitle: Text(
            date == null ? l10n.wzPickDate : formatDate(l10n, date),
          ),
          trailing: date == null
              ? const Icon(Icons.calendar_today_outlined)
              : IconButton(
                  tooltip: l10n.wzClearDate,
                  icon: const Icon(Icons.close),
                  onPressed: () => controller.edit((s) => s.expectedDate = null),
                ),
          onTap: () async {
            final now = DateTime.now();
            final picked = await showDatePicker(
              context: context,
              initialDate: date ?? now.add(const Duration(days: 30)),
              firstDate: now.add(const Duration(days: 1)),
              lastDate: DateTime(now.year + 10),
            );
            if (picked != null) controller.edit((s) => s.expectedDate = DateTime(picked.year, picked.month, picked.day));
          },
        ),
        if (_fieldError(context, state, 'expectedCompletionDate') case final message?)
          Text(message, style: const TextStyle(color: AppTokens.error)),
      ],
    );
  }
}

String uploadFailureText(AppLocalizations l10n, UploadOutcome o) {
  if (o.localProblem == UploadProblem.tooLarge) return l10n.wzTooLarge(o.name, maxUploadBytes ~/ (1024 * 1024));
  if (o.localProblem == UploadProblem.typeNotAllowed) return l10n.wzTypeNotAllowed(o.name);
  return l10n.wzUploadFailed(o.name, projectErrorText(l10n, o.error!));
}

class _ReferencesStep extends StatefulWidget {
  const _ReferencesStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  State<_ReferencesStep> createState() => _ReferencesStepState();
}

class _ReferencesStepState extends State<_ReferencesStep> {
  final _title = TextEditingController();
  final _url = TextEditingController();

  @override
  void dispose() {
    _title.dispose();
    _url.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final state = widget.state;
    final controller = widget.controller;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(l10n.wzRefsHint, style: const TextStyle(color: AppTokens.textSecondary)),
        const SizedBox(height: AppTokens.space3),
        OutlinedButton.icon(
          key: const Key('wz-upload'),
          onPressed: state.busy ? null : controller.uploadReferences,
          icon: const Icon(Icons.upload_file),
          label: Text(state.uploading ? l10n.wzUploading : l10n.wzUploadFiles),
        ),
        Padding(
          padding: const EdgeInsets.only(top: AppTokens.space1),
          child: Text(l10n.wzUploadHint, style: Theme.of(context).textTheme.bodySmall),
        ),
        for (final failed in state.failedUploads)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space2),
            child: Text(uploadFailureText(l10n, failed), key: const Key('upload-failed'), style: const TextStyle(color: AppTokens.error)),
          ),
        const SizedBox(height: AppTokens.space4),
        Text(l10n.wzAddLink, style: Theme.of(context).textTheme.titleSmall),
        TextField(
          key: const Key('wz-link-title'),
          controller: _title,
          decoration: InputDecoration(labelText: l10n.wzLinkTitle),
        ),
        TextField(
          key: const Key('wz-link-url'),
          controller: _url,
          keyboardType: TextInputType.url,
          textDirection: TextDirection.ltr,
          decoration: InputDecoration(
            labelText: l10n.wzLinkUrl,
            errorText: _fieldError(context, state, 'url'),
          ),
        ),
        Align(
          alignment: AlignmentDirectional.centerEnd,
          child: TextButton(
            key: const Key('wz-link-add'),
            onPressed: state.busy
                ? null
                : () async {
                    final ok = await controller.addLink(url: _url.text, title: _title.text);
                    if (ok) {
                      _url.clear();
                      _title.clear();
                    }
                  },
            child: Text(l10n.wzAdd),
          ),
        ),
        const Divider(),
        if (state.references.isEmpty)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: AppTokens.space3),
            child: Text(l10n.wzNoRefs, key: const Key('wz-no-refs'), style: const TextStyle(color: AppTokens.textSecondary)),
          ),
        for (final r in state.references)
          ListTile(
            key: Key('ref-${r.id}'),
            contentPadding: EdgeInsets.zero,
            leading: Icon(r.isLink ? Icons.link : Icons.insert_drive_file_outlined),
            title: Text(r.title ?? r.fileName ?? r.url ?? '', overflow: TextOverflow.ellipsis),
            subtitle: r.isLink && r.url != null ? Text(r.url!, textDirection: TextDirection.ltr, overflow: TextOverflow.ellipsis) : null,
            trailing: IconButton(
              tooltip: l10n.wzRemove,
              icon: const Icon(Icons.delete_outline),
              onPressed: state.busy ? null : () => controller.removeReference(r),
            ),
          ),
      ],
    );
  }
}

class _ServicesStep extends ConsumerWidget {
  const _ServicesStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final catalog = ref.watch(catalogProvider);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(l10n.wzServicesTitle, style: Theme.of(context).textTheme.titleMedium),
        if (state.fieldErrors['services'] != null && state.selections.isEmpty)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space2),
            child: Text(l10n.wzNeedOne, key: const Key('wz-need-one'), style: const TextStyle(color: AppTokens.error)),
          ),
        catalog.when(
          loading: () => const Padding(padding: EdgeInsets.all(AppTokens.space4), child: LinearProgressIndicator()),
          error: (_, __) => TextButton(onPressed: () => ref.invalidate(catalogProvider), child: Text(l10n.pjRetry)),
          data: (items) => ServicesEditor(
            catalog: items,
            selections: state.selections,
            language: language,
            busy: state.busy,
            showProblems: state.fieldErrors.containsKey('services'),
            onToggle: controller.toggleCatalog,
            onChange: controller.updateSelection,
            onUploadOwn: controller.uploadOwnDesign,
          ),
        ),
        for (final failed in state.failedUploads)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space2),
            child: Text(uploadFailureText(l10n, failed), key: const Key('upload-failed'), style: const TextStyle(color: AppTokens.error)),
          ),
      ],
    );
  }
}

class _ReviewStep extends ConsumerWidget {
  const _ReviewStep({required this.state, required this.controller});

  final WizardState state;
  final ProjectWizardController controller;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    String nameOf(String type, String? id) {
      if (id == null) return l10n.pjNotSet;
      final list = ref.watch(lookupProvider(type)).valueOrNull ?? const <Lookup>[];
      return list.where((x) => x.id == id).firstOrNull?.name(language) ?? l10n.pjNotSet;
    }

    String orNotSet(String text) => text.trim().isEmpty ? l10n.pjNotSet : text.trim();
    Widget row(String label, String value, WizardStep step, {String? errorKey}) => Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(child: InfoRow(label: label, value: value)),
                TextButton(
                  key: Key('review-edit-${step.name}-${label.hashCode}'),
                  onPressed: () => controller.goTo(step),
                  child: Text(l10n.wzEdit),
                ),
              ],
            ),
            if (errorKey != null)
              if (_fieldError(context, state, errorKey) case final message?)
                Text(message, key: Key('review-error-$errorKey'), style: const TextStyle(color: AppTokens.error)),
          ],
        );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(l10n.wzReviewTitle, style: Theme.of(context).textTheme.titleMedium),
        const SizedBox(height: AppTokens.space2),
        row(l10n.wzProjectTitle, orNotSet(state.title), WizardStep.property, errorKey: 'title'),
        row(l10n.wzPropertyType, nameOf(LookupTypes.propertyTypes, state.propertyTypeId), WizardStep.property,
            errorKey: 'propertyTypeId'),
        row(l10n.wzCity, nameOf(LookupTypes.cities, state.cityId), WizardStep.property, errorKey: 'cityId'),
        row(l10n.wzTotalArea, orNotSet(state.totalAreaText), WizardStep.spaces, errorKey: 'totalAreaM2'),
        row(l10n.wzSpaces, '${state.spaces.length}', WizardStep.spaces),
        row(l10n.wzRequirements, orNotSet(state.requirements), WizardStep.needs, errorKey: 'requirements'),
        row(l10n.pjBudget, '${orNotSet(state.budgetFromText)} – ${orNotSet(state.budgetToText)}', WizardStep.budget,
            errorKey: 'budgetToSar'),
        row(l10n.wzStepReferences, '${state.references.length}', WizardStep.references),
        row(
          l10n.wzStepServices,
          state.selections.isEmpty ? l10n.pjNotSet : state.selections.map((s) => s.catalog.name(language)).join('، '),
          WizardStep.services,
          errorKey: 'services',
        ),
        const SizedBox(height: AppTokens.space4),
        Text(l10n.wzReviewNext, style: Theme.of(context).textTheme.titleSmall),
        Text(l10n.wzReviewNextBody, style: const TextStyle(color: AppTokens.textSecondary)),
      ],
    );
  }
}
