# Fonts (IBM Plex Sans Arabic + IBM Plex Sans)

Same families as `src/web` (`@fontsource/ibm-plex-sans-arabic`, `@fontsource/ibm-plex-sans`), SIL Open Font License 1.1.

**Why this folder has no font files yet:** Flutter loads TrueType/OpenType (`.ttf` / `.otf`) on iOS and Android. The web
app only has `.woff` / `.woff2` (npm packages), which the mobile engine does not accept, and the build run that wrote
this code could not copy or convert binary files.

## Add them (5 minutes, once)

1. Download the TTF files of the same two families: GitHub release of `IBM/plex` (IBM Plex Sans) and
   `IBM/plex` `IBM-Plex-Sans-Arabic`, or Google Fonts "IBM Plex Sans Arabic" and "IBM Plex Sans".
2. Copy exactly these six files here, with these names:
   - `IBMPlexSansArabic-Regular.ttf`, `IBMPlexSansArabic-Medium.ttf`, `IBMPlexSansArabic-SemiBold.ttf`
   - `IBMPlexSans-Regular.ttf`, `IBMPlexSans-Medium.ttf`, `IBMPlexSans-SemiBold.ttf`
3. In `pubspec.yaml` uncomment the `fonts:` block (the family names must stay `IBM Plex Sans Arabic` and
   `IBM Plex Sans`, the theme refers to them).
4. `flutter pub get`, run the app: Arabic text is now IBM Plex Sans Arabic, Latin text IBM Plex Sans.

Until then the app uses the platform font (works, only the look differs).
