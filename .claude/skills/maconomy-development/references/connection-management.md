# Connection management

One Maconomy connection per tenant (or per application, if the app is single-tenant). The connection
row is the record of *where* Maconomy is, *who* the app signs in as, and *how the last attempts went*.

---

## 1. The connection record

| Field | Notes |
|---|---|
| `Id`, `TenantId` | One live row per tenant (unique index on the tenant among rows that are not deleted) |
| `BaseUrl` | API root, HTTPS only, saved trimmed and without a trailing slash |
| `InstanceCode` | The short name in `/auth/{code}/login` and `/containers/{code}/…` |
| `UserName` | The Maconomy service user |
| `EncryptedPassword` | Encrypted at rest; **write-only**, never returned by any API |
| `EncryptedReconnectToken` | The last `Maconomy-Reconnect` header, encrypted; null until the first login |
| `ReconnectTokenIssuedOnUtc` | Decides whether the token is still used (age, not a reply) |
| `LastLoginError`, `LastLoginErrorUtc` | What the last failure said (capped at about 500 characters), for the settings screen |
| `DefaultLimit` | Rows a search returns when the caller does not say (for example 25), clamped by a platform maximum (for example 100) |
| `IsEnabled` | Admin switch: off stops every call without losing the credentials |
| `ConsecutiveFailureCount` | Refused logins and unanswered calls in a row since Maconomy last answered |
| `AutoDisabledOnUtc` | Set when the app switched the connection off by itself; cleared when an admin switches it on |
| `<Feature>SyncEnabled`, `…ChangedOnUtc`, `…ChangedById` | One Start/Stop switch per write feature (customer sync, job sync, …), off by default |

Plus the app's standard audit and soft-delete columns.

**Platform settings** (configuration, the same for every tenant), with values that worked:

| Setting | Default | Purpose |
|---|---|---|
| `TimeoutSeconds` | 15 | Ordinary calls |
| `UploadTimeoutSeconds` | 120 | File drop |
| `TokenLifetimeMinutes` | 15 | Token age limit |
| `TokenRefreshMarginSeconds` | 60 | Never use a token in its last minute |
| `FailureCooldownSeconds` | 60 | Leave Maconomy alone after a refusal or an outage |
| `FailuresBeforeDisable` | 3 | Auto switch-off threshold (0 = never) |
| `MaxLimit` | 100 | Upper bound on rows for any search |
| `PickListCacheSeconds` | 600 | Popups and dimension lists |
| `SearchCacheSeconds` | 120 | Same search text, absorbing keystroke bursts |
| `CustomerCacheSeconds` | 600 | Read-through directory of linked customers |
| `NumbersPerCall` | 100 | Keys per chained-`or` read |
| `<Feature>StaleMinutes` | 10 | A "Syncing" row older than this was lost |
| Per-instance container overrides | e.g. `CustomerCard:Container` | A customer-specific card variant (`dpl:…`) on one instance and the plain one on another |

---

## 2. Saving the connection

- **New connection without a password → refuse** ("A password is required to create the connection").
- **Editing with an empty password keeps the stored one.** The screen shows the password box empty,
  with a hint, never the secret.
- If the base URL, instance, user or password changes, **forget the token and the last error, and reset
  the failure count**: the token was issued to the old credentials.
- An admin switching the connection **on** clears `AutoDisabledOnUtc` and resets the failure count.
- **Audit every create, update and delete** with the address, instance, user, limit and enabled flag,
  never the secrets. Record whether the credentials changed.
- After a save or a delete, **drop every in-memory cache for that tenant** (directory, searches, pick
  lists): they were read through the old connection.

## 3. The session manager: the one place that logs in

Every call is `Invoke(connection, (token) => gatewayCall(token))`:

```
Invoke(connection, call):
  if tenant is paused → throw the paused failure (no call)
  token = EnsureToken(connection, rejected = null)
  try   result = call(token); reset failure count if it was > 0; return result
  catch Unavailable caused by a network error or timeout (an outage) → RecordFailure; Pause; rethrow
  catch TokenRejected →
        token = EnsureToken(connection, rejected = token)       // forces a fresh login
        try   return call(token)
        catch TokenRejected again → ForgetToken; raise AuthFailed("Maconomy refused a token it had just issued. Check the user's access.")
                                     RecordFailure; Pause

EnsureToken(connection, rejected):            // under a per-tenant lock
  held = shared-cache[tenant] ?? decrypt(row token, row issuedOn)
  if held and not stale and held.token != rejected → return held
  return Login(connection)

Login(connection):
  token = gateway.Login(base, instance, user, decrypt(password))
  on AuthFailed → ForgetToken; RecordFailure; Pause; rethrow
  on outage     → RecordFailure; Pause; rethrow
  save encrypted token + issuedOn, clear error, failures = 0
  shared-cache[tenant] = (token, issuedOn) until expiry
```

Why each part is there:

- **Per-tenant lock (process-wide)**: two requests in flight would otherwise both log in, and the
  second would replace the token the first had just fetched.
- **Shared memory cache in front of the row**: each request holds its own copy of the row, so the
  newest token has to be visible across requests without a database read.
- **Refresh by age**: replies do not extend the token, so waiting for the 401 costs a failed call
  every 15 minutes.
- **Retry once, then stop**: a fresh token that is refused straight away is the account, not the token.
- **Cooldown (pause)**: a refused login repeated on every keystroke of a search is how a service
  account gets locked. An unreachable host makes every caller wait out the full timeout. Cache the
  failure for `FailureCooldownSeconds` and answer callers from it. An admin pressing **Test connection**
  clears the pause first: they are asking for a real attempt.
- **Only refusals and outages count.** A `Rejected` write (validation) or a 5xx does not count toward the switch-off.

## 4. Auto switch-off and developer emails

When `ConsecutiveFailureCount` reaches `FailuresBeforeDisable` while the connection is enabled:

1. Set `IsEnabled = false` and `AutoDisabledOnUtc = now`. Write an audit entry
   (`…ConnectionAutoDisabled`, with the count, the error and who was told). **Save before emailing**:
   an email about a switch-off that did not stick would be false.
2. Queue one email per **developer address named on the tenant** (a semicolon- or comma-separated
   setting on the tenant record), with the failure count, the last error, the instance, base URL and
   user, the time, and a link to the settings page. HTML-encode everything Maconomy said.
3. If nobody is named, the log (as an error) and the audit trail are the only record.

Any answer from Maconomy resets the count to 0. The settings page shows the auto switch-off
differently from an admin's ("Switched off automatically on … after N failures in a row: …; fix it,
then switch it on").

## 5. Endpoints the host app exposes

Permission-gated, tenant-scoped, admin-only:

| Method | Path (example) | Does |
|---|---|---|
| GET | `/api/integrations/maconomy/connection` | The row without secrets: `hasPassword`, a token summary (present, issued, expires), last error, auto-disabled time |
| PUT | `/api/integrations/maconomy/connection` | Save (rules in §2) |
| DELETE | `/api/integrations/maconomy/connection` | Delete; forget the token; drop caches |
| POST | `/api/integrations/maconomy/connection/login` | **Test connection**: a real login; returns issued and expiry times, or Maconomy's sentence |
| DELETE | `/api/integrations/maconomy/connection/token` | Forget the token (forces a fresh login next time) |
| GET | `/api/integrations/maconomy/customers?search=&limit=` | Live search for pickers (any signed-in user who needs it) |
| GET | `/api/integrations/maconomy/mapping` | Each mapping module's description, for the settings page |
| GET/POST | `…/{feature}-sync`, `…/start`, `…/stop`, `…/{id}/run` | Overview and counts, switch, list of failed or unsynced records, Sync now |

Validate input: the base URL must be absolute HTTPS; the instance code and user name are required; the
default limit is between 1 and `MaxLimit`.

Map the failure kinds to HTTP: `NotConfigured` → 409 or 412 with "Maconomy is not connected"; `AuthFailed`
→ 502 with Maconomy's sentence; `Unavailable` → 503 or 504; `Rejected` → 422 with `errorMessage`. Never
let a Maconomy 401 become the app's own 401: the browser would treat it as the user's session expiring.

## 6. Settings screen (one page, three tabs)

- **Authentication**: Base URL (with a hint: "the API root, up to /maconomy-api; HTTPS only"),
  Instance code, User name, Password (empty = keep), Default limit, the Enabled toggle. A status block
  shows the token (present, issued and expiry times), the last error, and an auto switch-off banner.
  Buttons: Delete, Forget token, **Test connection**, Save.
- **Customer** (disabled until a connection exists): a live search box, so an admin can see the lookup
  work before it is used anywhere; the customer **mapping card** (form field → Maconomy field →
  rule); the customer sync overview with counts, a Start/Stop switch and the list of failed or unsynced
  records with **Sync now**.
- **Job**: the job mapping card, the job sync Start/Stop switch, and the list of records with sync now, document status and the reason for each failure.

All dialogs on the page are persistent (they close only through their own buttons), and every refusal
is shown in Maconomy's own words.
