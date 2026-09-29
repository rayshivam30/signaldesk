# ADR 0006: JWT Authentication and Role Claims

## Status

Accepted

## Context

The initial API needs authenticated tenant users, verifiable role claims, and a tenant identity that clients cannot override. The current deployment is a single ASP.NET Core API; a separate identity provider is not part of this delivery slice.

## Decision

- Issue signed JWT bearer access tokens with HS256, a configured issuer and audience, and a 30-minute default lifetime.
- Require a signing key of at least 32 bytes. Supply it from deployment configuration outside Development; the checked-in Development key is local-only.
- Put the user ID in `sub`, tenant ID in `tenant_id`, and the user's role in the role claim. The API validates algorithm, signature, issuer, audience, and expiry before using these claims.
- Hash passwords with ASP.NET Core's `PasswordHasher<User>`. Login requires an organization slug, email, and password; error responses do not distinguish missing organizations from invalid credentials.
- Issue a token when an organization is registered with its first administrator or an existing user logs in. Tenant user creation is restricted to the `OrganizationAdmin` role.

## Consequences

### Positive

- The API can validate identity and apply role policies without trusting client-supplied tenant identifiers.
- Short-lived signed claims keep normal API authorization stateless and straightforward.

### Trade-offs

- All API instances share the signing key. Key rotation invalidates existing tokens, and this initial slice does not provide refresh tokens or immediate token revocation.
- Role or account status changes do not update already-issued claims before token expiry; the default 30-minute lifetime bounds that window.
- Self-service organization registration needs rate limiting and abuse controls before public production exposure; those are addressed in later security hardening.
