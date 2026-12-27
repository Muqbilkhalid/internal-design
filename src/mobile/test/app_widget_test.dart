import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/chat/presentation/messages_page.dart';
import 'package:mocktail/mocktail.dart';

import 'support/test_support.dart';

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;

  setUp(() {
    storage = FakeTokenStorage();
    api = MockAuthApi();
  });

  group('signed out', () {
    testWidgets('starts in Arabic, RTL; switching to English gives LTR', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      expect(find.text('البريد الإلكتروني'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.rtl);

      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();

      expect(find.text('Email'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.ltr);

      await tester.tap(find.text('العربية'));
      await tester.pumpAndSettle();
      expect(currentDirection(tester), TextDirection.rtl);
    });

    testWidgets('a saved English choice is restored at start', (tester) async {
      await pumpApp(tester, storage: storage, api: api, prefs: {'app_locale': 'en'});
      expect(find.text('Email'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.ltr);
    });

    testWidgets('empty form shows validation messages and does not call the API', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('أدخل بريدك الإلكتروني.'), findsOneWidget);
      expect(find.text('أدخل كلمة المرور.'), findsOneWidget);
      verifyNever(() => api.login(any(), any()));
    });

    testWidgets('invalid email is rejected', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'not-an-email');
      await tester.enterText(find.byType(TextFormField).last, 'secret');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('أدخل بريدًا إلكترونيًا صحيحًا.'), findsOneWidget);
      verifyNever(() => api.login(any(), any()));
    });

    testWidgets('wrong password (401) shows the localized message', (tester) async {
      when(() => api.login('c@example.com', 'bad')).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 401),
      );
      await pumpApp(tester, storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'c@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'bad');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('البريد الإلكتروني أو كلمة المرور غير صحيحة.'), findsOneWidget);
    });

    testWidgets('network failure shows the connection message in English', (tester) async {
      when(() => api.login('c@example.com', 'pw')).thenThrow(
        const ApiException(kind: ApiFailureKind.network),
      );
      await pumpApp(tester, storage: storage, api: api, prefs: {'app_locale': 'en'});

      await tester.enterText(find.byType(TextFormField).first, 'c@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'pw');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(
        find.text("Can't reach the server. Check your internet connection and try again."),
        findsOneWidget,
      );
    });

    testWidgets('successful sign-in lands on Home with the greeting', (tester) async {
      when(() => api.login('c@example.com', 'pw')).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpApp(tester, storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'c@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'pw');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('مرحبًا، Test Client'), findsOneWidget);
      expect(find.text('لا توجد مشاريع بعد'), findsOneWidget);
    });
  });

  group('signed in (restored session)', () {
    setUp(() {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
    });

    testWidgets('shell shows the 5 tabs and Home greets the user (AR)', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      expect(find.byType(NavigationDestination), findsNWidgets(5));
      for (final label in ['الرئيسية', 'المشاريع', 'الرسائل', 'الإشعارات', 'الحساب']) {
        expect(find.text(label), findsWidgets);
      }
      expect(find.text('مرحبًا، Test Client'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.rtl);
    });

    testWidgets('English labels and LTR after switching', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();

      expect(find.text('Hello, Test Client'), findsOneWidget);
      for (final label in ['Home', 'Projects', 'Messages', 'Notifications', 'Account']) {
        expect(find.text(label), findsWidgets);
      }
      expect(currentDirection(tester), TextDirection.ltr);
    });

    testWidgets('the Messages tab is a real screen since B4 (no coming-soon placeholder)', (tester) async {
      await pumpApp(tester, storage: storage, api: api);

      await tester.tap(find.text('الرسائل'));
      await tester.pumpAndSettle();

      expect(find.byType(MessagesPage), findsOneWidget);
      expect(find.text('قريبًا'), findsNothing);
    });

    testWidgets('sign-out calls logout, clears storage and shows sign-in', (tester) async {
      when(() => api.logout('r1')).thenAnswer((_) async {});
      await pumpApp(tester, storage: storage, api: api);

      await tester.tap(find.byIcon(Icons.logout));
      await tester.pumpAndSettle();

      verify(() => api.logout('r1')).called(1);
      expect(storage.refresh, isNull);
      expect(find.text('البريد الإلكتروني'), findsOneWidget);
    });
  });

  group('wrong role', () {
    testWidgets('admin account sees the clients-only message with sign-out', (tester) async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe(roles: ['Admin']));
      await pumpApp(tester, storage: storage, api: api, prefs: {'app_locale': 'en'});

      expect(find.text('This app is for clients; please use the web app.'), findsOneWidget);
      expect(find.byType(NavigationDestination), findsNothing);

      when(() => api.logout('r1')).thenAnswer((_) async {});
      await tester.tap(find.text('Sign out'));
      await tester.pumpAndSettle();
      expect(find.text('Email'), findsOneWidget);
    });
  });
}
