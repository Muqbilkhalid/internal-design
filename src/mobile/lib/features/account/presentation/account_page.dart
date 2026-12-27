import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/account/application/language_sync.dart';
import 'package:masar_client/features/account/presentation/reauth_sheet.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

/// Sign-in methods of the signed-in account; reloaded after a link / unlink.
final loginMethodsProvider = FutureProvider.autoDispose<LoginMethods>(
  (ref) => ref.read(accountApiProvider).loginMethods(),
);

/// Account tab (CM-14): profile, language (saved to the account), sign-in methods (link / unlink one login per
/// provider), sign out and the entry to delete the account (CM-15).
class AccountPage extends ConsumerStatefulWidget {
  const AccountPage({super.key});

  @override
  ConsumerState<AccountPage> createState() => _AccountPageState();
}

class _AccountPageState extends ConsumerState<AccountPage> {
  final _formKey = GlobalKey<FormState>();
  final _name = TextEditingController();
  bool _nameLoaded = false;
  bool _saving = false;
  String? _profileError;
  String? _profileInfo;
  String? _loginsError;
  String? _loginsInfo;
  String? _busyProvider;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  Me? get _me => switch (ref.read(authControllerProvider)) {
        AuthSignedIn(:final me) => me,
        _ => null,
      };

  Future<void> _saveProfile() async {
    final me = _me;
    if (me == null || _saving || !(_formKey.currentState?.validate() ?? false)) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _saving = true;
      _profileError = null;
      _profileInfo = null;
    });
    try {
      final updated = await ref.read(accountApiProvider).updateProfile(
            fullName: _name.text,
            languageCode: me.languageCode,
          );
      ref.read(authControllerProvider.notifier).updateMe(updated);
      if (mounted) setState(() => _profileInfo = l10n.savedMessage);
    } on ApiException catch (e) {
      if (mounted) setState(() => _profileError = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _changeLanguage(String code) async {
    final messenger = ScaffoldMessenger.of(context);
    final saved = await ref.read(languageSyncProvider).change(code);
    if (!saved && mounted) {
      // The message is shown in the language the user just picked. Built from the code, not from the widget tree:
      // the tree only gets the new locale at the next frame, after this continuation has already run.
      final l10n = AppLocalizations(Locale(code));
      messenger.showSnackBar(SnackBar(content: Text(l10n.languageSyncFailed)));
    }
  }

  Future<void> _link(ExternalIdentityProvider provider) async {
    if (_busyProvider != null) return;
    final l10n = AppLocalizations.of(context);
    setState(() {
      _busyProvider = provider.id;
      _loginsError = null;
      _loginsInfo = null;
    });
    try {
      final credential = await provider.authenticate();
      if (credential == null) return;
      final api = ref.read(accountApiProvider);
      try {
        await api.linkLogin(
          provider: credential.provider,
          idToken: credential.idToken,
          nonce: credential.nonce,
        );
      } on ApiException catch (e) {
        // The server may ask for a fresh proof first.
        if (e.code != 'reauth_required') rethrow;
        final methods = await ref.read(loginMethodsProvider.future);
        if (!mounted) return;
        final token = await requestReauthToken(context, methods);
        if (token == null) return;
        await api.linkLogin(
          provider: credential.provider,
          idToken: credential.idToken,
          nonce: credential.nonce,
          reauthToken: token,
        );
      }
      ref.invalidate(loginMethodsProvider);
      if (mounted) setState(() => _loginsInfo = l10n.providerLinked);
    } on ExternalSignInException {
      if (mounted) setState(() => _loginsError = l10n.providerFailed);
    } on ApiException catch (e) {
      // 409 provider_already_linked: this provider account belongs to someone else, or you have one already.
      if (mounted) setState(() => _loginsError = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busyProvider = null);
    }
  }

  Future<void> _unlink(String provider, LoginMethods methods) async {
    if (_busyProvider != null) return;
    final l10n = AppLocalizations.of(context);
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(l10n.unlinkConfirmTitle),
        content: Text(l10n.unlinkConfirmBody),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: Text(l10n.actionCancel),
          ),
          TextButton(
            key: const Key('unlink-confirm'),
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(l10n.unlinkAction),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;
    final token = await requestReauthToken(context, methods);
    if (token == null) return;
    setState(() {
      _busyProvider = provider;
      _loginsError = null;
      _loginsInfo = null;
    });
    try {
      await ref
          .read(accountApiProvider)
          .unlinkLogin(provider: provider, reauthToken: token);
      ref.invalidate(loginMethodsProvider);
      if (mounted) setState(() => _loginsInfo = l10n.providerUnlinked);
    } on ApiException catch (e) {
      // 422 last_sign_in_method: the last way to sign in cannot be removed.
      if (mounted) setState(() => _loginsError = apiErrorText(l10n, e));
    } finally {
      if (mounted) setState(() => _busyProvider = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final auth = ref.watch(authControllerProvider);
    final me = auth is AuthSignedIn ? auth.me : null;
    if (me != null && !_nameLoaded) {
      _name.text = me.fullName;
      _nameLoaded = true;
    }
    final locale = ref.watch(localeControllerProvider);
    final methods = ref.watch(loginMethodsProvider);
    final providers = ref
        .watch(externalProvidersProvider)
        .values
        .where((p) => p.isSupportedOnPlatform)
        .toList();

    return Scaffold(
      appBar: AppBar(title: Text(l10n.accountTitle)),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsetsDirectional.all(AppTokens.space6),
          children: [
            Text(l10n.profileSection, style: theme.textTheme.titleMedium),
            const SizedBox(height: AppTokens.space3),
            Form(
              key: _formKey,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  TextFormField(
                    key: const Key('account-name'),
                    controller: _name,
                    enabled: !_saving,
                    textInputAction: TextInputAction.done,
                    decoration: InputDecoration(labelText: l10n.fullNameLabel),
                    validator: fieldValidator(l10n, Validators.fullName),
                    onFieldSubmitted: (_) => _saveProfile(),
                  ),
                  if ((me?.email ?? '').isNotEmpty) ...[
                    const SizedBox(height: AppTokens.space3),
                    Text(l10n.emailLabel, style: theme.textTheme.bodySmall),
                    Text(
                      me!.email!,
                      textDirection: TextDirection.ltr,
                      textAlign: TextAlign.start,
                      style: theme.textTheme.bodyLarge,
                    ),
                  ],
                ],
              ),
            ),
            ErrorMessage(_profileError),
            InfoMessage(_profileInfo),
            const SizedBox(height: AppTokens.space3),
            Align(
              alignment: AlignmentDirectional.centerStart,
              child: SubmitButton(
                label: l10n.actionSave,
                loading: _saving,
                onPressed: _saveProfile,
              ),
            ),
            const Divider(height: AppTokens.space10),
            Text(l10n.languageSection, style: theme.textTheme.titleMedium),
            const SizedBox(height: AppTokens.space3),
            SegmentedButton<String>(
              key: const Key('account-language'),
              segments: [
                ButtonSegment(value: 'ar', label: Text(l10n.languageArabic)),
                ButtonSegment(value: 'en', label: Text(l10n.languageEnglish)),
              ],
              selected: {locale.languageCode},
              onSelectionChanged: (s) => _changeLanguage(s.first),
            ),
            const Divider(height: AppTokens.space10),
            Text(l10n.loginsSection, style: theme.textTheme.titleMedium),
            const SizedBox(height: AppTokens.space3),
            methods.when(
              loading: () => const Center(
                child: Padding(
                  padding: EdgeInsets.all(AppTokens.space4),
                  child: CircularProgressIndicator(),
                ),
              ),
              error: (_, __) => Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(l10n.loginsLoadFailed),
                  TextButton(
                    key: const Key('logins-retry'),
                    onPressed: () => ref.invalidate(loginMethodsProvider),
                    child: Text(l10n.retry),
                  ),
                ],
              ),
              data: (data) => Column(
                children: [
                  _MethodRow(
                    label: l10n.passwordMethod,
                    detail: data.hasPassword ? l10n.linkedLabel : l10n.notLinkedLabel,
                  ),
                  _MethodRow(
                    label: l10n.mobileMethod,
                    detail: (data.mobile ?? '').isEmpty ? l10n.notLinkedLabel : data.mobile!,
                    detailLtr: (data.mobile ?? '').isNotEmpty,
                  ),
                  for (final p in providers)
                    _ProviderRow(
                      provider: p,
                      linked: data.login(p.id),
                      busy: _busyProvider == p.id,
                      disabled: _busyProvider != null,
                      onLink: () => _link(p),
                      onUnlink: () => _unlink(p.id, data),
                    ),
                ],
              ),
            ),
            ErrorMessage(_loginsError),
            InfoMessage(_loginsInfo),
            const Divider(height: AppTokens.space10),
            OutlinedButton(
              key: const Key('account-sign-out'),
              style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
              onPressed: () => ref.read(authControllerProvider.notifier).signOut(),
              child: Text(l10n.signOut),
            ),
            const SizedBox(height: AppTokens.space3),
            TextButton(
              key: const Key('account-delete'),
              style: TextButton.styleFrom(foregroundColor: AppTokens.actionDanger),
              onPressed: () => context.push(AppRoutes.deleteAccount),
              child: Text(l10n.deleteAccountLink),
            ),
          ],
        ),
      ),
    );
  }
}

class _MethodRow extends StatelessWidget {
  const _MethodRow({required this.label, required this.detail, this.detailLtr = false});

  final String label;
  final String detail;
  final bool detailLtr;

  @override
  Widget build(BuildContext context) {
    return ListTile(
      contentPadding: EdgeInsets.zero,
      title: Text(label),
      trailing: Text(detail, textDirection: detailLtr ? TextDirection.ltr : null),
    );
  }
}

class _ProviderRow extends StatelessWidget {
  const _ProviderRow({
    required this.provider,
    required this.linked,
    required this.busy,
    required this.disabled,
    required this.onLink,
    required this.onUnlink,
  });

  final ExternalIdentityProvider provider;
  final LinkedLogin? linked;
  final bool busy;
  final bool disabled;
  final VoidCallback onLink;
  final VoidCallback onUnlink;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final isLinked = linked != null;
    final canLink = provider.isConfigured;
    return ListTile(
      key: Key('row-${provider.id}'),
      contentPadding: EdgeInsets.zero,
      title: Text(l10n.providerName(provider.id)),
      subtitle: isLinked
          ? Text(
              linked!.email ?? l10n.linkedLabel,
              textDirection: (linked!.email ?? '').isEmpty ? null : TextDirection.ltr,
            )
          : Text(canLink ? l10n.notLinkedLabel : l10n.providerNotConfigured),
      trailing: busy
          ? const SizedBox(
              width: 20,
              height: 20,
              child: CircularProgressIndicator(strokeWidth: 2),
            )
          : TextButton(
              key: Key('${isLinked ? 'unlink' : 'link'}-${provider.id}'),
              // Unlinking needs no provider ID; linking does.
              onPressed: disabled || (!isLinked && !canLink)
                  ? null
                  : (isLinked ? onUnlink : onLink),
              child: Text(isLinked ? l10n.unlinkAction : l10n.linkAction),
            ),
    );
  }
}
