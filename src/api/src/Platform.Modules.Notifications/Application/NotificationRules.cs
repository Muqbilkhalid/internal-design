namespace Platform.Modules.Notifications.Application;

/// <summary>Who an event is for. The dispatcher turns an audience into users from the event's ids (never from names).</summary>
public enum Audience
{
    /// <summary>The owner of the project.</summary>
    Client,

    /// <summary>The freelancer the service is offered to or assigned to (after the change, else before it).</summary>
    Freelancer,

    /// <summary>The freelancer the service had before a reassignment (N-18).</summary>
    PreviousFreelancer,

    /// <summary>All active admins.</summary>
    Admins,

    /// <summary>Everyone in the project chat except admins: the client and the freelancers with a service of the project (N-19).</summary>
    Participants,

    /// <summary>The one user named in the event (N-22).</summary>
    TheUser,
}

[Flags]
public enum Channels
{
    None = 0,
    InApp = 1,
    Email = 2,
    Push = 4,
}

public sealed record Rule(Audience Audience, Channels Channels);

/// <summary>
/// SRS §7 as data: event (and variant) → audience → channels. Push is for clients only; the dispatcher drops it for anybody else.
/// Variant = the transition code (T-xx) for workflow events, or the reminder kind (OFFER_48H, CLIENT_3D) for N-21.
/// </summary>
public static class NotificationRules
{
    public const string CategoryChat = "CHAT_MESSAGES";
    public const string CategoryReminders = "REMINDERS";

    private const Channels IA = Channels.InApp;
    private const Channels EM = Channels.Email;
    private const Channels PU = Channels.Push;

    /// <summary>N-01..N-22 (N-20 was removed in SRS v1.0).</summary>
    public static readonly IReadOnlyList<string> EventCodes =
        Enumerable.Range(1, 22).Where(n => n != 20).Select(n => $"N-{n:00}").ToArray();

    public static IReadOnlyList<Rule> For(string eventCode, string? variant = null) => eventCode switch
    {
        "N-01" => [new(Audience.Admins, IA | EM)],
        "N-02" => [new(Audience.Freelancer, IA | EM)],   // the client is not told (DA-05)
        "N-03" => [new(Audience.Client, IA | EM | PU), new(Audience.Admins, IA)],
        "N-04" => [new(Audience.Admins, IA | EM)],   // never the client
        "N-05" => [new(Audience.Freelancer, IA | EM), new(Audience.Admins, IA)],
        "N-06" => [new(Audience.Client, IA | EM | PU)],
        "N-07" => [new(Audience.Freelancer, IA | EM), new(Audience.Admins, variant == "T-10" ? IA | EM : IA)],
        "N-08" => [new(Audience.Admins, IA | EM)],
        "N-09" => [new(Audience.Client, IA | EM | PU)],
        "N-10" => [new(Audience.Freelancer, IA | EM)],
        "N-11" => [new(Audience.Client, IA | EM | PU)],
        "N-12" => [new(Audience.Freelancer, IA | EM), new(Audience.Admins, IA)],
        "N-13" => [new(Audience.Client, IA), new(Audience.Admins, IA)],
        "N-14" => [new(Audience.Client, IA | PU), new(Audience.Freelancer, IA | EM)],
        "N-15" => [new(Audience.Client, IA | EM | PU), new(Audience.Freelancer, IA | EM), new(Audience.Admins, IA)],
        "N-16" => [new(Audience.Client, IA | EM | PU), new(Audience.Freelancer, IA | EM)],
        "N-17" => [new(Audience.Client, IA | EM | PU), new(Audience.Freelancer, IA | EM), new(Audience.Admins, IA)],
        "N-18" => [new(Audience.PreviousFreelancer, IA | EM), new(Audience.Client, IA | PU)],
        "N-19" => [new(Audience.Participants, IA | PU)],   // the email digest after 30 minutes is a job (t4)
        "N-21" => variant == "OFFER_48H"
            ? [new(Audience.Freelancer, IA | EM), new(Audience.Admins, IA)]
            : [new(Audience.Client, IA | EM | PU), new(Audience.Admins, IA)],
        "N-22" => [new(Audience.TheUser, EM)],   // an OTP goes by SMS through ISmsSender, outside the inbox
        _ => [],
    };

    /// <summary>The preference category of an event, or null for workflow events that cannot be turned off (FR-59).</summary>
    public static string? CategoryOf(string eventCode) => eventCode switch
    {
        "N-19" => CategoryChat,
        "N-21" => CategoryReminders,
        _ => null,
    };

    public static readonly IReadOnlyList<string> Categories = [CategoryChat, CategoryReminders];
}

/// <summary>
/// Drafts of the in-app, email and push texts (AR/EN), picked by the recipient's language. <c>{ref}</c> is the service or project
/// reference, <c>{name}</c> the freelancer's name (N-03 only). The client approves the Arabic wording (SRS §12).
/// </summary>
public static class NotificationTemplates
{
    public sealed record Text(string TitleEn, string BodyEn, string TitleAr, string BodyAr);

    private static readonly Dictionary<string, Text> Texts = new()
    {
        ["N-01"] = new("New project submitted", "Project {ref} was submitted and needs assignment.", "مشروع جديد", "تم إرسال المشروع {ref} ويحتاج إلى إسناد."),
        ["N-02"] = new("New service offered to you", "Service {ref} is offered to you. Please accept or decline.", "عرض خدمة جديد", "تم عرض الخدمة {ref} عليك. يرجى القبول أو الرفض."),
        ["N-03"] = new("Freelancer accepted", "{name} accepted service {ref}.", "تم قبول الخدمة", "قبل {name} الخدمة {ref}."),
        ["N-03.admin"] = new("Freelancer accepted", "A freelancer accepted service {ref}.", "تم قبول الخدمة", "قبل مستقل الخدمة {ref}."),
        ["N-04"] = new("Freelancer declined", "A freelancer declined service {ref}. It is back in the queue.", "تم رفض العرض", "رفض مستقل الخدمة {ref} وعادت إلى قائمة الإسناد."),
        ["N-05"] = new("Implementation offered to you", "You are offered the implementation {ref} after your design. Please accept or decline.", "عرض تنفيذ", "عُرض عليك تنفيذ الخدمة {ref} بعد التصميم. يرجى القبول أو الرفض."),
        ["N-06"] = new("Approve your implementer", "A freelancer accepted to implement {ref}. Your approval is needed.", "مطلوب موافقتك", "وافق مستقل على تنفيذ الخدمة {ref}. نحتاج إلى موافقتك."),
        ["N-07"] = new("Implementer approved", "The client approved you for service {ref}.", "تمت الموافقة على التنفيذ", "وافق العميل عليك لتنفيذ الخدمة {ref}."),
        ["N-07.T-10"] = new("Implementer declined", "The client did not approve the implementer for service {ref}.", "رفض العميل المنفذ", "لم يوافق العميل على المنفذ للخدمة {ref}."),
        ["N-08"] = new("Implementation needs assignment", "The design is complete; implementation {ref} waits for assignment.", "تنفيذ بانتظار الإسناد", "اكتمل التصميم والتنفيذ {ref} بانتظار الإسناد."),
        ["N-09"] = new("Information requested", "Your freelancer asked a question on service {ref}.", "طلب معلومات", "طلب المستقل معلومات بخصوص الخدمة {ref}."),
        ["N-10"] = new("The client replied", "The client replied on service {ref}.", "ردّ العميل", "ردّ العميل على الخدمة {ref}."),
        ["N-11"] = new("Delivery ready for review", "A delivery of service {ref} is ready for your review.", "تسليم جاهز للمراجعة", "تسليم الخدمة {ref} جاهز لمراجعتك."),
        ["N-12"] = new("Revision requested", "The client requested changes on service {ref}.", "طلب تعديل", "طلب العميل تعديلات على الخدمة {ref}."),
        ["N-13"] = new("Revision limit reached", "Service {ref} used all its revision rounds.", "استُنفدت جولات التعديل", "استُنفدت جولات التعديل للخدمة {ref}."),
        ["N-14"] = new("Extra revisions granted", "Extra revision rounds were granted for service {ref}.", "جولات تعديل إضافية", "تمت إضافة جولات تعديل للخدمة {ref}."),
        ["N-15"] = new("Service completed", "Service {ref} is completed. The client can now rate the work.", "اكتملت الخدمة", "اكتملت الخدمة {ref}. يمكن للعميل تقييم العمل."),
        ["N-15.client"] = new("Service completed", "Service {ref} is completed. Please rate the freelancer.", "اكتملت الخدمة", "اكتملت الخدمة {ref}. يرجى تقييم المستقل."),
        ["N-16.T-17"] = new("Service on hold", "Service {ref} was put on hold.", "الخدمة معلّقة", "تم تعليق الخدمة {ref}."),
        ["N-16.T-18"] = new("Service resumed", "Service {ref} was resumed.", "استئناف الخدمة", "تم استئناف الخدمة {ref}."),
        ["N-17"] = new("Service cancelled", "Service {ref} was cancelled.", "تم إلغاء الخدمة", "تم إلغاء الخدمة {ref}."),
        ["N-18"] = new("Service reassigned", "Service {ref} was assigned to another freelancer.", "تغيير المستقل", "تم إسناد الخدمة {ref} إلى مستقل آخر."),
        ["N-18.client"] = new("Freelancer changed", "The freelancer of service {ref} changed. You will be told when the new one accepts.", "تغيير المستقل", "تغيّر المستقل المسؤول عن الخدمة {ref}. سنخبرك عند قبول المستقل الجديد."),
        ["N-19"] = new("New message", "You have a new message in project {ref}.", "رسالة جديدة", "لديك رسالة جديدة في المشروع {ref}."),
        ["N-21.OFFER_48H"] = new("Offer waiting for an answer", "Service {ref} has waited for an answer for more than 48 hours.", "عرض بانتظار الرد", "الخدمة {ref} بانتظار الرد منذ أكثر من 48 ساعة."),
        ["N-21.CLIENT_3D"] = new("Action needed", "Service {ref} has waited for your action for 3 days.", "إجراء مطلوب", "الخدمة {ref} بانتظار إجرائك منذ 3 أيام."),
        ["N-22"] = new("Account notice", "There is an update on your account.", "إشعار الحساب", "هناك تحديث على حسابك."),
    };

    /// <summary>Finds the text for an event: <c>N-xx.{variant}</c>, then <c>N-xx.{audienceKey}</c>, then <c>N-xx</c>.</summary>
    public static Text Find(string eventCode, string? variant, string? audienceKey)
    {
        foreach (var key in new[] { variant is null ? null : $"{eventCode}.{variant}", audienceKey is null ? null : $"{eventCode}.{audienceKey}", eventCode })
        {
            if (key is not null && Texts.TryGetValue(key, out var text))
            {
                return text;
            }
        }

        return new Text(eventCode, eventCode, eventCode, eventCode);
    }

    public static (string Title, string Body) Render(Text text, string language, string reference, string? name)
    {
        var ar = string.Equals(language, "AR", StringComparison.OrdinalIgnoreCase);
        var deleted = ar ? "مستخدم محذوف" : "Deleted user";
        string Fill(string s) => s.Replace("{ref}", reference, StringComparison.Ordinal).Replace("{name}", name ?? deleted, StringComparison.Ordinal);
        return ar ? (Fill(text.TitleAr), Fill(text.BodyAr)) : (Fill(text.TitleEn), Fill(text.BodyEn));
    }
}
