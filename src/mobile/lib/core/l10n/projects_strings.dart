import 'package:masar_client/core/l10n/app_localizations.dart';

/// Error messages of the B2 project / service / file endpoints (p5 M4 T1; contract §11.5.8). Merged into the main
/// maps (app_localizations.dart), so the parity test covers them. Screen texts of T2 go in their own file.
/// Arabic labels are drafts until the client approves the label table.
extension ProjectErrorStrings on AppLocalizations {
  String get errProjectNotDraft => text('errProjectNotDraft');
  String get errProjectEditLocked => text('errProjectEditLocked');
  String get errServiceNotDraft => text('errServiceNotDraft');
  String get errServiceNotEditable => text('errServiceNotEditable');
  String get errServiceFinal => text('errServiceFinal');
  String get errServiceNotSubmitted => text('errServiceNotSubmitted');
  String get errCancelAfterWork => text('errCancelAfterWork');
  String get errServiceNotCancellable => text('errServiceNotCancellable');
  String get errStatusChanged => text('errStatusChanged');
  String get errProjectClosed => text('errProjectClosed');
  String get errDesignLinkInvalid => text('errDesignLinkInvalid');
  String get errServiceAlreadyRequested => text('errServiceAlreadyRequested');
  String get errCatalogServiceInvalid => text('errCatalogServiceInvalid');
  String get errIdempotencyReused => text('errIdempotencyReused');
  String get errFileTypeNotAllowed => text('errFileTypeNotAllowed');
  String get errFileTooLarge => text('errFileTooLarge');
  String get errFileInfected => text('errFileInfected');
  String get errFileNotReady => text('errFileNotReady');
  String get errScannerUnavailable => text('errScannerUnavailable');
  String get errNotFound => text('errNotFound');
  String get errCannotDoThis => text('errCannotDoThis');
  String get errCheckFields => text('errCheckFields');
}

const Map<String, String> projectsStringsAr = {
  'errProjectNotDraft': 'لا يمكن حذف المشروع بعد إرساله.',
  'errProjectEditLocked': 'لا يمكن تعديل هذا المشروع الآن.',
  'errServiceNotDraft': 'لا يمكن تغيير هذه الخدمة بعد إرسالها.',
  'errServiceNotEditable': 'لا يمكن تعديل هذه الخدمة.',
  'errServiceFinal': 'هذه الخدمة منتهية ولا يمكن تغييرها.',
  'errServiceNotSubmitted': 'هذه الخدمة لم تُرسل بعد.',
  'errCancelAfterWork': 'لا يمكن إلغاء الخدمة بعد بدء العمل عليها. تواصل مع فريق المنصة.',
  'errServiceNotCancellable': 'لا يمكن إلغاء هذه الخدمة في حالتها الحالية.',
  'errStatusChanged': 'تغيّرت حالة الخدمة. حدّث الصفحة وحاول مرة أخرى.',
  'errProjectClosed': 'هذا المشروع مغلق ولا يمكن إضافة خدمات إليه.',
  'errDesignLinkInvalid': 'التصميم المرتبط غير صالح. اختر خدمة تصميم من المشروع نفسه.',
  'errServiceAlreadyRequested': 'هذه الخدمة مطلوبة بالفعل في المشروع.',
  'errCatalogServiceInvalid': 'هذه الخدمة غير متاحة حاليًا.',
  'errIdempotencyReused': 'تعذّر تنفيذ الطلب. أعد المحاولة.',
  'errFileTypeNotAllowed': 'نوع الملف غير مسموح به.',
  'errFileTooLarge': 'حجم الملف أكبر من المسموح.',
  'errFileInfected': 'تم رفض الملف لأسباب أمنية.',
  'errFileNotReady': 'الملف لم يُفحص بعد. انتظر لحظات وحاول مرة أخرى.',
  'errScannerUnavailable': 'تعذّر فحص الملف الآن. حاول لاحقًا.',
  'errNotFound': 'لم نعثر على هذا العنصر.',
  'errCannotDoThis': 'لا يمكن تنفيذ هذا الإجراء الآن.',
  'errCheckFields': 'راجع الحقول المعلَّمة وحاول مرة أخرى.',
};

const Map<String, String> projectsStringsEn = {
  'errProjectNotDraft': 'A project can only be deleted before it is submitted.',
  'errProjectEditLocked': 'This project cannot be edited now.',
  'errServiceNotDraft': 'This service cannot be changed after it is submitted.',
  'errServiceNotEditable': 'This service cannot be edited.',
  'errServiceFinal': 'This service is finished and cannot be changed.',
  'errServiceNotSubmitted': 'This service has not been submitted yet.',
  'errCancelAfterWork': 'A service cannot be cancelled once work has started. Please contact the platform team.',
  'errServiceNotCancellable': 'This service cannot be cancelled in its current status.',
  'errStatusChanged': 'The service status changed. Refresh and try again.',
  'errProjectClosed': 'This project is closed, so services cannot be added.',
  'errDesignLinkInvalid': 'The linked design is not valid. Pick a design service of the same project.',
  'errServiceAlreadyRequested': 'This service is already requested in the project.',
  'errCatalogServiceInvalid': 'This service is not available right now.',
  'errIdempotencyReused': 'The request could not be completed. Please try again.',
  'errFileTypeNotAllowed': 'This file type is not allowed.',
  'errFileTooLarge': 'The file is larger than the allowed size.',
  'errFileInfected': 'The file was rejected for security reasons.',
  'errFileNotReady': 'The file has not been checked yet. Wait a moment and try again.',
  'errScannerUnavailable': 'The file could not be checked right now. Please try later.',
  'errNotFound': 'We could not find this item.',
  'errCannotDoThis': 'This action cannot be done now.',
  'errCheckFields': 'Check the highlighted fields and try again.',
};
