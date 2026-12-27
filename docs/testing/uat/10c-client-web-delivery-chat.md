# UAT 10c – Client web: delivery, hand-over, rating, chat, notifications, dashboard (UAT-CW-60..96)

**Wording check (QA dry run t11, from the live screens):** buttons are **Reply**, **Request changes** (not "Request revision"; implementation:
**Send snag list**), **Accept the final design** (implementation: **Accept the site hand-over**), **Approve** / **Decline** on the hand-over page;
the client has a **Rate the freelancer** card (button **Rate**, stars 1–5, "Only the platform team sees your rating"; final once sent), so CW-71/72
should read "one rating form, no stars shown back"; the bell is in the header; notification screens: **Notifications**, **Mark all as read**,
**Preferences**; the chat button is **Chat** on the project page; the Home tiles are Active projects, Services in progress, Waiting for my answer,
Completed services, Unread chat messages, plus Needs my action / Drafts / Waiting for your rating. These steps have not been run yet (see `30-dry-run.md` §6).

Read `10-client-web.md` §1–§2 first. Needs the **[Helper]**. Main run: `uat-client-en` with the project from 10b (design
D-01 In progress + linked implementation I-01). Second run (AR): the demo project **UAT 3** of `uat-client-ar` (service
D-03 already Delivered) and **UAT 2** (service 1 In progress).

## A. Question and reply

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-60 | EN | **[Helper]** (designer) clicks **Ask a question** on the design. You open the service. | A question card and an answer box. Status **Awaiting client**. Bell shows a new notification. | | |
| UAT-CW-61 | EN+AR | Click **Reply** with an empty box, then with a real answer. | Empty is refused. The answer is sent once; status goes back to **In progress**. | | |
| UAT-CW-62 | EN | Network off, click **Reply**, network on, click again. | Network message, your text is kept, only **one** answer is saved. | | |

## B. Delivery, revisions, accept

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-63 | EN | **[Helper]** (designer) adds a link and a file, clicks **Deliver** (round 1). | You get a notification. Service **Delivered**. Round 1 lists the files and the link. | | |
| UAT-CW-64 | EN+AR | Click the link deliverable, then a file deliverable. | The link opens in a new tab; the file opens or downloads. The platform page stays open. | | |
| UAT-CW-65 | EN | **Request revision** with 5 characters. | Refused (10 to 1000 characters). | | |
| UAT-CW-66 | EN+AR | **Request revision** with a clear reason. | Status **Revision**. "Revisions left" goes down by one (3 in total). | | |
| UAT-CW-67 | EN | **[Helper]** delivers round 2. Open the service. | The list shows **round 2 first**, then round 1. | | |
| UAT-CW-68 | EN | Request a revision again, helper delivers round 3, you request again, helper delivers round 4. | After 3 revisions the button **Request revision** is gone ("0 left"); only **Accept delivery** shows. | | |
| UAT-CW-69 | EN | **[Helper]** (admin) grants 1 extra revision with a reason. Refresh. | "Revisions left" shows 1 and the button is back. | | |
| UAT-CW-70 | EN+AR | Click **Accept delivery**, confirm. (AR: do it on UAT 3, D-03.) | The design is **Completed**. | | |

## C. Rating (client has no rating screen to read)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-71 | EN | On the completed service, look for ratings. | You can leave **one** rating (1–5 stars, comment optional) as built. You **cannot see** any rating, average or other clients' stars. Only the admin can. | | |
| UAT-CW-72 | EN | Try to rate a second time or reload and look again. | Not allowed again; only a note "rated". No stars are shown back to you. | | |
| UAT-CW-73 | EN | **[Helper]** (designer) looks at their own pages. | No rating or stars anywhere for the freelancer. | | |

If the team decides the client should have **no rating form at all**, write that in Note and report it. (Open point to confirm with the PM.)

## D. Hand-over to implementation

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-74 | EN | After CW-70, **[Helper]** (designer) opens **Offers** and accepts the linked implementation. | Implementation status **Pending client approval**. | | |
| UAT-CW-75 | EN | You: Home shows "needs my action". Open the implementation. Before the helper accepted, was the freelancer's name visible? | The name was hidden while the offer was pending. | | |
| UAT-CW-76 | EN+AR | Click **Decline** with 5 characters, then with a clear reason. | Short refused; valid accepted. Service leaves your action list and goes back to waiting for assignment. | | |
| UAT-CW-77 | EN+AR | Repeat the hand-over (new offer). Click **Approve hand-over**. | Status **In progress**. The list updates. | | |
| UAT-CW-78 | EN | With 2–3 hand-overs waiting (ask the helper to create them): **Approve all**. | All approved in one go, each one on its own. If one was already approved elsewhere, only its card shows an error. | | |
| UAT-CW-79 | EN | Approve two and decline one. | Each service is handled alone. Only the decline needs a reason. | | |

## E. Implementation acceptance

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-80 | EN | **[Helper]** (designer) delivers the implementation (a link or a site picture). | Notification. Service **Delivered**. | | |
| UAT-CW-81 | EN | **Accept delivery**. | Implementation **Completed**. When all services are done, the project becomes **Completed**. | | |
| UAT-CW-82 | EN+AR | Open the **history/timeline** of the project. | Status changes in order with dates. **Other freelancers' names are not shown** to you. | | |

## F. Chat

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-83 | EN | Project → **Chat**. Send a text message. | Appears at once, newest at the bottom, "Live" shown. | | |
| UAT-CW-84 | EN | Send an empty message; then 4001 characters. | Both refused. | | |
| UAT-CW-85 | EN | Attach 2 files and send; then try 12 files. | 2 files sent. Maximum is 10 per message. | | |
| UAT-CW-86 | EN | **[Helper]** (designer) sends a message and a file while your chat is open. | Arrives in seconds **without reload**, once. Click the file: it opens. Name of the freelancer is shown after acceptance. | | |
| UAT-CW-87 | EN | Close the tab, **[Helper]** sends 2 messages, open the project list. | A badge with the unread number and the last message. Opening the chat clears it. | | |
| UAT-CW-88 | EN | **[Helper]** (admin) hides one message with a reason. | You see "message hidden by the platform team", no text, no reason. | | |
| UAT-CW-89 | AR | Do CW-83 and CW-85 in Arabic. | Text in the right-to-left box. Digits 0-9. Nothing is cut. | | |
| UAT-CW-90 | EN | Open the chat of a **Completed** project. | Still open and you can write. | | |

## G. Notifications, dashboard, search

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-91 | EN+AR | Look at the **bell** while the helper does something (message, delivery). | The number goes up live. Open **Notifications**: newest first. | | |
| UAT-CW-92 | EN | Click one notification. Then **Mark all read**. | It opens the right page and the count goes down by one. After "Mark all read" the count is 0. The **Unread** filter is empty. | | |
| UAT-CW-93 | EN | Account → **Notifications**: turn **Chat messages: email** off, save, reload. Try to turn the workflow notification off. | Choice is kept. The workflow notification **cannot** be turned off. | | |
| UAT-CW-94 | EN+AR | **Home** dashboard: tiles (needs my action, drafts, by status, unread messages). Click a tile. | Numbers match your projects. The tile opens a filtered list (the filter stays in the address). | | |
| UAT-CW-95 | EN+AR | **Projects**: type 2+ characters (a title or `PRJ-2026-…`), use the status chips. | The list filters. A search with no result shows an "empty" message. One character does nothing or is refused. | | |
| UAT-CW-96 | EN | Type `/admin` after the web address (http://localhost:5301/admin). | You are sent away or told you are not allowed. | | |

> Wording check (t14, 2026-12-23): ran in AR and EN, Pass. "Request revision" is **Request changes**; links open through **Open link**; after 3 revisions the text says "You have used all 3 revision rounds"; the search box filters from the first character (one character: "0 results").
