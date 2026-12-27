# Risk register

Updated 2026-12-27 · PM / Product Owner. Go-live risks come from the Tech Lead's B5 review
(`docs/architecture/reviews/2026-12-27-b5.md` §4); go-live blockers are in
`docs/operations/production-readiness/08-go-live-blockers.md`.

| ID | Risk | Likelihood | Impact | Action | Owner | Status |
|---|---|---|---|---|---|---|
| R-1 | Scope creep: organizations, marketplace and payments pull work into the first release | Medium | High | Later items go to later phases; every new item goes through a change request (CR-1 handled this way) | PM | Open |
| R-2 | Msegat sender-name approval takes weeks and delays mobile OTP sign-in | Medium | High | Client opens the Msegat account and requests the sender name now (blocker B-1); email, Google and Apple sign-in work meanwhile | Client | Open |
| R-3 | Apple developer account and Google sign-in setup delays | – | – | Paid Apple account, Firebase, APNs key, Google and Apple sign-in all set up and tested 2026-12-27 | Client | Closed |
| R-4 | KSA data residency limits hosting and storage choices | Medium | High | Saudi region required; hosting choice still open (R1); S3 adapter and local disk both ready | Client / Tech Lead | Open |
| R-5 | Arabic RTL underestimated | – | – | RTL-first design; AR+EN browser and mobile checks pass | UI/UX | Closed |
| R-6 | Open questions block design | – | – | All Phase 1 questions closed | Client | Closed |
| R-7 | Email provider late or unreliable: email sign-up and admin sign-in need an email code | Medium | High | Choose the provider early, SPF/DKIM/DMARC, alert on send failures, one admin with a fallback | Client / DevOps | Open |
| R-8 | Containers never built here (no Docker): first cloud build may differ from Windows staging | Medium | Medium | Build and start once before go-live; keep 2–3 days in R1 | DevOps | Open |
| R-9 | A new migration without GRANT breaks a feature in production only | Low | High | Review checklist + grants audit script after each migration | Backend / DBA | Open |
| R-10 | iOS push not yet verified on a real iPhone; iOS 27 start-up change | Medium | Medium | p9 M3 on a real iPhone; test the release build on iOS 27 before upload | QA / client | Open |
| R-11 | One API instance with local disk if S3 is not used: disk loss = files lost | Medium (if VPS) | High | Off-server nightly backup of uploads with the DB; S3 when the cloud is chosen | Client / DevOps | Open |
| R-12 | Store review rejection (sign-in rules, account deletion, privacy labels, demo account) | Medium | Medium | Store-listing pack, review account, account deletion built | Client / mobile | Open |
| R-13 | Manual accessibility checks not done (screen reader, 200 % zoom) | Medium | Low–Medium | Short manual pass before go-live | QA / client | Open |
| R-14 | Open low security findings (SEC-06/07/13/14/15) | Low | Low–Medium | Small backend task before go-live + proxy log rule at R1 | Backend / DevOps | Open |
| R-15 | Google sign-in library uses a deprecated iOS API and may break on a future iOS | Low | Medium | Upgrade to google_sign_in 7.x as maintenance | Mobile | Open |
| R-16 | Only one test Mac, often offline and low on disk: mobile tests and store builds depend on it | High | Medium | Client keeps it online with ≥ 25 GB free; hosted macOS runner with CI/CD after go-live | Client | Open |
| R-17 | Go-live cleanup deletes the wrong data (rule not confirmed, `uat-*` prefix missing) | Low | High | Client confirms the rule, DBA adds `uat-`, dry run on a copy, backup first | DBA / client | Open |
| R-18 | Staging database service stopped (happened 2026-12-27) | – | – | `postgresql-17` set to Automatic by the client | Client | Closed |
