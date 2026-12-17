# Sync patterns: background jobs, status, caches and UI

How to move records into Maconomy reliably, and how to read Maconomy data without calling it on every
page. The examples use Hangfire (.NET); any job runner with enqueue, recurring jobs and per-job retry
settings works the same way.

---

## 1. One status per synced record

Put the sync state **on the record being synced** (or a side table keyed by it):

| Column | Meaning |
|---|---|
| `MaconomySyncStatus` | `NotSynced` → `Pending` → `Syncing` → `Synced` / `Linked` / `Failed` (stored as text) |
| `MaconomySyncError` | Maconomy's sentence or the app's own reason (cap at about 1,000 characters) |
| `MaconomyNumber` | The key Maconomy assigned or the record was linked to |
| `MaconomySyncedOnUtc`, `MaconomySyncedById` | When, and who pressed it (null for the background job) |
| `IsMaconomy<FollowUp>SyncPending` | One flag per step that follows the create (persons, budget, update-only fields, …) |
| (other side keys) | Numbers the app picked itself, such as a contact company number, saved as soon as they exist |

`Linked` means an existing Maconomy record was found (duplicate check) and adopted. It is a success.

**Stale attempts.** A `Syncing` (or `Pending`) row older than `StaleMinutes` (10) is treated as an
attempt the app lost track of (a crash, a restart). The lists offer Sync now again for it, and the next run proceeds.

## 2. The attempt

```
Attempt(record):
  if done (Synced/Linked and nothing owed) → return
  if Syncing and not stale → return ("already under way")
  if only follow-ups are owed → do them (below) and return

  eligibility check (pure function, shared with the UI) → Fail(reason) when ineligible
  pre-flight: duplicate check, popup values, template resolution → Fail(reason) or Link
  status = Syncing; SAVE                         ← before the create, so a crash leaves a trace
  try
     key = create(...)                           ← the one non-repeatable step
     record.MaconomyNumber = key; status = Synced; set owed flags; SAVE
     queue dependents (documents, a child sync)
  catch Maconomy failure → Fail(message + advice)
  catch anything else    → log as an error; Fail("The app hit an error: …")
  if any follow-up is owed → do follow-ups

FollowUps(record):
  for each owed step in order: do it; clear its flag; SAVE
  first failure stops the rest → status = Failed, reason = "X is in Maconomy, but Y could not …;
                                  sync again to try that again; no second X is created."
```

Rules:

- **Eligibility is one pure function** of the record and the tenant's context (connected? switch on?
  already synced? queued? required fields?). The list's action button, the confirmation dialog and the
  job all call it, so they always give the same answer and the same sentence.
- **The service never throws for a failed post.** It records the outcome on the row. The job wrapper
  therefore has nothing to retry.
- **Background job: no automatic retry** (`[AutomaticRetry(Attempts = 0)]` in Hangfire). A failure
  waits for a person's **Sync now**. Repeating a refused record or a locked login in the background
  hides the problem and can lock the service account.
- **Sync now** runs the same attempt in the request (with the actor's id), after checking the
  connection is on, the feature switch is on, the record exists and is eligible, and no attempt is under way.
- Each failure and success writes an **activity or audit entry** on the business record ("Created
  Maconomy customer 10023", "Linked to Maconomy customer 10023", "Added 3 contact persons …", or the
  failure reason), so people see the history where they work.

## 3. Triggering and chaining

- A business event (for example a record being approved) **records `Pending`** inside the same unit of
  work as the event, then **enqueues after the commit**. Enqueue before the commit and the job can run
  against data that is not there yet, or that was rolled back.
- If the feature switch is off, record `NotSynced` and enqueue nothing. Switching it on does not
  backfill: the list of unsynced records with Sync now covers those.
- **Chains**: a dependent sync starts only when its prerequisite succeeds. A job needs a customer, and
  documents need their customer or job. The prerequisite's success records the dependent as `Pending`
  in the same save and enqueues it after the commit. The dependent's eligibility repeats the check
  ("the client is not in Maconomy yet; sync the customer first").
- One job class per sync (customer, job, documents, option lists). Each is a thin wrapper that resolves
  the service and calls `Run(id, tenantId)`. Jobs run **outside a web request**, so set the tenant context
  explicitly in the job before any tenant-scoped query.
- Hangfire specifics: register the job classes in DI where the server can resolve them (if a separate
  Workers process also runs a Hangfire server, it must have the same build). Disable `AutomaticRetry` in
  test harnesses too, and turn the in-process server off in harnesses.

## 4. Document uploads

- One row per file: status (`NotSynced`, `Pending`, `Uploading`, `Uploaded`, `Failed`), error, archive
  number, document name and key, and when it was uploaded.
- Which record a file goes under is a rule in the mapping (for example general attachments under the
  customer; contract files under the job). The file waits until that record exists in Maconomy.
- Upload one file at a time, each in its own try. One file failing does not stop the others.
- Stale `Uploading` rows (after `DocumentSyncStaleMinutes`) are offered again.

## 5. Reading without calling: caches

Calls take about 0.3 s each, and pages often show many Maconomy-linked records. Layer the reads:

1. **Search cache**: per tenant + limit + lower-cased term, 2 minutes. Keystrokes arrive faster than Maconomy answers.
2. **Narrowing**: if a *shorter* term's cached result was complete (fewer rows than the limit), answer a
   longer term from it in memory, provided the term has no wildcard characters (`* ? % _ [ ]`). Match
   the way Maconomy does: contains, any case, accents ignored, names word by word.
3. **Directory of linked records**: per tenant, an **immutable snapshot swapped whole**, of every
   Maconomy record your rows reference (read by number, 100 per call), refreshed every 10 minutes.
   - Stale but complete → answer from it now and refresh **in the background** (only one refresh at a time).
   - A number met that was never asked about → remember it; the next load reads just the unknown ones.
   - Maconomy failing → keep serving the old snapshot and back off for the cooldown.
   - Optional "preload all": read every record once (a cap of about 50,000 rows), so searches never call
     Maconomy. Fall back to live search if the cap was hit.
   - Read in **a DI scope of its own**: a login saves the token through that scope's unit of work, and
     doing it in the caller's would flush whatever the caller had half staged.
4. **Hydrate on materialise** (optional, EF Core): a materialisation interceptor fills a non-mapped
   `Maconomy` property on each linked entity from the snapshot, with no call, so every query that
   includes the entity carries a name and email from Maconomy.
5. After a create or link, **read the new record into the directory** (failures here are only logged).

Your own row stores only the Maconomy key for records that live in Maconomy. Store your own copy of a
field only if the workflow produces it.

## 6. The admin UI pieces

- **Customer picker**: a select that **calls the server on every filter** (300 ms debounce, at least 2
  characters). The usual "narrow a held list" select does not fit. Options read
  "number - name (classification)" with "email · phone" as a caption. The empty state says *why* it is empty:
  too few characters, no match, or Maconomy's error.
- **Mapping card**: a table built from each mapping module's description: section, form field,
  Maconomy field (API name and screen title), rule, with markers for "read back" and "document". Fields
  that are not sent are listed too, so nobody has to ask.
- **Sync chip** on the business record: "Customer 10023", "Queued", "Posting…", "Sync failed" (with the reason in a tooltip), "Not in Maconomy".
- **Sync now confirmation**: shows what will be sent, the values that will be left out and why ("2026 is
  not on Maconomy's Popup 1 list, so it is left out"), and whether this is the create or only the owed
  follow-ups ("Finish the Maconomy job: set budget").
- **Template pick dialog** when the job sync stopped for want of a template: the template list from
  Maconomy. The pick is checked against the list and kept on the record.
- **Start/Stop per feature**, with who changed it and when. While a feature is off, its actions are
  hidden everywhere, not just disabled.
- **Option list source dialog**: a "Fetch from Maconomy" toggle; container, restriction, value field
  and text field; **Test** (a table of rows with their status: new, renamed, linked, hidden, in step, plus
  what would be hidden); **Save** (only once tested); **Sync now** on the list page.
