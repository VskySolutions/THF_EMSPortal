# Maconomy REST web services: the transport layer

Everything here is HTTP. `{base}` is the API root as the customer gives it (typically ending
`/maconomy-api`, HTTPS only, no trailing slash). `{instance}` is the instance short name, also called
the "shortname" or "instance code", that appears in every path. Both are per-connection settings,
never constants: test and production instances differ.

Deltek's API guide sits behind a customer login, so the sequences below were confirmed against a live
instance and its own links rather than taken from the documentation. When a call does not behave as
described here, read the instance's links and specification before changing code (see `discovery-and-testing.md`).

---

## 1. Media types and common headers

| Use | Header value |
|---|---|
| Authentication `Accept` | `application/vnd.deltek.maconomy.authentication+json; charset=utf-8; version=3.0` |
| Containers `Accept` | `application/vnd.deltek.maconomy.containers+json; charset=utf-8; version=9.0` |
| Containers body `Content-Type` | `application/vnd.deltek.maconomy.containers+json; charset=UTF-8; version=9.0` |
| File drop `Accept` | `application/vnd.deltek.maconomy.filedrop+json; charset=utf-8; version=3.0` |
| `Accept-Language` on login | `en-US` (error messages come back in this language) |

Other headers:

- `Authorization: X-Reconnect <token>` on every call after login.
- `Maconomy-Concurrency-Control: <value>`: each reply in an instance sequence returns one. Send it on
  the next request of the same sequence. If a reply has none, keep sending the last one you had.
- `Maconomy-File-Callback: <{dropUri}>` (with the angle brackets) on the action that consumes an uploaded file.

Use one HTTP client with a short timeout for ordinary calls (15 s worked well) and a second one with a
long timeout for file uploads (around 120 s). Build every URL absolute per call, because the base
address differs per tenant.

Container names may contain a colon (`dpl:customercard`, a customer-specific variant of a standard
container). **Keep the colon unescaped** in the path. Escape every other path segment (keys, values,
the instance code).

---

## 2. Login and the reconnect token

```
GET {base}/auth/{instance}/login
Authorization: Basic base64(user:password)
Accept: application/vnd.deltek.maconomy.authentication+json; charset=utf-8; version=3.0
Accept-Language: en-US
Maconomy-Authentication: X-Reconnect
```

- Success: 2xx with a **`Maconomy-Reconnect` response header**. That header is the token. If it is
  missing, X-Reconnect authentication is not enabled on the instance; report that as a set-up problem.
- 401/403: the credentials were refused (a wrong user, password or instance code, or a locked account).
  Do not retry in a loop: every attempt counts against the service account.
- Lifetime: roughly **15 minutes**, and later calls do not extend it. Treat the token as stale at
  `issuedOn + 15 min − 60 s` and log in again *before* the call. The 401-then-retry path is the
  safety net, not the normal path.
- Timing seen in production: the first call after a login takes about 2 s; later calls about 0.3 s.

---

## 3. Filter: searching and reading

```
POST {base}/containers/{instance}/{container}/filter
Authorization: X-Reconnect <token>
Accept: …containers+json…version=9.0
Content-Type: …containers+json…version=9.0

{ "restriction": "name1 like '*acme*' or customernumber = '10023'",
  "fields": ["customernumber", "name1", "electronicmailaddress"],
  "limit": 25 }
```

Reply shape:

```json
{ "panes": { "filter": {
    "meta": { "rowCount": 2 },
    "records": [ { "data": { "customernumber": "10023", "name1": "ACME LTD", … } }, … ] } } }
```

- Read `panes.filter.records[].data`. Treat every value as text: strings as they are; `true`/`false`
  for booleans; the raw JSON for numbers; `null` for null. If anything is missing, read it as "no
  records", not as an error.
- `meta.rowCount` may be absent. Fall back to the number of records.
- **Ask only for the fields you show or use.** Every extra field is more data on every call.
- An unknown field name is refused with a 400 and Maconomy's own sentence. Show it as it is.
- An empty restriction (`""`) returns everything up to `limit`. This is how small lists are read
  (popups, dimensions, every contact company number). A whole customer table of about 5,000 rows came
  back in one call in about 4 s.
- Results are capped by `limit`. A result with **fewer rows than the limit is complete**. Use that to
  decide whether a cached result can answer a longer search term (see `sync-patterns.md`).

### The restriction language

| Want | Write |
|---|---|
| Equality | `customernumber = '10023'` |
| Contains | `name1 like '*acme*'` (`*` is the wildcard) |
| Equality, any case | `electronicmailaddress like 'a@b.com'` (`like` with no wildcard). Compare again in memory, because `_` and other characters may be read as patterns. |
| Boolean | `template = true`, `blocked = false` |
| Not equal | `locationname <> '6'` |
| Combine | `and`, `or`, parentheses |
| Set membership | **No `in`.** Chain it: `customernumber = 'A' or customernumber = 'B' …` (100 per call worked well). |
| Everything | `customernumber like '*'`, or an empty restriction |

Text comparisons are **textual**: you cannot ask for "the highest number". Read all the numbers and
compute it in memory.

**Injection safety.** The search text goes inside single quotes. Before it goes in: remove control
characters, `'` and `\`; collapse whitespace; trim; cap the length (100 characters). Split names into
words and `and` one `like` per word, so "John Smith" finds "SMITH, JOHN". Maconomy often stores
people as "LAST, FIRST".

---

## 4. Container instances: the unit of every write

Every read-modify-write happens on a **container instance**, a server-side session for one container
that holds the panes you name.

### 4.1 Open

```
POST {base}/containers/{instance}/{container}/instances
{ "panes": { "card": { "fields": ["jobnumber", "jobname"] },
             "table": { "fields": ["linetype", "taskname", "numberof"] } } }
```

→ `meta.containerInstanceId` in the body, plus a `Maconomy-Concurrency-Control` header. Name only the
panes you use (`card`, and also `table` for a card with lines). Naming a field the container does not
have is refused: this doubles as a cheap check of field names (open, then delete).

### 4.2 Load a record by key

```
POST {base}/containers/{instance}/{container}/instances/{id}/data;{keyField}={keyValue}
(no body)
```

→ `panes.card.records[0].data` (and `panes.table.records[]` when a table pane was named). **A key
that does not exist answers 204 with no body.** Read that as "not found", not as an error.

### 4.3 Release

```
DELETE {base}/containers/{instance}/{container}/instances/{id}
```

Always do this in a `finally`. An instance left open holds a slot on the server until it expires.
Ignore failures of the delete itself (log them at debug level).

---

## 5. Create a card record

```
1. POST …/{container}/instances                      {"panes":{"card":{"fields":[…]}}}   → id, cc1
2. POST …/instances/{id}/data/panes/card/init        {}                                  (cc1) → cc2
3. POST …/instances/{id}/data/panes/card             {"data":{ field: value, … }}        (cc2) → created record
4. DELETE …/instances/{id}
```

- Step 2 may carry `{"data":{…}}` instead of `{}` when a value should seed defaults (for example, a
  template reference). A job created **from a template job** also worked with the template number
  sent in step 3 alongside everything else. Choose one and prove it on the instance.
- **Do not use the `init-create` link.** It is a different action that validates an empty record and refuses it.
- The created record is in `panes.card.records[0].data`. If it is not there, look for the first `data`
  object in the reply that contains any field you asked for. Read the assigned key (`customernumber`,
  `jobnumber`, …) from it. **A create that returns no key is an error.** Say "look for a new record named X
  in Maconomy before syncing again" rather than retrying blindly.
- Type the values: fields the specification calls numbers (`integer`, `real`, `amount`) go as JSON
  numbers, everything else as strings. `"2026"` for an integer field is refused.

---

## 6. Update a card

```
1. POST …/instances        {"panes":{"card":{"fields":[key, …fields to write]}}}
2. POST …/instances/{id}/data;{key}={value}            → record (or 204 = no such record)
3. POST …/instances/{id}/data/panes/card/0              {"data":{ field: value }}
4. DELETE …/instances/{id}
```

The reply to step 3 holds the record as it now stands. If it does not, the record loaded in step 2 is
the best information there is. Some fields are **update-only**: the specification marks them
`create: false, update: true`. Write those in a second step after the create.

---

## 7. Run a card action

```
1. open instance (card fields), 2. load by key,
3. POST …/instances/{id}/data/panes/card/0/action;name={action}
   [Maconomy-File-Callback: <{dropUri}>   when the action consumes an uploaded file]
4. DELETE
```

Action names come from the record's links in the load reply and from the specification (for example
`attachdocument` on a customer card). An action that answers with no record has still run.

---

## 8. Tables under a card (lines)

Open the instance with **both** panes, load the card by key, then work on `panes/table`.

### 8.1 Add rows (tables without line-number control)

Per row: `POST …/data/panes/table/init` `{}`, then `POST …/data/panes/table` `{"data":{…}}`, passing
the concurrency value forward.

Make it idempotent: before adding, compare each new row with the loaded `panes.table.records` on a
set of match fields (for contact persons: kind + first name + last name + email, case-insensitively and
trimmed) and skip rows that already exist. A second attempt then adds nobody twice.

### 8.2 Add a row to a line-numbered table (for example a job budget)

`…/table/init` answers *"A row parameter is required on record initialization"*. None of `?row=end`,
`?row=1`, `;row=end` or a row number in the path helps. What works is **one** POST, with no init:

```
POST …/instances/{id}/data/panes/table
{ "row": "end", "data": { "linetype": "outlay", "taskname": "FEE", "numberof": 1, … } }
```

After an init, this same call is refused. The same approach is expected to apply to other line-numbered
tables, such as job price lines. Prove it on each one.

### 8.3 Update a row in place

Find the row's **zero-based index** among the loaded `panes.table.records` by matching on its
identifying fields, then:

```
POST …/instances/{id}/data/panes/table/{index}     {"data":{ only the fields to change }}
```

"Set a row" = update the matching row, or add one at the end (8.2) when none matches.

---

## 9. Files: file drop, then the action or archive line that consumes it

### 9.1 Drop the bytes

```
POST {base}/filedrop/{instance}/create
Authorization: X-Reconnect <token>
Accept: application/vnd.deltek.maconomy.filedrop+json; charset=utf-8; version=3.0
Content-Type: <file's type or application/octet-stream>
Content-Disposition: attachment; filename="<ASCII-safe name>"
<raw bytes>
```

→ the drop's URI in the `Location` header, or else in the body as an `href`/`location` containing
`/filedrop/` (not the `/create` link). Resolve it against `{base}` if it is relative. The file name
travels in a header: replace anything outside printable ASCII, and `"` and `\`, with `_`.

### 9.2 Consume it

- **Card action** (for example a customer's `attachdocument`): §7 with `Maconomy-File-Callback: <uri>`.
- **Document archive line**: open `documentarchives` with the card (`documentarchivenumber`,
  `description`) and the table (`documentname`, `instancekey`); load by archive number; create the
  archive first if none exists (§5); then `POST …/panes/table/init` `{}` and
  `POST …/panes/table` `{"data":{}}` with the file callback header. Point the owning record's
  `documentarchivenumber` at the archive with a card update (§6).

Status: on the integration this skill comes from, the file drop, the attach action and the archive
"Add Document" sit where the instance's links say. **The upload itself has not yet been proven live.**
Still unconfirmed: whether the drop takes the name from `Content-Disposition`, whether `attachdocument`
needs anything besides the callback, and whether a job's documents tab shows an archive the API created.
Record whatever Maconomy answers on the file's row.

---

## 10. Errors and how to classify them

| Situation | Classify as | Do |
|---|---|---|
| Connection refused, DNS failure, timeout | `Unavailable` (an outage) | Count toward the switch-off; pause the tenant briefly |
| 401/403 on login | `AuthFailed` | Forget the token; count; pause |
| 401/403 on any other call | `TokenRejected` | Log in again; retry once; if the fresh token is also refused, raise `AuthFailed` ("check the user's access in Maconomy") |
| Other 4xx on a write | `Rejected` | Show Maconomy's `errorMessage` as it is; record it on the row; no retry |
| 5xx, or a body that is not JSON | `Unavailable` (not an outage) | Record it; do not count it toward the switch-off |
| No tenant connection, or it is switched off | `NotConfigured` | Say so; do not call |

Maconomy's error bodies are JSON with an **`errorMessage`** string. That sentence is the one to show
a person ("Specification N X does not exist", "There is no access to Employee N",
"Employee no. N … is not set up as account manager"). Anything else in an error body is only for the log.

Common refusals and what they mean:

- *"There is no access to Employee N"*: the integration user cannot see that employee record. An
  employee field (project manager, account manager, employee 1–n) is validated against the records the
  **service account** may see. Ask the Maconomy administrator for access; this is not a code problem.
- *"… is not set up as account manager"*: an account-manager field takes only employees flagged as one.
- *"Specification N X does not exist"*: a specification popup is validated against its own list.
- *"Invalid field name"* when opening an instance: you used the screen title ("Remark 27") instead of
  the API name. Read the specification.
- *"A row parameter is required on record initialization"*: a line-numbered table; use §8.2.

---

## 11. Container specification

```
GET {base}/containers/{instance}/{container}/specification
```

Returns every pane's fields with their **type** (`string`, `integer`, `real`, `amount`, `date`,
`boolean`, popup types), and whether each is a key, mandatory, writable on **create** and writable on
**update**. It also returns the action and link names. Read it, keep a copy beside the mapping
code, and test the mapping against the saved copy (see `discovery-and-testing.md`). `GET` on the
container without `/specification` also returns its description and links.
