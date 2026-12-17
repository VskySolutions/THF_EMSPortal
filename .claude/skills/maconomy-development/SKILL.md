---
name: maconomy-development
description: How to integrate any application with Deltek Maconomy over its REST web services — the containers API (login and the X-Reconnect token, filter queries, container instances, card and table reads/creates/updates, card actions, file drop and document archives, the /specification endpoint), per-tenant connection management (encrypted credentials, token reuse, failure cooldown, auto switch-off with developer emails), entity recipes (customer, contact company, contact persons, job from a template job, job budget lines, card fields that are update-only, documents, popups/pick lists, option lists fed from Maconomy dimensions) and the background sync patterns and admin UI around them. Use this whenever building, extending, debugging or reviewing a Maconomy integration in any codebase or language, whenever someone mentions Maconomy, Deltek, "containers", customercard, jobs, jobbudgets, contactcompanys, documentarchives, reconnect token or Maconomy-Concurrency-Control, or asks to "call a Maconomy container", "sync customers/jobs to Maconomy", "pull a list from Maconomy" or "read Maconomy data".
---

# Maconomy development

This skill is a working reference for talking to **Deltek Maconomy's REST web services** from any
application: how the calls are shaped, how to keep a connection healthy, how the common records are
created, and how to run syncs in the background without duplicates or silent failures.

It comes from a production .NET integration that has created customers, contact companies, contact
persons and jobs, and updated job cards and job budgets, on a live Maconomy instance. It is written
**language-neutrally, as HTTP**. There is no code kit: build the pieces in whatever stack the host
application uses, following the shapes and rules here.

What it deliberately leaves out: any one customer's own set-up (their custom field numbers, remark
slots, specification numbers, employee numbers, template names, price categories). Those vary per
instance and must be read from the instance itself (see `references/discovery-and-testing.md`).

## How to use this skill

1. Read this file, then the reference for the job at hand. They are specific; read the whole file.
2. **Before any write against a new instance, read its specification** (`GET .../containers/{instance}/{container}/specification`)
   and open an instance naming your fields. Field names, popups, mandatory fields and which fields
   may be written on create versus update all come from there. Never guess them from screen labels.
3. Build in layers (below). Keep every Maconomy field name in one mapping module per record type.

| Task | Read |
|---|---|
| Any HTTP call: login, filter, instances, create, update, actions, tables, file drop, errors | `references/rest-api.md` |
| Storing the connection, token reuse, retries, cooldown, auto switch-off, settings screen | `references/connection-management.md` |
| Creating or updating customers, contact companies, contact persons, jobs, budgets, documents; popups | `references/entity-recipes.md` |
| Background jobs, sync status, idempotency, follow-up steps, read caches, option lists fed from Maconomy, admin UI | `references/sync-patterns.md` |
| Starting on a new instance: probing, reading specifications, testing safely | `references/discovery-and-testing.md` |

## The architecture that works

```
UI (settings page, pickers, "Sync now")
  └─ API endpoints (permission-gated, tenant-scoped)
       └─ Sync services (eligibility rules, status on the row, ordering, follow-ups)
            └─ Mapping modules (one per record type: field names + "what goes where", pure functions)
            └─ Writers / readers (customer writer, card writer, document writer, pick lists, directory)
                 └─ Session manager (token per tenant, re-login once on 401, cooldown, failure count, switch-off)
                      └─ Gateway (pure HTTP: one typed method per Maconomy call, knows no tenants or business)
```

- **Gateway**: one method per call shape: `Login`, `Filter`, `Create`, `UpdateCard`, `RunCardAction`,
  `AddTableRows`, `SetTableRow`, `DropFile`, `AddArchiveDocument`. It is handed the endpoint and the
  token, and it returns plain `field → text` dictionaries. It throws one typed error with a failure kind
  (`NotConfigured`, `TokenRejected`, `AuthFailed`, `Unavailable`, `Rejected`).
- **Session manager**: every call goes through `Invoke(connection, token => call)`. That is the only
  place that logs in, reuses or renews the token, counts failures and pauses.
- **Mapping modules** hold the field names and the rules for each record type, and nothing else does.
  A field renamed for writes is then renamed for reads in the same edit. Each module can also *describe*
  itself (form field → Maconomy field → rule) so an admin screen shows the mapping without anyone reading code.
- **Sync services** own status, eligibility and ordering. They never throw for a failed post: they
  record the reason on the row.

## Non-negotiables

1. **Authenticate once, then use the reconnect token.** Basic auth only on `/auth/{instance}/login`
   with `Maconomy-Authentication: X-Reconnect`. Every later call sends `Authorization: X-Reconnect <token>`.
   The token lives about 15 minutes and replies do **not** renew it: replace it by age, before it expires.
   On a 401/403, log in again and retry **once**.
2. **Every write is a sequence on one container instance**, each step carrying the previous reply's
   `Maconomy-Concurrency-Control` header. Delete the instance afterwards (in a `finally`).
3. **Create = instances → `panes/card/init` → `panes/card`.** Not `init-create`, which validates an
   empty record and refuses it.
4. **Popups take their literal, never their title** (`fl`, not `FL`; `united_kingdom`, not `United Kingdom`).
   Read the popup's list and translate. If the list does not hold a value, leave the field out or stop with a clear reason.
5. **Send number fields as JSON numbers.** Check the field type in the specification. On the instance
   this was built against, `amount` fields were whole hundredths (40% → `4000`, 12,500.50 → `1250050`)
   while `real` fields were plain (`85.5`). Confirm the scaling on your instance before trusting it.
6. **Dates are `yyyy-MM-dd`; text fields are 255 characters.** A longer value refuses the whole record.
7. **Leave blanks out** of a create, so Maconomy (or the template) applies its own default.
8. **Read keys back; never invent them**, unless the instance has no number series for that record
   (contact companies on some instances; see entity recipes).
9. **Quote-safe restrictions.** Search text goes inside `'…'` in Maconomy's query language. Strip
   quotes, backslashes and control characters, and cap the length. There is no `in`: chain `or`.
10. **Commit "Syncing" before a create**, so a crash between the create and saving the result leaves
    a trace rather than a duplicate on the next attempt. After a create, mark each later step as owed
    and retry only what is owed.
11. **No automatic retries of writes.** A failed write records its reason and waits for a person's
    "Sync now". Retrying in the background against a refused record or a locked account only makes things worse.
12. **Never log or return secrets**: not the password, not the token, not the Basic header. Store both encrypted.

## Quick reference: the calls

| Purpose | Request |
|---|---|
| Login | `GET {base}/auth/{instance}/login`, Basic auth, `Maconomy-Authentication: X-Reconnect` → `Maconomy-Reconnect` response header |
| Search / read | `POST {base}/containers/{instance}/{container}/filter` `{"restriction":"…","fields":[…],"limit":n}` |
| Container specification | `GET {base}/containers/{instance}/{container}/specification` |
| Open an instance | `POST …/{container}/instances` `{"panes":{"card":{"fields":[…]},"table":{"fields":[…]}}}` → `meta.containerInstanceId` |
| Load a record into it | `POST …/instances/{id}/data;{keyField}={value}` (no body) → 204 if there is no such key |
| New card | `POST …/instances/{id}/data/panes/card/init` `{}` then `POST …/data/panes/card` `{"data":{…}}` |
| Update card | load, then `POST …/data/panes/card/0` `{"data":{…}}` |
| Card action | load, then `POST …/data/panes/card/0/action;name={action}` |
| New table row | `POST …/data/panes/table/init` `{}` then `POST …/data/panes/table` `{"data":{…}}`; on a line-numbered table use one `POST …/panes/table` `{"row":"end","data":{…}}` with no init |
| Update table row | load, then `POST …/data/panes/table/{index}` `{"data":{…}}` |
| Upload a file | `POST {base}/filedrop/{instance}/create` (raw bytes) → drop URI; pass it as `Maconomy-File-Callback: <uri>` on the consuming action |
| Release | `DELETE …/instances/{id}` |

The details, headers, media types, reply shapes and error handling are in `references/rest-api.md`.
