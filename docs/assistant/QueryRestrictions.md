# OpenFlow ERP AI Assistant — Query Restrictions & Security Guardrails

The AI Assistant enforces defense-in-depth so that neither natural-language input nor an LLM output (`LocalNlpQueryProvider`) can ever compromise data confidentiality, integrity, or availability.

---

## 1. Read-Only Enforcement
- The Assistant **never** performs `INSERT`, `UPDATE`, `DELETE`, `DDL`, or state-transition operations (such as posting invoices, creating orders, or adjusting stock).
- Only `IModuleQueryHandler` implementations—which use read-only EF Core LINQ projections (`AsNoTracking()`)—can be invoked.
- Raw SQL strings from user prompts or NLP outputs are **never** executed.

---

## 2. Authentication & RBAC Authorization
- **Endpoint Gate**: `POST /api/assistant/query` and `GET /api/assistant/capabilities` require an authenticated JWT user with the `assistant.query` permission (`401 Unauthorized` if unauthenticated, `403 Forbidden` if missing `assistant.query`).
- **Intent-Level Gate**: Every `SupportedIntentMetadata` declares a `RequiredPermission` (e.g., `sales.invoices.read`, `inventory.stock.read`, `accounting.journals.read`).
  - `QueryPlanValidator` checks `context.UserPermissions.Contains(intent.RequiredPermission, StringComparer.OrdinalIgnoreCase)`.
  - If the user lacks the required permission, execution is blocked with a clear authorization error.

---

## 3. `QueryPlanValidator` Allowlist Rules
Every `QueryPlan` produced by Lite or Smart mode must pass `QueryPlanValidator` before any handler runs:

1. **Module Allowlist**: `plan.Module` must match an enabled module in `context.EnabledModules`. Unknown or disabled modules are rejected.
2. **Intent Allowlist**: `plan.Intent` must exist in the target module's `SupportedIntents`.
3. **Filter Field & Operator Allowlist**:
   - Every `QueryFilter.Field` must be in `SupportedIntentMetadata.AllowedFilters` (case-insensitive).
   - Allowed operators are strictly restricted to safe comparison operators (`eq`, `neq`, `gt`, `gte`, `lt`, `lte`, `contains`, `in`).
4. **GroupBy & SortBy Allowlist**:
   - If `plan.GroupBy` is specified, it must be in `SupportedIntentMetadata.AllowedGroupByFields`.
   - `SortDirection` (if set) must be `asc` or `desc`.
5. **SQL Injection & Dangerous Token Screening**:
   - Filter values, `GroupBy`, `SortBy`, `Module`, and `Intent` are screened against SQL injection patterns (`;`, `--`, `/*`, `*/`, `DROP TABLE`, `SELECT * FROM`, `UNION SELECT`, `EXEC `, `xp_`, etc.). Any match causes immediate rejection.
6. **Row Limit Clamping**:
   - `plan.Limit` is clamped to `[1, context.MaxRows]` (default `MaxRows = 25`). Excessive limits (e.g., `10000`) are clamped rather than allowed to cause unbounded queries.
   - Negative or zero limits are normalized or rejected.

---

## 4. Excluded Data & Domains
- **Never Exposed**: Password hashes, JWT signing keys, refresh tokens, reset tokens, connection strings, or raw `OutboxMessages`.
- **Unsupported Domains**: Non-ERP topics (e.g., HR/payroll, weather, external web search, personal data) are rejected politely with `IsUnderstood = false` and an `UnsupportedReason`.
