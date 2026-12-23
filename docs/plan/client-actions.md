# What the client needs to do (accounts, setup, decisions)

Version 1.0 · 2026-12-21 · PM. One list of everything that needs the client (owner of the accounts and the decisions),
with the steps, what can be automated, and when each item is needed. The technical details of Google and Apple
sign-in are in `docs/operations/auth-providers-setup.md`. This file says **what** and **when**; that one says **which
values go where**.

**Never send passwords, `.p8` keys or other secrets by chat or email.** Keep them in a password vault. Client ids,
bundle ids and the Team ID are not secrets.

## 0. Summary: what blocks what

| # | Item | Needed by | Blocks |
|---|---|---|---|
| 1 | Final app id (bundle id / package name) | **Before** creating Firebase/Apple apps | Everything in §2 and §3 |
| 2 | Mac ready for mobile tests (§4) | Now (the app has never been compiled) | Testing the mobile app |
| 3 | Firebase / Google project and OAuth ids (§2) | During B2 | Real Google sign-in |
| 4 | Apple App ID, Services ID, Team ID (§3) | During B2 | Real Apple sign-in, iOS builds |
| 5 | Decisions and content (§6) | Before the end of B3 | Final texts in the apps |
| 6 | Email and SMS providers (§5) | Before B5 (UAT) | Real emails and SMS (today they go to a local folder) |
| 7 | Cloud provider (Saudi region), domain, DNS (§7) | Before B5 | Cloud staging, production |
| 8 | Store accounts and listings (§8) | Before R1 (release) | Publishing |
| 9 | Housekeeping on this server (§9) | Any time | Nothing (tidiness and safety) |

## 1. Decide the app id first

- Working value: `sa.masar.masar_client`, used as both the Android package name and the iOS bundle id.
- It **cannot be changed** after the app is published, and Google/Apple ids are created for it. Pick the final one
  now, for example `sa.<company>.client`, and tell the PM.
- Also decide the app's public name, in Arabic and English.

## 2. Google / Firebase

**Manual steps** (about 30–60 minutes, in a browser, with the company Google account):
1. Create the Firebase project at <https://console.firebase.google.com> and link a Google Cloud project.
2. Turn on Authentication → Sign-in method → **Google**.
3. Fill in the OAuth consent screen: app name, support email, logo, domain, privacy and terms links. Then publish it
   (move it out of *Testing*).
4. Register the apps: **Android** (package = app id), **iOS** (bundle id = app id) and **Web**.
5. Add the Android **SHA-1/SHA-256** fingerprints. The mobile developer gives you the debug one, and the release one
   comes later with the store key.
6. Send the developers the **web, Android and iOS client ids**, and the files `google-services.json` and
   `GoogleService-Info.plist`, through the vault.
7. Later, for push notifications (B4): enable Cloud Messaging. On iOS this also needs the Apple push key (§3 step 5).

**Can it be automated?** Partly.
- Can be scripted, with the Firebase CLI and FlutterFire, run once on the Mac after `firebase login`:
  - `firebase projects:create`
  - `flutterfire configure` registers the Android, iOS and web apps and writes the config files into the Flutter project
  - `firebase apps:android:sha:create` adds the SHA fingerprints

  A developer can run these for you on the Mac over SSH (§4), but you must do the `firebase login` yourself, because it
  is your Google account.
- **Stays manual:** the OAuth consent screen (Google requires the console for branding, verification and publishing),
  and checking the OAuth client ids that Firebase creates.

## 3. Apple (Developer Program)

You need a **paid Apple Developer Program** membership for the company, which is $99 a year. Enrolling as an
organisation needs a D-U-N-S number.

**Manual steps** (about 30 minutes at <https://developer.apple.com/account>):
1. Note your **Team ID**, shown on the membership page.
2. Under Identifiers → **App ID**: create it with the bundle id = app id, and enable **Sign in with Apple** (and later
   Push Notifications).
3. Under Identifiers → **Services ID** (for web sign-in), for example `sa.<company>.web`: enable Sign in with Apple,
   then enter the web **domain** and the **return URL**. The return URL comes from the developers; Apple does not
   accept `localhost`, so this waits for the staging domain (§7).
4. Send the developers the Team ID, the bundle id and the Services ID. These are not secrets.
5. Later (B4, push notifications): Keys → create an **APNs key** (a `.p8` file) and upload it to Firebase Cloud
   Messaging. Keep the `.p8` in the vault; it can only be downloaded once.
6. Later (R1): create the app record in **App Store Connect**.

**Can it be automated?** Partly.
- Can be scripted: with an **App Store Connect API key** (Users and Access → Integrations → create a key with the
  *App Manager* role), the bundle id and its capabilities (Sign in with Apple, Push) can be created by script, for
  example with `fastlane produce`. Later the same key lets fastlane create the App Store Connect app, upload builds to
  TestFlight and fill in the store metadata.
- Keep the API key (`.p8`, Key ID, Issuer ID) in the vault. The script would run on the Mac (§4) and read the key
  from there.
- **Stays manual:** enrolment and the agreements, the Services ID with its domain and return URL (simple in the portal
  and not reliably scriptable), and the APNs key download.
- Recommendation: do steps 1–4 by hand now, because it's quicker than setting up automation for one-time work. Set up
  the App Store Connect API key before R1, so builds and uploads can be scripted.

## 4. The Mac (mobile tests)

The Flutter app has **never been compiled** (there is no Flutter on this server). The Mac is where it gets built and
tested on the iOS simulator, and on the Android emulator if Android Studio is installed.

### 4.1 One-time setup on the Mac
1. **Xcode** from the App Store. Open it once, accept the licence and let it install the extra components. Then run:
   `sudo xcodebuild -license accept` and `xcodebuild -runFirstLaunch`
2. **iOS simulator runtime:** Xcode → Settings → Components (or Platforms) → install the latest iOS.
3. **Command Line Tools:** `xcode-select --install` (skip if already installed).
4. **CocoaPods:** `brew install cocoapods`, or `sudo gem install cocoapods`.
5. **Flutter** (already installed): check that `flutter --version` is 3.32 or newer, then `flutter doctor`. Fix
   whatever it marks red for iOS.
6. **Android** (optional, to test Android on the Mac too): install Android Studio, then the SDK and an emulator (API
   34/35). Run `flutter doctor --android-licenses`.
7. **Node.js and the Firebase CLI** (only for the §2 automation): `brew install node`,
   `npm install -g firebase-tools`, `dart pub global activate flutterfire_cli`.

### 4.2 Option A (recommended): let the team test on the Mac over SSH
The agents run on this Windows server and would control the Mac through SSH. They would copy the code, run
`flutter analyze` and `flutter test`, start the simulator, run the app, and take screenshots in Arabic and English.
1. **Create a separate macOS user** for the agents, for example `ci-agent`, with the tools above usable by that user.
   Your personal account stays untouched.
2. Turn on System Settings → General → Sharing → **Remote Login**, for that user only.
3. **SSH key from this server:** in PowerShell on the server, run `ssh-keygen -t ed25519` (keep the default path and
   no passphrase). Then copy the content of `%USERPROFILE%\.ssh\id_ed25519.pub` into
   `/Users/ci-agent/.ssh/authorized_keys` on the Mac.
4. **Network:** this server must reach the Mac, either on the same network/VPN or through a tunnel you choose. Test it
   from the server with `ssh ci-agent@<mac-address> "flutter --version"`.
5. **Simulator needs a logged-in session:** keep the Mac awake (System Settings → Energy, prevent sleep) and logged in
   to `ci-agent` while tests run.
6. **API access from the Mac:** the app on the simulator must reach the API on this server. The agents open a reverse
   SSH tunnel, so the Mac's `localhost:5189` points to the server. Nothing else is needed.
7. **In ClaudeLocal:** allow `ssh` and `scp` for the Mobile Developer, the Tech Lead and the QA Tester.
8. Send the PM the Mac's address and the user name. **No password**: the key handles access.

### 4.3 Option B: you run it yourself
Copy `src/mobile` to the Mac, or clone the repository once it is committed. Then follow `src/mobile/README.md`
§2–§8 and §8b, and paste the output of `flutter analyze` and `flutter test` plus the checklist results into the chat.

### 4.4 Can it be automated?
Yes, once Option A is set up. The whole run can be one script on the server: copy the code, analyze, test, boot the
simulator, run the integration tests, take screenshots and bring them back. The team writes it in the first mobile
milestone of B2. A real iPhone needs signing with your Apple account (§3); the simulator does not.

## 5. Email and SMS providers

- **Email** (needed before UAT, B5): pick a provider that can send from the platform domain, with SPF and DKIM records
  in your DNS. The developers need the provider name, an API key (through the vault) and the sender address.
- **SMS** (needed before UAT): a Saudi-licensed SMS gateway. The **sender name must be registered** with the Saudi
  operators, which can take a few weeks, so start early. The developers need the API key and the sender id.
- Until then, emails and codes are written to a local folder on this server
  (`%LOCALAPPDATA%\Platform\dev-outbox`).
- **Not automatable:** contracts and sender registration are business steps.

## 6. Decisions and content to approve

- [ ] Last onboarding slide: two buttons as designed ("Create account" + "Sign in") or one "Start" button.
      [PM recommends: two buttons.] See the onboarding design (phase "Onboarding mockup").
- [ ] Arabic and English descriptions of the 16 catalog services (drafts are in the admin catalog screen).
- [ ] The Arabic labels table: screen texts, statuses, messages (team drafts).
- [ ] Privacy policy and terms of use in Arabic and English. These are needed for the Google consent screen, the store
      listings and sign-up (today the version is assumed to be "1.0"). Usually written by your legal adviser.
- [ ] App name and logo for the stores and the Google consent screen.

## 7. Cloud, domain and DNS

- Choose the **cloud provider with a Saudi region**: needed for cloud staging, then production (decision 2026-12-18:
  "later").
- **Domain** for the web app and the API, with DNS access for the developers (records for the web, API, email SPF/DKIM
  and Apple's domain check).
- After that, the DevOps engineer sets up the cloud with Docker (prepared in `infra/cloud/`).

## 8. Store accounts (before release R1)

- **Google Play Console**: an organisation account ($25 one-time, with identity verification, which can take days).
  Create the app record, then later the release key and Play App Signing. Add its SHA-1 to Firebase (§2 step 5).
- **App Store Connect**: the app record, with name, privacy details and screenshots. You upload the builds, or the team
  scripts it with the API key (§3).
- Store listings in Arabic and English: description, screenshots, privacy labels, support URL.
- **Uploads and production deploys are done by you** (decision of the release phase).

## 9. Housekeeping on this server (any time)

- Delete `%TEMP%\qa-admin-pw.txt`. It holds a dev test password.
- Delete these leftover files:
  - the 3 `.tmp` files in `src\web\scripts`
  - `docs\database\reviews\row18.tmp`
  - the 6 `.log` files in the repository root
  - the template leftovers from B0: `Class1.cs`, `UnitTest1.cs`, `WeatherForecast*` and `Platform.Api.http` in
    `src\api`, then `src\api\Directory.Build.targets`
- **Git:** nothing is committed yet. Before the first commit, run `git rm -r --cached .claudelocal-backup`. You do the
  commits.
- The dev and staging admin passwords are random. When you need to sign in, set one with `DbTool set-password`.

## 10. Checklist

- [ ] 1 Final app id and app name
- [ ] 2 Mac set up (§4.1), plus Option A (§4.2) or Option B (§4.3)
- [ ] 3 Firebase / Google done, ids sent (§2)
- [ ] 4 Apple App ID, Services ID and Team ID sent (§3)
- [ ] 5 Decisions and content (§6)
- [ ] 6 Email and SMS providers (§5)
- [ ] 7 Cloud, domain, DNS (§7)
- [ ] 8 Store accounts (§8)
- [ ] 9 Housekeeping (§9)
