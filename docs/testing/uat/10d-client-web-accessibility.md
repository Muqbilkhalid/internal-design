# UAT 10d – Client web: keyboard, 200% zoom, screen reader (UAT-CW-100..125)

Moved from M4 (`docs/testing/b5-a11y.md` §4–§5). The team already fixed the keyboard problems (skip link, dialog focus); this is
the real person check. Use `uat-client-en` (EN) and `uat-client-ar` (AR). Chrome or Edge.

## A. Keyboard only (no mouse) – EN + AR

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-100 | EN+AR | Open the sign-in page, press **Tab** once. | A "Skip to content" link is the first stop. | | |
| UAT-CW-101 | EN+AR | Keep pressing **Tab** over the page. | A clear outline shows where you are on **every** stop. Order is email → password → sign in, also in Arabic. | | |
| UAT-CW-102 | EN+AR | Press **Enter** on an empty form. | Error messages appear and are read as errors. The first wrong field is marked. | | |
| UAT-CW-103 | EN+AR | Sign in with the keyboard only. | Works without the mouse. | | |
| UAT-CW-104 | EN+AR | Go through the **new project wizard** steps 1–6 with Tab, Space, Enter and arrow keys only. | Every field, chip, space card and button can be used. No keyboard trap. | | |
| UAT-CW-105 | EN | Upload a file with the keyboard (Tab to the upload button, Enter). | The file picker opens. After closing it, focus returns to the button. | | |
| UAT-CW-106 | EN+AR | Open **Account → Delete account** with Enter. | Focus moves **into** the box. Tab stays **inside** it. | | |
| UAT-CW-107 | EN+AR | Press **Esc** in that box. | It closes. Focus goes back to the button that opened it. | | |
| UAT-CW-108 | EN | Do the same for **Cancel service**, **Request revision**, **Decline hand-over** boxes. | Same behaviour as CW-106/107. | | |
| UAT-CW-109 | EN+AR | In **Chat** use Tab to reach the text box, the attach button and **Send**. Send with the keyboard. | Works. New messages are read out ("Live"), focus is not stolen. | | |
| UAT-CW-110 | EN | Use the **bell** and the notification list with the keyboard. | Opens with Enter; items can be activated; Esc closes the menu. | | |

## B. Zoom 200% – EN + AR

Press **Ctrl +** until the browser shows **200%** (or set it in the browser menu). Window about 1280 px wide.

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-111 | EN+AR | Sign-in page at 200%. | Nothing cut off; no sideways scroll for text; buttons usable. | | |
| UAT-CW-112 | EN+AR | Home and **Projects** list at 200%. | Menu stays usable (may become a menu button). Tiles stack. No overlapping text. | | |
| UAT-CW-113 | EN+AR | The wizard (all 6 steps) at 200%. | Fields and **Next/Back** buttons always reachable. | | |
| UAT-CW-114 | EN+AR | Project page, a service with rounds, and the hand-over card at 200%. | All text and buttons visible and clickable. | | |
| UAT-CW-115 | EN+AR | Chat at 200%. | Message box and **Send** stay visible; the keyboard-less layout does not hide them. | | |
| UAT-CW-116 | EN+AR | A dialog (delete account) at 200%. | Dialog fits; you can scroll inside it and reach both buttons. | | |
| UAT-CW-117 | EN | Set zoom back to 100% (Ctrl+0). | Page returns to normal. | | |

## C. Screen reader – NVDA (Windows, free: nvaccess.org)

Start NVDA (Ctrl+Alt+N). Use Chrome/Edge. Keys: **Tab** next control, **H** next heading, **D** next landmark, **Insert+Space** browse/focus mode. Stop with **Insert+Q**. NVDA speech
language: English voice reads English pages; for Arabic install an Arabic voice (Windows speech settings) or write **Not run**.

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-118 | EN | Open sign-in. Listen to the page. | It says the page title, "main", the heading, and each field with its **label** (not just "edit"). | | |
| UAT-CW-119 | EN+AR | Submit empty. | Errors are announced automatically and the field says "invalid / required". | | |
| UAT-CW-120 | EN | Home: press **D** and **H**. | Landmarks (navigation, main) and headings are announced in a sensible order. | | |
| UAT-CW-121 | EN | Open the **bell**. | Says "Notifications, N unread". Updates are announced when a new one arrives (not repeated noisily). | | |
| UAT-CW-122 | EN | Open a project and a service. | Status is read as text (e.g. "In progress"), not only by colour. Buttons have names ("Request revision", not "button"). | | |
| UAT-CW-123 | EN | Open a dialog (delete account / cancel). | Read as a "dialog" with its title; focus inside; closes with Esc. | | |
| UAT-CW-124 | EN | In **Chat**, receive a message from the helper. | A short announcement ("new message") and the list is readable in order with sender and time. | | |
| UAT-CW-125 | AR | Repeat CW-118 on the Arabic page with an Arabic voice. | Reading order follows right to left; labels are read; buttons named. | | |

Anything unclear to the listener (unnamed button, unread status, silent error) is a **Fail**: note the page and what NVDA said.

> Wording check (t14, 2026-12-23): ran in AR and EN, Pass. The bell is a **link** to the Notifications page (no pop-up menu). The hand-over decline is an inline form, not a dialog. NVDA steps stay manual.
