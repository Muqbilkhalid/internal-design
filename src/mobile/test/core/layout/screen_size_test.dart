import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/layout/app_frame.dart';
import 'package:masar_client/features/onboarding/presentation/onboarding_page.dart';

import '../../support/test_support.dart';

void _surface(WidgetTester tester, Size size, {double textScale = 1.0}) {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1.0;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(() {
    tester.view.resetPhysicalSize();
    tester.view.resetDevicePixelRatio();
    tester.platformDispatcher.clearTextScaleFactorTestValue();
  });
}

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;

  setUp(() {
    storage = FakeTokenStorage();
    api = MockAuthApi();
  });

  group('MOB-SZ-02 large text', () {
    for (final lang in ['ar', 'en']) {
      testWidgets('onboarding at text scale 1.5 on 375x667 has no overflow ($lang)', (tester) async {
        _surface(tester, const Size(375, 667), textScale: 1.5);
        await pumpApp(tester, storage: storage, api: api, prefs: {'onboarding_done': false, 'app_locale': lang});
        expect(find.byType(OnboardingPage), findsOneWidget);
        expect(tester.takeException(), isNull);

        // Skip stays on screen, then walk to the last slide (Create account + Sign in).
        expect(tester.getRect(find.byKey(const Key('onboarding-skip'))).right, lessThanOrEqualTo(375));
        expect(tester.getRect(find.byKey(const Key('onboarding-skip'))).left, greaterThanOrEqualTo(0));
        for (var i = 0; i < 2; i++) {
          await tester.tap(find.byKey(const Key('onboarding-next')));
          await tester.pumpAndSettle();
          expect(tester.takeException(), isNull);
        }
        expect(find.byKey(const Key('onboarding-create')), findsOneWidget);
        expect(find.byKey(const Key('onboarding-signin')), findsOneWidget);
        expect(tester.takeException(), isNull);
      });
    }

    testWidgets('a system text scale of 3.0 is clamped to the app maximum', (tester) async {
      _surface(tester, const Size(375, 667), textScale: 3.0);
      await pumpApp(tester, storage: storage, api: api);
      final context = tester.element(find.byType(Scaffold).first);
      expect(MediaQuery.textScalerOf(context).scale(10), closeTo(10 * appMaxTextScale, 0.001));
    });
  });

  group('MOB-SZ-01 wide screens', () {
    testWidgets('on a 1024-wide surface the content column is at most 600 wide and centred', (tester) async {
      _surface(tester, const Size(1024, 768));
      await pumpApp(tester, storage: storage, api: api); // signed out: the sign-in page
      final rect = tester.getRect(find.byType(Scaffold).first);
      expect(rect.width, appMaxContentWidth);
      expect(rect.center.dx, closeTo(512, 0.5));
      expect(tester.takeException(), isNull);
    });

    testWidgets('a phone-width surface is not constrained', (tester) async {
      _surface(tester, const Size(375, 667));
      await pumpApp(tester, storage: storage, api: api);
      expect(tester.getRect(find.byType(Scaffold).first).width, 375);
    });
  });
}
