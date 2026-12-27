# Sign-in providers: setup guide for the client (Google, Apple, SMS, email)

For: the client (owner of the Google/Firebase and Apple developer accounts, SRS OQ-9).
Status: B1 M1 (2026-12-19). The platform already contains the code. Until you finish the steps below, **Google and Apple
sign-in answer "token not valid"** (empty client ids) and SMS/email codes are written to a development log instead of
being sent. Nothing here needs a secret to be stored in the repository.

> **To confirm:** the app id `sa.masar.client` (Android package and iOS bundle id) is the working name from the
> Flutter shell. Decide the final id **before** you create the projects: it cannot be changed afterwards in the stores.

## 1. How the platform checks a Google/Apple sign-in

The app (or the web page) signs the user in with Google/Apple and sends the provider's **ID token** to the API
(`POST /api/v1/auth/external/google` or `/apple`). The API downloads the provider's public keys and checks the
signature, the issuer, the expiry and the **audience (`aud`)**. The audience must be one of the client ids you
configure in section 4. The API stores no Google/Apple password and needs **no client secret and no `.p8` key** for this.
(The `.p8` is only needed if the platform one day calls Apple's server APIs, for example to revoke tokens; not in Phase 1.)

## 2. Google / Firebase

1. Go to <https://console.firebase.google.com> with the company Google account, create a project (for example
   "Masar") and, when asked, link or create a Google Cloud project. Keep the same project for Android, iOS and web.
2. **Authentication → Sign-in method → Google → Enable.** Set the public project name and the support email.
3. **Google Cloud console → APIs & Services → OAuth consent screen:** user type *External*, app name, support email,
   logo, authorized domain (the platform's domain), links to the privacy policy and terms (AR/EN), developer contact.
   Scopes: only `openid`, `email`, `profile`. Publish the app (move it from *Testing* to *In production*), otherwise only
   listed test users can sign in.
4. **Create three OAuth client ids** (Google Cloud → APIs & Services → Credentials → Create credentials → OAuth client ID):

   | Type | Needed values | Used by |
   |---|---|---|
   | Web application | Authorized JavaScript origins: the web app origins (`https://<domain>`, and `http://localhost:5180` for development). No redirect needed for the one-tap / button flow | Web app |
   | Android | Package name `sa.masar.client` (confirmed 2026-12-23) and the **SHA-1** fingerprint of the signing key (below) | Flutter Android |
   | iOS | Bundle id `sa.masar.client` (confirmed 2026-12-23), Apple team id | Flutter iOS |

   Firebase creates some of these when you register the apps (Project settings → *Your apps* → add Android / iOS / Web).
5. **SHA-1 / SHA-256 of the Android signing key.** Register **each** key that signs the app:
   - debug key (developers): `keytool -list -v -keystore %USERPROFILE%\.android\debug.keystore -alias androiddebugkey -storepass android -keypass android`
   - release/upload key: `keytool -list -v -keystore <release.jks> -alias <alias>`
   - if you use **Play App Signing**, also add the SHA-1/SHA-256 shown in Play Console → *App integrity → App signing*
     (this is the key users' devices actually see).
   Paste the SHA-1 (and SHA-256) into Firebase → Project settings → your Android app → *Add fingerprint*.
6. Download `google-services.json` (Android) and `GoogleService-Info.plist` (iOS) for the mobile team. They are not
   secrets in the cryptographic sense, but the mobile README says where to put them; do not commit them to a public repository.
7. In the Flutter app the **web client id** is the "server client id" used to obtain the ID token; the API must therefore
   accept the web, Android and iOS client ids in `aud` (all three go to `ExternalAuth:GoogleClientIds`).

## 3. Apple (Sign in with Apple)

Needs a paid Apple Developer Program account (owner: the client). Sign in with Apple is required by the App Store
because the app offers Google sign-in (NFR-16).

1. <https://developer.apple.com/account> → **Certificates, Identifiers & Profiles → Identifiers → App IDs →** create or open
   the App ID with bundle id `sa.masar.client` (confirmed 2026-12-23) → enable the capability **Sign in with Apple**.
2. Same screen, **Identifiers → Services IDs → +**: create a Services ID (for example `sa.masar.web`). This is the
   **web client id**. Enable *Sign in with Apple* → *Configure*: primary App ID = the one above;
   **Domains and subdomains** = the web domain (no scheme, no path); **Return URLs** = the web page that completes the
   sign-in (for example `https://<domain>/auth/apple/callback`; the web team confirms the exact path). Apple does not
   accept `localhost`; for local web tests use a tunnel domain or test Apple sign-in on the staging/cloud domain.
3. Note your **Team ID** (top right of the account page or *Membership details*).
4. **Keys → +** → *Sign in with Apple* → choose the primary App ID → download the `.p8` once and note the **Key ID**.
   Keep the `.p8` in the company password vault. **Not required in Phase 1** (section 1); create it now only if you want
   it ready. Never send it by chat or email and never put it in the repository.
5. In Xcode (or the mobile team's Codemagic/CI) add the *Sign in with Apple* capability to the iOS target.
6. Apple's "Hide my email" gives a private relay address (`…@privaterelay.appleid.com`). The platform never matches an
   account by a relay address (FR-04): the user is recognized by the Apple id.

## 4. What the developers set (names only; values come from sections 2 and 3)

Client ids are not secrets, but they are configuration of the environment, so they are set outside the repository
(`appsettings.json` keeps empty lists). Use the API project `src/api/src/Platform.Api`.

| Key | Value | Notes |
|---|---|---|
| `ExternalAuth:GoogleClientIds:0` | Web OAuth client id (`…apps.googleusercontent.com`) | accepted `aud` of Google tokens |
| `ExternalAuth:GoogleClientIds:1` | Android OAuth client id | |
| `ExternalAuth:GoogleClientIds:2` | iOS OAuth client id | |
| `ExternalAuth:AppleClientIds:0` | Services ID (web), for example `sa.masar.web` | accepted `aud` of Apple tokens |
| `ExternalAuth:AppleClientIds:1` | iOS bundle id `sa.masar.client` (confirmed 2026-12-23) | the native iOS token has the bundle id as `aud` |
| `ExternalAuth:GoogleJwksUrl`, `ExternalAuth:AppleJwksUrl` | defaults are the providers' public key URLs | change only for tests |
| `ExternalAuth:JwksCacheMinutes`, `ExternalAuth:ClockSkewSeconds` | 360 / 60 | optional |

Development (user-secrets, run in `src/api/src/Platform.Api`):

```powershell
dotnet user-secrets set "ExternalAuth:GoogleClientIds:0" "<web client id>"
dotnet user-secrets set "ExternalAuth:GoogleClientIds:1" "<android client id>"
dotnet user-secrets set "ExternalAuth:GoogleClientIds:2" "<ios client id>"
dotnet user-secrets set "ExternalAuth:AppleClientIds:0" "<services id>"
dotnet user-secrets set "ExternalAuth:AppleClientIds:1" "sa.masar.client"
```

Staging/production (environment variables; double underscore = colon):
`ExternalAuth__GoogleClientIds__0`, `ExternalAuth__GoogleClientIds__1`, `ExternalAuth__GoogleClientIds__2`,
`ExternalAuth__AppleClientIds__0`, `ExternalAuth__AppleClientIds__1`. Restart the API after changing them.
The local staging scripts read the same names from the environment's secret store (`docs/operations/environments.md`).

Other keys used by the sign-in code (already have defaults): `Auth:WebBaseUrl` (the web origin used in emailed links,
set it per environment), `Auth:RefreshCookieName`, `Auth:OtpMinutes`, `Auth:OtpPerDay`, `Auth:ReauthSeconds`,
`Jwt:*` (signing key created by `scripts/migrate.ps1`), `RateLimiting:*`.

## 5. How to check it works

1. Restart the API with the keys set. In the log there must be **no** warning "sign-in is not configured".
2. On a phone/emulator or the web page, sign in with Google. The API answers 200 with tokens; with a wrong or missing
   client id it answers 401 `unauthenticated` ("The sign-in token is not valid") and logs the reason at information level.
3. Common causes of failure: the Android SHA-1 is not registered (the app gets no token), the consent screen is still in
   *Testing*, the Services ID domain/return URL differs from the page, the iOS bundle id differs from the one in
   `AppleClientIds`, the phone clock is wrong.

## 6. SMS and email providers (later)

No provider is chosen yet (client decision: no SMS provider for now). The code sends through two interfaces in
`Platform.SharedKernel/Messaging.cs`:

- `ISmsSender.SendAsync(SmsMessage)`: mobile sign-in codes and the re-authentication code. The message carries the
  recipient (E.164), a template name (`otp-sign-in`, `otp-reauth`), the user's language (`AR`/`EN`), the text already
  rendered in that language and the data (`code`).
- `IEmailSender.SendAsync(EmailMessage)`: verification, password reset, invitation and admin second-factor emails, with the
  same shape (`email-verification`, `password-reset`, `admin-mfa`, subject and body already in the user's language).

Today the development senders in `Platform.Api/Senders/DevSenders.cs` write the messages to a log/file. To connect a
real provider a developer writes one class per interface (a Saudi-licensed SMS gateway registered with CST, an email
service with SPF/DKIM on the platform domain), reads its settings from user-secrets/environment variables (API key,
sender id, from address) and registers it in place of the development sender. No other code changes. For Saudi SMS the
sender id must be registered with the operators; allow some weeks. Arabic SMS must be sent as Unicode (70 characters per part).

## 7. Checklist for the client

- [x] Final app id decided: `sa.masar.client` (client, 2026-12-23)
- [ ] Firebase/Google Cloud project, consent screen published
- [ ] Web, Android and iOS OAuth client ids created; SHA-1/SHA-256 registered (debug, release, Play App Signing)
- [ ] Apple App ID with *Sign in with Apple*, Services ID with domain and return URL, Team ID noted
- [ ] The three Google ids and two Apple ids sent to the developers through the password vault (not by chat)
- [ ] Privacy policy and terms URLs (AR/EN) ready for the consent screen and the store listings
