# CR-6 – Code boxes, auto-fill/auto-submit, Google account picker

| Field | Value |
|---|---|
| Raised | 2027-01-01 by the client |
| Status | Proposed as phase p14 (waits for the client's approval in 🚦 Phases) |

## 1. What the client asked (word for word)
> "Google sign-in OK
> but i don't need to cache the use in google sign in
> for verification code i need it with this style C:\Users\khaled\Desktop\internal design\docs\testing\code.png in web
> and mobile app , 4 or 6 code
> also i need to auto-fill in mobile app and auto submit in the 4 or 6 digit"

Reference picture: `docs/testing/code.png`. It shows one box per digit, rounded corners, a light grey border, and the
active box with a dark border and a cursor.

## 2. Scope
1. **Code boxes (web + mobile):** every verification-code entry uses one box per digit. This covers the phone sign-in
   code, the re-auth ("confirm it's you") code, the email verify/change code and the admin MFA code. The number of
   boxes follows the code length: 4 or 6 from the SMS settings for SMS codes; 6 for email and MFA codes.
   - Typing moves to the next box, and Backspace moves back.
   - Pasting a full code fills all boxes.
   - The boxes work right-to-left in Arabic, but the digits stay in left-to-right order.
   - Accessibility: one label for the group, and screen readers announce the code.
2. **Auto-submit (web + mobile):** when the last box is filled, the code is sent at once. There is no Verify button
   press. After a wrong code, the boxes clear and focus returns to the first box. The 3-tries rule and the lock rule
   don't change.
3. **Auto-fill (mobile):**
   - **iOS:** the system suggests the code from the SMS above the keyboard (one-time-code field).
   - **Android:** the SMS User Consent prompt ("Allow Masar to read this code?"), then fill and auto-submit. This works
     with the current Msegat test text `Pin Code is: xxxx`. The hash-based SMS Retriever would need a special text
     that the test sender refuses, so it isn't used.
   - **Web on phones:** `autocomplete="one-time-code"` so browsers can offer the code too.
4. **Google account picker (PM's reading of "don't cache the user", client to confirm):** after a user signs out of
   Masar, the next "Continue with Google" shows Google's account chooser instead of signing in straight away with the
   last account.
   - On the web: no automatic selection, and the remembered choice is cleared on sign-out.
   - On mobile: sign out of the Google plugin too.
   
   The platform account itself is unchanged: Google stays linked to the Masar account.

## 3. Out of scope
- Changing code lengths, tries or lock rules (CR-3 / p11 stay as they are).
- Apple sign-in behaviour: Apple always shows its own sheet.

## 4. Impact
- **Order:** p11 M3 is fixing the same screens now (bugs L-1/L-2, Resend countdown). CR-6 starts after p11 M3 is
  submitted, so the same files aren't changed twice.
- **Size:** about 1–2 working sessions. It covers web, mobile (Mac needed for auto-fill on the test devices) and tests.
  Real SMS auto-fill can only be proven with a real SMS, so one live test on the client's phone (05…9882) or a test
  device is needed.
- **Risk (low):** auto-submit sends wrong codes faster, but the 3-tries rule still applies.

## 5. Recommendation
Approve as phase **p14 "B9 – Code boxes, auto-fill + Google account picker (CR-6)"** with one Tech Lead milestone.

## 6. Decision
_Waiting for the client (approve p14 in 🚦 Phases; confirm the reading of item 4)._
