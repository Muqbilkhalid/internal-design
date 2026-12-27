# CR-1: Real email, SMS and push providers, and cloud file storage (S3)

- **Raised:** 2026-12-23 by the PM, from p8 M5 (`docs/build/p8-m5-verification.md`)
- **Status:** waiting for the client's decision

## What and why
Every build phase used **dev senders**, which write emails, SMS and push messages to a local folder, and **local disk** for uploads. That followed the client's decisions of 2026-12-19 (no SMS provider yet) and 2026-12-18 (cloud chosen later).

Production now refuses to start with dev senders (p8 M1 `ProductionStartupGuard`). So before go-live the code needs:
1. a real **email** sender
2. a real **SMS** sender, for the OTP
3. a real **push** sender (Firebase Cloud Messaging, for the client app on Android and iOS)
4. **S3-compatible object storage** for uploads

Until item 4 is done, production can run only **one API instance**, with uploads on a single disk volume. That's acceptable for launch, but there's no scaling out and no high availability.

## Impact
- **Scope:** new code in the Notifications module (3 provider adapters) and in Uploads (S3 storage). Each comes with tests and config names. There are no UI changes.
- **Time:** about one short build phase (estimate: 1–2 weeks), with the same flow as before (backend → QA → TL review).
- **Dependencies (client):**
  - choose the Saudi SMS and email providers and open the accounts
  - create the Firebase project (Apple and Firebase accounts already exist)
  - choose the cloud provider, which also gives S3 storage
  - The keys go into the cloud's secret store, never into the repo or a chat.
- **Other milestones:** p8 M6 (UAT) and M7 can go ahead on staging with the dev senders. R1 (go-live) can't start until CR-1 is done.

## PM recommendation
Approve CR-1 as its own phase, **"B6 – Providers & storage"**, after B5. Start it as soon as the client has chosen the providers and the cloud. The adapters could be built earlier against the providers' sandbox accounts.

## Client decision
2026-12-23: the client continued with the PM's recommendation. The work is proposed as **p9 "Build B6 – Providers & storage"** (4 milestones) and is waiting for approval in 🚦 Phases.
