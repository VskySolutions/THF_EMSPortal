# Starting on a new instance: discovery and testing

Maconomy instances differ: custom containers, renamed fields, customer-defined remarks,
specifications, popups and employee slots. The integration is only as right as what was read from
**the instance itself**. Work in this order.

---

## 1. Ask the customer's Maconomy administrator

- The **base URL** (up to `/maconomy-api`) and the **instance short names** for test and production.
  Expect to start on a test instance; production is often not reachable from development machines.
- A **service user** for the integration with X-Reconnect authentication enabled, and what it may
  see. Employee fields are validated against the employee records *this user* can see, and
  account-manager fields only accept employees set up as account managers.
- Which **containers** to write through (some instances add `dpl:`-style create containers, possibly only in production).
- What each custom slot means: which `specificationN` is which classification, which remarks hold
  what, which popups and amounts are used, which template jobs exist, and which employee number is the
  default project manager.
- Whether contact companies have a number series, and whether a customer create makes its own
  contact company.
- Which number fields are `amount` (and their scaling) and which are `real`.

Write the answers down **with the date and the instance**. They are facts about one instance, not about Maconomy.

## 2. Probe read-only

Use a small console harness (outside the web app, so you need no browser sign-in and no second API
instance) that reuses the app's gateway and session manager, and run only reads:

1. Log in and print the token's presence (never the token).
2. `GET …/containers/{instance}/{container}/specification` for every container you will touch
   (`customercard`, `contactcompanys`, `jobs`, `jobbudgets`, `documentarchives`, the popups). **Save
   the JSON beside the mapping code.**
3. Filter a few records with the fields you plan to read. Check value formats (dates, numbers, popup literals).
4. **Open an instance naming exactly the fields you plan to write, then delete it.** An invalid name is
   refused on opening, so this validates names without creating anything.
5. Load one existing record by key into an instance (and delete it) to see the reply shape, links and
   action names.
6. Read every popup list you will write to. Note any that are empty.
7. Read the template jobs (`template = true`) and one template's budget lines.

Nothing in this list creates or changes data.

## 3. Check the mapping offline

Before any write, test the mapping against the **saved** specification, with no database and no Maconomy:

- Every field the mapping writes exists in the specification and may be written at that step (create or update).
- Number fields are sent as JSON numbers with the right scaling; dates as `yyyy-MM-dd`; text within 255 characters.
- Popup values translate to literals; a value missing from a list is left out or stops the sync.
- Template, location and other number resolutions give the expected results for sample records.

Test the gateway with a fake HTTP handler and assert **what goes on the wire**: the path (container colon
unescaped), the headers (`Authorization: X-Reconnect`, the concurrency value passed forward, the file callback
in `<…>`), and the body (`{"data":{"keynumber":85.5}}` with a number, `{"row":"end","data":…}` with no init).

For the sync services, a harness over a **scratch copy of the database** with the writer replaced by a
stub proves the ordering (create → update-only fields → budget), the owed flags, and that a second
run after a failure does only what is owed.

## 4. The first writes

- On the **test instance only**, with made-up test data that is easy to find and delete (for example
  a "ZZ … Test" name). Started by a person, one record at a time, never by a background job.
- Follow the dependency order: contact company → customer → contact persons → job → update-only fields → budget → documents.
- After each step, read the record back through the API **and** have someone look at it in the Maconomy
  client. Record what it taught (the number assigned, how amounts were stored, which defaults the template supplied).
- A second press must add nothing twice. Prove that on purpose.

## 5. Operating rules

- Keep the Start/Stop switches **off** until the first live writes are proven on the test instance.
- Point production at its own connection row. Nothing about an instance (containers, numbers, field
  meanings) is hard-coded; it all comes from configuration, option-item numbers or the mapping modules.
- When Maconomy refuses something new, show its sentence as it is, then read the specification before
  changing code. The answer is usually there (a different field name, update-only, a popup literal, the
  service user's access).
- Keep a plan document per sync (decisions, field tables, instance facts with dates, what has been
  proven live and what has not). "Built" and "proven against Maconomy" are different states: say which one applies.
