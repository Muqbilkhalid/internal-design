import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/router/app_router.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/features/onboarding/presentation/onboarding_page.dart';
import 'package:mocktail/mocktail.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../support/test_support.dart';

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;

  setUp(() {
    storage = FakeTokenStorage();
    api = MockAuthApi();
  });

  group('router redirect', () {
    test('signed out + flag unset goes to onboarding; flag set closes it', () {
      expect(
        redirectForAuth(const AuthSignedOut(), AppRoutes.signIn, onboardingDone: false),
        AppRoutes.onboarding,
      );
      expect(
        redirectForAuth(const AuthSignedOut(), AppRoutes.onboarding, onboardingDone: false),
        isNull,
      );
      expect(
        redirectForAuth(const AuthSignedOut(), AppRoutes.onboarding, onboardingDone: true),
        AppRoutes.signIn,
      );
      expect(
        redirectForAuth(const AuthSignedOut(), AppRoutes.signIn, onboardingDone: true),
        isNull,
      );
    });
  });

  group('app start', () {
    testWidgets('is shown on first launch (flag unset)', (tester) async {
      await pumpApp(tester, storage: storage, api: api, prefs: {'onboarding_done': false});

      expect(find.byType(OnboardingPage), findsOneWidget);
      expect(find.text('صِف مشروعك'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.rtl);
    });

    testWidgets('is not shown when the flag is set: sign-in opens', (tester) async {
      await pumpApp(tester, storage: storage, api: api, prefs: {'onboarding_done': true});

      expect(find.byType(OnboardingPage), findsNothing);
      expect(find.text('البريد الإلكتروني'), findsOneWidget);
    });

    testWidgets('Skip sets the flag and opens sign-in', (tester) async {
      await pumpApp(tester, storage: storage, api: api, prefs: {'onboarding_done': false});

      await tester.tap(find.byKey(const Key('onboarding-skip')));
      await tester.pumpAndSettle();

      final prefs = await SharedPreferences.getInstance();
      expect(prefs.getBool('onboarding_done'), isTrue);
      expect(find.byType(OnboardingPage), findsNothing);
      expect(find.text('البريد الإلكتروني'), findsOneWidget);
    });

    testWidgets('a signed-in user never sees it, even with the flag unset', (tester) async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpApp(tester, storage: storage, api: api, prefs: {'onboarding_done': false});

      expect(find.byType(OnboardingPage), findsNothing);
      expect(find.byType(NavigationDestination), findsNWidgets(5));
    });
  });

  group('onboarding page', () {
    Future<void> goToLastSlide(WidgetTester tester) async {
      for (var i = 0; i < 2; i++) {
        await tester.tap(find.byKey(const Key('onboarding-next')));
        await tester.pumpAndSettle();
      }
    }

    testWidgets('Next moves through the 3 slides; Skip shows on the first two', (tester) async {
      await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);

      expect(find.text('Describe your project'), findsOneWidget);
      expect(find.byKey(const Key('onboarding-next')), findsOneWidget);
      expect(find.byKey(const Key('onboarding-skip')), findsOneWidget);
      expect(find.byKey(const Key('onboarding-create')), findsNothing);

      await tester.tap(find.byKey(const Key('onboarding-next')));
      await tester.pumpAndSettle();
      expect(find.text('We match you with a professional'), findsOneWidget);
      expect(find.byKey(const Key('onboarding-skip')), findsOneWidget);
    });

    testWidgets('variant A: the last slide hides Skip and shows Create account + Sign in', (tester) async {
      await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);
      await goToLastSlide(tester);

      expect(find.text('Track design to hand-over'), findsOneWidget);
      expect(find.byKey(const Key('onboarding-skip')), findsNothing);
      expect(find.byKey(const Key('onboarding-next')), findsNothing);
      expect(find.byKey(const Key('onboarding-start')), findsNothing);
      expect(find.byKey(const Key('onboarding-create')), findsOneWidget);
      expect(find.byKey(const Key('onboarding-signin')), findsOneWidget);
      expect(find.text('Create account'), findsOneWidget);
      expect(find.text('Sign in'), findsOneWidget);
    });

    testWidgets('the main button is the accent colour and the slides use SVG art', (tester) async {
      await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);

      final button = tester.widget<FilledButton>(find.byKey(const Key('onboarding-next')));
      final background = button.style?.backgroundColor?.resolve(<WidgetState>{});
      expect(background, AppTokens.actionAccent);
      expect(find.byType(SvgPicture), findsWidgets);
      expect(onboardingIllustrations, hasLength(3));
    });

    testWidgets('Create account sets the flag and opens sign-up', (tester) async {
      final container =
          await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);
      await goToLastSlide(tester);

      await tester.tap(find.byKey(const Key('onboarding-create')));
      await tester.pumpAndSettle();

      expect(container.read(sharedPreferencesProvider).getBool('onboarding_done'), isTrue);
      expect(find.text('route:${AppRoutes.signUp}'), findsOneWidget);
    });

    testWidgets('Sign in sets the flag and opens sign-in', (tester) async {
      final container =
          await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);
      await goToLastSlide(tester);

      await tester.tap(find.byKey(const Key('onboarding-signin')));
      await tester.pumpAndSettle();

      expect(container.read(sharedPreferencesProvider).getBool('onboarding_done'), isTrue);
      expect(find.text('route:${AppRoutes.signIn}'), findsOneWidget);
    });

    testWidgets('the Arabic last slide shows the Arabic labels', (tester) async {
      await pumpPage(tester, const OnboardingPage(),
          storage: storage, api: api, locale: const Locale('ar'));
      for (var i = 0; i < 2; i++) {
        await tester.tap(find.byKey(const Key('onboarding-next')));
        await tester.pumpAndSettle();
      }

      expect(find.text('إنشاء حساب'), findsOneWidget);
      expect(find.text('تسجيل الدخول'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.rtl);
    });

    testWidgets('picking a language on the onboarding keeps it pending for the account', (tester) async {
      final container =
          await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);

      await tester.tap(find.text('العربية'));
      await tester.pumpAndSettle();

      expect(container.read(sharedPreferencesProvider).getString('pending_language_sync'), 'ar');
    });

    testWidgets('choosing Arabic switches to RTL and is saved; English switches back', (tester) async {
      final container =
          await pumpPage(tester, const OnboardingPage(), storage: storage, api: api);
      expect(currentDirection(tester), TextDirection.ltr);

      await tester.tap(find.text('العربية'));
      await tester.pumpAndSettle();

      expect(currentDirection(tester), TextDirection.rtl);
      expect(find.text('صِف مشروعك'), findsOneWidget);
      expect(container.read(sharedPreferencesProvider).getString('app_locale'), 'ar');

      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();
      expect(currentDirection(tester), TextDirection.ltr);
      expect(find.text('Describe your project'), findsOneWidget);
    });
  });
}
