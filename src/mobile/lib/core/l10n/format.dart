/// Short date-time for lists and bubbles: `HH:mm` today, `d/M/yyyy HH:mm` otherwise. Western digits and the Gregorian
/// calendar in both languages (decision 2026-12-18), built by hand so no locale data can switch the digits.
String formatDateTimeShort(DateTime value, {DateTime? now}) {
  final local = value.toLocal();
  final today = (now ?? DateTime.now()).toLocal();
  String two(int n) => n.toString().padLeft(2, '0');
  final time = '${two(local.hour)}:${two(local.minute)}';
  final sameDay = local.year == today.year && local.month == today.month && local.day == today.day;
  return sameDay ? time : '${local.day}/${local.month}/${local.year} $time';
}
