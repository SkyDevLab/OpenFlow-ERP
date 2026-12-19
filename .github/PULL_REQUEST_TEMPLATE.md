## Summary
Describe what this PR changes and why.

## Checklist
- [ ] Preserves modular monolith boundaries (`*.Contracts` only across modules, no cross-module `DbContext` access)
- [ ] Read/write endpoints enforce explicit permissions (`RequirePermission`)
- [ ] Database migrations / model snapshots updated if persistence changed
- [ ] `dotnet format --verify-no-changes` and `dotnet build -c Release` pass
- [ ] Unit, architecture, and relevant integration/frontend tests pass
