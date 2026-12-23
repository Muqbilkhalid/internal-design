import 'package:flutter/material.dart';
import 'package:masar_client/core/theme/app_tokens.dart';

/// Font fallbacks from tokens.json. Only used if the font is installed or bundled later (see pubspec.yaml).
const List<String> _fontFallback = [
  'IBM Plex Sans Arabic',
  'IBM Plex Sans',
  'Noto Sans Arabic',
  'Noto Sans',
];

/// Builds the light theme from the design tokens. Line heights differ per language (tokens.json font.scale).
ThemeData buildAppTheme(Locale locale) {
  final isAr = locale.languageCode == 'ar';

  TextStyle style(double size, FontWeight weight, double lineHeightPx) {
    return TextStyle(
      fontSize: size,
      fontWeight: weight,
      height: lineHeightPx / size,
      color: AppTokens.textPrimary,
      fontFamilyFallback: _fontFallback,
      letterSpacing: 0,
    );
  }

  final textTheme = TextTheme(
    displaySmall: style(32, FontWeight.w700, isAr ? 48 : 40),
    headlineMedium: style(28, FontWeight.w700, isAr ? 42 : 36),
    headlineSmall: style(24, FontWeight.w600, isAr ? 36 : 32),
    titleLarge: style(20, FontWeight.w600, isAr ? 32 : 28),
    titleMedium: style(18, FontWeight.w600, isAr ? 28 : 26),
    bodyLarge: style(16, FontWeight.w400, isAr ? 28 : 24),
    bodyMedium: style(14, FontWeight.w400, isAr ? 24 : 20),
    labelLarge: style(16, FontWeight.w500, 24),
    labelMedium: style(14, FontWeight.w500, 20),
    bodySmall: style(12, FontWeight.w400, isAr ? 18 : 16),
  );

  const scheme = ColorScheme(
    brightness: Brightness.light,
    primary: AppTokens.actionPrimary,
    onPrimary: AppTokens.textOnAction,
    secondary: AppTokens.actionAccent,
    onSecondary: AppTokens.textOnAction,
    error: AppTokens.error,
    onError: AppTokens.textOnAction,
    surface: AppTokens.bgSurface,
    onSurface: AppTokens.textPrimary,
    onSurfaceVariant: AppTokens.textSecondary,
    outline: AppTokens.borderStrong,
    outlineVariant: AppTokens.borderDefault,
    surfaceContainerHighest: AppTokens.bgSubtle,
    primaryContainer: AppTokens.bgSelected,
    onPrimaryContainer: AppTokens.actionPrimaryPressed,
  );

  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    scaffoldBackgroundColor: AppTokens.bgCanvas,
    textTheme: textTheme,
    dividerColor: AppTokens.borderDefault,
    appBarTheme: AppBarTheme(
      backgroundColor: AppTokens.bgSurface,
      foregroundColor: AppTokens.textPrimary,
      elevation: 0,
      scrolledUnderElevation: 0,
      titleTextStyle: textTheme.titleLarge,
    ),
    navigationBarTheme: NavigationBarThemeData(
      backgroundColor: AppTokens.bgSurface,
      indicatorColor: AppTokens.bgSelected,
      height: 72,
      iconTheme: WidgetStateProperty.resolveWith((states) {
        final selected = states.contains(WidgetState.selected);
        return IconThemeData(
          size: AppTokens.iconLg,
          color: selected ? AppTokens.actionPrimary : AppTokens.textSecondary,
        );
      }),
      labelTextStyle: WidgetStateProperty.resolveWith((states) {
        final selected = states.contains(WidgetState.selected);
        return TextStyle(
          fontSize: 11,
          fontWeight: selected ? FontWeight.w600 : FontWeight.w400,
          color: selected ? AppTokens.actionPrimary : AppTokens.textSecondary,
          fontFamilyFallback: _fontFallback,
        );
      }),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size(AppTokens.touchTarget, AppTokens.touchTarget),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(AppTokens.radiusMd),
        ),
        textStyle: textTheme.labelLarge,
      ),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: AppTokens.bgSurface,
      contentPadding: const EdgeInsetsDirectional.symmetric(
        horizontal: AppTokens.space4,
        vertical: AppTokens.space3,
      ),
      border: OutlineInputBorder(
        borderRadius: BorderRadius.circular(AppTokens.radiusMd),
        borderSide: const BorderSide(color: AppTokens.borderStrong),
      ),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(AppTokens.radiusMd),
        borderSide: const BorderSide(color: AppTokens.borderStrong),
      ),
      focusedBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(AppTokens.radiusMd),
        borderSide: const BorderSide(color: AppTokens.borderFocus, width: 2),
      ),
    ),
  );
}
