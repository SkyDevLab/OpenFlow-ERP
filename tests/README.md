# Tests

All backend tests use **xUnit**. See the [development guide](../docs/development/README.md#building-formatting-and-testing) for commands.

| Project | Scope |
| --- | --- |
| `OpenFlowErp.Tests.Unit` | Module registration and descriptor validation, middleware ordering, configuration fail-fast, audit timestamp interceptor (sync and async), per-provider model/migration consistency, SQLite `DateTimeOffset` conversion. |
| `OpenFlowErp.Tests.Integration` | `WebApplicationFactory` API tests, readiness/liveness behaviour, production fail-fast, SQLite migrations, unique constraints and `DateTimeOffset` queries, and **real PostgreSQL** tests under `Postgres/`. |
| `OpenFlowErp.Tests.Architecture` | Reflection-based dependency rules: Core is framework-free, Infrastructure does not depend on modules, modules reference other modules only through `.Contracts`, module persistence stays internal and in its own schema. `ModuleCoverageTests` fails if the validated modules differ from those the API references or registers. |

## PostgreSQL tests

PostgreSQL tests use `[PostgresFact]` and run against the server given by `OPENERP_TEST_POSTGRES_CONNECTION`. That account must be allowed to create databases, because each test class creates and drops its own uniquely named database.

- Without the variable, the tests are reported as **skipped**, never as passed.
- With `OPENERP_REQUIRE_POSTGRES_TESTS=true` (set in CI), a missing or unreachable server **fails** them. CI also fails if any test was skipped.