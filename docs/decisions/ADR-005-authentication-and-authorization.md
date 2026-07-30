# ADR-005: Authentication and Authorization Foundation

- Status: Accepted
- Date: 2026-07-30

## Context

`CLAUDE.md` requires server-enforced authorization, policy-based business permissions and
secure cookie-based authentication unless another model is approved. The browser client and
the API share one origin: Vite proxies `/api` in development and Nginx serves both in
production.

The identity model had to be placed without dragging framework types into the business core.

## Decision

### Cookie authentication, not JWT

The session lives in an `HttpOnly`, `SameSite=Strict` cookie issued by the ASP.NET Core
Identity application cookie. No token is ever readable by JavaScript and nothing is stored in
`localStorage`.

- Development: plain HTTP on `localhost`, `CookieSecurePolicy.None`, cookie name `cerp.auth`.
  This is what removes the need for a development HTTPS certificate.
- Every other environment: `CookieSecurePolicy.Always` and the `__Host-` cookie name prefix,
  which a browser accepts only for a Secure, host-only, path-`/` cookie.

Sliding expiration, eight hours. The cookie handler answers 401/403 instead of redirecting,
because there is no server-rendered login page.

### Layer ownership

| Layer | Owns |
|---|---|
| `Domain` | Nothing. No Identity, EF Core, HTTP or cookie dependency. |
| `Application` | `ICurrentUser` and `ApplicationRoles` — authentication-independent contracts. |
| `Infrastructure` | `ApplicationUser`, `ApplicationRole`, `IdentityDbContext`, stores, options, seeding. |
| `Api` | Cookie and antiforgery configuration, the endpoints, `HttpContextCurrentUser`. |

There is **no domain `User` entity mirroring `IdentityUser`**. Business code refers to a user
by `Guid`.

`Infrastructure` calls `AddIdentityCore`, which registers stores and managers but no
authentication scheme. `SignInManager` and the cookie schemes are registered by `Api`, because
transporting a signed-in principal over HTTP is a web concern.

### Antiforgery on every unsafe request

Cookie authentication is ambient, so every non-`GET`/`HEAD`/`OPTIONS`/`TRACE` request must
carry an antiforgery request token in the `X-CSRF-TOKEN` header. The client obtains one from
`GET /api/auth/csrf`.

The antiforgery middleware ASP.NET Core adds automatically only validates form-bound endpoints,
so `AntiforgeryValidationMiddleware` requests validation explicitly. It runs *after*
`UseAuthorization`, so an unauthenticated caller still receives 401 rather than 400.

Sign-in is included deliberately: without it, a forged cross-site POST can log a victim into an
attacker-controlled account.

The request token is bound to the current principal, so it becomes invalid the moment the user
signs in or out. The client caches it, discards it on any authentication change, and retries a
rejected request exactly once with a fresh token.

### Deny by default

`FallbackPolicy` requires an authenticated user. Anonymous access is an explicit `AllowAnonymous`
on exactly four surfaces: the two health endpoints, the Development OpenAPI/Scalar endpoints,
`GET /api/auth/csrf` and `POST /api/auth/sign-in`.

### Password and lockout policy

Minimum 12 characters, upper, lower, digit and non-alphanumeric required, at least 4 distinct
characters. Five failed attempts lock the account for 15 minutes. Sign-in answers identically
for an unknown account and a wrong password so the endpoint cannot enumerate email addresses.

### No public registration

Accounts are provisioned, never self-registered. The only account the system creates is the
Development bootstrap administrator, whose credentials come from configuration
(`Identity:BootstrapAdministrator`) and are never committed. Seeding is idempotent and never
resets an existing password.

### Startup responsibilities

`IdentityStartupService` (an `IHostedService`, so it also runs under
`WebApplicationFactory`) ensures the roles exist. In Development only, it also applies pending
migrations and creates the bootstrap administrator. Other environments are migrated by the
deployment pipeline.

## Consequences

### Positive

- No token handling in the browser, so no XSS token-theft surface.
- A forgotten `[Authorize]` cannot expose an endpoint.
- The business core stays free of framework identity types.
- Development needs no HTTPS certificate.

### Negative

- Every unsafe request needs a token round trip on first use.
- `SameSite=Strict` rules out cross-site entry points into an authenticated view; acceptable
  while the client and API are one origin.
- Data-protection keys are not yet persisted, so a restart invalidates existing sessions.
  This must be addressed before the first multi-instance or containerised deployment.

## Follow-up

- Persist data-protection keys (file share or database) before deployment.
- Add policy-based business permissions as modules define them; roles alone are not a
  permission model.
- Add user provisioning (invitation) and password change once a mail transport is approved.
