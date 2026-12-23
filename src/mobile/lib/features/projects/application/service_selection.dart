import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';

/// Where an implementation service gets its design from.
enum DesignSource {
  /// No design (design services, or an implementation whose catalog entry says the design is optional).
  none,

  /// A design service of the same project: one picked in this form ([ServiceSelection.linkedCatalogId]) or one
  /// that already exists on the server ([ServiceSelection.linkedServiceId]).
  link,

  /// The client's own design files, attached to the service ([ServiceSelection.ownFiles]).
  own,
}

/// A file the client attached as their own design (an upload, or one read back from a draft).
class OwnFile {
  const OwnFile({required this.fileId, required this.name});
  final String fileId;
  final String name;
}

/// One service the client picked in the wizard or in "Add services". [serverId] is set once the service exists on the
/// server (a resumed draft, or after sync); such a service is no longer edited, only removed.
class ServiceSelection {
  ServiceSelection({
    required this.catalog,
    this.note = '',
    this.source = DesignSource.none,
    this.linkedCatalogId,
    this.linkedServiceId,
    this.ownFiles = const [],
    this.serverId,
    String? idempotencyKey,
  }) : idempotencyKey = idempotencyKey ?? newIdempotencyKey();

  final CatalogService catalog;
  final String note;
  final DesignSource source;
  final String? linkedCatalogId;
  final String? linkedServiceId;
  final List<OwnFile> ownFiles;
  final String? serverId;

  /// One key per selection: a retry of the same add (lost answer, double tap) never creates two services.
  final String idempotencyKey;

  bool get isNew => serverId == null;

  ServiceSelection copyWith({
    String? note,
    DesignSource? source,
    String? linkedCatalogId,
    String? linkedServiceId,
    bool clearLink = false,
    List<OwnFile>? ownFiles,
    String? serverId,
  }) =>
      ServiceSelection(
        catalog: catalog,
        note: note ?? this.note,
        source: source ?? this.source,
        linkedCatalogId: clearLink ? null : (linkedCatalogId ?? this.linkedCatalogId),
        linkedServiceId: clearLink ? null : (linkedServiceId ?? this.linkedServiceId),
        ownFiles: ownFiles ?? this.ownFiles,
        serverId: serverId ?? this.serverId,
        idempotencyKey: idempotencyKey,
      );

  /// What the service form still needs: `needsDesign` (an implementation that requires a design and has none),
  /// `needsOwnFiles` (own design chosen, no file yet), or null when it is complete.
  SelectionProblem? get problem {
    if (!catalog.isImplementation) return null;
    switch (source) {
      case DesignSource.none:
        return catalog.requiresDesign ? SelectionProblem.needsDesign : null;
      case DesignSource.link:
        return linkedCatalogId == null && linkedServiceId == null ? SelectionProblem.needsDesign : null;
      case DesignSource.own:
        return ownFiles.isEmpty ? SelectionProblem.needsOwnFiles : null;
    }
  }

  /// `POST /projects/{id}/services` body. [resolvedLinkId] is the server id of the linked design service.
  AddServiceInput toAddInput({String? resolvedLinkId}) => AddServiceInput(
        catalogServiceId: catalog.id,
        note: note.trim().isEmpty ? null : note.trim(),
        linkedDesignServiceId: source == DesignSource.link ? (linkedServiceId ?? resolvedLinkId) : null,
        attachedDesignFileIds:
            source == DesignSource.own ? ownFiles.map((f) => f.fileId).toList(growable: false) : const [],
      );
}

enum SelectionProblem { needsDesign, needsOwnFiles }
