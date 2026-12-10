# Option sets fed from Maconomy

Status: **built 27 Nov 2026** on `feat/maconomy-option-sets`, not committed. Checked through the real API
on a scratch copy of the dev database (live read-only reads of thmasd01 plus scripted replies) and in a
headless browser over a stubbed API. **No list is switched on yet**, on any database.

## Why

Some option lists (Department is the first) are maintained by hand in the portal but already exist in
Maconomy. When Maconomy changes a text or a value, or removes one, the portal does not know until a sync
to Maconomy fails. A list marked as fed from Maconomy is read from it directly, and a nightly job keeps
it in step.

## Decisions (user, 25 Nov 2026)

1. The option set stores a **source**, not a full URL. The server address and instance code stay on the
   tenant's Maconomy connection.
2. A value removed in Maconomy is **deactivated automatically** in the portal.
3. **Department** is the first list.
4. A **read-only probe** of the test instance (thmasd01) is approved.

## What the probe found (27 Nov 2026, thmasd01, read-only)

| List | Container | Value field | Text field | Rows |
|---|---|---|---|---|
| Department | `locations` | `locationname` | `description` | 1 Assurance, 2 Tax, 3 Admin, 4 GCS, 5 CAS, 6 Consulting |
| Job Type | `specification2` | `specification2name` | `description` | 54 (100 Agreed Upon Procedures … 625 Peer Review) |

- Department is **not** in a `specification` container; it is the location dimension.
- The numbers already on the portal's Department items match Maconomy's (1 to 5).
- Both containers have a `blocked` field, and `blocked = false` is accepted as a restriction.
- Every dimension list carries a `-` / `Default` row. The sync leaves it out.
- An unknown field is refused by Maconomy with its own sentence (400), which Test shows as is.

## Source design

Only the container name is stored (`locations`), not `/containers/thmasd01/locations/filter`: the portal
builds the path from the connection, and a stored path would break when the instance changes from test
to production. The filter payload is built from plain columns rather than stored as JSON.

Columns on `OptionSets` (migration `20261127090000_AddOptionSetMaconomySource`):

| Column | Example | What it is |
|---|---|---|
| `IsMaconomyOption` | true | The list is fed from Maconomy |
| `MaconomyContainer` | `locations` | The container to filter |
| `MaconomyValueField` | `locationname` | Field holding the value; stored on the item as its Maconomy number |
| `MaconomyTextField` | `description` | Field holding the text; becomes the item's label |
| `MaconomyRestriction` | blank, or `blocked = false` | Optional filter |
| `MaconomySourceTenantId` | | Whose Maconomy connection feeds the list (see below) |
| `MaconomyLastSyncedOnUtc` | | When the last sync ran |
| `MaconomyLastSyncResult` | "2 added, 1 renamed, 0 deactivated" or "Failed: …" | What it did |

`MaconomySourceTenantId` was not in the plan. The lists in the database are the shared standard lists
(`TenantId` null), so the row cannot say whose connection reads it; this column does. Another tenant
sees such a list as fed and cannot change the source or sync it.

Items need no new column: `OptionSetItems.MaconomyNumber` takes the value field, `Label` the text field.

## Sync rules (as built)

- **Match:** by `MaconomyNumber`.
- **Matched by name:** a portal value with no number, or with a number Maconomy no longer uses, that has
  the same label as a Maconomy row takes that row's number instead of getting a twin. *(added)*
- **Renamed in Maconomy:** the label is updated.
- **New in Maconomy:** added as an active item. Its internal code is the text as a code
  ("Consulting" → `consulting`).
- **Removed in Maconomy:** deactivated, never deleted (requests point at the item).
- **Never switched back on:** a value that is hidden in the portal stays hidden, whether an admin hid it
  or a sync did. An admin switches it on by hand. *(added: Admin is hidden on purpose today)*
- **Internal code:** `Value` on an existing item is never rewritten.
- **Safety stop:** an unreachable Maconomy, a refused read, an empty reply, a reply holding only the
  default row, or 1,000 rows or more changes nothing and is recorded on the list as "Failed: …".
- **Hand edits on a fed list:** adding a value, and changing a label or Maconomy number, are refused.
  Colour, icon, description, sort order, default, active and "valid under" stay editable.
- A list the application depends on (`IsClosed`) cannot be fed.

## Where it lives

- **Screen:** Option Sets → open the list. A "Values" card shows "Maintained here" or "Fetch from
  Maconomy" with the source and the last sync. **Source** opens the dialog (switch, container, value
  field, text field, restriction, **Test**); **Sync now** runs it. This is on the list's page rather
  than in the list's edit drawer, so the Test rows and the last-sync line have room.
- **Source dialog rules (user, 27 Nov 2026):** while the switch is off the four boxes sit under a lock
  overlay and Test and Save are off (Save stays on only to switch off a list that is fetched today). With
  the switch on, Test and Save are on; container, value field and text field are mandatory and turn red
  when either button is pressed with one empty. Save is refused with a message until Test has returned
  values for exactly what is in the boxes (an edit after a Test asks for a new one). Buttons read Cancel,
  Test, Save. The API holds the same rule: switching on reads Maconomy first and is refused unless values
  come back.
- **Who:** `integrations.maconomy.manage` (Super Admin and Tenant Admin), the same people who manage
  the connection. Everybody else with Option Sets sees that a list is fed, and no buttons.
- **API:** `PUT /api/option-sets/{id}/maconomy`, `POST …/maconomy/test`, `POST …/maconomy/sync`
  (`OptionSetMaconomyController`).
- **Service:** `MaconomyOptionSetSyncService`, with the decisions in `MaconomyOptionSetSyncRules`.
- **Nightly job:** `MaconomyOptionSetSyncJob`, recurring id `maconomy-option-set-sync`, at
  `Maconomy:OptionSetSyncCron` (default `0 6 * * *`, UTC). Listed on the Background Jobs screen as
  "Maconomy option lists sync" with Run now. A tenant whose connection is off is skipped.
- **Email:** template "Maconomy Option Lists Synced" (key 19) to the tenant's developer emails, one per
  night and only when a list changed or failed.
- **Audit:** `OptionSetMaconomySourceChanged` and `OptionSetSyncedFromMaconomy` (each change by name).

## Switching Department on

1. Restart the API (the migration applies on start).
2. Option Sets → REMS Department → **Source**: switch "Fetch from Maconomy" on, then container `locations`, value field `locationname`, text
   field `description`. Press **Test**.
3. **Save** (available once Test has returned values), then **Sync now**.

The first sync adds **Consulting (6)** as an active department. Audit (no number) and Admin are already
hidden and stay hidden. To keep Consulting out, hide it after the first sync, or give the source the
restriction `locationname <> '6'` (not tried against Maconomy).

## Open points

- **Consulting as a department.** Nothing in the portal knows it yet: no department director, and only
  the service lines that are valid under every department are offered under it.
- **Next lists.** Job Type is ready to switch on with `specification2` / `specification2name` /
  `description`; its 54 portal values already carry Maconomy's numbers, and a first sync would only
  re-capitalise two labels ("NONCHARGEABLE - INTERNAL …"). Entity Type and Industry were not probed.
- **A deactivated item can block a draft** that already holds it, until a new value is picked.
- **A second tenant with its own Maconomy** cannot feed a shared standard list that another tenant feeds.
