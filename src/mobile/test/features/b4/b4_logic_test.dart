import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/format.dart';
import 'package:masar_client/core/realtime/realtime_client.dart';
import 'package:masar_client/core/router/deep_link.dart';
import 'package:masar_client/features/chat/application/chat_providers.dart';
import 'package:masar_client/features/chat/data/chat_api.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';
import 'package:masar_client/features/notifications/data/notifications_api.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';

import '../../support/test_support.dart';

class _Adapter implements HttpClientAdapter {
  _Adapter(this.status, [this.body]);
  final int status;
  final Object? body;
  final List<RequestOptions> requests = [];

  @override
  Future<ResponseBody> fetch(RequestOptions options, Stream<Uint8List>? requestStream, Future<void>? cancelFuture) async {
    requests.add(options);
    return ResponseBody.fromString(body == null ? '' : jsonEncode(body), status,
        headers: {Headers.contentTypeHeader: ['application/json']});
  }

  @override
  void close({bool force = false}) {}
}

Dio _dio(_Adapter a) => Dio(BaseOptions(baseUrl: 'http://api.test'))..httpClientAdapter = a;

void main() {
  group('chat models and merge', () {
    test('parses a message; numbers may be strings; hidden has no text', () {
      final m = ChatMessage.fromJson({...messageJson(seq: 5), 'seq': '5', 'body': null, 'isHidden': true});
      expect(m.seq, 5);
      expect(m.isHidden, isTrue);
      expect(m.isMine('u-other'), isTrue);
    });

    test('mergeMessages dedupes by id, sorts newest first and lets the newest copy win', () {
      final merged = mergeMessages(
        [testMessage(id: 'a', seq: 1), testMessage(id: 'b', seq: 2)],
        [testMessage(id: 'b', seq: 2, body: null, isHidden: true), testMessage(id: 'c', seq: 3)],
      );
      expect(merged.map((m) => m.id), ['c', 'b', 'a']);
      expect(merged[1].isHidden, isTrue);
    });

    test('ChatPage parses cursor and canWrite', () {
      final p = ChatPage.fromJson({'items': [messageJson()], 'nextBefore': '7', 'unread': 2, 'canWrite': false});
      expect(p.nextBefore, 7);
      expect(p.canWrite, isFalse);
      expect(p.unread, 2);
    });
  });

  group('chat api matches the contract', () {
    test('messages, send, read and unread use the contract paths and bodies', () async {
      final page = {'items': <Object?>[], 'nextBefore': null, 'unread': 0, 'canWrite': true};
      var a = _Adapter(200, page);
      await ChatApi(_dio(a)).messages('p1', before: 9, limit: 30);
      expect(a.requests.single.path, '/api/v1/projects/p1/messages');
      expect(a.requests.single.queryParameters, {'before': 9, 'limit': 30});

      a = _Adapter(201, messageJson());
      await ChatApi(_dio(a)).send('p1', body: '  hi ', fileIds: ['f1']);
      expect(a.requests.single.method, 'POST');
      expect(a.requests.single.data, {'body': 'hi', 'fileIds': ['f1']});

      a = _Adapter(200, {'projectId': 'p1', 'lastReadSeq': 3, 'unread': 0});
      await ChatApi(_dio(a)).markRead('p1', messageId: 'm1');
      expect(a.requests.single.path, '/api/v1/projects/p1/messages/read');
      expect(a.requests.single.data, {'messageId': 'm1'});

      a = _Adapter(200, {'totalUnread': 2, 'items': <Object?>[]});
      expect((await ChatApi(_dio(a)).unread()).totalUnread, 2);
      expect(a.requests.single.path, '/api/v1/chats/unread');
    });

    test('hub names are the ones of the server and the web', () {
      expect(HubEvents.messageCreated, 'messageCreated');
      expect(HubEvents.messageHidden, 'messageHidden');
      expect(HubEvents.unreadChanged, 'unreadChanged');
      expect(HubEvents.unreadNotifications, 'unreadNotifications');
      expect(HubMethods.joinProject, 'JoinProject');
      expect(HubMethods.leaveProject, 'LeaveProject');
    });
  });

  group('notifications api matches the contract', () {
    test('list, count, read, read-all, devices, preferences', () async {
      var a = _Adapter(200, {'items': <Object?>[], 'page': 1, 'pageSize': 20, 'total': 0});
      await NotificationsApi(_dio(a)).list(unreadOnly: true);
      expect(a.requests.single.queryParameters, {'page': 1, 'pageSize': 20, 'unreadOnly': true});

      a = _Adapter(200, {'unread': 4});
      expect(await NotificationsApi(_dio(a)).unreadCount(), 4);

      a = _Adapter(200, {'marked': 1, 'unread': 3});
      expect((await NotificationsApi(_dio(a)).markRead('n1')).unread, 3);
      expect(a.requests.single.path, '/api/v1/notifications/n1/read');
      await NotificationsApi(_dio(a)).markAllRead();
      expect(a.requests.last.path, '/api/v1/notifications/read-all');

      a = _Adapter(200, {'id': 'd', 'platform': 'ios', 'appVersion': '1', 'lastSeenAt': '2026-12-22T10:00:00Z'});
      await NotificationsApi(_dio(a)).registerDevice(token: 't', platform: 'ios', appVersion: '1');
      expect(a.requests.single.data, {'token': 't', 'platform': 'ios', 'appVersion': '1'});

      a = _Adapter(204);
      await NotificationsApi(_dio(a)).deleteDevice('a:b/c');
      expect(a.requests.single.method, 'DELETE');
      expect(a.requests.single.uri.path, '/api/v1/me/devices/a%3Ab%2Fc');

      a = _Adapter(200, {'items': [{'category': 'CHAT_MESSAGES', 'channel': 'EMAIL', 'enabled': false}]});
      final prefs = await NotificationsApi(_dio(a)).updatePreferences(
          const [NotificationPreference(category: 'CHAT_MESSAGES', channel: 'EMAIL', enabled: false)]);
      expect(a.requests.single.method, 'PUT');
      expect(a.requests.single.data, {'items': [{'category': 'CHAT_MESSAGES', 'channel': 'EMAIL', 'enabled': false}]});
      expect(prefs.single.enabled, isFalse);
    });
  });

  group('deep links', () {
    test('N-19 opens the chat, a service id the service, else the project, no project nothing', () {
      expect(notificationTarget(eventCode: 'N-19', projectId: 'p', serviceId: 's'),
          const DeepLink(DeepLinkKind.chat, projectId: 'p'));
      expect(notificationTarget(eventCode: 'N-06', projectId: 'p', serviceId: 's'),
          const DeepLink(DeepLinkKind.service, projectId: 'p', serviceId: 's'));
      expect(notificationTarget(eventCode: 'N-01', projectId: 'p')?.kind, DeepLinkKind.project);
      expect(notificationTarget(eventCode: 'N-22'), isNull);
    });

    test('routes', () {
      expect(routeForDeepLink(const DeepLink(DeepLinkKind.chat, projectId: 'p')), '/projects/p/chat');
      expect(routeForDeepLink(const DeepLink(DeepLinkKind.service, projectId: 'p', serviceId: 's')), '/projects/p/services/s');
      expect(routeForDeepLink(const DeepLink(DeepLinkKind.project, projectId: 'p')), '/projects/p');
    });

    test('push is off by default and the no-op service does nothing', () async {
      const push = NoopPushService();
      expect(push.isEnabled, isFalse);
      await push.init();
      await push.unregister();
    });
  });

  group('projects query and dashboard', () {
    test('query sends the contract names and leaves empty values out', () {
      const q = ProjectQuery(past: true, hasUnread: true, text: ' villa ', sort: '-lastMessageAt');
      expect(q.toQueryParameters(), {'Past': true, 'HasUnread': true, 'Q': 'villa', 'Sort': '-lastMessageAt'});
      expect(const ProjectQuery().toQueryParameters(), isEmpty);
      expect(const ProjectQuery().isFiltered, isFalse);
    });

    test('dashboard parses; empty detection', () {
      final d = ClientDashboard.fromJson({
        'needsMyAction': <Object?>[],
        'drafts': [{'projectId': 'p', 'title': 'T', 'updatedAt': '2026-12-22T10:00:00Z', 'completedSteps': '2'}],
        'toRate': <Object?>[],
        'counts': {'activeProjects': 1, 'servicesInProgress': 2, 'completedServices': 3},
        'projectsByStatus': {'ACTIVE': 1},
        'servicesAwaitingClient': 0,
        'unreadMessages': 4,
      });
      expect(d.drafts.single.completedSteps, 2);
      expect(d.counts.servicesInProgress, 2);
      expect(d.isEmpty, isFalse);
      expect(const ClientDashboard.empty().isEmpty, isTrue);
    });

    test('date format uses Western digits, time only today', () {
      final now = DateTime(2026, 12, 22, 12);
      expect(formatDateTimeShort(DateTime(2026, 12, 22, 9, 5), now: now), '09:05');
      expect(formatDateTimeShort(DateTime(2026, 12, 20, 9, 5), now: now), '20/12/2026 09:05');
    });
  });

  test('B4 keys exist in both languages', () {
    for (final k in ['chatSend', 'ntfMarkAll', 'prefWorkflowHint', 'dashNeedsAction', 'pjsFilterPast']) {
      expect(AppLocalizations.arStrings[k], isNotEmpty);
      expect(AppLocalizations.enStrings[k], isNotEmpty);
    }
  });
}
