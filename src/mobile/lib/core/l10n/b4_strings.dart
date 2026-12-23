import 'package:masar_client/core/l10n/app_localizations.dart';

/// Texts of the B4 client screens (p7 M5): chat, notifications, preferences, dashboard, project list search and
/// filters. Merged into the main maps, so the AR/EN parity test covers them. Arabic labels are drafts until the
/// client approves the label table.
extension B4Strings on AppLocalizations {
  String _n(String key, Map<String, Object> values) {
    var s = text(key);
    values.forEach((k, v) => s = s.replaceFirst('{$k}', '$v'));
    return s;
  }

  // Project list: search and filters
  String get pjsSearchHint => text('pjsSearchHint');
  String get pjsSearchClear => text('pjsSearchClear');
  String get pjsFilterPast => text('pjsFilterPast');
  String get pjsFilterUnread => text('pjsFilterUnread');
  String pjsUnreadLabel(int n) => _n('pjsUnreadLabel', {'n': formatNumber(n)});

  // Messages tab
  String get msgSearchTitle => text('msgSearchTitle');
  String get msgEmpty => text('msgEmpty');
  String get msgEmptyUnread => text('msgEmptyUnread');
  String get msgNoMessagesYet => text('msgNoMessagesYet');
  String get msgUnreadOnly => text('msgUnreadOnly');

  // Chat
  String get chatEmpty => text('chatEmpty');
  String get chatInputHint => text('chatInputHint');
  String get chatSend => text('chatSend');
  String get chatAttach => text('chatAttach');
  String get chatReadOnly => text('chatReadOnly');
  String get chatHidden => text('chatHidden');
  String get chatLoadOlder => text('chatLoadOlder');
  String get chatLive => text('chatLive');
  String get chatNotLive => text('chatNotLive');
  String get chatYou => text('chatYou');
  String get chatRoleAdmin => text('chatRoleAdmin');
  String get chatRoleFreelancer => text('chatRoleFreelancer');
  String get chatRoleClient => text('chatRoleClient');
  String get chatTooLong => text('chatTooLong');
  String get chatNothingToSend => text('chatNothingToSend');
  String get chatAttachLimit => text('chatAttachLimit');
  String get chatUploading => text('chatUploading');
  String get chatRemoveAttachment => text('chatRemoveAttachment');
  String get chatSendFailed => text('chatSendFailed');
  String get chatReadOnlyError => text('chatReadOnlyError');
  String get chatFileNotAvailable => text('chatFileNotAvailable');
  String get chatOpenFailed => text('chatOpenFailed');
  String get chatUploadTooLarge => text('chatUploadTooLarge');
  String get chatUploadType => text('chatUploadType');
  String get chatUploadFailed => text('chatUploadFailed');
  String chatAttachmentsCount(int n, int max) =>
      _n('chatAttachmentsCount', {'n': formatNumber(n), 'max': formatNumber(max)});

  // Notifications
  String get ntfAll => text('ntfAll');
  String get ntfUnread => text('ntfUnread');
  String get ntfMarkAll => text('ntfMarkAll');
  String get ntfMarkAllFailed => text('ntfMarkAllFailed');
  String get ntfEmpty => text('ntfEmpty');
  String get ntfEmptyUnread => text('ntfEmptyUnread');
  String get ntfPreferences => text('ntfPreferences');
  String get ntfOpenFailed => text('ntfOpenFailed');
  String ntfUnreadLabel(int n) => _n('ntfUnreadLabel', {'n': formatNumber(n)});

  // Notification preferences
  String get prefTitle => text('prefTitle');
  String get prefIntro => text('prefIntro');
  String get prefChat => text('prefChat');
  String get prefChatHint => text('prefChatHint');
  String get prefReminders => text('prefReminders');
  String get prefRemindersHint => text('prefRemindersHint');
  String get prefWorkflow => text('prefWorkflow');
  String get prefWorkflowHint => text('prefWorkflowHint');
  String get prefLocked => text('prefLocked');
  String get prefSaveFailed => text('prefSaveFailed');
  String get prefPushNote => text('prefPushNote');

  // Dashboard (Home tab)
  String get dashActiveProjects => text('dashActiveProjects');
  String get dashInProgress => text('dashInProgress');
  String get dashCompleted => text('dashCompleted');
  String get dashUnreadMessages => text('dashUnreadMessages');
  String get dashNeedsAction => text('dashNeedsAction');
  String get dashDrafts => text('dashDrafts');
  String get dashToRate => text('dashToRate');
  String get dashLoadFailed => text('dashLoadFailed');
  String dashDraftSteps(int n) => _n('dashDraftSteps', {'n': formatNumber(n)});
}

const Map<String, String> b4StringsAr = {
  'pjsSearchHint': 'ابحث بالاسم أو الرقم المرجعي',
  'pjsSearchClear': 'مسح البحث',
  'pjsFilterPast': 'السابقة',
  'pjsFilterUnread': 'رسائل غير مقروءة',
  'pjsUnreadLabel': '{n} رسائل غير مقروءة',
  'msgSearchTitle': 'المحادثات',
  'msgEmpty': 'لا توجد مشاريع بعد. ستظهر هنا محادثات مشاريعك.',
  'msgEmptyUnread': 'لا توجد رسائل غير مقروءة.',
  'msgNoMessagesYet': 'لا توجد رسائل بعد',
  'msgUnreadOnly': 'غير المقروءة فقط',
  'chatEmpty': 'لا توجد رسائل بعد. ابدأ المحادثة.',
  'chatInputHint': 'اكتب رسالة',
  'chatSend': 'إرسال',
  'chatAttach': 'إرفاق ملف',
  'chatReadOnly': 'هذه المحادثة للقراءة فقط.',
  'chatHidden': 'تم إخفاء هذه الرسالة من فريق المنصة.',
  'chatLoadOlder': 'تحميل رسائل أقدم',
  'chatLive': 'مباشر',
  'chatNotLive': 'غير مباشر: اسحب للتحديث',
  'chatYou': 'أنت',
  'chatRoleAdmin': 'فريق المنصة',
  'chatRoleFreelancer': 'المختص',
  'chatRoleClient': 'العميل',
  'chatTooLong': 'الرسالة أطول من 4000 حرف.',
  'chatNothingToSend': 'اكتب رسالة أو أرفق ملفًا.',
  'chatAttachLimit': 'يمكنك إرفاق 10 ملفات كحد أقصى في الرسالة الواحدة.',
  'chatUploading': 'جارٍ رفع الملف…',
  'chatRemoveAttachment': 'إزالة المرفق',
  'chatSendFailed': 'تعذّر إرسال الرسالة. حاول مرة أخرى.',
  'chatReadOnlyError': 'لم يعد بإمكانك إرسال رسائل في هذه المحادثة.',
  'chatFileNotAvailable': 'أحد المرفقات غير جاهز أو تم رفضه. أزله وحاول مرة أخرى.',
  'chatOpenFailed': 'تعذّر فتح الملف.',
  'chatUploadTooLarge': 'الملف أكبر من الحد المسموح (50 ميغابايت).',
  'chatUploadType': 'نوع الملف غير مسموح.',
  'chatUploadFailed': 'تعذّر رفع الملف.',
  'chatAttachmentsCount': '{n} من {max} مرفقات',
  'ntfAll': 'الكل',
  'ntfUnread': 'غير المقروءة',
  'ntfMarkAll': 'تحديد الكل كمقروء',
  'ntfMarkAllFailed': 'تعذّر تحديث الإشعارات. حاول مرة أخرى.',
  'ntfEmpty': 'لا توجد إشعارات بعد.',
  'ntfEmptyUnread': 'لا توجد إشعارات غير مقروءة.',
  'ntfPreferences': 'تفضيلات الإشعارات',
  'ntfOpenFailed': 'العنصر لم يعد متاحًا.',
  'ntfUnreadLabel': '{n} إشعارات غير مقروءة',
  'prefTitle': 'تفضيلات الإشعارات',
  'prefIntro': 'اختر الإشعارات التي تصلك عبر البريد الإلكتروني.',
  'prefChat': 'رسائل المحادثة',
  'prefChatHint': 'ملخص بالبريد عند وصول رسائل جديدة.',
  'prefReminders': 'التذكيرات',
  'prefRemindersHint': 'تذكيرات بالإجراءات المنتظرة منك.',
  'prefWorkflow': 'تحديثات المشروع والخدمات',
  'prefWorkflowHint': 'تُرسل دائمًا ولا يمكن إيقافها: التسليم، والمراجعات، والموافقات، وتغيّر الحالة.',
  'prefLocked': 'مفعّل دائمًا',
  'prefSaveFailed': 'تعذّر حفظ التفضيل. أعدنا الإعداد السابق.',
  'prefPushNote': 'الإشعارات على الهاتف تتبع إعدادات جهازك.',
  'dashActiveProjects': 'مشاريع نشطة',
  'dashInProgress': 'خدمات قيد التنفيذ',
  'dashCompleted': 'خدمات مكتملة',
  'dashUnreadMessages': 'رسائل غير مقروءة',
  'dashNeedsAction': 'بانتظار إجراء منك',
  'dashDrafts': 'مسودات',
  'dashToRate': 'بانتظار تقييمك',
  'dashLoadFailed': 'تعذّر تحميل الملخص.',
  'dashDraftSteps': 'أُنجزت {n} خطوات',
};

const Map<String, String> b4StringsEn = {
  'pjsSearchHint': 'Search by name or reference',
  'pjsSearchClear': 'Clear search',
  'pjsFilterPast': 'Past',
  'pjsFilterUnread': 'Unread messages',
  'pjsUnreadLabel': '{n} unread messages',
  'msgSearchTitle': 'Conversations',
  'msgEmpty': 'No projects yet. The chats of your projects will appear here.',
  'msgEmptyUnread': 'No unread messages.',
  'msgNoMessagesYet': 'No messages yet',
  'msgUnreadOnly': 'Unread only',
  'chatEmpty': 'No messages yet. Start the conversation.',
  'chatInputHint': 'Write a message',
  'chatSend': 'Send',
  'chatAttach': 'Attach a file',
  'chatReadOnly': 'This chat is read-only.',
  'chatHidden': 'This message was hidden by the platform team.',
  'chatLoadOlder': 'Load older messages',
  'chatLive': 'Live',
  'chatNotLive': 'Not live: pull to refresh',
  'chatYou': 'You',
  'chatRoleAdmin': 'Platform team',
  'chatRoleFreelancer': 'Specialist',
  'chatRoleClient': 'Client',
  'chatTooLong': 'The message is longer than 4000 characters.',
  'chatNothingToSend': 'Write a message or attach a file.',
  'chatAttachLimit': 'You can attach up to 10 files to one message.',
  'chatUploading': 'Uploading the file…',
  'chatRemoveAttachment': 'Remove attachment',
  'chatSendFailed': 'The message was not sent. Try again.',
  'chatReadOnlyError': 'You can no longer send messages in this chat.',
  'chatFileNotAvailable': 'An attachment is not ready or was rejected. Remove it and try again.',
  'chatOpenFailed': 'The file could not be opened.',
  'chatUploadTooLarge': 'The file is larger than the allowed 50 MB.',
  'chatUploadType': 'This file type is not allowed.',
  'chatUploadFailed': 'The file could not be uploaded.',
  'chatAttachmentsCount': '{n} of {max} attachments',
  'ntfAll': 'All',
  'ntfUnread': 'Unread',
  'ntfMarkAll': 'Mark all as read',
  'ntfMarkAllFailed': 'Notifications could not be updated. Try again.',
  'ntfEmpty': 'No notifications yet.',
  'ntfEmptyUnread': 'No unread notifications.',
  'ntfPreferences': 'Notification preferences',
  'ntfOpenFailed': 'This item is no longer available.',
  'ntfUnreadLabel': '{n} unread notifications',
  'prefTitle': 'Notification preferences',
  'prefIntro': 'Choose which notifications reach you by email.',
  'prefChat': 'Chat messages',
  'prefChatHint': 'An email summary when new messages arrive.',
  'prefReminders': 'Reminders',
  'prefRemindersHint': 'Reminders about actions waiting for you.',
  'prefWorkflow': 'Project and service updates',
  'prefWorkflowHint': 'Always sent and cannot be turned off: deliveries, reviews, approvals and status changes.',
  'prefLocked': 'Always on',
  'prefSaveFailed': 'The preference was not saved. The previous setting is back.',
  'prefPushNote': 'Notifications on your phone follow your device settings.',
  'dashActiveProjects': 'Active projects',
  'dashInProgress': 'Services in progress',
  'dashCompleted': 'Completed services',
  'dashUnreadMessages': 'Unread messages',
  'dashNeedsAction': 'Waiting for you',
  'dashDrafts': 'Drafts',
  'dashToRate': 'To rate',
  'dashLoadFailed': 'The summary could not be loaded.',
  'dashDraftSteps': '{n} steps done',
};
