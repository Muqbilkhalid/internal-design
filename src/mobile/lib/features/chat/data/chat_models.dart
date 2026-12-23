/// Typed models of the p7 chat contract (`docs/api/openapi.json`: `ChatMessageDto`, `ChatAttachmentDto`, `ChatPageDto`,
/// `MyChatsUnreadDto`, `ChatUnreadDto`). Parsing accepts numbers as JSON numbers or strings (the API serializer may
/// send either).
library;

int? _int(Object? v) {
  if (v == null) return null;
  if (v is num) return v.toInt();
  return int.tryParse(v.toString());
}

DateTime? _date(Object? v) => v == null ? null : DateTime.tryParse(v.toString());

List<T> _list<T>(Object? raw, T Function(Map<String, dynamic>) parse) => raw is List
    ? raw.whereType<Map<String, dynamic>>().map(parse).toList(growable: false)
    : const [];

/// `purpose` of `POST /files` for a chat attachment (p7 M1: send the returned ids in `fileIds`).
abstract final class ChatPurposes {
  static const String chatAttachment = 'CHAT_ATTACHMENT';
}

/// `ChatMessageDto.senderRole`.
abstract final class ChatRoles {
  static const String client = 'CLIENT';
  static const String freelancer = 'FREELANCER';
  static const String admin = 'ADMIN';
}

/// Server limits (p7 M1): text 1-4000 characters, at most 10 attachments per message.
abstract final class ChatLimits {
  static const int maxBodyLength = 4000;
  static const int maxAttachments = 10;
  static const int pageSize = 30;
}

/// `ChatAttachmentDto`.
class ChatAttachment {
  const ChatAttachment({required this.fileId, required this.name, required this.contentType, required this.sizeBytes});

  factory ChatAttachment.fromJson(Map<String, dynamic> json) => ChatAttachment(
        fileId: json['fileId'] as String,
        name: (json['name'] as String?) ?? '',
        contentType: (json['contentType'] as String?) ?? '',
        sizeBytes: _int(json['sizeBytes']) ?? 0,
      );

  final String fileId;
  final String name;
  final String contentType;
  final int sizeBytes;
}

/// `ChatMessageDto`. A hidden message has no text and no attachments for a client (`isHidden`).
class ChatMessage {
  const ChatMessage({
    required this.id,
    required this.seq,
    this.projectId,
    required this.senderId,
    required this.senderName,
    required this.senderRole,
    required this.body,
    required this.attachments,
    required this.createdAt,
    required this.isHidden,
  });

  factory ChatMessage.fromJson(Map<String, dynamic> json) => ChatMessage(
        id: json['id'] as String,
        seq: _int(json['seq']) ?? 0,
        projectId: json['projectId'] as String?,
        senderId: (json['senderId'] as String?) ?? '',
        senderName: json['senderName'] as String?,
        senderRole: (json['senderRole'] as String?) ?? '',
        body: json['body'] as String?,
        attachments: _list(json['attachments'], ChatAttachment.fromJson),
        createdAt: _date(json['createdAt']) ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
        isHidden: json['isHidden'] == true,
      );

  final String id;

  /// Per-conversation sequence number: the order and the paging cursor.
  final int seq;

  /// Present since the p7 M7 backend (REST and hub events); null from an older server.
  final String? projectId;
  final String senderId;

  /// Null while a freelancer only holds an offer (BR-28) and for other freelancers' names (BR-27).
  final String? senderName;
  final String senderRole;
  final String? body;
  final List<ChatAttachment> attachments;
  final DateTime createdAt;
  final bool isHidden;

  bool isMine(String? userId) => userId != null && userId == senderId;
}

/// `ChatPageDto`: one page, newest first.
class ChatPage {
  const ChatPage({required this.items, required this.nextBefore, required this.unread, required this.canWrite});

  factory ChatPage.fromJson(Map<String, dynamic> json) => ChatPage(
        items: _list(json['items'], ChatMessage.fromJson),
        nextBefore: _int(json['nextBefore']),
        unread: _int(json['unread']) ?? 0,
        canWrite: json['canWrite'] != false,
      );

  final List<ChatMessage> items;

  /// Cursor (`before=<seq>`) of the next older page; null at the end.
  final int? nextBefore;
  final int unread;
  final bool canWrite;
}

/// `ChatUnreadDto` (answer of `POST /projects/{id}/messages/read`) and the `unreadChanged` hub event.
class ChatUnread {
  const ChatUnread({required this.projectId, required this.unread});

  factory ChatUnread.fromJson(Map<String, dynamic> json) =>
      ChatUnread(projectId: (json['projectId'] as String?) ?? '', unread: _int(json['unread']) ?? 0);

  final String projectId;
  final int unread;
}

/// `ChatUnreadItemDto`.
class ChatUnreadItem {
  const ChatUnreadItem({
    required this.projectId,
    required this.projectReference,
    required this.projectTitle,
    required this.unread,
    required this.lastMessageAt,
  });

  factory ChatUnreadItem.fromJson(Map<String, dynamic> json) => ChatUnreadItem(
        projectId: json['projectId'] as String,
        projectReference: (json['projectReference'] as String?) ?? '',
        projectTitle: (json['projectTitle'] as String?) ?? '',
        unread: _int(json['unread']) ?? 0,
        lastMessageAt: _date(json['lastMessageAt']),
      );

  final String projectId;
  final String projectReference;
  final String projectTitle;
  final int unread;
  final DateTime? lastMessageAt;
}

/// `MyChatsUnreadDto` (`GET /chats/unread`).
class MyChatsUnread {
  const MyChatsUnread({required this.totalUnread, required this.items});

  const MyChatsUnread.empty()
      : totalUnread = 0,
        items = const [];

  factory MyChatsUnread.fromJson(Map<String, dynamic> json) => MyChatsUnread(
        totalUnread: _int(json['totalUnread']) ?? 0,
        items: _list(json['items'], ChatUnreadItem.fromJson),
      );

  final int totalUnread;
  final List<ChatUnreadItem> items;
}
