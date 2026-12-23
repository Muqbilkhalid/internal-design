import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';

/// Shared-preferences key of the "first launch is over" flag (not a secret; the non-secure store).
const String onboardingDoneKey = 'onboarding_done';

/// True once the user finished or skipped CM-01. Unset (false) only on a fresh install.
final onboardingDoneProvider = NotifierProvider<OnboardingController, bool>(
  OnboardingController.new,
);

class OnboardingController extends Notifier<bool> {
  @override
  bool build() =>
      ref.read(sharedPreferencesProvider).getBool(onboardingDoneKey) ?? false;

  /// Skip and Start both call this.
  Future<void> complete() async {
    state = true;
    await ref.read(sharedPreferencesProvider).setBool(onboardingDoneKey, true);
  }
}
