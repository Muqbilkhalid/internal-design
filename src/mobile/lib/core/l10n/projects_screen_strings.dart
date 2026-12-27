import 'package:masar_client/core/l10n/app_localizations.dart';

/// Texts of the B2 client screens (p5 M4 T2): projects list, project and service detail, timeline, cancel, add
/// service and the project wizard. Status words follow the web `status.*` keys. Merged into the main maps, so the
/// AR/EN parity test covers them. Arabic labels are drafts until the client approves the label table.
extension ProjectScreenStrings on AppLocalizations {
  // List
  String get pjNewProject => text('pjNewProject');
  String get pjFilterAll => text('pjFilterAll');
  String get pjEmptyTitle => text('pjEmptyTitle');
  String get pjEmptyBody => text('pjEmptyBody');
  String get pjEmptyFilter => text('pjEmptyFilter');
  String get pjDraftHint => text('pjDraftHint');
  String get pjLoadMore => text('pjLoadMore');
  String get pjRetry => text('pjRetry');
  String pjServicesCount(int n) => text('pjServicesCount').replaceFirst('{n}', '$n');

  // Statuses
  String get pjHandover => text('pjHandover');
  String serviceStatusText(String status) => switch (status) {
        'DRAFT' => text('stDraft'),
        'SUBMITTED' => text('stSubmitted'),
        'WAITING_FOR_DESIGN' => text('stWaitingForDesign'),
        'PENDING_ACCEPTANCE' => text('stPendingAcceptance'),
        'PENDING_CLIENT_APPROVAL' => text('stPendingClientApproval'),
        'IN_PROGRESS' => text('stInProgress'),
        'AWAITING_CLIENT' => text('stAwaitingClient'),
        'DELIVERED' => text('stDelivered'),
        'REVISION' => text('stRevision'),
        'ON_HOLD' => text('stOnHold'),
        'COMPLETED' => text('stCompleted'),
        'CANCELLED' => text('stCancelled'),
        _ => status,
      };
  String projectStatusText(String status) => switch (status) {
        'DRAFT' => text('stDraft'),
        'ACTIVE' => text('stActive'),
        'COMPLETED' => text('stProjectCompleted'),
        'CANCELLED' => text('stProjectCancelled'),
        _ => status,
      };

  // Detail
  String get pjSectionDetails => text('pjSectionDetails');
  String get pjSectionServices => text('pjSectionServices');
  String get pjSectionReferences => text('pjSectionReferences');
  String get pjSectionTimeline => text('pjSectionTimeline');
  String get pjAddService => text('pjAddService');
  String get pjEditDraft => text('pjEditDraft');
  String get pjDeleteDraft => text('pjDeleteDraft');
  String get pjDeleteDraftConfirm => text('pjDeleteDraftConfirm');
  String get pjDeleted => text('pjDeleted');
  String get pjNoServices => text('pjNoServices');
  String get pjNoReferences => text('pjNoReferences');
  String get pjCity => text('pjCity');
  String get pjArea => text('pjArea');
  String get pjBudget => text('pjBudget');
  String get pjExpected => text('pjExpected');
  String get pjReference => text('pjReference');
  String get pjNotSet => text('pjNotSet');
  String pjSqm(String value) => text('pjSqm').replaceFirst('{value}', value);
  String get pjLink => text('pjLink');
  String get pjConfirm => text('pjConfirm');

  // Service detail and timeline
  String get pjFreelancer => text('pjFreelancer');
  String get pjFreelancerWaiting => text('pjFreelancerWaiting');
  String get pjFreelancerNone => text('pjFreelancerNone');
  String pjRevisions(int used, int total) =>
      text('pjRevisions').replaceFirst('{used}', '$used').replaceFirst('{total}', '$total');
  String get pjNote => text('pjNote');
  String pjLinkedTo(String name) => text('pjLinkedTo').replaceFirst('{name}', name);
  String get pjLinkedDesign => text('pjLinkedDesign');
  String get pjOwnDesign => text('pjOwnDesign');
  String get pjCancelUnavailable => text('pjCancelUnavailable');
  String get pjTimelineEmpty => text('pjTimelineEmpty');
  String get pjByYou => text('pjByYou');
  String get pjByPlatform => text('pjByPlatform');
  String get pjReason => text('pjReason');

  // Cancel
  String get pjCancelService => text('pjCancelService');
  String get pjCancelTitle => text('pjCancelTitle');
  String get pjCancelReason => text('pjCancelReason');
  String get pjCancelReasonRequired => text('pjCancelReasonRequired');
  String pjCancelLinked(int n) => text('pjCancelLinked').replaceFirst('{n}', '$n');
  String get pjCancelConfirm => text('pjCancelConfirm');
  String get pjCancelAll => text('pjCancelAll');
  String get pjKeep => text('pjKeep');
  String get pjCancelled => text('pjCancelled');

  // Add service
  String get pjAddServiceTitle => text('pjAddServiceTitle');
  String get pjAddServiceInfo => text('pjAddServiceInfo');
  String get pjAddConfirmTitle => text('pjAddConfirmTitle');
  String get pjAddConfirmBody => text('pjAddConfirmBody');
  String get pjSend => text('pjSend');
  String get pjServicesAdded => text('pjServicesAdded');
  String get pjNothingToAdd => text('pjNothingToAdd');

  // Wizard
  String get wzTitleNew => text('wzTitleNew');
  String get wzNotDraft => text('wzNotDraft');
  String get wzOpenProject => text('wzOpenProject');
  String wzStepOf(int n, int total) =>
      text('wzStepOf').replaceFirst('{n}', '$n').replaceFirst('{total}', '$total');
  String wzStepName(int index) => text(const [
        'wzStepProperty',
        'wzStepSpaces',
        'wzStepNeeds',
        'wzStepBudget',
        'wzStepReferences',
        'wzStepServices',
        'wzStepReview',
      ][index]);
  String get wzStepReferences => text('wzStepReferences');
  String get wzStepServices => text('wzStepServices');
  String get wzNext => text('wzNext');
  String get wzPrevious => text('wzPrevious');
  String get wzSaveExit => text('wzSaveExit');
  String get wzSaving => text('wzSaving');
  String get wzSaved => text('wzSaved');
  String get wzErrorSummary => text('wzErrorSummary');
  String get wzProjectTitle => text('wzProjectTitle');
  String get wzPropertyType => text('wzPropertyType');
  String get wzCity => text('wzCity');
  String get wzDistrict => text('wzDistrict');
  String get wzAddress => text('wzAddress');
  String get wzAddressHint => text('wzAddressHint');
  String get wzChoose => text('wzChoose');
  String get wzTotalArea => text('wzTotalArea');
  String get wzFloors => text('wzFloors');
  String get wzSpaces => text('wzSpaces');
  String get wzSpaceType => text('wzSpaceType');
  String get wzCount => text('wzCount');
  String get wzSpaceArea => text('wzSpaceArea');
  String get wzAddSpace => text('wzAddSpace');
  String get wzRemove => text('wzRemove');
  String get wzNoSpaces => text('wzNoSpaces');
  String get wzRequirements => text('wzRequirements');
  String get wzRequirementsHint => text('wzRequirementsHint');
  String get wzStyles => text('wzStyles');
  String get wzStyleNotes => text('wzStyleNotes');
  String get wzProductNotes => text('wzProductNotes');
  String get wzBudgetFrom => text('wzBudgetFrom');
  String get wzBudgetTo => text('wzBudgetTo');
  String get wzDate => text('wzDate');
  String get wzPickDate => text('wzPickDate');
  String get wzClearDate => text('wzClearDate');
  String get wzBudgetInfo => text('wzBudgetInfo');
  String get wzRefsHint => text('wzRefsHint');
  String get wzUploadFiles => text('wzUploadFiles');
  String get wzUploadHint => text('wzUploadHint');
  String get wzAddLink => text('wzAddLink');
  String get wzLinkTitle => text('wzLinkTitle');
  String get wzLinkUrl => text('wzLinkUrl');
  String get wzAdd => text('wzAdd');
  String get wzUploading => text('wzUploading');
  String get wzNoRefs => text('wzNoRefs');
  String get wzUploadsBusy => text('wzUploadsBusy');
  String wzTooLarge(String name, int mb) =>
      text('wzTooLarge').replaceFirst('{name}', name).replaceFirst('{mb}', '$mb');
  String wzTypeNotAllowed(String name) => text('wzTypeNotAllowed').replaceFirst('{name}', name);
  String wzUploadFailed(String name, String message) =>
      text('wzUploadFailed').replaceFirst('{name}', name).replaceFirst('{message}', message);
  String get wzServicesTitle => text('wzServicesTitle');
  String get wzDesign => text('wzDesign');
  String get wzImplementation => text('wzImplementation');
  String get wzRequiresDesign => text('wzRequiresDesign');
  String get wzDesignOptional => text('wzDesignOptional');
  String get wzAlreadyIn => text('wzAlreadyIn');
  String get wzServiceNote => text('wzServiceNote');
  String get wzLinkNone => text('wzLinkNone');
  String get wzLinkTo => text('wzLinkTo');
  String get wzLinkOwn => text('wzLinkOwn');
  String get wzPickDesign => text('wzPickDesign');
  String get wzOwnFiles => text('wzOwnFiles');
  String get wzOwnFilesNeeded => text('wzOwnFilesNeeded');
  String get wzLinkRequired => text('wzLinkRequired');
  String get wzNeedOne => text('wzNeedOne');
  String get wzWaits => text('wzWaits');
  String get wzAttachFile => text('wzAttachFile');
  String get wzOnServer => text('wzOnServer');
  String get wzReviewTitle => text('wzReviewTitle');
  String get wzReviewNext => text('wzReviewNext');
  String get wzReviewNextBody => text('wzReviewNextBody');
  String get wzSubmit => text('wzSubmit');
  String get wzSubmitting => text('wzSubmitting');
  String get wzSubmitted => text('wzSubmitted');
  String get wzMissing => text('wzMissing');
  String get wzEdit => text('wzEdit');

  /// Message of a field error code of the project validator (`required`, `range`, `below_from`, `https_url`...).
  String wizardFieldError(String code) {
    if (code == 'required') return text('wzFErrRequired');
    if (code.startsWith('range') || code == 'min_0') return text('wzFErrRange');
    if (code == 'below_from') return text('wzFErrBelowFrom');
    if (code == 'must_be_future') return text('wzFErrFuture');
    if (code == 'https_url' || code == 'file_or_url') return text('wzFErrHttps');
    if (code == 'too_many') return text('wzFErrTooMany');
    if (code.startsWith('max_')) return text('wzFErrTooLong').replaceFirst('{max}', code.substring(4));
    if (code == 'pin_needs_both') return text('wzFErrRange');
    return text('errCheckFields');
  }
}

const Map<String, String> projectScreenStringsAr = {
  'pjNewProject': 'مشروع جديد',
  'pjFilterAll': 'الكل',
  'pjEmptyTitle': 'لا توجد مشاريع بعد',
  'pjEmptyBody': 'أنشئ مشروعك الأول واطلب الخدمات التي تحتاجها.',
  'pjEmptyFilter': 'لا توجد مشاريع بهذه الحالة.',
  'pjDraftHint': 'مسودة، اضغط للمتابعة',
  'pjLoadMore': 'عرض المزيد',
  'pjRetry': 'إعادة المحاولة',
  'pjServicesCount': 'الخدمات: {n}',
  'pjHandover': 'استكمال',
  'stDraft': 'مسودة',
  'stSubmitted': 'مُقدَّمة',
  'stWaitingForDesign': 'بانتظار التصميم',
  'stPendingAcceptance': 'بانتظار القبول',
  'stPendingClientApproval': 'بانتظار موافقة العميل',
  'stInProgress': 'قيد التنفيذ',
  'stAwaitingClient': 'بانتظار ردك',
  'stDelivered': 'تم التسليم',
  'stRevision': 'قيد التعديل',
  'stOnHold': 'متوقفة مؤقتًا',
  'stCompleted': 'مكتملة',
  'stCancelled': 'ملغاة',
  'stActive': 'نشط',
  'stProjectCompleted': 'مكتمل',
  'stProjectCancelled': 'ملغى',
  'pjSectionDetails': 'التفاصيل',
  'pjSectionServices': 'الخدمات',
  'pjSectionReferences': 'المراجع',
  'pjSectionTimeline': 'الخط الزمني',
  'pjAddService': 'إضافة خدمة',
  'pjEditDraft': 'متابعة التعديل',
  'pjDeleteDraft': 'حذف المسودة',
  'pjDeleteDraftConfirm': 'حذف هذه المسودة؟ لا يمكن التراجع عن ذلك.',
  'pjDeleted': 'تم حذف المسودة',
  'pjNoServices': 'لا توجد خدمات بعد.',
  'pjNoReferences': 'لا توجد مراجع.',
  'pjCity': 'المدينة',
  'pjArea': 'المساحة الإجمالية',
  'pjBudget': 'الميزانية (ر.س)',
  'pjExpected': 'الإنجاز المتوقع',
  'pjReference': 'الرقم المرجعي',
  'pjNotSet': 'غير محدد',
  'pjSqm': '{value} م²',
  'pjLink': 'رابط',
  'pjConfirm': 'تأكيد',
  'pjFreelancer': 'المستقل',
  'pjFreelancerWaiting': 'بانتظار قبول المستقل. يظهر اسمه بعد القبول.',
  'pjFreelancerNone': 'لم يُعيَّن مستقل بعد. سيقوم فريق المنصة بالتعيين.',
  'pjRevisions': 'التعديلات المستخدمة: {used} من {total}',
  'pjNote': 'ملاحظتك',
  'pjLinkedTo': 'مرتبطة بالتصميم: {name}',
  'pjLinkedDesign': 'خدمة تصميم من المشروع',
  'pjOwnDesign': 'ملفات تصميمك',
  'pjCancelUnavailable': 'لا يمكن إلغاء هذه الخدمة من هنا الآن. تواصل مع فريق المنصة.',
  'pjTimelineEmpty': 'لا توجد أحداث بعد',
  'pjByYou': 'أنت',
  'pjByPlatform': 'المنصة',
  'pjReason': 'السبب',
  'pjCancelService': 'إلغاء الخدمة',
  'pjCancelTitle': 'إلغاء هذه الخدمة؟',
  'pjCancelReason': 'السبب (مطلوب)',
  'pjCancelReasonRequired': 'اكتب السبب من فضلك.',
  'pjCancelLinked': 'سيتم أيضًا إلغاء {n} من خدمات التنفيذ المنتظرة لهذا التصميم.',
  'pjCancelConfirm': 'إلغاء الخدمة',
  'pjCancelAll': 'إلغاء الكل',
  'pjKeep': 'إبقاء الخدمة',
  'pjCancelled': 'تم إلغاء الخدمة',
  'pjAddServiceTitle': 'إضافة خدمات',
  'pjAddServiceInfo': 'تُرسل الخدمات التي تضيفها إلى فريق المنصة فورًا.',
  'pjAddConfirmTitle': 'إرسال هذه الخدمات الآن؟',
  'pjAddConfirmBody': 'ستُرسل فورًا ولا يمكن تعديلها بعد ذلك.',
  'pjSend': 'إرسال',
  'pjServicesAdded': 'تم إرسال الخدمات',
  'pjNothingToAdd': 'كل الخدمات المتاحة مطلوبة بالفعل في هذا المشروع.',
  'wzTitleNew': 'مشروع جديد',
  'wzNotDraft': 'أُرسل هذا المشروع بالفعل ولا يمكن تعديله هنا.',
  'wzOpenProject': 'فتح المشروع',
  'wzStepOf': 'الخطوة {n} من {total}',
  'wzStepProperty': 'العقار',
  'wzStepSpaces': 'المساحات',
  'wzStepNeeds': 'الاحتياجات',
  'wzStepBudget': 'الميزانية',
  'wzStepReferences': 'المراجع',
  'wzStepServices': 'الخدمات',
  'wzStepReview': 'المراجعة',
  'wzNext': 'التالي',
  'wzPrevious': 'السابق',
  'wzSaveExit': 'حفظ وخروج',
  'wzSaving': 'جارٍ الحفظ…',
  'wzSaved': 'تم حفظ المسودة',
  'wzErrorSummary': 'صحّح ما يلي قبل المتابعة:',
  'wzProjectTitle': 'عنوان المشروع',
  'wzPropertyType': 'نوع العقار',
  'wzCity': 'المدينة',
  'wzDistrict': 'الحي',
  'wzAddress': 'العنوان',
  'wzAddressHint': 'يبقى العنوان مخفيًا عن المستقلين حتى يقبلوا الخدمة.',
  'wzChoose': 'اختر…',
  'wzTotalArea': 'المساحة الإجمالية (م²)',
  'wzFloors': 'عدد الأدوار',
  'wzSpaces': 'المساحات',
  'wzSpaceType': 'نوع المساحة',
  'wzCount': 'العدد',
  'wzSpaceArea': 'المساحة (م²)',
  'wzAddSpace': 'إضافة مساحة',
  'wzRemove': 'حذف',
  'wzNoSpaces': 'لم تُضف مساحات. هذه الخطوة اختيارية.',
  'wzRequirements': 'المتطلبات',
  'wzRequirementsHint': 'صف ما تريده. حتى 5000 حرف.',
  'wzStyles': 'أنماط التصميم',
  'wzStyleNotes': 'ملاحظات النمط',
  'wzProductNotes': 'منتجات تريد تضمينها (ملاحظات فقط)',
  'wzBudgetFrom': 'الميزانية من (ر.س)',
  'wzBudgetTo': 'الميزانية إلى (ر.س)',
  'wzDate': 'تاريخ الإنجاز المتوقع',
  'wzPickDate': 'اختر تاريخًا',
  'wzClearDate': 'مسح التاريخ',
  'wzBudgetInfo': 'للاسترشاد فقط. لا تتم المدفوعات على المنصة.',
  'wzRefsHint': 'أضف صورًا أو مخططات أو روابط توضح ما يعجبك. اختياري.',
  'wzUploadFiles': 'رفع ملفات',
  'wzUploadHint': 'صور، PDF، ملفات Office، DWG، DXF، SKP، ZIP أو MP4، حتى 50 م.ب لكل ملف',
  'wzAddLink': 'إضافة رابط',
  'wzLinkTitle': 'عنوان الرابط',
  'wzLinkUrl': 'الرابط (https://)',
  'wzAdd': 'إضافة',
  'wzUploading': 'جارٍ الرفع والفحص…',
  'wzNoRefs': 'لا توجد مراجع بعد',
  'wzUploadsBusy': 'انتظر انتهاء الرفع.',
  'wzTooLarge': '{name}: حجم الملف أكبر من {mb} م.ب',
  'wzTypeNotAllowed': '{name}: نوع الملف غير مسموح به',
  'wzUploadFailed': '{name}: {message}',
  'wzServicesTitle': 'اختر الخدمات التي تحتاجها',
  'wzDesign': 'التصميم',
  'wzImplementation': 'التنفيذ',
  'wzRequiresDesign': 'يتطلب تصميمًا',
  'wzDesignOptional': 'التصميم اختياري',
  'wzAlreadyIn': 'مطلوبة بالفعل في المشروع',
  'wzServiceNote': 'ملاحظة لهذه الخدمة',
  'wzLinkNone': 'بدون تصميم',
  'wzLinkTo': 'ربط بخدمة تصميم في هذا المشروع',
  'wzLinkOwn': 'لدي تصميم جاهز وسأرفق ملفاته',
  'wzPickDesign': 'خدمة التصميم',
  'wzOwnFiles': 'ملفات التصميم',
  'wzOwnFilesNeeded': 'أرفق ملف تصميم واحدًا على الأقل.',
  'wzLinkRequired': 'اختر مصدر التصميم لهذه الخدمة.',
  'wzNeedOne': 'اختر خدمة واحدة على الأقل.',
  'wzWaits': 'ستنتظر هذه الخدمة حتى تعتمد التصميم النهائي.',
  'wzAttachFile': 'إرفاق ملف',
  'wzOnServer': 'محفوظة',
  'wzReviewTitle': 'المراجعة والإرسال',
  'wzReviewNext': 'ماذا بعد؟',
  'wzReviewNextBody': 'يعيّن فريق المنصة مستقلًا لكل خدمة، وسنُعلمك عند وصول التحديثات.',
  'wzSubmit': 'إرسال المشروع',
  'wzSubmitting': 'جارٍ الإرسال…',
  'wzSubmitted': 'تم إرسال المشروع',
  'wzMissing': 'بعض البيانات المطلوبة ناقصة.',
  'wzEdit': 'تعديل',
  'wzFErrRequired': 'هذا الحقل مطلوب.',
  'wzFErrRange': 'القيمة خارج النطاق المسموح.',
  'wzFErrBelowFrom': 'يجب ألا تقل عن قيمة «من».',
  'wzFErrFuture': 'يجب أن يكون التاريخ في المستقبل.',
  'wzFErrHttps': 'أدخل رابطًا صحيحًا يبدأ بـ https://',
  'wzFErrTooMany': 'عدد العناصر أكبر من المسموح.',
  'wzFErrTooLong': 'النص أطول من {max} حرفًا.',
};

const Map<String, String> projectScreenStringsEn = {
  'pjNewProject': 'New project',
  'pjFilterAll': 'All',
  'pjEmptyTitle': 'No projects yet',
  'pjEmptyBody': 'Create your first project and request the services you need.',
  'pjEmptyFilter': 'No projects with this status.',
  'pjDraftHint': 'Draft, tap to continue',
  'pjLoadMore': 'Load more',
  'pjRetry': 'Retry',
  'pjServicesCount': 'Services: {n}',
  'pjHandover': 'Hand-over',
  'stDraft': 'Draft',
  'stSubmitted': 'Submitted',
  'stWaitingForDesign': 'Waiting for design',
  'stPendingAcceptance': 'Pending acceptance',
  'stPendingClientApproval': 'Pending client approval',
  'stInProgress': 'In progress',
  'stAwaitingClient': 'Awaiting your reply',
  'stDelivered': 'Delivered',
  'stRevision': 'Revision',
  'stOnHold': 'On hold',
  'stCompleted': 'Completed',
  'stCancelled': 'Cancelled',
  'stActive': 'Active',
  'stProjectCompleted': 'Completed',
  'stProjectCancelled': 'Cancelled',
  'pjSectionDetails': 'Details',
  'pjSectionServices': 'Services',
  'pjSectionReferences': 'References',
  'pjSectionTimeline': 'Timeline',
  'pjAddService': 'Add a service',
  'pjEditDraft': 'Continue editing',
  'pjDeleteDraft': 'Delete draft',
  'pjDeleteDraftConfirm': 'Delete this draft? This cannot be undone.',
  'pjDeleted': 'Draft deleted',
  'pjNoServices': 'No services yet.',
  'pjNoReferences': 'No references.',
  'pjCity': 'City',
  'pjArea': 'Total area',
  'pjBudget': 'Budget (SAR)',
  'pjExpected': 'Expected completion',
  'pjReference': 'Reference',
  'pjNotSet': 'Not set',
  'pjSqm': '{value} m²',
  'pjLink': 'Link',
  'pjConfirm': 'Confirm',
  'pjFreelancer': 'Freelancer',
  'pjFreelancerWaiting': 'Waiting for the freelancer to accept. Their name appears after they accept.',
  'pjFreelancerNone': 'No freelancer yet. The platform team will assign one.',
  'pjRevisions': 'Revisions used: {used} of {total}',
  'pjNote': 'Your note',
  'pjLinkedTo': 'Linked to design: {name}',
  'pjLinkedDesign': 'A design service of the project',
  'pjOwnDesign': 'Your own design files',
  'pjCancelUnavailable': 'This service cannot be cancelled from here now. Please contact the platform team.',
  'pjTimelineEmpty': 'No events yet',
  'pjByYou': 'You',
  'pjByPlatform': 'Platform',
  'pjReason': 'Reason',
  'pjCancelService': 'Cancel service',
  'pjCancelTitle': 'Cancel this service?',
  'pjCancelReason': 'Reason (required)',
  'pjCancelReasonRequired': 'Please write a reason.',
  'pjCancelLinked': '{n} implementation service(s) waiting for this design will be cancelled too.',
  'pjCancelConfirm': 'Cancel service',
  'pjCancelAll': 'Cancel all',
  'pjKeep': 'Keep it',
  'pjCancelled': 'Service cancelled',
  'pjAddServiceTitle': 'Add services',
  'pjAddServiceInfo': 'Services you add are sent to the platform team at once.',
  'pjAddConfirmTitle': 'Send these services now?',
  'pjAddConfirmBody': 'They are submitted at once and cannot be edited after.',
  'pjSend': 'Send',
  'pjServicesAdded': 'Services sent',
  'pjNothingToAdd': 'Every available service is already requested in this project.',
  'wzTitleNew': 'New project',
  'wzNotDraft': 'This project was already sent and cannot be edited here.',
  'wzOpenProject': 'Open the project',
  'wzStepOf': 'Step {n} of {total}',
  'wzStepProperty': 'Property',
  'wzStepSpaces': 'Spaces',
  'wzStepNeeds': 'Needs',
  'wzStepBudget': 'Budget',
  'wzStepReferences': 'References',
  'wzStepServices': 'Services',
  'wzStepReview': 'Review',
  'wzNext': 'Next',
  'wzPrevious': 'Previous',
  'wzSaveExit': 'Save and exit',
  'wzSaving': 'Saving…',
  'wzSaved': 'Draft saved',
  'wzErrorSummary': 'Fix these before continuing:',
  'wzProjectTitle': 'Project title',
  'wzPropertyType': 'Property type',
  'wzCity': 'City',
  'wzDistrict': 'District',
  'wzAddress': 'Address',
  'wzAddressHint': 'The address is hidden from freelancers until they accept the service.',
  'wzChoose': 'Choose…',
  'wzTotalArea': 'Total area (m²)',
  'wzFloors': 'Floors',
  'wzSpaces': 'Spaces',
  'wzSpaceType': 'Space type',
  'wzCount': 'Count',
  'wzSpaceArea': 'Area (m²)',
  'wzAddSpace': 'Add space',
  'wzRemove': 'Remove',
  'wzNoSpaces': 'No spaces added. They are optional.',
  'wzRequirements': 'Requirements',
  'wzRequirementsHint': 'Describe what you want. Up to 5,000 characters.',
  'wzStyles': 'Design styles',
  'wzStyleNotes': 'Style notes',
  'wzProductNotes': 'Products you want included (notes only)',
  'wzBudgetFrom': 'Budget from (SAR)',
  'wzBudgetTo': 'Budget to (SAR)',
  'wzDate': 'Expected completion date',
  'wzPickDate': 'Pick a date',
  'wzClearDate': 'Clear date',
  'wzBudgetInfo': 'For guidance only. Payments are not made on the platform.',
  'wzRefsHint': 'Add photos, plans or links that show what you like. Optional.',
  'wzUploadFiles': 'Upload files',
  'wzUploadHint': 'Images, PDF, Office files, DWG, DXF, SKP, ZIP or MP4, up to 50 MB each',
  'wzAddLink': 'Add link',
  'wzLinkTitle': 'Link title',
  'wzLinkUrl': 'Link (https://)',
  'wzAdd': 'Add',
  'wzUploading': 'Uploading and scanning…',
  'wzNoRefs': 'No references yet',
  'wzUploadsBusy': 'Wait for the uploads to finish.',
  'wzTooLarge': '{name}: the file is larger than {mb} MB',
  'wzTypeNotAllowed': '{name}: this file type is not allowed',
  'wzUploadFailed': '{name}: {message}',
  'wzServicesTitle': 'Choose the services you need',
  'wzDesign': 'Design',
  'wzImplementation': 'Implementation',
  'wzRequiresDesign': 'Requires a design',
  'wzDesignOptional': 'Design is optional',
  'wzAlreadyIn': 'Already in this project',
  'wzServiceNote': 'Note for this service',
  'wzLinkNone': 'No design',
  'wzLinkTo': 'Link to a design service in this project',
  'wzLinkOwn': 'I have a ready design and will attach its files',
  'wzPickDesign': 'Design service',
  'wzOwnFiles': 'Design files',
  'wzOwnFilesNeeded': 'Attach at least one design file.',
  'wzLinkRequired': 'Choose how this service gets its design.',
  'wzNeedOne': 'Choose at least one service.',
  'wzWaits': 'This service will wait until you accept the final design.',
  'wzAttachFile': 'Attach a file',
  'wzOnServer': 'Saved',
  'wzReviewTitle': 'Review and submit',
  'wzReviewNext': 'What happens next',
  'wzReviewNextBody': 'The platform team assigns a freelancer to each service, and we notify you of updates.',
  'wzSubmit': 'Submit project',
  'wzSubmitting': 'Submitting…',
  'wzSubmitted': 'Project submitted',
  'wzMissing': 'Some required details are missing.',
  'wzEdit': 'Edit',
  'wzFErrRequired': 'This field is required.',
  'wzFErrRange': 'The value is outside the allowed range.',
  'wzFErrBelowFrom': 'It must not be below the "from" value.',
  'wzFErrFuture': 'The date must be in the future.',
  'wzFErrHttps': 'Enter a valid link starting with https://',
  'wzFErrTooMany': 'There are more items than allowed.',
  'wzFErrTooLong': 'The text is longer than {max} characters.',
};
