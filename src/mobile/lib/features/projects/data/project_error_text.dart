import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/projects_strings.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';

/// Problem Details `code` -> l10n key (contract §11.5.8). Null when the code is not a B2 code.
/// Kept as keys so tests can check the mapping without a locale.
const Map<String, String> projectErrorKeys = {
  // 409
  'project_not_draft': 'errProjectNotDraft',
  'project_edit_locked': 'errProjectEditLocked',
  'service_not_draft': 'errServiceNotDraft',
  'service_not_editable': 'errServiceNotEditable',
  'service_final': 'errServiceFinal',
  'service_not_submitted': 'errServiceNotSubmitted',
  'cancel_not_allowed_after_work_started': 'errCancelAfterWork',
  'service_not_cancellable': 'errServiceNotCancellable',
  'status_changed': 'errStatusChanged',
  // B3 (p6 M4)
  'revision_limit_reached': 'errRevisionLimit',
  'already_rated': 'errAlreadyRated',
  'approval_not_pending': 'errApprovalNotPending',
  'service_not_delivered': 'errNotDelivered',
  'service_not_awaiting_client': 'errNotAwaitingClient',
  'service_not_completed': 'errNotCompleted',
  // 422
  'project_closed': 'errProjectClosed',
  'design_link_invalid': 'errDesignLinkInvalid',
  'service_already_requested': 'errServiceAlreadyRequested',
  'catalog_service_invalid': 'errCatalogServiceInvalid',
  'idempotency_key_reused': 'errIdempotencyReused',
  'file_type_not_allowed': 'errFileTypeNotAllowed',
  'file_too_large': 'errFileTooLarge',
  'file_infected': 'errFileInfected',
  'file_not_ready': 'errFileNotReady',
  // 503
  'scanner_unavailable': 'errScannerUnavailable',
  // 400
  'validation_failed': 'errCheckFields',
};

/// The l10n key for [e]: the code first, then a generic key for the HTTP status; null = use [apiErrorText].
String? projectErrorKey(ApiException e) {
  final byCode = projectErrorKeys[e.code];
  if (byCode != null) return byCode;
  switch (e.status) {
    case 403:
      return 'errCannotDoThis';
    case 404:
      return 'errNotFound';
    case 409:
      return 'errCannotDoThis';
  }
  return null;
}

/// Localized message for a failed projects / services / files call. Connectivity and unknown errors use the shared
/// [apiErrorText] (network message, "something went wrong" with the trace id). 403 `forbidden` stays the shared
/// forbidden text.
String projectErrorText(AppLocalizations l10n, ApiException e) {
  if (e.isConnectivity) return l10n.errorNetwork;
  if (e.code == 'forbidden') return l10n.errorForbidden;
  final key = projectErrorKey(e);
  return key == null ? apiErrorText(l10n, e) : l10n.text(key);
}

/// Field messages of a 400 `validation_failed` answer: first message per field, field names with a lower-case first
/// letter and array indexes kept (`spaces[0].areaM2`), so a screen can match them to inputs. Empty for other errors.
Map<String, String> projectFieldErrors(ApiException e) {
  if (e.code != 'validation_failed') return const {};
  return {
    for (final entry in e.fieldErrors.entries)
      if (entry.value.isNotEmpty) _lowerFirst(entry.key): entry.value.first,
  };
}

String _lowerFirst(String s) => s.isEmpty ? s : s[0].toLowerCase() + s.substring(1);
