import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/app.dart';
import 'package:masar_client/core/account/account_api.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_api.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/features/delivery/application/delivery_providers.dart';
import 'package:masar_client/features/delivery/data/delivery_api.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';

import 'package:masar_client/core/realtime/realtime_client.dart';
import 'package:masar_client/features/chat/data/chat_api.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/dashboard/data/dashboard_api.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';
import 'package:masar_client/features/notifications/application/notifications_providers.dart';
import 'package:masar_client/features/notifications/data/notifications_api.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';
import 'dart:async';

import 'project_fixtures.dart';
import 'package:masar_client/core/auth/token_storage.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:mocktail/mocktail.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// In-memory [TokenStorage] for tests.
class FakeTokenStorage implements TokenStorage {
  FakeTokenStorage({this.access, this.refresh});

  String? access;
  String? refresh;
  int clearCount = 0;

  @override
  Future<String?> readAccessToken() async => access;

  @override
  Future<String?> readRefreshToken() async => refresh;

  @override
  Future<void> save(AuthTokens tokens) async {
    access = tokens.accessToken;
    refresh = tokens.refreshToken;
  }

  @override
  Future<void> clear() async {
    access = null;
    refresh = null;
    clearCount++;
  }
}

class MockAuthApi extends Mock implements AuthApi {}

const AuthTokens testTokens = AuthTokens(
  accessToken: 'access-1',
  refreshToken: 'refresh-1',
  expiresIn: 900,
  tokenType: 'Bearer',
);

Me testMe({
  List<String> roles = const ['Client'],
  String fullName = 'Test Client',
  String preferredLanguage = 'ar',
}) =>
    Me(
      id: '11111111-1111-1111-1111-111111111111',
      fullName: fullName,
      email: 'client@example.com',
      emailConfirmed: true,
      preferredLanguage: preferredLanguage,
      status: 'ACTIVE',
      roles: roles,
    );

class MockAccountApi extends Mock implements AccountApi {}

class MockProjectsApi extends Mock implements ProjectsApi {}

class MockDeliveryApi extends Mock implements DeliveryApi {}

class MockChatApi extends Mock implements ChatApi {}

class MockNotificationsApi extends Mock implements NotificationsApi {}

class MockDashboardApi extends Mock implements DashboardApi {}

/// A live connection driven by the test: [emitCreated] etc. play hub events, [joined] / [left] record the groups.
class FakeRealtimeClient implements RealtimeClient {
  FakeRealtimeClient({this.joinResult = true});

  /// What `join` answers (false = the hub refused or was unreachable).
  bool joinResult;
  final List<String> joined = [];
  final List<String> left = [];
  int starts = 0;
  int stops = 0;

  final _created = StreamController<ChatMessage>.broadcast();
  final _hidden = StreamController<ChatMessage>.broadcast();
  final _unread = StreamController<ChatUnread>.broadcast();
  final _notifications = StreamController<int>.broadcast();
  final _reconnected = StreamController<void>.broadcast();

  void emitCreated(ChatMessage m) => _created.add(m);
  void emitHidden(ChatMessage m) => _hidden.add(m);
  void emitUnread(ChatUnread u) => _unread.add(u);
  void emitNotifications(int n) => _notifications.add(n);
  void emitReconnected() => _reconnected.add(null);

  @override
  Stream<ChatMessage> get messageCreated => _created.stream;
  @override
  Stream<ChatMessage> get messageHidden => _hidden.stream;
  @override
  Stream<ChatUnread> get unreadChanged => _unread.stream;
  @override
  Stream<int> get unreadNotifications => _notifications.stream;
  @override
  Stream<void> get reconnected => _reconnected.stream;
  @override
  Future<void> start() async => starts++;
  @override
  Future<void> stop() async => stops++;
  @override
  Future<bool> join(String projectId) async {
    joined.add(projectId);
    return joinResult;
  }

  @override
  Future<void> leave(String projectId) async => left.add(projectId);
}

/// JSON of a chat message like the API sends it (`ChatMessageDto`).
Map<String, dynamic> messageJson({
  String id = 'm1',
  int seq = 1,
  String senderId = 'u-other',
  String? senderName = 'Layla',
  String senderRole = 'FREELANCER',
  String? body = 'Hello',
  List<Map<String, dynamic>> attachments = const [],
  bool isHidden = false,
}) =>
    {
      'id': id,
      'seq': seq,
      'senderId': senderId,
      'senderName': senderName,
      'senderRole': senderRole,
      'body': body,
      'attachments': attachments,
      'createdAt': '2026-12-22T10:00:00Z',
      'isHidden': isHidden,
      'hiddenReason': null,
      'hiddenAt': null,
    };

ChatMessage testMessage({
  String id = 'm1',
  int seq = 1,
  String senderId = 'u-other',
  String? senderName = 'Layla',
  String senderRole = 'FREELANCER',
  String? body = 'Hello',
  List<Map<String, dynamic>> attachments = const [],
  bool isHidden = false,
}) =>
    ChatMessage.fromJson(messageJson(
      id: id,
      seq: seq,
      senderId: senderId,
      senderName: senderName,
      senderRole: senderRole,
      body: body,
      attachments: attachments,
      isHidden: isHidden,
    ));

ChatPage testChatPage(List<ChatMessage> items, {int? nextBefore, bool canWrite = true, int unread = 0}) =>
    ChatPage(items: items, nextBefore: nextBefore, unread: unread, canWrite: canWrite);

/// Chat API with an empty chat that can be written to.
MockChatApi defaultChatApi() {
  final api = MockChatApi();
  when(() => api.messages(any(), before: any(named: 'before'), limit: any(named: 'limit')))
      .thenAnswer((_) async => testChatPage(const []));
  when(() => api.markRead(any(), messageId: any(named: 'messageId')))
      .thenAnswer((_) async => const ChatUnread(projectId: 'p1', unread: 0));
  when(() => api.unread()).thenAnswer((_) async => const MyChatsUnread.empty());
  return api;
}

/// Notifications API with nothing unread, no notifications and default preferences.
MockNotificationsApi defaultNotificationsApi() {
  final api = MockNotificationsApi();
  when(() => api.unreadCount()).thenAnswer((_) async => 0);
  when(() => api.list(
        page: any(named: 'page'),
        pageSize: any(named: 'pageSize'),
        unreadOnly: any(named: 'unreadOnly'),
      )).thenAnswer((_) async => const PagedResult<AppNotification>(items: [], page: 1, pageSize: 20, total: 0));
  when(() => api.preferences()).thenAnswer((_) async => const []);
  return api;
}

/// Dashboard API with nothing to show (the Home tab keeps its first-project empty state).
MockDashboardApi defaultDashboardApi() {
  final api = MockDashboardApi();
  when(() => api.client()).thenAnswer((_) async => const ClientDashboard.empty());
  return api;
}

/// Delivery API with nothing delivered and no questions (what a service page fetches on open).
MockDeliveryApi defaultDeliveryApi() {
  final api = MockDeliveryApi();
  when(() => api.deliveries(any())).thenAnswer((_) async => <DeliveryRound>[]);
  when(() => api.infoRequests(any())).thenAnswer((_) async => <InfoRequest>[]);
  return api;
}

/// Records the opened URIs instead of launching them.
class FakeLinkOpener implements LinkOpener {
  FakeLinkOpener({this.result = true});

  final bool result;
  final List<Uri> opened = [];

  @override
  Future<bool> open(Uri uri) async {
    opened.add(uri);
    return result;
  }
}

/// Call once in `setUpAll` of tests that use [MockProjectsApi] with `any()` matchers on these types.
void registerProjectFallbacks() {
  registerFallbackValue(const ProjectInput(title: ''));
  registerFallbackValue(const AddServiceInput(catalogServiceId: ''));
  registerFallbackValue(const ReferenceInput(url: 'https://x.test'));
}

/// Projects API with the lists the screens fetch on open: no projects, no lookups, the 3-service catalog.
MockProjectsApi defaultProjectsApi() {
  final api = MockProjectsApi();
  registerFallbackValue(const ProjectQuery());
  when(() => api.searchProjects(any(), page: any(named: 'page'), pageSize: any(named: 'pageSize')))
      .thenAnswer((_) async => pageOf(const []));
  when(() => api.listProjects(
        status: any(named: 'status'),
        query: any(named: 'query'),
        page: any(named: 'page'),
        pageSize: any(named: 'pageSize'),
      )).thenAnswer((_) async => pageOf(const []));
  when(() => api.lookups(any())).thenAnswer((_) async => const <Lookup>[]);
  when(() => api.catalogServices()).thenAnswer((_) async => testCatalogList());
  return api;
}

/// Provider fake: [credential] is returned by `authenticate`; null = the user cancelled.
class FakeExternalProvider implements ExternalIdentityProvider {
  FakeExternalProvider(
    this.id, {
    this.isConfigured = true,
    this.isSupportedOnPlatform = true,
    this.credential,
  });

  @override
  final String id;
  @override
  final bool isConfigured;
  @override
  final bool isSupportedOnPlatform;
  ExternalCredential? credential;
  int calls = 0;
  int signOutCalls = 0;
  int disconnectCalls = 0; // never incremented by the app: the interface has no disconnect
  bool throwOnSignOut = false;

  @override
  Future<void> signOutExternal() async {
    signOutCalls++;
    if (throwOnSignOut) throw StateError('plugin failed');
  }

  @override
  Future<ExternalCredential?> authenticate() async {
    calls++;
    return credential;
  }
}

/// Account API whose language save succeeds (the shell language switch calls it when signed in).
MockAccountApi defaultAccountApi() {
  final api = MockAccountApi();
  when(() => api.updateProfile(
        fullName: any(named: 'fullName'),
        languageCode: any(named: 'languageCode'),
      )).thenAnswer((_) async => testMe());
  return api;
}

Map<String, ExternalIdentityProvider> fakeProviders({
  bool googleConfigured = false,
  bool appleConfigured = false,
}) =>
    {
      Providers.google: FakeExternalProvider(Providers.google, isConfigured: googleConfigured),
      Providers.apple: FakeExternalProvider(Providers.apple, isConfigured: appleConfigured),
    };

/// Overrides shared by widget tests of single screens (no router).
List<Override> testOverrides({
  required SharedPreferences prefs,
  required FakeTokenStorage storage,
  required MockAuthApi api,
  MockAccountApi? account,
  Map<String, ExternalIdentityProvider>? providers,
  ProjectsApi? projects,
  FilePickerService? picker,
  DeliveryApi? delivery,
  LinkOpener? opener,
  ChatApi? chat,
  NotificationsApi? notifications,
  DashboardApi? dashboard,
  RealtimeClient? realtime,
}) =>
    [
      // p7 M5: no network and no real hub in tests; the unread poll timer is off.
      chatApiProvider.overrideWithValue(chat ?? defaultChatApi()),
      notificationsApiProvider.overrideWithValue(notifications ?? defaultNotificationsApi()),
      dashboardApiProvider.overrideWithValue(dashboard ?? defaultDashboardApi()),
      realtimeClientProvider.overrideWithValue(realtime ?? FakeRealtimeClient()),
      unreadPollIntervalProvider.overrideWithValue(null),
      deliveryApiProvider.overrideWithValue(delivery ?? defaultDeliveryApi()),
      if (opener != null) linkOpenerProvider.overrideWithValue(opener),
      sharedPreferencesProvider.overrideWithValue(prefs),
      tokenStorageProvider.overrideWithValue(storage),
      authApiProvider.overrideWithValue(api),
      accountApiProvider.overrideWithValue(account ?? defaultAccountApi()),
      externalProvidersProvider.overrideWithValue(providers ?? fakeProviders()),
      projectsApiProvider.overrideWithValue(projects ?? defaultProjectsApi()),
      if (picker != null) filePickerProvider.overrideWithValue(picker),
    ];

/// A picker that returns [files] (an empty list = the user cancelled).
class FakeFilePicker implements FilePickerService {
  FakeFilePicker(this.files);

  List<PickedFile> files;
  int calls = 0;

  @override
  Future<List<PickedFile>> pick({bool multiple = true}) async {
    calls++;
    return files;
  }
}

/// Pumps the whole app with fakes: no network, no secure storage.
Future<void> pumpApp(
  WidgetTester tester, {
  required FakeTokenStorage storage,
  required MockAuthApi api,
  MockAccountApi? account,
  Map<String, ExternalIdentityProvider>? providers,
  ProjectsApi? projects,
  FilePickerService? picker,
  Map<String, Object> prefs = const {},
}) async {
  // Onboarding (CM-01) is treated as done unless a test sets 'onboarding_done' itself (false = first launch).
  SharedPreferences.setMockInitialValues({'onboarding_done': true, ...prefs});
  final sharedPrefs = await SharedPreferences.getInstance();
  await tester.pumpWidget(
    ProviderScope(
      overrides: testOverrides(
        prefs: sharedPrefs,
        storage: storage,
        api: api,
        account: account,
        providers: providers,
        projects: projects,
        picker: picker,
      ),
      child: const MasarApp(),
    ),
  );
  await tester.pumpAndSettle();
}

/// Pumps one screen in the real app theme + localization without the router (for pages that don't navigate).
Future<ProviderContainer> pumpPage(
  WidgetTester tester,
  Widget page, {
  required FakeTokenStorage storage,
  required MockAuthApi api,
  MockAccountApi? account,
  Map<String, ExternalIdentityProvider>? providers,
  Locale locale = const Locale('en'),
  ProjectsApi? projects,
  FilePickerService? picker,
  DeliveryApi? delivery,
  LinkOpener? opener,
  ChatApi? chat,
  NotificationsApi? notifications,
  DashboardApi? dashboard,
  RealtimeClient? realtime,
  List<GoRoute> extraRoutes = const [],
}) async {
  SharedPreferences.setMockInitialValues({'app_locale': locale.languageCode});
  final prefs = await SharedPreferences.getInstance();
  final container = ProviderContainer(
    overrides: testOverrides(
      prefs: prefs,
      storage: storage,
      api: api,
      account: account,
      providers: providers,
      projects: projects,
      picker: picker,
      delivery: delivery,
      opener: opener,
      chat: chat,
      notifications: notifications,
      dashboard: dashboard,
      realtime: realtime,
    ),
  );
  addTearDown(container.dispose);
  // Every real route is a stub that shows `route:<path>`, so a test can check where a screen navigated to.
  final router = GoRouter(
    routes: [
      GoRoute(path: '/', builder: (context, state) => page),
      for (final path in [
        AppRoutes.home,
        AppRoutes.signIn,
        AppRoutes.signUp,
        AppRoutes.signInMobile,
        AppRoutes.forgotPassword,
        AppRoutes.verifyEmail,
        AppRoutes.deleteAccount,
      ])
        GoRoute(
          path: path,
          builder: (context, state) => Scaffold(body: Text('route:$path')),
        ),
      ...extraRoutes,
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    UncontrolledProviderScope(
      container: container,
      child: Consumer(
        builder: (context, ref, _) => MaterialApp.router(
          locale: ref.watch(localeControllerProvider),
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: AppLocalizations.localizationsDelegates,
          routerConfig: router,
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return container;
}

/// Text direction of the screen currently shown.
TextDirection currentDirection(WidgetTester tester) =>
    Directionality.of(tester.element(find.byType(Scaffold).first));
