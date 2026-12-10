# CSE and Industry at client level

**Status: BUILT on 10 Dec 2026, uncommitted.** Verified through an API harness on a scratch copy of
`THF_EMSPortal_Local`; the screen has not been seen in a browser.

The ask: on a new COP request, picking an existing client filled every Client Information field except
**CSE** and **Industry**. Both now come with the client, and the CSE lives on the client, not the request.

## 1. Decisions (user, 10 Dec 2026)

1. **True move.** `REMS.CSEId` is dropped; the client holds the CSE and every request reads it.
2. **Backfill.** Each client takes the CSE of their most recent request that named one.
3. **Read-only for existing clients.** Only a new client created on COP has a CSE picked on the request.
   For an existing client it is pulled from their record or from Maconomy.
4. **A blank is the user's to fill.** An existing client without a CSE leaves the box open.

## 2. What was built

### Database (migration `20261210090000_MoveCseToClient`)

- `Client.CSEId`: the client's CSE (foreign key to Users).
- `Client.CSESetByRemsId`: the request the CSE was chosen on. That request alone may change it.
- Backfill of both from the most recent request with a CSE (a live request before a deleted one).
- `REMS.CSEId` dropped, with whatever index and foreign key sit on it. The local databases have no
  foreign key there and the server has one, so the migration looks them up instead of naming them.
- `usp_PurgeTenantUsers.sql` and `usp_RemsPurgeAllData.sql` updated for the moved column.

Industry needed no schema change: it was already `Client.IndustryId`.

### The rule (`EmsPortal.Api/Rems/RemsClientCse.cs`)

| Case | CSE box | On save |
|---|---|---|
| Maconomy names an account manager who is a portal CSE | Locked | Maconomy's is kept, whatever was sent |
| Client's CSE was chosen on another request | Locked | The client's is kept |
| Client's CSE was chosen on this request (a new client, or a blank this request filled) | Open | The pick is saved to the client |
| Client has no CSE, or theirs no longer holds the CSE role | Open | The pick is saved to the client |

The server applies the rule on the form save, so a locked CSE cannot be changed by calling the API.

### Maconomy

- The customer search and read now also bring back `accountmanagernumber`.
- It is matched to a user by **Maconomy Number** (set on the user's page), among holders of the CSE role.
- It is taken when a Maconomy customer is picked and on each save of the request's form.
- Checked live on thmasd01 on 10 Dec 2026: the filter accepts the field; 23 of 25 customers returned one.

### Search and form

- Client search results carry `cseUserId`, `isCseLocked` and, for portal clients too, `industry`.
- Picking a client fills Industry (when their entity type offers it) and CSE. Clearing the client clears
  what came with them.
- Industry stays editable for a portal client; a change saves to the client as before.
- The request detail carries `isCseLocked`. The request's `cse` and the `cseUserId` list filter are
  unchanged in shape, so the lists and the View page needed no change.

### Everything that read the request's CSE

Approver route, access rules, the three lists (column, filter, sort), notifications, send-back, the
Maconomy customer and job mappings: all now read the client's CSE.

## 3. Consequences

- **One CSE per client.** Changing it changes every request for that client: lists, access, the
  send-back target, and the account manager on the next Maconomy sync.
- **Past requests show the client's current CSE**, not the one they were approved under.
- **Rounds already out** keep the tasks they were sent with; a new round asks the current CSE.
- **Rolling back** restores the column from the client's CSE. Per-request differences are not kept.
- **Correcting a wrong CSE on an existing client** is done in Maconomy (set the account manager), or on
  the request it was chosen on while that request is still editable. There is no other screen for it.

## 4. Not confirmed by the user (my calls)

- The extra `CSESetByRemsId` column, so the request that chose a CSE can still correct it.
- A CSE who no longer holds the CSE role counts as blank, so the next request can pick another.
- Maconomy's account manager must hold the CSE role in the portal to be taken; otherwise it is ignored.
- Maconomy's value is taken at pick and at form save, not continuously: lists can lag until then.
- The "CSE assigned" notification goes out when a request's form is first built, or when the client's
  CSE changes.
- The old `CSEId` field on the request create and update payloads is removed; the screen never sent it.

## 5. Verification (10 Dec 2026)

- Migration run by API start on a scratch copy: 79 clients backfilled as expected, old column gone.
- The same migration round-tripped as idempotent deploy scripts (down, then up).
- Harness over HTTP, 39 checks passed: search brings CSE and industry; existing client locked and a
  different pick not taken; a new client's request picks and changes its own; a second request for
  that client is locked and follows; a blank is filled and then locked for others; CSE filter and sort
  on My Requests, COP Review and Approvals.
- Not done: the form in a browser, and a Maconomy customer picked end to end (the test data has no CSE
  whose Maconomy Number matches an account manager).
