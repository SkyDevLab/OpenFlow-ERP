# Template & NuGet Distribution Guide

**OpenFlowErp** is packaged as a `.NET` project template (`OpenFlowErp.Templates`, short name `openerp`) without duplicating source code: `.template.config/template.json` sits at the repository root and [OpenFlowErp.Templates.csproj](../../templates/OpenFlowErp.Templates/OpenFlowErp.Templates.csproj) packs the reusable solution (`src/`, `tests/`, `docs/`, `eng/`, `frontend/`, build configuration) into `content/`.

---

## 1. Prerequisites

- **.NET 10 SDK** (`10.0.x`)
- **Node.js 20+ & npm** *(optional — only needed if building/running `frontend/`)*
- **PostgreSQL 17** *(optional — SQLite is the default local database)*

---

## 2. Installing & Creating a Project

### From NuGet.org *(once published)*
```bash
dotnet new install OpenFlowErp.Templates
dotnet new openerp -n MyBusinessERP
cd MyBusinessERP
```

### From a Local `.nupkg` or Source Checkout
```bash
# From local .nupkg
dotnet pack templates/OpenFlowErp.Templates/OpenFlowErp.Templates.csproj -c Release -o artifacts/packages
dotnet new install ./artifacts/packages/OpenFlowErp.Templates.1.0.0.nupkg

# Or directly from the repository root
dotnet new install .

# Generate a new solution
dotnet new openerp -n MyBusinessERP
cd MyBusinessERP
```

### Updating & Uninstalling
```bash
dotnet new update
dotnet new uninstall OpenFlowErp.Templates
```

---

## 3. Generated Folder Structure & Differences from Source Repo

The generated `MyBusinessERP/` directory includes:
- `MyBusinessERP.sln`, `Directory.Build.props`, `Directory.Packages.props`, `dotnet-tools.json`
- `src/MyBusinessERP.{Core,Infrastructure,Modules.Identity,Modules.Inventory,Api}` (with all namespaces and migrations preserved)
- `tests/MyBusinessERP.Tests.{Unit,Architecture,Integration}`
- `frontend/` (React + TypeScript foundation, excluding `node_modules` and `dist`)
- `eng/ci/migrations.sh` and `docs/`

Excluded from generated projects: `.git/`, `.github/`, `templates/`, `samples/`, `bin/`, `obj/`, `node_modules/`, `dist/`, `TestResults/`, `artifacts/`, and local `*.db` files.

---

## 4. Building, Running & Testing the Generated Solution

```bash
dotnet restore
dotnet format --verify-no-changes
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/MyBusinessERP.Api
```

- See [Security & Deployment Hardening](../security/README.md) for JWT signing keys, initial admin provisioning, CORS, and reverse-proxy configuration.
- **Troubleshooting:** If `dotnet new openerp` fails with an existing template conflict, run `dotnet new uninstall OpenFlowErp.Templates` (or `dotnet new uninstall .`) first, then reinstall.

---

## 5. Distribution & Release Publishing

- **Versioning:** Semantic Versioning (`MAJOR.MINOR.PATCH`) matching OpenFlowErp releases, starting at `1.0.0`.
- **Release Workflow:** Tagging a release (`v1.0.0`) builds, tests, packs `OpenFlowErp.Templates.<version>.nupkg`, attaches it to GitHub Releases, and (once explicitly approved) pushes to NuGet.org.
- **Exact NuGet Publication Command (run only upon explicit release approval):**

### Trusted Publishing (Recommended — GitHub Actions OIDC)

Automated releases use `.github/workflows/release-template.yml` with **NuGet Trusted Publishing** (`NuGet/login@v1`), which exchanges a short-lived GitHub OIDC token for a temporary NuGet.org API key (no long-lived API key secrets required).

One-time setup:

1. **NuGet.org:** Go to **Account -> Trusted Publishing -> Add a new trusted publisher (GitHub)**:
   - **Package Owner:** Your NuGet.org username (default `SuryaPratap29`, overridable via `NUGET_USER` variable)
   - **Glob Patterns and Packages:** `OpenFlowErp.Templates` (or `OpenFlowErp.*`)
   - **Repository Owner:** `SkyDevLab`
   - **Repository:** `OpenFlowErp`
   - **Workflow File:** `release-template.yml`
   - **Environment:** `nuget-release`
2. **GitHub Environment (Optional Protection):** Create the `nuget-release` environment in **Settings -> Environments** if you want manual approval gates before publishing.
3. **Trigger a Release:** Push a version tag (`git tag v1.0.0 && git push origin v1.0.0`) or run the **Release Template to NuGet** workflow via `workflow_dispatch`.

### Manual Publish (Fallback)

```bash
dotnet pack templates/OpenFlowErp.Templates/OpenFlowErp.Templates.csproj -c Release -o artifacts/packages
dotnet nuget push artifacts/packages/OpenFlowErp.Templates.1.0.0.nupkg \
  --api-key <NUGET_API_KEY> \
  --source https://api.nuget.org/v3/index.json
```

- **Backward Compatibility:** Generated solutions own their code independently; template updates apply only to newly generated projects.
