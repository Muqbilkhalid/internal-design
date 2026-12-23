import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';

/// Message for a failed send (p7 M1 codes): 403 `chat_read_only`, 400 `body_or_attachment_required` /
/// `file_not_available`; connectivity and the rest use the shared texts.
String chatSendErrorText(AppLocalizations l10n, ApiException e) {
  if (e.isConnectivity) return l10n.errorNetwork;
  switch (e.code) {
    case 'chat_read_only':
      return l10n.chatReadOnlyError;
    case 'file_not_available':
      return l10n.chatFileNotAvailable;
    case 'body_or_attachment_required':
      return l10n.chatNothingToSend;
  }
  if (e.status == 400) return l10n.chatSendFailed;
  return projectErrorText(l10n, e);
}

/// Message for one file that was not uploaded (local check or API answer).
String chatUploadProblemText(AppLocalizations l10n, UploadOutcome outcome) {
  final problem = outcome.localProblem;
  if (problem == UploadProblem.tooLarge) return '${outcome.name}: ${l10n.chatUploadTooLarge}';
  if (problem == UploadProblem.typeNotAllowed) return '${outcome.name}: ${l10n.chatUploadType}';
  final error = outcome.error;
  return '${outcome.name}: ${error == null ? l10n.chatUploadFailed : projectErrorText(l10n, error)}';
}
