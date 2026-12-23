# B2 "Projects & workflow core": demo script for the client

Environment: **local staging**: web http://localhost:5301 (API :5300). Arabic (RTL) is the default; the switch is at the top.
About 25 minutes (timings per part below). Walked through by QA on staging on 2026-12-22 with data named `qa-p5m6-*`
(the steps with the API were done by script, the actions by browser; the wizard is covered by the browser checks, 18/18 pass).

## Before you start (team)
1. Check http://localhost:5300/health/ready shows `Healthy` (if not, see `scripts/README.md`, `deploy-api.ps1 -StartOnly`).
2. Admin password: set a fresh one with `Platform.DbTool set-password` (see `docs/testing/playwright-howto.md`) and tell the
   client in person. **Never write it down.** Admin sign-in needs an email code: open `%LOCALAPPDATA%\Platform\dev-outbox`
   (paste in Explorer), newest file in `email`, copy the code (expires in 5 minutes).
3. Prepare three accounts (names `demo-...@dsr.local`): a client (sign up on the web, confirm the email from the outbox) and two
   freelancers with the work role Designer (admin → Freelancers → Add; accept each invitation link from the outbox in a private
   window). Use three browser windows or profiles, one per role.

## 1. Client creates a project (about 6 min)
1. Sign in as the client → **New project**. The wizard has steps: property (type, city, district, address, area, floors),
   spaces, budget and dates, styles, references (upload a picture), requirements.
2. Leave the wizard half way and **Save draft**; open it again from **Projects**: the data is kept.
3. Finish, choose two services (for example *Interior design* and *Space planning*), **Submit**. Both services show
   **Submitted**; the project is **Active**.
4. On the project page: **Add service** works while the project is active (a new service is submitted at once).
   A client can still cancel a service that no freelancer has accepted.
5. *Mobile equivalent* (not runnable here; the client runs it on the Mac, `src/mobile/README.md` §8): the Flutter app has the same
   steps (new project, services, submit, project list, service page with the history). Checklist: `docs/testing/b2-test-cases/03-mobile-checklist.md`.

## 2. Admin assigns (about 5 min)
1. Switch the window to the admin: sign in, enter the email code from the outbox. Open **Service queue**; search by the project's
   reference (for example `PRJ-2026-000083`) → both services are waiting.
2. Open the first service. **Candidate freelancers** lists who can take it (role, open services, pending offers, rating, past declines).
3. **Assign** → choose freelancer A → **Send offer**. Status: **Pending acceptance**. Do the same for the second service (also A).
4. Client window: the services show "We offered your service to a freelancer. You will see their name once they accept." (the name stays hidden until accept).

## 3. Freelancer declines one offer and accepts the other (about 5 min)
1. Freelancer A: **Offers** shows both. Open the first: the brief shows no client name and no exact address ("Shown after you accept").
2. **Decline**, type fewer than 10 characters → refused; type a real reason (10 to 1,000 characters) → confirm. The offer disappears.
   The client never sees the reason; the admin does.
3. Admin window: the first service is back in the queue as **Submitted**, with the decline in its history. Assign it to freelancer B.
4. Freelancer A: open the second offer → **Accept offer** → **Accept**. The service is **In progress** and appears in **My work** and **Projects**.
5. Client window: the second service is **In progress** and now shows the freelancer's name; the first still shows no name.

## 4. The timeline (about 5 min)
Open each service page (client: Projects → service; admin: queue → service; freelancer: My work → service).
- **Client**: status rows only (Submitted → Pending acceptance → In progress, with time and who: System). No freelancer names or reasons for offers that were not accepted. The project page also has a **Project history**.
- **Admin**: everything: status rows, assignment rows, who, from → to, and the decline reason.
- **Freelancer** (BR-27): the freelancer currently assigned sees the whole status history of the service plus their own assignment rows ("Assigned to ..."). Rows that belong to another freelancer show no name and no reason.
  Try it: admin **Reassign** (reason of 10+ characters) the second service to B, then look at B's timeline: the earlier rows are there, A's name and reason are not.
- Switch the language to Arabic: same content, right-to-left, dates and statuses in Arabic. The language picked last is saved to the account.

## 5. Also available (optional, 4 min)
Admin: **Put on hold** / **Resume**; **Cancel service**. Interactive API docs: http://localhost:5300/scalar/v1 (staging and dev only).

## 6. What is not in B2
Delivering work, revisions, the client's acceptance, chat, ratings, the automatic hand-over offer to the same designer, and
implementation services after design (B3 to B5). Accepting a hand-over offer answers "not available in this release". No payments,
quotations, organizations or marketplace in the first release. The mobile app is code only until the client builds it.

## Known notes
- The candidate list and catalog still hold old QA entries (`QA P3M7 ...`): to be cleaned before go-live, with the `qa-p5m*` data.
- Open QA finding P5M6-1: the web catalog form refuses 3-digit codes (`D-576`); it does not affect this demo.
