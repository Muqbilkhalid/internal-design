import re
p = 'src/mobile/lib/core/realtime/realtime_client.dart'
s = open(p, encoding='utf-8').read()

def rep(a, b, count=-1):
    global s
    assert a in s, a[:60]
    s = s.replace(a, b, count)

rep("""        .withUrl(url, options: HttpConnectionOptions(accessTokenFactory: () async => (await accessToken()) ?? ''))
        .withAutomaticReconnect()""", """        .withUrl(url, options: HttpConnectionOptions(accessTokenFactory: _token))
        .withAutomaticReconnect(reconnectPolicy: _QuietRetryPolicy(() => _stopped || _noToken))""")
rep("""  HubConnection _build() {""", """  /// Set by [stop], cleared by [start]: no reconnect after sign-out (UAT-12).
  bool _stopped = false;

  /// The last token request found no token: the session is gone, so no reconnect retry until the next [start].
  bool _noToken = false;

  /// Token for the library, for every (re)connect. No token: the attempt is aborted quietly (an exception that
  /// reaches only the start/reconnect future) instead of contacting the hub with an empty token (a late 401).
  Future<String> _token() async {
    final token = _stopped ? null : await accessToken();
    if (token == null || token.isEmpty || _stopped) {
      _noToken = true;
      throw const RealtimeUnavailable();
    }
    _noToken = false;
    return token;
  }

  HubConnection _build() {""", 1)
rep("""  Future<void> start() {
    if (_connection""", """  Future<void> start() {
    _stopped = false;
    _noToken = false;
    if (_connection""")
rep("""  Future<void> stop() async {
    _joined.clear();""", """  Future<void> stop() async {
    _stopped = true;
    _joined.clear();""")
i = s.index('/// UAT-12: when the app is already gone')
j = s.index('Future<String?> _neverToken()')
j = s.index('\n', j) + 1
s = s[:i] + """/// Reconnect policy that gives up (null) once the connection is stopped or the session has no token, so a late
/// reconnect never reaches the hub with a stale or empty token (UAT-12).
class _QuietRetryPolicy implements IRetryPolicy {
  _QuietRetryPolicy(this._giveUp);
  final bool Function() _giveUp;
  static const _delays = [0, 2000, 10000, 30000];

  @override
  int? nextRetryDelayInMilliseconds(RetryContext retryContext) {
    if (_giveUp()) return null;
    final i = retryContext.previousRetryCount;
    return i < _delays.length ? _delays[i] : null;
  }
}
""" + s[j:]
s = s.replace('_neverToken()', 'null')
open(p, 'w', encoding='utf-8').write(s)

t = 'src/mobile/test/core/realtime/realtime_client_stop_race_test.dart'
x = open(t, encoding='utf-8').read()
x = x.replace('void main() {', 'void main() {\n  _more();', 1)
x += """
/// UAT-12 part 2: no token / failing token / sign-out never produce an uncaught error or a retry.
void _more() {
  test('start with no token: fails cleanly, no uncaught error', () async {
    final uncaught = <Object>[];
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(url: 'http://127.0.0.1:1/hubs/realtime', accessToken: () async => null);
      await client.start().then<void>((_) {}, onError: (Object _) {});
      await client.stop();
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }, (e, s) => uncaught.add(e));
    expect(uncaught, isEmpty);
  });

  test('start failing with an auth error: no uncaught error and no retry after sign-out', () async {
    final uncaught = <Object>[];
    var asked = 0;
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(
        url: 'http://127.0.0.1:1/hubs/realtime',
        accessToken: () async {
          asked++;
          throw StateError('401');
        },
      );
      await client.start().then<void>((_) {}, onError: (Object _) {});
      await client.stop();
      final after = asked;
      await Future<void>.delayed(const Duration(seconds: 1));
      expect(asked, after);
    }, (e, s) => uncaught.add(e));
    expect(uncaught, isEmpty);
  });
}
"""
open(t, 'w', encoding='utf-8').write(x)
