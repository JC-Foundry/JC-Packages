# CAP.SSO

The contract for CAP's single sign-on: the constants, DTOs and rules shared by **CAP**, which serves SSO,
and any application that consumes it.

CAP is an OIDC identity provider. An end user of a client's website signs in at CAP and is returned to that
site with a token carrying the roles that site defined. CAP owns the credentials, the second factor and the
account-management pages; the application owns what its roles mean.

This package is the half both sides need to agree on. It carries no implementation: CAP's storage, services
and operator surface stay in CAP, and the consuming half lives in **JC.CAP**, which wraps everything below
into an ordinary ASP.NET Core authentication handler. If you are integrating through JC.CAP, read its
documentation first and treat this as the reference underneath it.

---

## 1. What it is

`net10.0` and `net11.0`, with three dependencies, and deliberately nothing else:

| Dependency | Why |
|---|---|
| `OpenIddict.Abstractions` | Both stacks sit on it (the server in CAP, the client in JC.CAP), so the protocol vocabulary is defined **by reference** rather than restated as literals that could drift from the wire |
| `JC.Identity.Shared` | `DefaultClaims`, the names JC's claims projection reads back |
| `Microsoft.Bcl.Cryptography` | Not used directly. Pinned to a patched version, as the one that arrives transitively has a known advisory |

**No EF Core, no ASP.NET Core.** That is what lets the package be taken by an application sharing none of
CAP's storage or hosting.

What belongs in here is decided by one question: *does a consuming application need this to talk to CAP
correctly, or is it a rule CAP makes that a consumer needs to know?* CAP's cookie names, authentication
schemes, entities and services all fail that test and are not published. What is here is what you would
otherwise have to guess at, hardcode, or discover by trial.

---

## 2. What is in it

```
Endpoints/    SsoEndpoints        the account pages a user is sent to
              ProtocolEndpoints   the OIDC endpoints
              ApiEndpoints        /sso/api and its query parameters
Models/       OIDC                scopes, claims, grants, the projection preset
              CapDictionary       the one configuration key
              ApplicationUserDto  a member, as the users API returns them
              ApplicationRoleDto  one role in a published catalogue
              ApplicationInfoDto  what CAP is configured to be for the caller
              Records             CatalogueSync, ApiError
Enums/        UserRegistration    how accounts come into being
              ApiErrorReason      why an API call was refused
              RedirectUriError    why a URI was rejected
Extensions/   ClaimsPrincipalExtensions   reading CAP's role claims off a token
Validation/   RedirectUriRules    what CAP accepts as a redirect URI
```

Every public member carries a doc comment. Build with `-p:GenerateDocumentationFile=true` before shipping a
change: with it off, a broken `<see cref>` and an orphaned doc block are both completely silent.

---

## 3. The three surfaces

CAP serves three things, and confusing them is the commonest mistake.

| Surface | Paths | Audience |
|---|---|---|
| **Protocol** | `ProtocolEndpoints`: `/connect/*`, `/.well-known/*` | An OIDC client |
| **Account pages** | `SsoEndpoints`: `/sso/user/*` | A person, in a browser |
| **API** | `ApiEndpoints`: `/sso/api/*` | An application, with a token |

All three answer on one host, configured in CAP as `SSO:BaseUrl` (`CapDictionary.BaseUrlKey`). That host is
CAP's **issuer**, and it is the one URL that must never change once an application is talking to CAP.

CAP's operator portal is a separate surface on a different host, and the two are strictly bound: a portal
path requested on the SSO host is answered with a bodiless 404, and the reverse. An unexpected, empty 404 is
almost always the wrong host rather than a wrong path.

### Branding the account pages

`SsoEndpoints.ForApplication(route, clientId)` appends the client id, so the page brands as the application
rather than as CAP. Link to that form from the application's own site. CAP then remembers it for the rest of
the visit, so pages reached by redirect afterwards stay branded, but the first link has to carry it.

### Coming back afterwards

`SsoEndpoints.ReturnUrlParameter` is the query parameter naming where CAP sends the user once it is done with
them: after signing in, and after confirming an address. CAP reads it; an application writes it.

The value must be **absolute** and on an origin the application registered with CAP, which is what CAP checks
it against on arrival. Anything else is ignored in favour of the application's home URL, so a value reaching
CAP by some other route cannot redirect a user off-site.

It rides CAP's confirmation email, so it still works when that is opened later or on another device. **An
authorize request does not**: it is bound to the browser that began it and expires in minutes, so it is never
what belongs here. Name a page of the application instead.

Without one, a newly registered account is left on CAP's account pages, which carry no way back.

---

## 4. Signing a user in

### 4.1 Discovery

Point the client's authority at the origin of CAP's SSO host. CAP publishes a standard discovery document at
`ProtocolEndpoints.DiscoveryPath`; prefer reading it over hardcoding the endpoint constants, which exist
mainly so CAP can bind and serve them.

### 4.2 Flow and lifetimes

Authorization code with **PKCE, S256 only**. `plain` is removed from what CAP advertises, so a client that
selects it will fail. Refresh is supported. No implicit, no hybrid, no password grant.

```
Access token   15 minutes
Refresh token  14 days
```

The short access token is deliberate, and is what bounds a withdrawal. Disabling an application revokes its
stored tokens, which kills refresh immediately, but an access token is a self-contained JWT that CAP is not
asked about again until it expires.

### 4.3 Scopes

`OIDC.Scopes`. CAP registers `openid`, `profile`, `email`, `roles`, `offline_access`, `cap_identity` and
`cap_api`, and grants every application all but `openid` and `offline_access`, which are the client's to
request.

| Scope | Gets you |
|---|---|
| `openid` | Required. Its absence makes the request plain OAuth rather than OIDC |
| `profile` | `name`, `preferred_username` |
| `email` | `email` |
| `roles` | The user's role keys for **your application only** |
| `offline_access` | A refresh token |
| `cap_identity` | The JC identity block below. **Self-sufficient**, so it releases name and email too |
| `cap_api` | The API. Client-credentials only; never request it on a user's token |

### 4.4 The `cap_identity` block

Eight claims, `OIDC.UserClaims.All`, named by reference to `DefaultClaims` so JC's claims projection reads
them back onto `IUserInfo` with no mapping of your own:

```
is_enabled  email_confirmed  display_name  phone_number
phone_number_confirmed  two_factor_enabled  last_login_utc  registration_utc
```

Deliberately absent: the tenant id, because CAP's tenancy is not yours; `require_password_change`, always
false by the time a token is issued; and the lockout claims, which are credential state you cannot act on.

**`is_enabled` is load-bearing.** `IUserInfo.IsEnabled` defaults to **false**, so if the claim does not
arrive your application reads every user as disabled and locks out its own users against a perfectly good
token. If that happens, check you requested `cap_identity`.

`name` and `preferred_username` are both sent because the two words disagree across the stacks: OIDC's
`name` is the person's full name, where ASP.NET Identity's is the username. In CAP the username is the email
address. Point the handler's name claim type at `preferred_username`.

### 4.5 Configuring the projection, and the trap beside it

`OIDC.Projection` is the preset:

```csharp
options.UserIdClaimType = OIDC.Projection.UserIdClaimType;   // sub
options.EmailClaimType  = OIDC.Projection.EmailClaimType;    // email
options.RoleClaimType   = OIDC.Projection.RoleClaimType;     // role
```

That populates `IUserInfo`, so `userInfo.IsInRole("Editor")` works.

**It does not make `[Authorize(Roles = ...)]` work.** That attribute and `User.IsInRole` read the
*authentication handler's* role claim type, which is a separate setting whose default is the long
`ClaimTypes.Role` URI that CAP never issues. Configure only the projection and the two disagree in silence:
`IUserInfo.IsInRole` answers correctly while every `[Authorize(Roles = ...)]` refuses a token that plainly
carries the role. Set both.

`ClaimsPrincipalExtensions.GetCapRoles()` and `HasCapRole()` name the claim type themselves, so they are
correct either way. Both compare ordinally and case-sensitively, matching every other role check in the
stack, which matters for the next section.

---

## 5. Roles

An application is the source of truth for the roles it enforces. It publishes its catalogue to CAP, CAP
stores it as the authoritative list, and operators only ever *assign* from that list. There is no way for an
operator to invent a role your code does not know about, and no compile-time dependency in either direction.

### 5.1 Publishing the catalogue

`POST` to `ApiEndpoints.RolesApi.RoleCatalogueSyncPath` with `ApplicationRoleDto[]`. **Send the full set every
time.** Anything CAP holds that a publish does not name is marked **stale**, never deleted, because a deploy
that renames a role must not silently strip somebody's access. An empty array is a valid publish meaning
"I define none any more".

Answers `CatalogueSync`:

```json
{"created":0,"updated":1,"unchanged":2,"marked_stale":0,"recased":{"editor":"Editor"}}
```

### 5.2 The casing rule

CAP **trims** a published key and matches it **case-insensitively**, but the stored key is referenced by
every assignment made against it and cannot move afterwards. So the casing CAP keeps is **the one the key was
first published with, permanently.**

Every role check downstream compares **ordinally**. Publish `"Editor"` today and `"editor"` tomorrow and you
get no error, no stale marker, and tokens that keep carrying `"Editor"` while your code tests `"editor"` and
never matches.

`recased` in the sync response exists to tell you: it maps a key you sent to the form CAP holds, for the keys
where the two differ. A non-empty `recased` is something to correct in your source, not noise.

### 5.3 A stale role is still issued

Stale means "the application stopped publishing this, so an operator should decide", not "withdrawn". A stale
role keeps its assignments, is still stamped into tokens, and is still returned by the users API. Tolerate
receiving a role you no longer publish rather than treating it as impossible.

---

## 6. The API

`ApiEndpoints.SsoApiPathBase` is `/sso/api`. Machine to machine: authenticate with the **client-credentials**
grant and the `cap_api` scope. Every endpoint identifies the caller from its token, so **none of them takes a
client id**, because a route parameter would be an unauthenticated claim about who is calling.

| Endpoint | Returns |
|---|---|
| `ApplicationApi.InfoPath` | `ApplicationInfoDto`, what CAP is configured to be for you |
| `UsersApi.UsersPath` | `ApplicationUserDto[]`, filtered |
| `UsersApi.AllUsersPath` | `ApplicationUserDto[]`, every member regardless |
| `UsersApi.UserPath(id)` | one `ApplicationUserDto`, or 404 |
| `RolesApi.RoleCatalogueSyncPath` | `CatalogueSync` |

### 6.1 Query parameters

- `ApiEndpoints.SearchParam`: free text. On the user endpoints it matches an email or display name containing
  the term, or a user id exactly. Applies to `AllUsersPath` too.
- `UsersApi.EnabledAccountsParam`: `true`, the default, returns members whose account **and** membership are
  both live; `false` returns the rest, so a disabled account *or* a suspended membership is enough to match.
  **Send one or the other, never empty.** For every member regardless, call `AllUsersPath`.

### 6.2 `ApplicationInfoDto`

```json
{"client_id":"evbfqxmh","name":"Roles API Test","registration":"cap_created","enforce_two_factor":false}
```

`registration` is the useful one: offer a "create an account" link only on `standard_registration`, because
CAP refuses self-registration in the other modes. Hardcoding that in the client is how it goes stale the
moment an operator changes the setting.

### 6.3 Error shapes, three of them

| Shape | When |
|---|---|
| `ApiError` | CAP's own refusals and faults under `/sso/api` |
| `ProblemDetails` | The framework rejected the request before CAP saw it, such as a malformed parameter |
| OIDC error | Anything on `/connect`, including `invalid_client` from the token endpoint |

`ApiError` carries prose in `Error`, **which must not be matched on**, and the machine-readable half in
`Reason` (`ApiErrorReason`). `Reason` is omitted entirely when there is nothing to say, so a body with no
reason is a fault and a body with one is a refusal.

```json
{"error":"This token does not carry the cap_api scope.","reason":"invalid_scope"}
{"error":"This application cannot currently use CAP's API.","reason":"application_unavailable"}
{"error":"A role catalogue is required. Send [] to publish none."}
```

The two reasons are different in kind, which is the whole point of the enum:

- `invalid_scope`: **your configuration**. Request `cap_api`. You can fix this.
- `application_unavailable`: CAP is not currently serving your application. You cannot fix it and retrying
  will not help; it needs a CAP operator. **Do not retry in a loop.**

CAP deliberately does not say which of disabled, deleted or lapsed-tenant it was. A caller cannot act on the
difference, and it is CAP's account state rather than yours.

---

## 7. When CAP will refuse

CAP re-evaluates three things at **authorize**, again at **every token exchange including refresh**, and
again at **userinfo**:

1. The application is usable: enabled, undeleted, and its CAP tenant current
2. The account exists, is enabled, and is entitled to sign in through SSO
3. There is a live, enabled membership for **this** application

Failing the first returns an OIDC error to the client. Failing the second or third lands the user on
`SsoEndpoints.SsoDeniedPath`, branded as your application, because that is theirs to resolve with an operator
rather than something your site can explain.

Re-checking at refresh is why access genuinely ends when it is withdrawn, rather than riding until the token
expires. Re-checking at userinfo is why that endpoint reflects the present rather than the moment of sign-in.

**Two-factor** is enforced per application but enrolled per account: one person, one authenticator. If any
application a user belongs to requires it, it is required of that account everywhere, and CAP handles the
enrolment. `enforce_two_factor` on `ApplicationInfoDto` reports your own setting; it is not a challenge your
application issues.

---

## 8. Wire conventions

- **snake_case** on every JSON field. Every DTO names its fields explicitly rather than relying on a
  serialiser policy, so a consumer's own configuration cannot change the shape.
- **Enums are strings, never ints**, via `JsonStringEnumConverter<T>` and `JsonStringEnumMemberName`. So
  `registration` is `"cap_created"`, not `0`, and a value added later is readable rather than depending on
  declaration order.
- `UserRegistration` is persisted as an int inside CAP, so its **declaration order is fixed**. The wire names
  are free to differ from the member names, and do.

---

## 9. Traps

The ones that actually cost time, in roughly that order:

1. **The handler's role claim type** (§4.5). `[Authorize(Roles = ...)]` silently refuses while
   `IUserInfo.IsInRole` works.
2. **Role key casing** (§5.2). Compiles, runs, matches nothing.
3. **Forgetting `cap_identity`** (§4.4). `IUserInfo.IsEnabled` defaults false, so your application locks out
   its own users.
4. **Asking the wrong host** (§3). Bodiless 404, by design, in both directions.
5. **Retrying on `application_unavailable`** (§6.3). Nothing you do will clear it.
6. **Assuming a stale role cannot arrive** (§5.3).

---

## 10. Redirect URIs

`Validation.RedirectUriRules` is the one rule set that runs on both sides. Check a URI with it before asking
a CAP operator to register one, and you will get the same answer CAP gives:

```csharp
if (RedirectUriRules.Validate(uri, out _) is { } error) { /* RedirectUriError */ }
```

Absolute, `http` or `https` only, no fragment, and `http` only for a loopback address. CAP validates its own
settings page through this same class, so there is no second copy to drift from. If these rules change, they
change here.
