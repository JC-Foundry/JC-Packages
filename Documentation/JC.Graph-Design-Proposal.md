# JC.Graph: design proposal

> **Status:** draft, for review. No code exists. Section 11 lists the decisions needed.
> **Owner:** John · **Drafted by:** Claude · **Date:** 2026-12-15

JC.Graph connects an application to its owner's Microsoft 365 tenant: files in SharePoint and OneDrive, mail, and calendars. It is a friendly layer over Microsoft's own Graph library, not a replacement for it.

**Verdict: feasible.** The calls themselves are well supported. The effort is in permissions, staying in sync, and not trying to wrap everything.

Statements are labelled **Decided** (settled in conversation on 2026-12-15), **Proposed** (a recommendation) or **To prove** (not confirmed by Microsoft's documentation, so tested in phase 0).

---

## 1. Scope

**Decided.**

1. One application, one tenant: the application owner's own.
2. Mail, files and calendars, for shared resources and for individual people.
3. Microsoft is authoritative for permissions. The application does not keep a second list of what it is allowed to do.
4. No application is waiting for this, so it is built in small, separately useful phases.

| Not in JC.Graph | Why |
|---|---|
| Sending email | JC.Communication does it |
| Signing users in | JC.Identity and JC.CAP do it |
| Several tenants at once | Decided above. JC.Tenancy tenants are unrelated to Microsoft tenants |
| Teams messages | Microsoft restricts what an application can send as itself |
| Anything not wrapped | Reached through Microsoft's client, which JC.Graph exposes |

---

## 2. Example: holidays and bookings

This example tests the design, because it uses most of it.

1. Staff put holiday in their Outlook calendar, or the application's holiday dashboard puts it there.
2. The application learns that the person is away.
3. The public site stops offering that person's slots.
4. A customer books, and the application adds the visit to the calendar.

What it tells us:

- **The public site must not call Microsoft on every page view.** It would be slow, count against limits, and break when Microsoft does. The application keeps a local copy of busy times and refreshes it.
- **Re-check at the moment of booking.** The local copy can be minutes old. The application decides what happens if Microsoft cannot be reached.
- **Only busy times are needed, not event details.** Graph has a free/busy call (`getSchedule`) with a smaller permission, `Calendars.ReadBasic`.
- **One side must own a holiday.** If the dashboard and Outlook can both edit it, conflicts follow. That rule belongs to the application.

JC.Graph supplies the calendar reads, writes and change checks. Holidays and booking slots stay in the application.

---

## 3. Who the application acts as

| | As itself (application) | As the signed-in user (delegated) |
|---|---|---|
| Works in background jobs | Yes | Only with a stored, refreshable sign-in |
| Shared mailboxes and sites | Yes | If that user has access |
| One person's mail or files | Yes, by naming the person | Yes |
| Who enforces access | **The application** | Microsoft |
| Extra work | None | A Microsoft sign-in beside CAP, and token storage |

**Proposed.** Start with the application acting as itself. It covers every case in section 1, including individual people.

The catch is the fourth row. Microsoft sees only the application, so the application must check that the current user may open the mailbox or file they asked for. JC.Graph methods always take an explicit mailbox, person or site, and never guess one from the current user.

Delegated access can follow as its own phase if an application needs Microsoft to enforce it.

---

## 4. Permissions

### 4.1 Can the application look up what it is allowed to do?

Partly. No single lookup gives a complete answer.

| Approach | Problem |
|---|---|
| Read the permissions inside the access token | Microsoft says clients must not parse these tokens |
| Ask Graph for the application's granted permissions | Needs `Application.Read.All`, which also lets it read every other app registration. It also misses the limits in 4.3 |
| Try something harmless and see whether it is refused | Accurate for that mailbox or site, but cannot safely test writing |

### 4.2 Proposed approach

**Attempt it, and report a refusal clearly.** Microsoft's answer to the real call is the only one that is always right.

1. Every operation returns a result that distinguishes **not permitted** from not found, throttled and failed.
2. An optional check makes one harmless read against a named mailbox, calendar or site, and answers **Allowed**, **Denied** or **Unknown**. An application can use it to hide features or show a status page.
3. Write access reports **Unknown** until a real write succeeds or is refused.
4. Answers are remembered briefly and then re-checked, because Exchange permission changes can take from 30 minutes to 2 hours to apply.
5. `Application.Read.All` is never required.

The application still configures **where** to look, such as which site or mailbox. That is a destination, not a permission, so nothing is duplicated.

### 4.3 Limiting what the application can reach

By default, a permission such as `Mail.ReadWrite` covers every mailbox in the tenant. The setup guide must lead with the limited versions:

- **Mail and calendars:** Exchange's *RBAC for Applications* limits an application to chosen mailboxes. The tenant-wide permission must **not** also be granted in Entra: the two add together, which cancels the limit.
- **SharePoint:** `Sites.Selected` gives no access until an administrator grants individual sites. An application cannot list the sites it has been given, so it must be told which to use.

---

## 5. What the package offers

**Proposed.** Each area is registered separately, as in JC.Communication.

| Area | Operations |
|---|---|
| **Mail** | List, search and read messages and attachments; read/unread, flag, categories, move, Focused or Other |
| **Files** | List, download, upload, create folder, move, rename, delete; SharePoint libraries and OneDrive |
| **Calendars** | List, create, update and delete events; free/busy for several people |
| **Changes** | "What is new since last time?" for all three |
| **Raw client** | Microsoft's `GraphServiceClient`, already connected |

Behaviour handled once, for every area:

- **Throttling:** wait as long as Microsoft asks, then retry. Outlook allows four requests at once per application and mailbox.
- **Large files:** a simple upload stops at 250 MB. JC.Graph switches to chunked upload well before that.
- **Stable message ids:** ordinary Outlook ids change when a message moves folder. JC.Graph always asks for the permanent kind.
- **Paging:** results arrive in pages, and callers are not silently given only the first.
- **Time zones:** explicit on every calendar call, with recurring and all-day events handled.

---

## 6. SharePoint as a file server

This suits documents that people also open in SharePoint or Office: contracts, reports, job files. Users get version history, sharing and a recycle bin for free.

It does not suit public website images or files fetched on every request. Calls are slower than disk and have per-minute limits.

**Proposed.** Keep JC.Graph separate from JC.FileStorage for now. `StorageService` is written directly against local disk, with no interchangeable back end. Letting it store in SharePoint means changing JC.FileStorage first, and deserves its own proposal.

---

## 7. Finding out about changes

| | Check regularly (polling) | Microsoft tells us (webhooks) |
|---|---|---|
| Delay | Minutes | Usually much shorter |
| Needs a public URL | No | Yes |
| Upkeep | None | Subscriptions expire: under 7 days for mail and calendars, under 30 for files |
| Can miss changes | Catches up next time | Yes, so it needs polling as well |

**Proposed.** Polling only, as an `IBackgroundJob` that runs under JC.BackgroundJobs. Graph returns only what has changed, using a bookmark the application stores between runs. Bookmarks can expire, so the job must also cope with starting again from scratch.

Webhooks can be added later as a "check now" signal without changing anything built on polling.

---

## 8. Dependencies

**Proposed.**

| Package | Why | Cost |
|---|---|---|
| `Microsoft.Graph` 6.x | Microsoft's client. Covers all of Graph and is maintained for us | Large: the 6.12.0 package is about 53 MB |
| `Azure.Identity` | Secrets, certificates and managed identity through one mechanism | New to the suite |
| `JC.Core` | `IBackgroundJob` and shared models | Already shared |

The alternative is a small hand-written client. It would be lighter, but paging, chunked upload and every data model would become ours to maintain, and there would be no raw client for what we have not wrapped. I do not recommend it.

Only applications that install JC.Graph carry the size.

---

## 9. Risks

| Risk | Answer |
|---|---|
| Scope grows without end | The raw client covers the rest. Wrap something only when an application needs it |
| An application is given the whole tenant | The setup guide leads with the limited permissions in 4.3 |
| One user is shown another's mail | Targets are always explicit, and the guide is clear that the application must check access |
| Private data reaches logs | Never log subjects, bodies, addresses or file contents |
| A secret expires and everything stops | Support certificates and managed identity, and give expiry its own clear error |
| No automated tests exist in this repository | Phase 0 and each phase's acceptance checks run against a test setup |

---

## 10. Phases

Each phase is useful on its own, and the work can stop after any of them.

| Phase | Delivers | Finished when |
|---|---|---|
| **0. Prove it** | A throwaway console application. Nothing ships | Every item below has an answer |
| **1. Connect, and files** | Registration, errors, permission check, raw client, files | A large file uploads to the permitted site, and another site is refused clearly |
| **2. Calendars** | Events and free/busy | A test user's holiday shows as busy, and a booking appears in their calendar |
| **3. Mail** | Read, mark, flag, categorise, move | A message keeps its id after being moved, and other mailboxes are refused |
| **4. Changes** | Polling for all three | Changes made while the application was stopped are picked up |
| **Later, if needed** | Webhooks, delegated access, a JC.FileStorage back end | |

**To prove in phase 0:**

1. Limited mailbox access covers reading, updating, free/busy and change checks.
2. `Sites.Selected` with write access is enough for chunked upload. Microsoft's page lists only `Sites.ReadWrite.All`.
3. "Not permitted" can be told apart from "not found" for mailboxes and sites.
4. The smallest calendar permission for change checks. Microsoft's page is unclear.
5. How out-of-office time appears in free/busy.

**Test setup.** Dummy users, a shared mailbox and a test site, with a separate app registration limited to them. The tenant also holds real data, so this app registration must never be given tenant-wide permissions.

---

## 11. Decisions needed

| # | Question | Recommendation |
|---|---|---|
| 1 | Act as the application only, to begin with? | Yes (section 3) |
| 2 | Attempt-and-report permissions, instead of a full lookup? | Yes (section 4) |
| 3 | Accept `Microsoft.Graph` and `Azure.Identity` as dependencies? | Yes (section 8) |
| 4 | Files first, then calendars, then mail? | Yes. Files are your main use, and the holiday example needs calendars |
| 5 | Polling only, to begin with? | Yes (section 7) |
| 6 | Keep JC.FileStorage separate for now? | Yes (section 6) |
| 7 | One package or several? | One. Every area needs the same large dependency, so splitting saves nothing |

---

## 12. Sources

Microsoft documentation, read on 2026-12-15:

- [Access tokens](https://learn.microsoft.com/en-us/entra/identity-platform/access-tokens)
- [List granted app roles](https://learn.microsoft.com/en-us/graph/api/serviceprincipal-list-approleassignments)
- [RBAC for Applications in Exchange](https://learn.microsoft.com/en-us/exchange/permissions-exo/application-rbac)
- [Selected permissions in SharePoint](https://learn.microsoft.com/en-us/graph/permissions-selected-overview)
- [Throttling limits](https://learn.microsoft.com/en-us/graph/throttling-limits)
- [File upload](https://learn.microsoft.com/en-us/graph/api/driveitem-put-content) and [upload sessions](https://learn.microsoft.com/en-us/graph/api/driveitem-createuploadsession)
- [Delta query](https://learn.microsoft.com/en-us/graph/delta-query-overview) and [subscriptions](https://learn.microsoft.com/en-us/graph/api/resources/subscription)
- [Immutable ids](https://learn.microsoft.com/en-us/graph/outlook-immutable-id)
- [Free/busy](https://learn.microsoft.com/en-us/graph/api/calendar-getschedule)
