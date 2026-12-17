# Entity recipes

How the common Maconomy records are read and written, independent of any business workflow. Field
names below are Maconomy's **standard** API names as seen on the instance this was built against. Every
instance can rename containers or add custom ones, and custom slots (remarks, specifications, popups,
amounts, employee fields) mean whatever that customer decided. **Confirm each name against the
instance's specification before writing** (`discovery-and-testing.md`).

General naming patterns:

- A card field's API name is usually the database column in lower case (`jobnumber`, `customernumber`).
- **Specification popups are written through their `…name` field** (`specification1name` …
  `specification10name`); the plain `specificationN` is something else.
- Remarks are `customerremarkN` on the customer card (the screen says "Remark N"; the API refuses `remarkN`).
- A popup's list lives in a popup container, usually `popup_<field>type` (`popup_countrytype`,
  `popup_jobpopuptype2`, `popup_contactpersonpopup2type`).
- Dimension lists (locations, specifications) live in their own containers (`locations`, `specification2`, …).

---

## 1. Popups and pick lists

A popup stores a **literal** (`fl`, `united_kingdom`, `december`, `nil`), not the title a person reads
(`FL`, `United Kingdom`, `December`).

Read a list:

```
POST …/containers/{instance}/{popupContainer}/filter
{ "restriction": "", "fields": ["value", "title", "hidden"], "limit": 2000 }
```

- Drop `nil` (the blank entry every popup carries), blanks, and rows with `hidden = true`.
- Translate case-insensitively: **title first, then literal** (so either "FL" or "fl" finds `fl`).
- Cache per tenant and container (10 minutes).
- If a value is not on the list, either leave the field out (when it is optional) or **stop before
  posting**, naming the value and the list ("…names "UM-81", which Maconomy's Country list does not hold;
  add it in Maconomy or correct the address"). Posting it anyway gets the whole record refused.
- Lists can be empty on a fresh instance. Treat "list empty" as "leave it out", and say so in the
  confirmation the user sees before a sync.

Template jobs are a pick list of a different kind: filter `jobs` with `template = true`, fields
`jobnumber`, `jobname`.

## 2. Customer (`customercard`)

Read fields commonly used: `customernumber` (key), `name1` (name), `electronicmailaddress`, `telephone`,
`accountmanagernumber`, and the address block `name2`, `name3` (address lines), `postaldistrict` (city),
`zipcode`, `country` (a popup), plus whichever `specificationNname` popups the customer uses for
classification (entity type, industry, …).

**Search** (pickers): see `rest-api.md` §3. Restriction:
`(name1 like '*w1*' and name1 like '*w2*') or customernumber like '*t*' or electronicmailaddress like '*t*' or telephone like '*t*'`.
Show "number - name (classification)" with email and phone as a caption, and store only the number.

**Read by numbers**: chained `customernumber = '…' or …`, 100 per call.

**Create**:

1. **Duplicate check first.** Filter by email (`electronicmailaddress like '<email>'`), compare again in
   memory, exactly, and also compare the name (whitespace collapsed, any case), because emails can be
   shared. One match → **link** to it instead of creating. More than one → stop and list them.
   None → create.
2. Check every popup value against its list (country especially) **before** anything is created.
3. If the instance needs a **contact company first** (§3), create it, and save its number on your
   record straight away so a retry does not make a second one.
4. Create the customer card (instances → init → card) with the number when the instance does not
   assign one, the contact company number, the name, email, phone, address block and classification
   popups, and leave blanks out.
5. Read `customernumber` back from the reply. If it is missing → stop ("look for X in Maconomy before syncing again").
6. Add the contact persons (§4). Mark them **owed** until they are in.

Name conventions that worked: an organisation by its legal name; a person as `Last, First Suffix`. If
the customer keeps the name parts separately, put them in remark fields the customer designates.

Some instances have a customer-specific create container (`dpl:customercard`) beside the plain one.
**Read through the plain container, write through the configured one.** Make the write container a
per-instance setting.

## 3. Contact company (`contactcompanys`, spelled this way by Maconomy)

On some instances a customer must reference an existing contact company (`contactcompanynumber`), and
there is **no number series** for contact companies. Then:

- Read **every** contact company number (empty restriction, field `contactcompanynumber`, a very
  high limit). Keep only the all-digit ones (`20280A`-style suffixes are sub-entities) and take max + 1.
  Text comparison means you cannot ask Maconomy for the maximum.
- Check that the number is free on `customercard` too (`customernumber = 'N'`, limit 1). Step up to a
  bounded number of tries (for example 25), then stop and ask the administrator.
- Create the company (instances → init → card) with the number, name, address block, email and
  phone, **then** the customer under the same number. Maconomy shows the address on both.
- Two syncs picking the same number at once is not guarded: Maconomy refuses the second, and syncing again takes the next number.

On instances where creating a customer makes its contact company by itself, skip this and use the
customer's number as the company number.

## 4. Contact persons (table under `contactcompanys`)

Open `contactcompanys` with the card (`contactcompanynumber`, `name1`) and the table (`firstname`,
`lastname`, `initials`, `electronicmailaddress`, `telephone`, `remarkN` for a role or kind label, and
`contactpersonpopupN` popups). Load by company number (no record → refuse: "no such contact company").
Add rows (`rest-api.md` §8.1), **skipping rows that match an existing one** on kind + first name + last
name + email. A person with no name at all is not a row. Maconomy assigns the contact person numbers.

If the customer is created but the persons fail, keep the customer, mark the persons **owed**, and say
"Customer N is in Maconomy, but its contact persons could not be added: … Sync again to add them."

## 5. Job (`jobs`) from a template job

Maconomy's own CRM → job integration sends **only a header against a template job**. Copy that: the
template carries the tasks, price list, invoicing principle, layouts, job group, company and dimensions.

Header fields commonly sent: `customernumber` (required), `jobname`, `templatejobnumber`,
`projectmanagernumber`, `accountmanagernumber`, `employeenumberN` (other people slots), `locationname`
(location dimension, a popup literal or number), `specificationNname` (job type and similar),
`textN`, `dateN` (`yyyy-MM-dd`), `popupN` (literals), `theyear` (an integer), and amount fields such as
`jobheaderextensionamountNvar`. Read `jobnumber` back: **Maconomy's number series assigns it.** Never send it.

Recipe:

1. Resolve the template: the one picked for this record, else a configured mapping (a category in
   your app → template number), else the single template whose **name equals** the category label.
   No unique match → stop, and let the user pick from the template list (`template = true`).
2. Map people to **employee numbers** kept on your users. A person without one is left out. When
   Maconomy then refuses the job, add to the message whose number is missing and where to set it.
3. Keep text at 255 characters or less (join lists with ", " and stop before overflowing; never cut a word).
4. Create (instances → init → card). Save the job number **immediately**.
5. Then do the follow-ups, each marked owed until done:
   - **Update-only card fields** (the specification says `create: false, update: true`; for example
     `keynumber`): a card update (`rest-api.md` §6).
   - **Budget line** (§6).
   - **Documents** (§8).
   A follow-up that fails keeps the job number and retries **only what is owed**: "Job N is in Maconomy,
   but X could not be put on it: … Sync again to try that again; no second job is created."

Without `projectmanagernumber`, Maconomy defaults it to the signed-in user, which is the service
account. New jobs typically start in a quote state; every job belongs to a job group, which comes from the template.

## 6. Job budget lines (`jobbudgets`)

Open `jobbudgets` with the card (`jobnumber`) and the table (`linetype`, `taskname`, `numberof`,
`billingpricecurrency`, …). Load by job number. Find the line by its identifying fields (for example
`linetype = outlay` and `taskname = FEE`):

- **Found**: update it in place at its index (`rest-api.md` §8.3), sending only the quantity and price, typed as numbers.
- **Not found**: add it with one `{"row":"end","data":{…}}` POST (§8.2; the budget table is line-numbered).

A template job may already carry the line, so prefer updating it to adding a second one. Fields
derived from the activity (`activitytype`) cannot be written. The price was an `amount` (scaled to
hundredths on the source instance), while the quantity was a `real` (plain). Check the scaling.

## 7. Job prices (`jobpriceinformation`, not yet proven)

Job-specific prices sit in a line-numbered table under the job. Expect the same approach as budgets
(load by job number, match on the identifying fields, update in place, or one `row: end` POST). The
category and field names are the customer's own. Prove it on a test job before building on it.

## 8. Documents

In Maconomy a document is a **line in a document archive**, and a record points at its archive by
`documentarchivenumber`. Standard archive numbers look like `Customer <n>` and `Job <n>`.

- **Customer**: read the customer's `documentarchivenumber` (may be empty); read the archive's lines
  (`documentarchivelines`, filter by `documentarchivenumber`, fields `documentname`, `instancekey`);
  pick a free name; drop the file; run `attachdocument` on the customer card with the callback. That
  action creates the archive the first time.
- **Job** (no attach action on jobs): if the job has no archive, create `Job <n>` in `documentarchives`
  and point the job at it with a card update **before** adding the file, so a failure leaves at most an
  empty archive, never an unreachable document. Then drop the file and add the archive line with the callback.
- **Names are half of the document's key.** Use the file's own name in plain ASCII, at most about 200
  characters, and number it `name (2).ext`, `name (3).ext` when the archive already holds that name.
- **Find where it landed** by comparing the archive's lines before and after: the line with the sent
  name, else the only new line, else just the sent name. Store the archive number, name and
  `instancekey` on your file row. A failure of that read-back does not fail the upload.

This route was built from the instance's links but **has not been run live yet** (see `rest-api.md` §9).

## 9. Option lists fed from Maconomy dimensions

To keep a dropdown in your app in step with a Maconomy list (locations, a specification, a popup):

- Store per list: the **container name only** (never a full path: it breaks when the instance changes), the
  value field, the text field and an optional restriction. Examples: `locations` / `locationname` /
  `description`; `specification2` / `specification2name` / `description`; restriction `blocked = false`.
- Read with one filter (empty or stored restriction, the two fields, a high limit). Drop the `-` /
  "Default" row every dimension carries, blanks and duplicates.
- **Match by Maconomy number first**, then by label (an item known only by name, or under a number
  Maconomy no longer uses, takes the number rather than getting a twin). Rename where the label
  changed, add new values (with a code made from the label, made unique), and **deactivate** what
  Maconomy no longer has. Never delete: other records refer to the items.
- **Test** reads and shows what a sync *would* do (new, renamed, linked, hidden, in step) without
  saving. **Save** stores the source. **Sync now** applies it. A nightly job applies it for every list
  that is switched on and emails the developers **only when something changed or failed**.
- Keep the Maconomy number on each item (`MaconomyNumber`, about 64 characters). Mappings that send a
  number (location, specification) read it from there, not from code.
