# CR-2 — SMS provider settings page for admins

- **Raised:** 2026-12-29 by the client
- **Status:** proposed as a new phase (p11), waiting for the client's approval in 🚦 Phases

## What the client asked (verbatim)

> for SMS, add page in admin that let me to choose the provider "now will be msegat only", change the sender name,
> change the template and choose the number of digit. So that in the future i can control it from the portal and i
> will need change if i have new provider only

## Why

The client wants to run SMS from the admin portal without asking the team. Code changes should only be needed
when a new provider is added.

## Scope

**In:**

- **Admin web page "SMS settings":**
  - provider, a list that today holds only Msegat
  - sender name
  - message template, Arabic and English; it must contain `{code}`, and the page shows a live preview
  - code length, 4–8 digits
  - wrong attempts allowed per code (3 by default, client 2026-12-29; built in p9 M2, shown on the page in p11)
  - shows whether the provider's credentials are set on the server (yes/no) and the remaining balance if
    the provider reports it
  - a **"Send test SMS"** button that sends a test to a phone number the admin types
- **Backend:**
  - settings stored in the database, admin-only API
  - every change audited (who, when, from, to)
  - changes take effect without a restart
  - validation of the template, length and sender
- **Code length end to end:**
  - the OTP request tells the web and the mobile app how many digits to expect
  - the code-entry fields on web and mobile adapt (mobile checked on the Mac)
- **Startup guard:** production refuses to send if the chosen provider has no credentials.
- **Tests:** API, browser (AR + EN), mobile.

**Out:**

- **Provider credentials on the page.** The API key and username stay in the server's secret file, typed by the
  client. Reason: a leaked admin account must not expose the SMS account.
- **Adding a new provider later.** This still needs a small code adapter; the page can only pick from
  providers already built, as the client expects.
- Email or push settings pages.

## Recommendations (PM; the client may change them)

1. **Code length in production:** at least 6 digits.
   - 4 digits are allowed only in test mode, which suits the Msegat free test.
   - Reason: 4 digits have 10,000 combinations, 6 have 1,000,000. This stays as decided on 2026-12-28.
2. **Template:** one Arabic and one English template, each with `{code}`.
   - The text used today for the Msegat test is `Pin Code is: {code}`.
   - Production texts should follow what Msegat/CST approve for the sender.
3. **Who may edit:** admins only. Every change is audited, and an email goes to all admins when settings change.

## Impact

- **Time:** about 1–2 days of team work after p9 M2.
  - backend + migration with DBA review
  - web admin page
  - mobile code field
  - QA
  - TL review
- **Other milestones:** R1 (p10) M4 production deploy starts after this phase, so the portal is ready before
  production. p9 M3 (provider QA) also tests this page.
- **Building on p9 M2:** p9 M2 (Msegat sender) is built so that sender name, template and length are read from one
  settings service. CR-2 then adds the database storage and the page, so no work is redone.

## Decision

- Client: **approved** 2026-12-29 (phase p11 approved in 🚦 Phases, with the PM's recommendations).
