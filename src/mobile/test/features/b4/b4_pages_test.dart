import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/chat/presentation/chat_page.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';
import 'package:masar_client/features/home/presentation/home_page.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/notifications/presentation/notifications_page.dart';
import 'package:masar_client/features/notifications/presentation/preferences_page.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

Map<String, dynamic> _notification({String id = 'n1', bool read = false, String code = 'N-06'}) => {
      'id': id,
      'eventCode': code,
      'title': 'Delivery ready',
      'body': 'Review the files',
      'createdAt': '2026-12-22T10:00:00Z',
      'readAt': read ? '2026-12-22T11:00:00Z' : null,
      'isRead': read,
      'link': {'entityType': 'SERVICE', 'projectId': 'p1', 'serviceId': 's1', 'route': '/x'},
    };

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;
  late MockChatApi chat;
  late MockNotificationsApi notifications;
  late FakeRealtimeClient realtime;

  setUpAll(() {
    registerFallbackValue(const <NotificationPreference>[]);
  });

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    when(() => projects.getProject(any())).thenThrow(const ApiException(kind: ApiFailureKind.network));
    chat = defaultChatApi();
    notifications = defaultNotificationsApi();
    realtime = FakeRealtimeClient();
  });

  Future<void> openChat(WidgetTester tester, {Locale locale = const Locale('en'), FilePickerService? picker}) =>
      pumpPage(tester, const ChatPage(projectId: 'p1'),
          storage: storage, api: auth, projects: projects, chat: chat, realtime: realtime, locale: locale, picker: picker);

  group('chat page', () {
    testWidgets('shows history, joins the project group and adds a live message once', (tester) async {
      when(() => chat.messages('p1', before: any(named: 'before'), limit: any(named: 'limit')))
          .thenAnswer((_) async => testChatPage([testMessage(id: 'm1', seq: 1, body: 'Hello there')]));
      await openChat(tester);
      expect(find.text('Hello there'), findsOneWidget);
      expect(realtime.joined, ['p1']);
      expect(find.byKey(const Key('chat-live')), findsOneWidget);

      realtime.emitCreated(testMessage(id: 'm2', seq: 2, body: 'Live one'));
      realtime.emitCreated(testMessage(id: 'm2', seq: 2, body: 'Live one'));
      await tester.pumpAndSettle();
      expect(find.text('Live one'), findsOneWidget);
      verify(() => chat.markRead('p1', messageId: 'm2')).called(greaterThan(0));
    });

    testWidgets('a reconnect fetches the newest page again', (tester) async {
      await openChat(tester);
      realtime.emitReconnected();
      await tester.pumpAndSettle();
      verify(() => chat.messages('p1', before: any(named: 'before'), limit: any(named: 'limit'))).called(2);
    });

    testWidgets('a hidden message shows the notice only', (tester) async {
      when(() => chat.messages('p1', before: any(named: 'before'), limit: any(named: 'limit')))
          .thenAnswer((_) async => testChatPage([testMessage(id: 'h1', body: null, isHidden: true)]));
      await openChat(tester);
      expect(find.byKey(const Key('hidden-h1')), findsOneWidget);
    });

    testWidgets('sends text through REST and clears the box', (tester) async {
      when(() => chat.send('p1', body: any(named: 'body'), fileIds: any(named: 'fileIds')))
          .thenAnswer((_) async => testMessage(id: 'new', seq: 5, body: 'Hi', senderId: 'me'));
      await openChat(tester);
      await tester.enterText(find.byKey(const Key('chat-input')), 'Hi');
      await tester.tap(find.byKey(const Key('chat-send')));
      await tester.pumpAndSettle();
      verify(() => chat.send('p1', body: 'Hi', fileIds: const [])).called(1);
      expect(find.text('Hi'), findsOneWidget);
    });

    testWidgets('an empty message is refused locally', (tester) async {
      await openChat(tester);
      await tester.tap(find.byKey(const Key('chat-send')));
      await tester.pump();
      verifyNever(() => chat.send(any(), body: any(named: 'body'), fileIds: any(named: 'fileIds')));
      expect(find.text('Write a message or attach a file.'), findsOneWidget);
    });

    testWidgets('read-only chat shows the notice and no composer', (tester) async {
      when(() => chat.messages('p1', before: any(named: 'before'), limit: any(named: 'limit')))
          .thenAnswer((_) async => testChatPage([testMessage()], canWrite: false));
      await openChat(tester);
      expect(find.byKey(const Key('chat-readonly')), findsOneWidget);
      expect(find.byKey(const Key('chat-input')), findsNothing);
    });

    testWidgets('403 chat_read_only on send turns the chat read-only', (tester) async {
      when(() => chat.send('p1', body: any(named: 'body'), fileIds: any(named: 'fileIds')))
          .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 403, code: 'chat_read_only'));
      await openChat(tester);
      await tester.enterText(find.byKey(const Key('chat-input')), 'Hi');
      await tester.tap(find.byKey(const Key('chat-send')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('chat-readonly')), findsOneWidget);
    });

    testWidgets('attachments upload with purpose CHAT_ATTACHMENT, 10 at most', (tester) async {
      var n = 0;
      when(() => projects.uploadFilePath(any(),
          fileName: any(named: 'fileName'),
          purpose: any(named: 'purpose'),
          contentType: any(named: 'contentType'),
          onProgress: any(named: 'onProgress'))).thenAnswer((_) async {
        n++;
        return FileInfo.fromJson({
          'id': 'f$n', 'name': 'a$n.pdf', 'contentType': 'application/pdf', 'sizeBytes': 10,
          'purpose': 'CHAT_ATTACHMENT', 'scanStatus': 'CLEAN', 'createdAt': '2026-12-22T10:00:00Z',
        });
      });
      final picker = FakeFilePicker([for (var i = 0; i < 12; i++) PickedFile(name: 'a$i.pdf', path: '/tmp/a$i.pdf', size: 10)]);
      await openChat(tester, picker: picker);
      await tester.tap(find.byKey(const Key('chat-attach')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('chat-attach-limit')), findsOneWidget);
      expect(find.byType(InputChip), findsNWidgets(10));
      verify(() => projects.uploadFilePath(any(),
          fileName: any(named: 'fileName'),
          purpose: 'CHAT_ATTACHMENT',
          contentType: any(named: 'contentType'),
          onProgress: any(named: 'onProgress'))).called(12);
    });

    testWidgets('Arabic is RTL', (tester) async {
      await openChat(tester, locale: const Locale('ar'));
      expect(currentDirection(tester), TextDirection.rtl);
      expect(find.text('لا توجد رسائل بعد. ابدأ المحادثة.'), findsOneWidget);
    });
  });

  group('notifications', () {
    PagedResult<AppNotification> list(List<Map<String, dynamic>> j) =>
        PagedResult(items: [for (final x in j) AppNotification.fromJson(x)], page: 1, pageSize: 20, total: j.length);

    List<GoRoute> routes() => [
          GoRoute(path: '/projects/:id/services/:sid', builder: (c, s) => Scaffold(body: Text('route:${s.uri.path}'))),
          GoRoute(path: '/projects/:id/chat', builder: (c, s) => Scaffold(body: Text('route:${s.uri.path}'))),
          GoRoute(path: '/notifications/preferences', builder: (c, s) => const Scaffold(body: Text('route:prefs'))),
        ];

    Future<void> openList(WidgetTester tester) => pumpPage(tester, const NotificationsPage(),
        storage: storage, api: auth, projects: projects, notifications: notifications, realtime: realtime, extraRoutes: routes());

    testWidgets('tap marks read, updates the count and opens the service', (tester) async {
      when(() => notifications.list(page: any(named: 'page'), pageSize: any(named: 'pageSize'), unreadOnly: any(named: 'unreadOnly')))
          .thenAnswer((_) async => list([_notification()]));
      when(() => notifications.unreadCount()).thenAnswer((_) async => 1);
      when(() => notifications.markRead('n1')).thenAnswer((_) async => const MarkedRead(marked: 1, unread: 0));
      await openList(tester);
      expect(find.byKey(const Key('unread-dot')), findsOneWidget);
      await tester.tap(find.byKey(const Key('notification-n1')));
      await tester.pumpAndSettle();
      verify(() => notifications.markRead('n1')).called(1);
      expect(find.text('route:/projects/p1/services/s1'), findsOneWidget);
    });

    testWidgets('an N-19 notification opens the chat', (tester) async {
      when(() => notifications.list(page: any(named: 'page'), pageSize: any(named: 'pageSize'), unreadOnly: any(named: 'unreadOnly')))
          .thenAnswer((_) async => list([_notification(code: 'N-19', read: true)]));
      await openList(tester);
      await tester.tap(find.byKey(const Key('notification-n1')));
      await tester.pumpAndSettle();
      expect(find.text('route:/projects/p1/chat'), findsOneWidget);
    });

    testWidgets('mark all read calls the API; live count from the hub enables the button', (tester) async {
      when(() => notifications.list(page: any(named: 'page'), pageSize: any(named: 'pageSize'), unreadOnly: any(named: 'unreadOnly')))
          .thenAnswer((_) async => list([_notification()]));
      when(() => notifications.markAllRead()).thenAnswer((_) async => const MarkedRead(marked: 1, unread: 0));
      await openList(tester);
      realtime.emitNotifications(3);
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('ntf-mark-all')));
      await tester.pumpAndSettle();
      verify(() => notifications.markAllRead()).called(1);
    });

    testWidgets('Unread filter asks the API for unreadOnly', (tester) async {
      await openList(tester);
      await tester.tap(find.byKey(const Key('ntf-filter-unread')));
      await tester.pumpAndSettle();
      verify(() => notifications.list(page: any(named: 'page'), pageSize: any(named: 'pageSize'), unreadOnly: true)).called(1);
      expect(find.byKey(const Key('notifications-empty')), findsOneWidget);
    });
  });

  group('preferences', () {
    Future<void> openPrefs(WidgetTester tester) => pumpPage(tester, const NotificationPreferencesPage(),
        storage: storage, api: auth, projects: projects, notifications: notifications, realtime: realtime);

    testWidgets('chat and reminders switch, workflow is locked', (tester) async {
      when(() => notifications.updatePreferences(any())).thenAnswer((_) async => const [
            NotificationPreference(category: 'CHAT_MESSAGES', channel: 'EMAIL', enabled: false),
          ]);
      await openPrefs(tester);
      expect(tester.widget<SwitchListTile>(find.byKey(const Key('pref-workflow'))).onChanged, isNull);
      await tester.tap(find.byKey(const Key('pref-chat')));
      await tester.pumpAndSettle();
      final sent = verify(() => notifications.updatePreferences(captureAny())).captured.single as List<NotificationPreference>;
      expect(sent.single.category, 'CHAT_MESSAGES');
      expect(sent.single.enabled, isFalse);
    });

    testWidgets('a failed save puts the switch back and shows a message', (tester) async {
      when(() => notifications.updatePreferences(any())).thenThrow(const ApiException(kind: ApiFailureKind.network));
      await openPrefs(tester);
      await tester.tap(find.byKey(const Key('pref-reminders')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('prefs-save-error')), findsOneWidget);
      expect(tester.widget<SwitchListTile>(find.byKey(const Key('pref-reminders'))).value, isTrue);
    });
  });

  group('dashboard on Home', () {
    testWidgets('shows counts, waiting services and drafts', (tester) async {
      final dashboard = MockDashboardApi();
      when(() => dashboard.client()).thenAnswer((_) async => ClientDashboard(
            needsMyAction: [testService(id: 's9', status: 'DELIVERED')],
            drafts: [DraftProject(projectId: 'd1', title: 'My draft', updatedAt: DateTime(2026, 12, 22), completedSteps: 2)],
            toRate: const [],
            counts: const ClientCounts(activeProjects: 2, servicesInProgress: 3, completedServices: 4),
            projectsByStatus: const {'ACTIVE': 2},
            servicesAwaitingClient: 1,
            unreadMessages: 5,
          ));
      await pumpPage(tester, const HomePage(),
          storage: storage, api: auth, projects: projects, dashboard: dashboard, realtime: realtime);
      expect(find.byKey(const Key('tile-unread')), findsOneWidget);
      expect(find.byKey(const Key('dash-service-s9')), findsOneWidget);
      expect(find.byKey(const Key('dash-draft-d1')), findsOneWidget);
    });

    testWidgets('an empty dashboard keeps the first-project empty state', (tester) async {
      await pumpPage(tester, const HomePage(), storage: storage, api: auth, projects: projects, realtime: realtime);
      expect(find.byKey(const Key('tile-active')), findsNothing);
      expect(find.byIcon(Icons.folder_open_outlined), findsOneWidget);
    });

    testWidgets('a failed load shows the error card and retry', (tester) async {
      final dashboard = MockDashboardApi();
      when(() => dashboard.client()).thenThrow(const ApiException(kind: ApiFailureKind.network));
      await pumpPage(tester, const HomePage(),
          storage: storage, api: auth, projects: projects, dashboard: dashboard, realtime: realtime);
      expect(find.byKey(const Key('dashboard-error')), findsOneWidget);
    });
  });
}
