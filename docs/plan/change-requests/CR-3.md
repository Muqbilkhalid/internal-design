# CR-3 — Code attempt limits and automatic account lock

- **Raised:** 2026-12-29 by the client
- **Status:** open questions to the client (below); then proposed by revising p11

## What the client asked (verbatim)

> Email and SMS should be 3 tries for the code and 3 times requisting code after that should consider as inactive
> with the reason and the admin has the ability to activate again

## Today

- **Phone (SMS) codes:** 3 wrong tries per code (built 2026-12-29 in p9 M2).
- **Email codes:** 5 wrong tries per code. This covers the sign-up verification code, the email-change code and the
  admin sign-in code.
- **Accounts:** none is deactivated by failed codes. Admins can already deactivate and reactivate freelancers and
  admins. Clients can't be deactivated by an admin today; they can only delete their own account.

## What changes

1. All email codes also get **3 wrong tries per code**. This is a small change.
2. **After 3 failed codes in a row, the account becomes inactive.**
   - Status "inactive" with the reason "too many wrong codes" and the time.
   - The user sees "Your account is locked, please contact support".
   - The admin sees the reason in the user list and the user's page, and can **reactivate** the account.
   - Everything is audited.
3. Admins can reactivate **clients** too. This is new: today clients can't be deactivated by an admin.

## Risks the PM sees

| # | Risk | Recommendation |
|---|---|---|
| R1 | **Anyone who knows a user's phone or email can lock them out.** They request 3 codes and type wrong digits; it takes 2 minutes and needs no password. A competitor or prankster could lock real clients. | Lock for **24 hours automatically**, with the admin able to unlock sooner and see the reason. If you still want "inactive until an admin reactivates", it can be done, but every lock then needs an admin. |
| R2 | **Admins locking themselves out.** If all admins get locked, nobody can reactivate anyone. | Admin accounts get the temporary lock only. The last active admin is never deactivated. |
| R3 | **A user who didn't receive the SMS and asks again.** | Count only **failed** codes, where all 3 tries were used wrongly. Codes that expired unused or were resent don't count. A successful sign-in resets the count. |
| R4 | **Phone numbers with no account.** | Sign-up codes for a new number lock nothing (there is no account). The normal rate limits still apply. |

## Impact

- **Work:**
  - backend lock rule + reasons + audit + admin reactivate for clients
  - web admin screens (reason, reactivate button)
  - web + mobile lock messages
  - tests
- **Time:** about 1 day. Recommended: add it to **p11** (SMS settings page), since both are code-security rules.
  The page would also show "wrong tries per code" and "failed codes before lock". Revising p11 needs the client's
  approval again in 🚦 Phases.
- **Other milestones:** p10 M4 (production) moves after p11, as already planned.

## Decision

- Client, 2026-12-29: all PM recommendations accepted.
  - R1: an automatic 24-hour lock, which an admin can unlock early.
  - R2: admin accounts get the temporary lock only, and the last active admin is never locked.
  - R3: only failed codes count.
  - Support contact in the lock message: **email only**. The address is a setting; the client gives it.
- Added to the revised p11 (waits for the client's re-approval).
