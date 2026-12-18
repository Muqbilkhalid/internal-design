# Technical risk list

Version 1.0 · 2026-12-17 · Tech Lead / Architect. Complements the PM's `docs/plan/risks.md`.

| ID | Risk | Likelihood | Impact | Mitigation | Owner |
|---|---|---|---|---|---|
| TR-1 | The chosen KSA cloud region lacks a needed managed service (managed PostgreSQL 17 with `pg_trgm`, Redis, S3-compatible storage, managed Kubernetes) | Medium | High | Portable building blocks only; checklist from the DBA review; decide Q-1 before build phase B0 ends | Tech Lead / DevOps |
| TR-2 | PDPL / cross-border transfer: Google/Apple sign-in, FCM/APNs, email provider are outside KSA | Medium | High | Data minimisation (no personal data in push/logs); client decision Q-2 with legal advice; email provider with KSA presence if available | PM / Client |
| TR-3 | Workflow complexity (22 transitions, hand-over, double acceptance, nested return states) causes bugs | Medium | High | Single table-driven state machine, generated full transition test matrix, Tech Lead review on Workflow PRs | Tech Lead / Backend |
| TR-4 | Authorization leaks (freelancer sees another project, client contact data, ratings) | Medium | High | `IAccessPolicy` + DTO per audience + authorization integration tests per endpoint + QA security test pass | Backend / QA |
| TR-5 | Race conditions between actors (client accepts while admin reassigns) | Medium | Medium | `xmin` optimistic concurrency, partial unique indexes, 409 handling in apps | Backend |
| TR-6 | SMS sender-name registration and provider onboarding delay OTP sign-in | Medium | Medium | Start in B0; email + Google/Apple work meanwhile; feature flag OTP | Client / DevOps |
| TR-7 | Apple App Store rejection (Sign in with Apple, account deletion, push permission) | Low | Medium | NFR-16 items built in from the start; pre-submission checklist | Mobile |
| TR-8 | RTL defects across web and mobile | Medium | Medium | RTL-first design system, logical properties only (lint rule), AR screenshots in every UI PR, E2E in AR | Frontend / Mobile / QA |
| TR-9 | Large file uploads (100 MB) on mobile networks fail or are slow | Medium | Medium | Direct-to-storage presigned uploads, progress + retry, links for larger files | Frontend / Mobile |
| TR-10 | Malware scanning adds latency or a backlog | Low | Medium | Async scan, "scanning" state in UI, alert on backlog | Backend / DevOps |
| TR-11 | Notification failures (email deliverability for Arabic content, push tokens expiring) | Medium | Medium | Outbox + retries + dead-letter alerts; SPF/DKIM/DMARC; token clean-up on FCM errors | Backend / DevOps |
| TR-12 | Append-only and anonymization conflict (PDPL deletion vs. history) | Low | Medium | History holds ids only; personal columns isolated; free-text note in privacy policy (ER-9) | Backend / PM |
| TR-13 | Mobile app versions in the field break after API changes | Medium | Medium | `/api/v1` versioning, additive changes only, `X-App-Version` + 426 forced update | Tech Lead |
| TR-14 | SRS v1.0 not issued (M1 blocked) while design continues on v0.2 + answers | Medium | Medium | All OQ answers are known and applied in M2–M5; re-check docs against SRS v1.0 when issued (small diff expected) | PM |
