import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/notifications/application/pending_link.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  final t0 = DateTime.utc(2026, 12, 23, 10);
  const chat = DeepLink(DeepLinkKind.chat, projectId: 'p1');
  const service = DeepLink(DeepLinkKind.service, projectId: 'p1', serviceId: 's1');

  Future<PendingLinkStore> store([Map<String, Object> initial = const {}]) async {
    SharedPreferences.setMockInitialValues(initial);
    return PendingLinkStore(await SharedPreferences.getInstance());
  }

  group('PendingLinkStore (p7 M7)', () {
    test('same user within 24 h: the link is returned once', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(service, now: t0);
      expect(await s.take('u1', now: t0.add(const Duration(hours: 23))), service);
      expect(await s.take('u1', now: t0.add(const Duration(hours: 23))), isNull); // read once
    });

    test('a chat link keeps only ids', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(chat, now: t0);
      expect(await s.take('u1', now: t0), chat);
    });

    test('a different account drops it', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(chat, now: t0);
      await s.rememberUser('u2'); // someone else signs in
      expect(await s.take('u2', now: t0), isNull);
      expect(await s.take('u1', now: t0), isNull); // and it is gone for good
    });

    test('older than 24 h is dropped', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(chat, now: t0);
      expect(await s.take('u1', now: t0.add(const Duration(hours: 24, seconds: 1))), isNull);
    });

    test('nobody ever signed in here: nothing is stored', () async {
      final s = await store();
      await s.save(chat, now: t0);
      expect(await s.take('u1', now: t0), isNull);
    });

    test('a newer tap replaces the older one', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(service, now: t0);
      await s.save(chat, now: t0);
      expect(await s.take('u1', now: t0), chat);
    });

    test('account deletion forgets the user and the link', () async {
      final s = await store();
      await s.rememberUser('u1');
      await s.save(chat, now: t0);
      await s.forgetUser();
      expect(s.lastUserId, isNull);
      expect(await s.take('u1', now: t0), isNull);
    });

    test('a service link without a service id is ignored', () async {
      final s = await store({
        'last_signed_in_user_id': 'u1',
        'pending_link_kind': 'service',
        'pending_link_project': 'p1',
        'pending_link_user': 'u1',
        'pending_link_at': t0.millisecondsSinceEpoch,
      });
      expect(await s.take('u1', now: t0), isNull);
    });
  });

  group('chat events with projectId', () {
    test('ChatMessage reads projectId, and tolerates its absence', () {
      final base = {'id': 'm', 'seq': 1, 'senderId': 'u', 'senderRole': 'CLIENT', 'createdAt': '2026-12-23T10:00:00Z'};
      expect(ChatMessage.fromJson({...base, 'projectId': 'p1'}).projectId, 'p1');
      expect(ChatMessage.fromJson(base).projectId, isNull);
    });
  });
}
