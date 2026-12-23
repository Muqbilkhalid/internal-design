/// Filters of the projects list (`GET /projects`, p7 M2 FR-65). Only what the client app uses.
class ProjectQuery {
  const ProjectQuery({this.status, this.past, this.hasUnread, this.text, this.sort});

  /// A `ProjectStatuses` value, or null for all.
  final String? status;

  /// `Past=true` = COMPLETED or CANCELLED, `Past=false` = DRAFT or ACTIVE, null = both.
  final bool? past;

  /// `HasUnread=true` = only chats with unread messages for the caller.
  final bool? hasUnread;

  /// `Q`: free text (title, reference, city).
  final String? text;

  /// `Sort`: `-updatedAt` (server default), `-createdAt`, `-lastMessageAt`.
  final String? sort;

  static const String sortUpdated = '-updatedAt';
  static const String sortLastMessage = '-lastMessageAt';

  bool get isFiltered => status != null || past != null || hasUnread == true || (text ?? '').trim().isNotEmpty;

  ProjectQuery copyWith({
    String? status,
    bool clearStatus = false,
    bool? past,
    bool clearPast = false,
    bool? hasUnread,
    bool clearHasUnread = false,
    String? text,
    bool clearText = false,
    String? sort,
  }) =>
      ProjectQuery(
        status: clearStatus ? null : (status ?? this.status),
        past: clearPast ? null : (past ?? this.past),
        hasUnread: clearHasUnread ? null : (hasUnread ?? this.hasUnread),
        text: clearText ? null : (text ?? this.text),
        sort: sort ?? this.sort,
      );

  /// Query-string map with the contract's PascalCase names; null and empty values are left out.
  Map<String, Object> toQueryParameters() => {
        if (status != null) 'Status': status!,
        if (past != null) 'Past': past!,
        if (hasUnread != null) 'HasUnread': hasUnread!,
        if ((text ?? '').trim().isNotEmpty) 'Q': text!.trim(),
        if (sort != null) 'Sort': sort!,
      };

  @override
  bool operator ==(Object other) =>
      other is ProjectQuery &&
      other.status == status &&
      other.past == past &&
      other.hasUnread == hasUnread &&
      other.text == text &&
      other.sort == sort;

  @override
  int get hashCode => Object.hash(status, past, hasUnread, text, sort);
}
