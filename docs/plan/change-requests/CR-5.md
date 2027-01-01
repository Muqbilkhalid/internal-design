# CR-5 — Production with the Msegat test sender, and Google sign-in on the website

| | |
|---|---|
| Raised | 2026-12-31, by the client (step C preparation, p10 m4) |
| Status | Client decision given; phase proposed, waits for approval in 🚦 Phases |
| Changes | 2026-12-29 decision "production ≥ 6 digits, test sender refused in production" (p9 M2 / p11 guard); 2026-12-31 PM recommendation D-3 (web Google sign-in at launch) |

## What the client asked (2026-12-31)
1. "For Msegat, I will go to production with the test only. This is my responsibility and I will tell you when I need to change."
2. Email: use a proper email provider on masar-tech.io, not Gmail (D-2).
3. Activate Google sign-in on the website now (D-3).

## Impact
**1. Msegat test sender in production.** Today the server refuses to start in production with the test sender `auth-mseg` or with codes shorter than 6 digits. That rule was built in p9 M2 and p11 on purpose. It needs a code change:
- an explicit setting that only the client turns on
- a warning when the server starts and on the admin SMS settings page
- an entry in the audit log

The rule stays the default, so switching to a real sender later only means turning the setting off.

Risks the client accepts:

| Risk | Effect |
|---|---|
| Daily limit of the free test (about 10 SMS a day) | After the limit, phone sign-in codes stop arriving until the next day. Email sign-in keeps working. |
| Fixed English text `Pin Code is: xxxx`, 4 digits | No Arabic text; shorter codes. This is reduced by the 3-tries rule and the 24-hour lock. |
| Msegat's terms for the free test | May not allow production use. This is the client's responsibility. |

**2. Email provider on masar-tech.io.** The server already sends through any SMTP provider (built in p9 M1), so no code change is needed. What it needs:
- the client chooses a provider
- the provider's DNS records (MX, SPF include, DKIM) and a gradual DMARC change, following the step B guide §7
- the client types the SMTP password with `provider-connect.sh smtp`

This stays inside p10 m4 step C.

**3. Google sign-in on the website.** The website build on the server doesn't include the Google client id, so the button is hidden. What it needs:
- the client adds `https://design-app.masar-tech.io` as an authorised web origin in Google Cloud
- the web build and the server settings include the client id
- a check that it works behind the preview gate

This is small, but it is a code and configuration change.

**Time:** about one working session for items 1 and 3. **Other milestones:** p10 m4 step C waits for this phase, because production mode needs item 1.

## Recommendation
- Do items 1 and 3 as one small phase (one milestone, Tech Lead), before step C.
- Item 2 stays in step C once the client has chosen the provider.

## Client decision
2026-12-31: items 1–3 as above. Item 1 is the client's own risk and responsibility; the client says when to switch to a real sender.
