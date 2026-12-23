import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/router/app_router.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    storage = FakeTokenStorage(refresh: 'r1');
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    when(() => auth.me()).thenAnswer((_) async => testMe());
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [serviceJson()]));
    when(() => projects.projectHistory(any())).thenAnswer((_) async => const []);
    when(() => projects.serviceHistory(any())).thenAnswer((_) async => const []);
    when(() => projects.getService('s1')).thenAnswer((_) async => testService());
  });

  Future<GoRouter> signedIn(WidgetTester tester) async {
    await pumpApp(tester, storage: storage, api: auth, projects: projects);
    return GoRouter.of(tester.element(find.byType(Scaffold).first));
  }

  group('route paths', () {
    test('helpers build the nested project routes', () {
      expect(AppRoutes.projectNew, '/projects/new');
      expect(AppRoutes.projectDetail('p1'), '/projects/p1');
      expect(AppRoutes.projectEdit('p1'), '/projects/p1/edit');
      expect(AppRoutes.projectAddService('p1'), '/projects/p1/add-service');
      expect(AppRoutes.serviceDetail('p1', 's1'), '/projects/p1/services/s1');
    });

    test('a signed-out user is sent to sign-in from every project route', () {
      for (final path in [
        AppRoutes.projects,
        AppRoutes.projectNew,
        AppRoutes.projectDetail('p1'),
        AppRoutes.projectEdit('p1'),
        AppRoutes.projectAddService('p1'),
        AppRoutes.serviceDetail('p1', 's1'),
      ]) {
        expect(redirectForAuth(const AuthSignedOut(), path, onboardingDone: true), AppRoutes.signIn, reason: path);
      }
    });

    test('a signed-in client stays on project routes', () {
      expect(redirectForAuth(AuthSignedIn(testMe()), AppRoutes.projectNew), isNull);
      expect(redirectForAuth(AuthSignedIn(testMe()), AppRoutes.serviceDetail('p1', 's1')), isNull);
    });
  });

  group('screens behind the routes', () {
    testWidgets('/projects is the list inside the tab bar', (tester) async {
      final router = await signedIn(tester);
      router.go(AppRoutes.projects);
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('projects-empty')), findsOneWidget);
      expect(find.byType(NavigationDestination), findsNWidgets(5));
    });

    testWidgets('/projects/new is the wizard, not a project called "new"', (tester) async {
      final router = await signedIn(tester);
      router.go(AppRoutes.projectNew);
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('wz-title')), findsOneWidget);
      verifyNever(() => projects.getProject('new'));
    });

    testWidgets('/projects/p1 is the project page', (tester) async {
      final router = await signedIn(tester);
      router.go(AppRoutes.projectDetail('p1'));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('project-detail')), findsOneWidget);
      expect(find.byType(NavigationDestination), findsNWidgets(5));
    });

    testWidgets('/projects/p1/edit resumes a draft in the wizard', (tester) async {
      when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT', title: 'My draft'));
      final router = await signedIn(tester);
      router.go(AppRoutes.projectEdit('p1'));
      await tester.pumpAndSettle();

      expect(find.text('My draft'), findsOneWidget);
    });

    testWidgets('/projects/p1/add-service opens the add-service page', (tester) async {
      final router = await signedIn(tester);
      router.go(AppRoutes.projectAddService('p1'));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('add-send')), findsOneWidget);
    });

    testWidgets('/projects/p1/services/s1 opens the service page', (tester) async {
      final router = await signedIn(tester);
      router.go(AppRoutes.serviceDetail('p1', 's1'));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('service-detail')), findsOneWidget);
    });
  });
}
