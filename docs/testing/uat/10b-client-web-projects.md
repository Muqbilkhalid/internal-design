# UAT 10b – Client web: projects and services (UAT-CW-30..52)

**Wording check (QA dry run t11):** the wizard has 7 steps (1 Property, 2 Spaces, 3 Needs, 4 Budget, 5 References, 6 Services, 7 Review); the
budget message is "The maximum budget must be at least the minimum"; the last button is **Submit project**; services are tick boxes (Design left,
Implementation right; an implementation that needs a design says "Requires a design"); the list tabs are All / Drafts / Active / Completed / Cancelled
and the draft link is **Continue draft** / **Delete draft**; cancelling is only possible before work starts (button **Cancel service**, reason 10–1,000 characters).

Read `10-client-web.md` §1–§2 first. Use `uat-client-en@dsr.local` for 30–48 (EN), then repeat 30–36 and 45–48 as
`uat-client-ar@dsr.local` (AR). Name every test project starting with `UAT-`.

## A. Create a project with the wizard

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-30 | EN | Sign in. Open **Projects**. | Empty list with a message and a **New project** button. | | |
| UAT-CW-31 | EN+AR | **New project**. Step 1: leave the title empty and click **Next**. | Message under the title. Does not move on. | | |
| UAT-CW-32 | EN+AR | Title `UAT-Villa-1`, property type, city, area. Click **Next**. | Moves to step 2. In **Projects** a **Draft** `UAT-Villa-1` now exists. | | |
| UAT-CW-33 | EN+AR | Steps 2–4: add two spaces, remove one; styles; budget **from 50000 to 20000**. | Space added/removed. The budget gives a message ("from must be lower than to"). Fix it to 20000–50000 and continue. | | |
| UAT-CW-34 | EN | Click **Save and exit** at step 3. In **Projects** open the draft. | Shows "Draft – continue". It opens at the right step with your values. | | |
| UAT-CW-35 | EN | Turn off the Wi-Fi or unplug the network, click **Next**, then turn it on and click again. | A network message, your data is kept, no second draft is created. | | |

## B. References and uploads (step 5)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-36 | EN | Upload a small PDF and a photo (JPG/PNG). | Both appear in the list with names and sizes. | | |
| UAT-CW-37 | EN | Try a file called `test.exe` (rename any file). | Refused: file type not allowed. Not uploaded. | | |
| UAT-CW-38 | EN | Try a file bigger than 50 MB (any large file). | Refused: too large. | | |
| UAT-CW-39 | EN | Upload a text file `qa-eicar.txt` (ask the team for the harmless test file). | Refused as infected / unsafe. | | |
| UAT-CW-40 | EN | Add the link `https://example.com/x`, then try `http://example.com`. | The https link is added. The http link is refused. | | |

## C. Services and submit (step 6)

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-41 | EN+AR | Try to continue with **no service** selected. | Cannot continue; message to choose a service. Clicking a selected service again un-selects it. | | |
| UAT-CW-42 | EN | Choose design **D-01** and implementation **I-01**, set I-01 as "after the design" (linked). | Both are listed. The list shows only the real 16 services (no `QA…` names). | | |
| UAT-CW-43 | EN | Choose an implementation that needs a design but give no link and no own design. Click **Submit**. | Submit sends you back to that step with the field marked. Fix it (link to D-01). | | |
| UAT-CW-44 | EN+AR | Click **Submit**. Confirm. | Project **Active**. Design = **Submitted**. Implementation = **Waiting for design**. A reference `PRJ-2026-…` appears. | | |
| UAT-CW-45 | EN+AR | Open the project page. | Details, services, references and a timeline. **No freelancer name** and no assignment rows. | | |

## D. After submitting

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-46 | EN | **[Helper]** (admin) assigns the design to `uat-designer`. You refresh the project. | Service shows "Waiting for the freelancer". **No freelancer name** yet. | | |
| UAT-CW-47 | EN | **[Helper]** (designer) accepts the offer. You refresh. | Name appears. Status **In progress**. Revisions: 0 of 3 used. | | |
| UAT-CW-48 | EN | **[Helper]** (another freelancer) declines a different offer for another of your services; you refresh. | Service goes back to **Submitted** with **no hint** that someone declined. | | |

## E. Add a service, cancel, delete a draft

| ID | Lang | Do this | Expected | P/F | Note |
|---|---|---|---|---|---|
| UAT-CW-49 | EN+AR | On an **Active** project click **Add service**. Pick one not yet chosen. Confirm. | The service is **Submitted** at once. A service already in the project cannot be picked twice. | | |
| UAT-CW-50 | EN+AR | Cancel a **Submitted** service. Reason of 5 characters, then 10+ characters. | Short reason refused; long reason accepted; status **Cancelled**. | | |
| UAT-CW-51 | EN | Cancel a design that has a **waiting implementation**. | A warning shows both will be cancelled. After "Cancel all" both are **Cancelled**. You cannot "unlink" (only an admin can). | | |
| UAT-CW-52 | EN | Open a service that is **In progress**. Look for a cancel button. | No cancel button (only the team can cancel once work started). | | |

Extra (any language): on a **Draft** (`UAT 1 - مسودة` of `uat-client-ar`) click **Delete**, answer **No** (stays), then **Yes** (deleted).
Active projects have no delete button. Write this in the Note column of CW-50.

> Wording check (t14, 2026-12-23): ran in AR and EN, Pass. Step 6: choose **Link to a design service**, then the design in the drop-down. Files over 50 MB: "larger than 50 MB"; .txt/.exe: "this file type is not allowed". Un-select (UAT-08) and two files at once (UAT-09) are fixed.
