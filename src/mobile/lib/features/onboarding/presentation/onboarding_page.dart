import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_svg/flutter_svg.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/onboarding_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/account/application/language_sync.dart';
import 'package:masar_client/features/onboarding/application/onboarding_controller.dart';

/// SVG khatam illustrations of the 3 slides (assets/onboarding, declared in pubspec.yaml).
const List<String> onboardingIllustrations = [
  'assets/onboarding/slide1.svg',
  'assets/onboarding/slide2.svg',
  'assets/onboarding/slide3.svg',
];

/// CM-01 Onboarding, variant A (approved, p4 M1): 3 intro slides, a dot indicator, Skip, Next and the AR / EN choice.
/// The last slide shows [Create account] (accent button, opens sign-up) and [Sign in]; Skip is hidden there.
/// Shown only while the local flag `onboarding_done` is unset (see the router redirect).
/// The PageView follows the text direction, so in Arabic the slides advance right-to-left.
class OnboardingPage extends ConsumerStatefulWidget {
  const OnboardingPage({super.key});

  @override
  ConsumerState<OnboardingPage> createState() => _OnboardingPageState();
}

class _OnboardingPageState extends ConsumerState<OnboardingPage> {
  static const int _slideCount = 3;
  final PageController _controller = PageController();
  int _index = 0;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  /// Skip, Create account and Sign in all set the flag first. Skip and Sign in open sign-in, Create account opens
  /// sign-up (variant A, p4 M1). The redirect also keeps a signed-in user off this route.
  Future<void> _finish(String route) async {
    await ref.read(onboardingDoneProvider.notifier).complete();
    if (!mounted) return;
    context.go(route);
  }

  void _next() {
    _controller.nextPage(duration: AppTokens.motionBase, curve: Curves.easeOut);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final locale = ref.watch(localeControllerProvider);
    final isLast = _index == _slideCount - 1;
    final slides = [
      (onboardingIllustrations[0], l10n.onboardingSlide1Title, l10n.onboardingSlide1Body),
      (onboardingIllustrations[1], l10n.onboardingSlide2Title, l10n.onboardingSlide2Body),
      (onboardingIllustrations[2], l10n.onboardingSlide3Title, l10n.onboardingSlide3Body),
    ];
    final accentStyle = FilledButton.styleFrom(
      backgroundColor: AppTokens.actionAccent,
      foregroundColor: Colors.white,
    );

    return Scaffold(
      backgroundColor: AppTokens.bgCanvas,
      body: SafeArea(
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsetsDirectional.fromSTEB(
                  AppTokens.space4, AppTokens.space2, AppTokens.space4, 0),
              child: Row(
                children: [
                  // Skip is hidden on the last slide: the choice there is Create account or Sign in.
                  if (isLast)
                    const SizedBox(height: AppTokens.touchTarget)
                  else
                    TextButton(
                      key: const Key('onboarding-skip'),
                      onPressed: () => _finish(AppRoutes.signIn),
                      child: Text(l10n.onboardingSkip),
                    ),
                  // Takes the space Skip leaves and shrinks to fit it (large text), so Skip is never pushed off.
                  Expanded(
                    child: Align(
                      alignment: AlignmentDirectional.centerEnd,
                      child: FittedBox(
                        fit: BoxFit.scaleDown,
                        child: Semantics(
                          label: l10n.onboardingLanguageLabel,
                          child: SegmentedButton<String>(
                            key: const Key('onboarding-language'),
                            showSelectedIcon: false,
                            segments: const [
                              ButtonSegment(value: 'ar', label: Text('العربية')),
                              ButtonSegment(value: 'en', label: Text('English')),
                            ],
                            selected: {locale.languageCode},
                            onSelectionChanged: (value) =>
                                ref.read(languageSyncProvider).change(value.first),
                          ),
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            ),
            Expanded(
              child: PageView.builder(
                key: const Key('onboarding-pages'),
                controller: _controller,
                itemCount: _slideCount,
                onPageChanged: (i) => setState(() => _index = i),
                itemBuilder: (context, i) {
                  final (asset, title, body) = slides[i];
                  return _Slide(asset: asset, title: title, body: body);
                },
              ),
            ),
            Semantics(
              label: l10n.onboardingPageOf(_index + 1, _slideCount),
              child: Row(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  for (var i = 0; i < _slideCount; i++)
                    AnimatedContainer(
                      duration: AppTokens.motionFast,
                      margin: const EdgeInsets.symmetric(horizontal: AppTokens.space1),
                      width: i == _index ? AppTokens.space6 : AppTokens.space2,
                      height: AppTokens.space2,
                      decoration: BoxDecoration(
                        color: i == _index ? AppTokens.actionPrimary : AppTokens.borderDefault,
                        borderRadius: BorderRadius.circular(AppTokens.radiusSm),
                      ),
                    ),
                ],
              ),
            ),
            Padding(
              padding: const EdgeInsets.all(AppTokens.space6),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  ConstrainedBox(
                    constraints: const BoxConstraints(minHeight: AppTokens.touchTarget),
                    child: SizedBox(
                      width: double.infinity,
                      child: FilledButton(
                      key: Key(isLast ? 'onboarding-create' : 'onboarding-next'),
                      style: accentStyle,
                      onPressed: isLast ? () => _finish(AppRoutes.signUp) : _next,
                      child: Text(isLast ? l10n.onboardingCreateAccount : l10n.onboardingNext),
                    ),
                    ),
                  ),
                  if (isLast) ...[
                    const SizedBox(height: AppTokens.space2),
                    ConstrainedBox(
                      constraints: const BoxConstraints(minHeight: AppTokens.touchTarget),
                      child: SizedBox(
                        width: double.infinity,
                        child: TextButton(
                          key: const Key('onboarding-signin'),
                          onPressed: () => _finish(AppRoutes.signIn),
                          child: Text(l10n.onboardingSignIn),
                        ),
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Slide extends StatelessWidget {
  const _Slide({required this.asset, required this.title, required this.body});

  final String asset;
  final String title;
  final String body;

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    // Centered when there is room; scrolls instead of overflowing on short screens (the last slide has two buttons).
    return LayoutBuilder(
      builder: (context, box) => SingleChildScrollView(
        padding: const EdgeInsets.symmetric(horizontal: AppTokens.space8),
        child: ConstrainedBox(
          constraints: BoxConstraints(minHeight: box.maxHeight),
          child: Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                // Decorative (the title says it all): hidden from screen readers.
                ExcludeSemantics(
                  child: SvgPicture.asset(asset, width: 220, height: 220, key: const Key('onboarding-art')),
                ),
                const SizedBox(height: AppTokens.space8),
                Text(
                  title,
                  textAlign: TextAlign.center,
                  style: text.headlineSmall?.copyWith(color: AppTokens.textPrimary),
                ),
                const SizedBox(height: AppTokens.space3),
                Text(
                  body,
                  textAlign: TextAlign.center,
                  style: text.bodyLarge?.copyWith(color: AppTokens.textSecondary),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
