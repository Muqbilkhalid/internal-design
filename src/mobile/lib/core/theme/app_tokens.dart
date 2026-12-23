import 'package:flutter/material.dart';

/// Design tokens (docs/design/tokens.json, light theme). The design system document wins on conflict.
abstract final class AppTokens {
  // Background
  static const Color bgCanvas = Color(0xFFFAF8F5);
  static const Color bgSurface = Color(0xFFFFFFFF);
  static const Color bgSubtle = Color(0xFFF3F0EB);
  static const Color bgSelected = Color(0xFFE2F0EE);

  // Text
  static const Color textPrimary = Color(0xFF1C1A17);
  static const Color textSecondary = Color(0xFF5C564E);
  static const Color textTertiary = Color(0xFF78716A);
  static const Color textOnAction = Color(0xFFFFFFFF);
  static const Color textLink = Color(0xFF1F5F5B);

  // Action
  static const Color actionPrimary = Color(0xFF1F5F5B);
  static const Color actionPrimaryHover = Color(0xFF184C49);
  static const Color actionPrimaryPressed = Color(0xFF123A38);
  static const Color actionAccent = Color(0xFFB4532A);
  static const Color actionDanger = Color(0xFFA3231B);

  // Border
  static const Color borderDefault = Color(0xFFE4DFD7);
  static const Color borderStrong = Color(0xFF8C857C);
  static const Color borderFocus = Color(0xFF1F5F5B);

  // Feedback
  static const Color success = Color(0xFF1E6B3A);
  static const Color warning = Color(0xFF7A4A05);
  static const Color error = Color(0xFFA3231B);
  static const Color info = Color(0xFF1D4E89);

  // Space (dp)
  static const double space1 = 4;
  static const double space2 = 8;
  static const double space3 = 12;
  static const double space4 = 16;
  static const double space5 = 20;
  static const double space6 = 24;
  static const double space8 = 32;
  static const double space10 = 40;
  static const double space12 = 48;

  // Radius
  static const double radiusSm = 4;
  static const double radiusMd = 8;
  static const double radiusLg = 12;
  static const double radiusXl = 16;

  // Sizes
  static const double touchTarget = 48;
  static const double iconLg = 24;

  // Motion (ms)
  static const Duration motionFast = Duration(milliseconds: 120);
  static const Duration motionBase = Duration(milliseconds: 200);
}

/// Status tones (fg/bg pairs) for status chips; used from t2 onward.
class AppTone {
  const AppTone(this.fg, this.bg);

  final Color fg;
  final Color bg;

  static const neutral = AppTone(Color(0xFF4A453F), Color(0xFFEFECE7));
  static const info = AppTone(Color(0xFF1D4E89), Color(0xFFE6EFF9));
  static const warning = AppTone(Color(0xFF7A4A05), Color(0xFFFCF1DC));
  static const client = AppTone(Color(0xFF5B3A8C), Color(0xFFEFE8F8));
  static const progress = AppTone(Color(0xFF1F5F5B), Color(0xFFE2F0EE));
  static const revision = AppTone(Color(0xFF8A3A12), Color(0xFFFBEADF));
  static const paused = AppTone(Color(0xFF3F4A5A), Color(0xFFE8ECF1));
  static const success = AppTone(Color(0xFF1E6B3A), Color(0xFFE3F3E8));
  static const danger = AppTone(Color(0xFFA3231B), Color(0xFFFBE7E5));
}
