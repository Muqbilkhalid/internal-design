import 'package:flutter/material.dart';
import 'package:masar_client/core/theme/app_tokens.dart';

/// Widest the app content gets (MOB-SZ-01): on an iPad or any wide window the screens stay phone-sized and centred
/// instead of stretching forms, buttons and lists across the whole width.
const double appMaxContentWidth = 600;

/// Largest text scale the app honours (MOB-SZ-02). The system text size still works up to this value; beyond it the
/// layouts (fixed-size dots, toggles, tiles) no longer fit.
const double appMaxTextScale = 1.5;

/// Wraps the whole app once, from `MaterialApp.builder`: clamps the text scale and centres the content in a column
/// of at most [appMaxContentWidth]. Phones are narrower than that, so they look exactly as before.
class AppFrame extends StatelessWidget {
  const AppFrame({super.key, required this.child, this.maxWidth = appMaxContentWidth});

  final Widget child;
  final double maxWidth;

  @override
  Widget build(BuildContext context) {
    return MediaQuery.withClampedTextScaling(
      maxScaleFactor: appMaxTextScale,
      child: ColoredBox(
        color: AppTokens.bgCanvas, // the strips on both sides of the content column on wide screens
        child: Align(
          alignment: Alignment.topCenter,
          child: ConstrainedBox(
            constraints: BoxConstraints(maxWidth: maxWidth),
            child: child,
          ),
        ),
      ),
    );
  }
}
