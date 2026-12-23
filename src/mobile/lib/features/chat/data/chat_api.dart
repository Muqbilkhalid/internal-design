import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';

/// Typed client of the chat endpoints (p7 M1, `docs/api/openapi.json` tag Chat). Every call throws [ApiException].
/// Sending stays REST: the hub only pushes (no send method).
class ChatApi {
  ChatApi(this._dio);

  final Dio _dio;

  /// `GET /projects/{id}/messages?before&limit`: newest first; `nextBefore` is the cursor of the older page.
  Future<ChatPage> messages(String projectId, {int? before, int limit = ChatLimits.pageSize}) => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/messages',
          queryParameters: {if (before != null) 'before': before, 'limit': limit},
        );
        return ChatPage.fromJson(response.data!);
      });

  /// `POST /projects/{id}/messages` (201): text 1-4000 characters and/or 1-10 attachments (ids of files uploaded with
  /// purpose `CHAT_ATTACHMENT`). 400 `body_or_attachment_required` / `file_not_available`, 403 `chat_read_only`.
  Future<ChatMessage> send(String projectId, {String? body, List<String> fileIds = const []}) => guardApi(() async {
        final text = body?.trim();
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/messages',
          data: {
            'body': (text == null || text.isEmpty) ? null : text,
            'fileIds': fileIds,
          },
        );
        return ChatMessage.fromJson(response.data!);
      });

  /// `POST /projects/{id}/messages/read` with `{messageId}` (null = latest). The marker only moves forward.
  Future<ChatUnread> markRead(String projectId, {String? messageId}) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/messages/read',
          data: {'messageId': messageId},
        );
        return ChatUnread.fromJson(response.data!);
      });

  /// `GET /chats/unread`: the chats with unread messages and the total (tab badge).
  Future<MyChatsUnread> unread() => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/chats/unread');
        return MyChatsUnread.fromJson(response.data!);
      });
}
