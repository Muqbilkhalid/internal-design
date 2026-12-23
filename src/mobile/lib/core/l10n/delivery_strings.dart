import 'package:masar_client/core/l10n/app_localizations.dart';

/// Texts of the B3 client screens (p6 M4): questions, deliveries, review, hand-over approval and rating. Merged into
/// the main maps, so the AR/EN parity test covers them. Arabic labels are drafts until the client approves the table.
extension DeliveryStrings on AppLocalizations {
  String _n(String key, Map<String, Object> values) {
    var s = text(key);
    values.forEach((k, v) => s = s.replaceFirst('{$k}', '$v'));
    return s;
  }

  // Questions (T-11 / T-12)
  String get dlQuestionsTitle => text('dlQuestionsTitle');
  String get dlQuestionWaiting => text('dlQuestionWaiting');
  String get dlAnswerLabel => text('dlAnswerLabel');
  String get dlSendAnswer => text('dlSendAnswer');
  String get dlAnswerInvalid => text('dlAnswerInvalid');
  String get dlAnswerSent => text('dlAnswerSent');
  String get dlYourAnswer => text('dlYourAnswer');

  // Deliveries
  String get dlDeliveriesTitle => text('dlDeliveriesTitle');
  String get dlSiteHandoverTitle => text('dlSiteHandoverTitle');
  String get dlNoDeliveries => text('dlNoDeliveries');
  String dlRound(int n) => _n('dlRound', {'n': n});
  String dlRoundStatus(String status) => switch (status) {
        'DELIVERED' => text('dlRoundDelivered'),
        'REVISION_REQUESTED' => text('dlRoundRevision'),
        'ACCEPTED' => text('dlRoundAccepted'),
        _ => status,
      };
  String get dlRoundNote => text('dlRoundNote');
  String get dlYourChangeRequest => text('dlYourChangeRequest');
  String get dlOpenItem => text('dlOpenItem');
  String get dlLinkItem => text('dlLinkItem');
  String get dlOpenFailed => text('dlOpenFailed');

  // Review (T-14 / T-16)
  String dlRevisionsLeft(int left, int total) => _n('dlRevisionsLeft', {'left': left, 'total': total});
  String get dlRevisionLimit => text('dlRevisionLimit');
  String get dlAcceptDelivery => text('dlAcceptDelivery');
  String get dlAcceptSite => text('dlAcceptSite');
  String get dlAcceptTitle => text('dlAcceptTitle');
  String get dlAcceptBody => text('dlAcceptBody');
  String get dlAcceptConfirm => text('dlAcceptConfirm');
  String get dlAccepted => text('dlAccepted');
  String get dlRequestRevision => text('dlRequestRevision');
  String get dlRevisionTitle => text('dlRevisionTitle');
  String get dlRevisionReason => text('dlRevisionReason');
  String get dlReasonInvalid => text('dlReasonInvalid');
  String get dlRevisionSend => text('dlRevisionSend');
  String get dlRevisionSent => text('dlRevisionSent');
  String get dlClose => text('dlClose');

  // Hand-over (T-09 / T-10)
  String get dlHandoverReview => text('dlHandoverReview');
  String get dlHandoverTitle => text('dlHandoverTitle');
  String get dlHandoverIntro => text('dlHandoverIntro');
  String get dlHandoverNone => text('dlHandoverNone');
  String get dlApprove => text('dlApprove');
  String get dlDecline => text('dlDecline');
  String get dlDeclineReason => text('dlDeclineReason');
  String get dlSubmitChoices => text('dlSubmitChoices');
  String get dlApproveAll => text('dlApproveAll');
  String get dlChooseEach => text('dlChooseEach');
  String get dlChosenApprove => text('dlChosenApprove');
  String get dlChosenDecline => text('dlChosenDecline');
  String get dlHandoverApproved => text('dlHandoverApproved');
  String get dlHandoverDeclined => text('dlHandoverDeclined');
  String get dlHandoverFailed => text('dlHandoverFailed');
  String dlBatchSummary(int done, int failed) => _n('dlBatchSummary', {'done': done, 'failed': failed});

  // Rating
  String get dlRateTitle => text('dlRateTitle');
  String get dlRateIntro => text('dlRateIntro');
  String dlStars(int n) => _n('dlStars', {'n': n});
  String get dlStarsRequired => text('dlStarsRequired');
  String get dlComment => text('dlComment');
  String get dlCommentInvalid => text('dlCommentInvalid');
  String get dlRateSubmit => text('dlRateSubmit');
  String get dlRated => text('dlRated');
  String get dlRatedThanks => text('dlRatedThanks');

  // Errors (B3 Problem Details codes)
  String get errRevisionLimit => text('errRevisionLimit');
  String get errAlreadyRated => text('errAlreadyRated');
  String get errApprovalNotPending => text('errApprovalNotPending');
  String get errNotDelivered => text('errNotDelivered');
  String get errNotAwaitingClient => text('errNotAwaitingClient');
  String get errNotCompleted => text('errNotCompleted');
}

const Map<String, String> deliveryStringsAr = {
  'dlQuestionsTitle': 'أسئلة المختص',
  'dlQuestionWaiting': 'ينتظر المختص إجابتك ليتابع العمل.',
  'dlAnswerLabel': 'إجابتك',
  'dlSendAnswer': 'إرسال الإجابة',
  'dlAnswerInvalid': 'اكتب إجابة من 1 إلى 5000 حرف.',
  'dlAnswerSent': 'تم إرسال إجابتك.',
  'dlYourAnswer': 'إجابتك',
  'dlDeliveriesTitle': 'التسليمات',
  'dlSiteHandoverTitle': 'تسليم الموقع',
  'dlNoDeliveries': 'لم يتم تسليم شيء بعد.',
  'dlRound': 'الدفعة {n}',
  'dlRoundDelivered': 'بانتظار مراجعتك',
  'dlRoundRevision': 'طُلبت تعديلات',
  'dlRoundAccepted': 'تم القبول',
  'dlRoundNote': 'ملاحظة المختص',
  'dlYourChangeRequest': 'طلب التعديل',
  'dlOpenItem': 'فتح',
  'dlLinkItem': 'رابط',
  'dlOpenFailed': 'تعذّر فتح الملف أو الرابط.',
  'dlRevisionsLeft': 'التعديلات المتبقية: {left} من {total}',
  'dlRevisionLimit': 'لا توجد تعديلات متبقية. يمكنك قبول التسليم أو التواصل مع فريق المنصة.',
  'dlAcceptDelivery': 'قبول التسليم',
  'dlAcceptSite': 'قبول تسليم الموقع',
  'dlAcceptTitle': 'قبول هذا التسليم؟',
  'dlAcceptBody': 'بعد القبول لا يمكن طلب تعديلات على هذا التسليم.',
  'dlAcceptConfirm': 'نعم، أقبل',
  'dlAccepted': 'تم قبول التسليم.',
  'dlRequestRevision': 'طلب تعديلات',
  'dlRevisionTitle': 'ما التعديلات المطلوبة؟',
  'dlRevisionReason': 'اشرح ما تريد تغييره',
  'dlReasonInvalid': 'اكتب من 10 إلى 1000 حرف.',
  'dlRevisionSend': 'إرسال طلب التعديل',
  'dlRevisionSent': 'تم إرسال طلب التعديل.',
  'dlClose': 'إغلاق',
  'dlHandoverReview': 'مراجعة الاستكمال',
  'dlHandoverTitle': 'الموافقة على الاستكمال',
  'dlHandoverIntro': 'أنهى المختص التصميم ويعرض تنفيذه. اختر لكل خدمة الموافقة أو الرفض.',
  'dlHandoverNone': 'لا توجد خدمات بانتظار موافقتك.',
  'dlApprove': 'موافقة',
  'dlDecline': 'رفض',
  'dlDeclineReason': 'سبب الرفض',
  'dlSubmitChoices': 'إرسال القرارات',
  'dlApproveAll': 'موافقة على الكل',
  'dlChooseEach': 'اختر قرارًا لكل خدمة، واكتب سبب كل رفض (10 إلى 1000 حرف).',
  'dlChosenApprove': 'موافقة',
  'dlChosenDecline': 'رفض',
  'dlHandoverApproved': 'تمت الموافقة على الاستكمال.',
  'dlHandoverDeclined': 'تم رفض الاستكمال.',
  'dlHandoverFailed': 'تعذّر تنفيذ القرار.',
  'dlBatchSummary': 'تم تنفيذ {done}، وتعذّر {failed}.',
  'dlRateTitle': 'قيّم المختص',
  'dlRateIntro': 'تقييمك يساعدنا على تحسين الخدمة. يراه فريق المنصة فقط.',
  'dlStars': '{n} من 5 نجوم',
  'dlStarsRequired': 'اختر من 1 إلى 5 نجوم.',
  'dlComment': 'تعليق (اختياري)',
  'dlCommentInvalid': 'التعليق أطول من 2000 حرف.',
  'dlRateSubmit': 'إرسال التقييم',
  'dlRated': 'تم تقييم هذه الخدمة',
  'dlRatedThanks': 'شكرًا لتقييمك.',
  'errRevisionLimit': 'استُخدمت كل التعديلات المتاحة. تواصل مع فريق المنصة لإضافة المزيد.',
  'errAlreadyRated': 'قيّمت هذه الخدمة من قبل.',
  'errApprovalNotPending': 'لم تعد هذه الخدمة بانتظار موافقتك. حدّث الصفحة.',
  'errNotDelivered': 'لا يوجد تسليم بانتظار مراجعتك الآن. حدّث الصفحة.',
  'errNotAwaitingClient': 'لم يعد المختص بانتظار إجابتك. حدّث الصفحة.',
  'errNotCompleted': 'يمكن التقييم بعد اكتمال الخدمة فقط.',
};

const Map<String, String> deliveryStringsEn = {
  'dlQuestionsTitle': 'Questions from your freelancer',
  'dlQuestionWaiting': 'Your freelancer is waiting for your answer to continue.',
  'dlAnswerLabel': 'Your answer',
  'dlSendAnswer': 'Send answer',
  'dlAnswerInvalid': 'Write an answer of 1 to 5000 characters.',
  'dlAnswerSent': 'Your answer was sent.',
  'dlYourAnswer': 'Your answer',
  'dlDeliveriesTitle': 'Deliveries',
  'dlSiteHandoverTitle': 'Site hand-over',
  'dlNoDeliveries': 'Nothing has been delivered yet.',
  'dlRound': 'Round {n}',
  'dlRoundDelivered': 'Waiting for your review',
  'dlRoundRevision': 'Changes requested',
  'dlRoundAccepted': 'Accepted',
  'dlRoundNote': "Freelancer's note",
  'dlYourChangeRequest': 'Your change request',
  'dlOpenItem': 'Open',
  'dlLinkItem': 'Link',
  'dlOpenFailed': "Couldn't open the file or link.",
  'dlRevisionsLeft': 'Revisions left: {left} of {total}',
  'dlRevisionLimit': 'No revisions left. You can accept the delivery or contact the platform team.',
  'dlAcceptDelivery': 'Accept delivery',
  'dlAcceptSite': 'Accept site hand-over',
  'dlAcceptTitle': 'Accept this delivery?',
  'dlAcceptBody': 'After you accept, you cannot ask for changes to this delivery.',
  'dlAcceptConfirm': 'Yes, accept',
  'dlAccepted': 'Delivery accepted.',
  'dlRequestRevision': 'Ask for changes',
  'dlRevisionTitle': 'What should change?',
  'dlRevisionReason': 'Describe what you want changed',
  'dlReasonInvalid': 'Write between 10 and 1000 characters.',
  'dlRevisionSend': 'Send change request',
  'dlRevisionSent': 'Change request sent.',
  'dlClose': 'Close',
  'dlHandoverReview': 'Review hand-over',
  'dlHandoverTitle': 'Approve hand-over',
  'dlHandoverIntro': 'The designer finished the design and is offered the implementation. Approve or decline each service.',
  'dlHandoverNone': 'No services are waiting for your approval.',
  'dlApprove': 'Approve',
  'dlDecline': 'Decline',
  'dlDeclineReason': 'Reason for declining',
  'dlSubmitChoices': 'Submit decisions',
  'dlApproveAll': 'Approve all',
  'dlChooseEach': 'Choose a decision for each service and write a reason for each decline (10 to 1000 characters).',
  'dlChosenApprove': 'Approve',
  'dlChosenDecline': 'Decline',
  'dlHandoverApproved': 'Hand-over approved.',
  'dlHandoverDeclined': 'Hand-over declined.',
  'dlHandoverFailed': "Couldn't apply the decision.",
  'dlBatchSummary': '{done} done, {failed} failed.',
  'dlRateTitle': 'Rate your freelancer',
  'dlRateIntro': 'Your rating helps us improve. Only the platform team sees it.',
  'dlStars': '{n} of 5 stars',
  'dlStarsRequired': 'Choose 1 to 5 stars.',
  'dlComment': 'Comment (optional)',
  'dlCommentInvalid': 'The comment is longer than 2000 characters.',
  'dlRateSubmit': 'Send rating',
  'dlRated': 'You rated this service',
  'dlRatedThanks': 'Thank you for your rating.',
  'errRevisionLimit': 'All revisions are used. Contact the platform team to add more.',
  'errAlreadyRated': 'You already rated this service.',
  'errApprovalNotPending': 'This service is no longer waiting for your approval. Refresh the page.',
  'errNotDelivered': 'No delivery is waiting for your review now. Refresh the page.',
  'errNotAwaitingClient': 'Your freelancer is no longer waiting for an answer. Refresh the page.',
  'errNotCompleted': 'You can rate a service once it is completed.',
};
