# ADR-0009: JWT Bearer Access Tokens and Rotating Refresh Tokens

- **Status:** Accepted (Architecture Baseline — Implementation in Phase 4.2/4.3)
- **Date:** 2026-12-05

## Context

OpenFlowErp is a self-hosted modular ERP with an ASP.NET Core 10 REST + OpenAPI backend and a planned React + TypeScript single-page application (SPA), alongside potential headless/API integrations. We need an authentication architecture that protects against XSS and CSRF, supports immediate revocation on user deactivation or role changes, and avoids external identity-provider lock-in.

## Decision

1. **Short-Lived JWT Bearer Access Tokens**:
   - Access tokens are short-lived JWTs (default 15 minutes) sent via `Authorization: Bearer <token>`.
   - In the planned React SPA, access tokens are held **exclusively in memory** (never in `localStorage` or `sessionStorage`).
2. **Hashed Opaque Refresh Tokens with Rotation & Replay Detection**:
   - Refresh tokens are 256-bit cryptographically random opaque tokens. Only their **SHA-256 hash** is stored in `identity.refresh_tokens`.
   - Every refresh rotates the token (`ReplacedByTokenId`) within a `TokenFamilyId`. Presenting an already-revoked token triggers replay detection and immediately revokes the entire `TokenFamilyId`.
   - **Browser clients:** Refresh tokens are delivered via `HttpOnly; Secure; SameSite=Strict` cookies scoped to the refresh endpoint.
   - **Non-browser API clients:** Explicit opt-in body-based refresh-token support may be enabled for supported non-browser clients without weakening browser cookie defaults.
3. **Signing Algorithms**:
   - **HS256** (with a minimum 256-bit secret loaded from environment variables or `/run/secrets`) is supported for single-host deployments.
   - **Asymmetric signing (RS256/ES256)** is documented as the recommended path if token issuance and validation are ever separated across services.
4. **Immediate Revocation via `SecurityStamp`**:
   - Each `UserAccount` carries a `SecurityStamp` included as a JWT claim.
   - Protected requests validate `IsActive` and `SecurityStamp` against a short-lived in-memory cache (e.g., 30–60s TTL) that is explicitly invalidated locally on user deactivation, password change, role assignment/removal, or logout.
5. **Initial Administrator & Password Reset Strategy**:
   - **One-time admin setup:** Production provisioning uses explicit environment variables / mounted secrets (`Identity:BootstrapAdmin`) or a one-time setup command only when no users exist, failing fast on weak or default credentials.
   - **Password reset delivery:** Deferred behind a pluggable `IPasswordResetNotifier` abstraction so the Identity module does not couple to a specific SMTP/notification provider.

## Consequences

### Positive
- Eliminates token theft from browser `localStorage` and avoids CSRF on standard API endpoints.
- Supports both browser SPAs and standard `Bearer` OpenAPI/API clients.
- Immediate revocation on user deactivation or privilege changes within cache-invalidation bounds.

### Negative / Risks
- In-memory access tokens require a silent `/auth/refresh` call on full browser page reload.
- In multi-instance deployments, `SecurityStamp` cache invalidation is bounded by the short cache TTL unless backed by a distributed cache.
