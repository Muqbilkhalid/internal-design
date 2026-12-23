import 'package:file_picker/file_picker.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

/// A file chosen on the device (kept free of the plugin type so tests can fake it).
class PickedFile {
  const PickedFile({required this.name, required this.path, required this.size});
  final String name;
  final String path;
  final int size;
}

/// Native picker behind a Dart interface (the only place that touches the `file_picker` plugin).
abstract class FilePickerService {
  /// Returns the chosen files; an empty list when the user cancelled.
  Future<List<PickedFile>> pick({bool multiple = true});
}

class DefaultFilePickerService implements FilePickerService {
  const DefaultFilePickerService();

  @override
  Future<List<PickedFile>> pick({bool multiple = true}) async {
    final result = await FilePicker.platform.pickFiles(
      type: FileType.custom,
      allowedExtensions: allowedUploadExtensions,
      allowMultiple: multiple,
    );
    if (result == null) return const [];
    return [
      for (final f in result.files)
        if (f.path != null) PickedFile(name: f.name, path: f.path!, size: f.size),
    ];
  }
}

final filePickerProvider = Provider<FilePickerService>((ref) => const DefaultFilePickerService());

/// Extensions the server accepts (`UploadRules.Allowed` in src/api, Files module) and the content type it expects for
/// each: the declared type must agree with the extension (422 `file_type_not_allowed` otherwise).
const Map<String, String> uploadContentTypes = {
  'jpg': 'image/jpeg',
  'jpeg': 'image/jpeg',
  'png': 'image/png',
  'webp': 'image/webp',
  'heic': 'image/heic',
  'pdf': 'application/pdf',
  'dwg': 'application/acad',
  'dxf': 'application/dxf',
  'skp': 'application/vnd.sketchup.skp',
  'doc': 'application/msword',
  'docx': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  'xls': 'application/vnd.ms-excel',
  'xlsx': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  'ppt': 'application/vnd.ms-powerpoint',
  'pptx': 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
  'zip': 'application/zip',
  'mp4': 'video/mp4',
};

List<String> get allowedUploadExtensions => uploadContentTypes.keys.toList(growable: false);

/// Server limit per file (`Storage:MaxBytes` default 50 MB; hard maximum 100 MB). Checked on the device first.
const int maxUploadBytes = 50 * 1024 * 1024;

String? uploadContentTypeOf(String fileName) {
  final dot = fileName.lastIndexOf('.');
  if (dot < 0 || dot == fileName.length - 1) return null;
  return uploadContentTypes[fileName.substring(dot + 1).toLowerCase()];
}

/// Result of one file: the stored file, or why it was not uploaded.
class UploadOutcome {
  const UploadOutcome.ok(this.name, FileInfo this.file)
      : error = null,
        localProblem = null;
  const UploadOutcome.apiError(this.name, ApiException this.error)
      : file = null,
        localProblem = null;
  const UploadOutcome.local(this.name, UploadProblem this.localProblem)
      : file = null,
        error = null;

  final String name;
  final FileInfo? file;
  final ApiException? error;
  final UploadProblem? localProblem;

  bool get isOk => file != null;
}

enum UploadProblem { tooLarge, typeNotAllowed }

/// Picks files and uploads them one by one with `POST /files`. A failing file does not stop the others.
class FileUploader {
  FileUploader(this._ref);

  final Ref _ref;

  Future<List<UploadOutcome>> pickAndUpload({required String purpose, bool multiple = true}) async {
    final picked = await _ref.read(filePickerProvider).pick(multiple: multiple);
    final api = _ref.read(projectsApiProvider);
    final outcomes = <UploadOutcome>[];
    for (final file in picked) {
      final contentType = uploadContentTypeOf(file.name);
      if (contentType == null) {
        outcomes.add(UploadOutcome.local(file.name, UploadProblem.typeNotAllowed));
        continue;
      }
      if (file.size > maxUploadBytes) {
        outcomes.add(UploadOutcome.local(file.name, UploadProblem.tooLarge));
        continue;
      }
      try {
        final info = await api.uploadFilePath(
          file.path,
          fileName: file.name,
          purpose: purpose,
          contentType: contentType,
        );
        outcomes.add(UploadOutcome.ok(file.name, info));
      } on ApiException catch (e) {
        outcomes.add(UploadOutcome.apiError(file.name, e));
      }
    }
    return outcomes;
  }
}

final fileUploaderProvider = Provider<FileUploader>(FileUploader.new);
