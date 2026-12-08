# First-Run System Bootstrap

OpenFlow ERP includes an idempotent, repeatable first-run bootstrap (`SystemBootstrapService`) that initializes a clean deployment with baseline organization settings, a fiscal calendar, a standard chart of accounts, document number sequences, and an optional initial administrator account.

## Idempotency & Non-Destructive Guarantees

Every bootstrap step checks for existing records before creating defaults and **never overwrites** user-modified configuration:

1. **Company Settings & Profile**
   - Creates `CompanySettings` (marked `IsInitialized = true`) **only** when no settings row exists (`GetSettingsAsync()` is `null`).
   - Creates `CompanyProfile` with `Bootstrap:CompanyLegalName` **only** when `CompanyLegalName` is configured and no profile row exists.
2. **Default Fiscal Year & Periods**
   - Creates `FY{year}` (starting `{year}-{startMonth:00}-01`, defaulting to the current UTC year and month `1` -> `{year}-01-01`) with 12 monthly periods (plus optional Period 13 adjustment period when `AllowOptionalAdjustmentPeriod` is `true`) **only** when no fiscal years exist yet.
3. **Default Chart of Accounts**
   - Creates each standard account **only** if its account code does not already exist:
     - `1000` Assets (`Asset`, group)
       - `1010` Cash on Hand (`Asset`)
       - `1020` Bank Account (`Asset`)
       - `1200` Accounts Receivable (`Asset`, `IsControlAccount = true`, `ControlAccountType = AccountsReceivable`)
       - `1500` Input Tax Receivable (`Asset`)
     - `2000` Liabilities (`Liability`, group)
       - `2100` Accounts Payable (`Liability`, `IsControlAccount = true`, `ControlAccountType = AccountsPayable`)
       - `2200` Output Tax Payable (`Liability`)
     - `3000` Equity (`Equity`, group) -> `3100` Retained Earnings (`Equity`)
     - `4000` Revenue (`Revenue`, group) -> `4100` Sales Revenue (`Revenue`)
     - `5000` Expenses (`Expense`, group) -> `5100` Purchases & Operating Expenses (`Expense`)
4. **Default Document Number Sequences**
   - Creates each sequence **only** if its `DocumentType` does not already exist:
     - `JE` (`JE-`), `PO` (`PO-`), `SQ` (`SQ-`), `SO` (`SO-`), `SDN` (`SDN-`), `SINV` (`SINV-`), `PBILL` (`PBILL-`), `RCPT` (`RCPT-`), `PAY` (`PAY-`).
5. **Initial Administrator**
   - Reuses `Identity:BootstrapAdmin` (`IdentityBootstrapOptions`) via `IdentityModule.InitializeAsync` / `IdentityAdminService.ProvisionInitialAdminAsync`.
   - Creates the initial `System Administrator` user **only** when `Identity:BootstrapAdmin:Enabled` is `true` and no users exist in the Identity database.

---

## Configuration & Environment Variables

> **Security:** Never hardcode production administrator passwords in `appsettings.json`, Dockerfiles, or source control. Supply `Identity__BootstrapAdmin__Password` via environment variables or mounted secret files (`OPENERP_SECRETS_PATH`, default `/run/secrets`).

### Bootstrap Options (`Bootstrap`)

| Environment Variable | Default | Description |
| --- | --- | --- |
| `Bootstrap__Enabled` | `false` | Runs `SystemBootstrapService.RunAsync` automatically on startup after migrations and module initialization. |
| `Bootstrap__BaseCurrencyCode` | `USD` | ISO 4217 base currency code used when creating initial company settings. |
| `Bootstrap__FiscalYearStartMonth` | `1` | 1-based month (`1`–`12`) for the start of the fiscal year. |
| `Bootstrap__DefaultTimezoneId` | `UTC` | Default timezone identifier for initial company settings. |
| `Bootstrap__DateFormat` | `yyyy-MM-dd` | Default date format for initial company settings. |
| `Bootstrap__AllowOptionalAdjustmentPeriod` | `true` | Whether new fiscal years include an optional Period 13 adjustment period. |
| `Bootstrap__CompanyLegalName` | *(unset)* | Optional legal name used to seed `CompanyProfile` if missing. |
| `Bootstrap__InitialFiscalYear` | *(current UTC year)* | Optional year override for the initial `FY{year}` fiscal year. |

### Initial Administrator Options (`Identity:BootstrapAdmin`)

| Environment Variable | Default | Description |
| --- | --- | --- |
| `Identity__BootstrapAdmin__Enabled` | `false` | Enables provisioning of the initial administrator when no users exist. |
| `Identity__BootstrapAdmin__Email` | *(required when enabled)* | Email address for the initial administrator account. |
| `Identity__BootstrapAdmin__Password` | *(required when enabled)* | Password meeting the configured password policy. Supply via secret/env var only. |
| `Identity__BootstrapAdmin__DisplayName` | `System Administrator` | Display name for the initial administrator account. |

---

## Running First-Run Bootstrap

### Option A: Automatic Startup Bootstrap (Recommended for Containers)

Set the environment variables on first launch:

```bash
Bootstrap__Enabled=true
Bootstrap__BaseCurrencyCode=USD
Bootstrap__CompanyLegalName="Acme Manufacturing Ltd"
Identity__BootstrapAdmin__Enabled=true
Identity__BootstrapAdmin__Email=admin@example.com
Identity__BootstrapAdmin__Password="<strong-secret-password>"
```

Because bootstrap is idempotent, leaving `Bootstrap__Enabled=true` across restarts is safe and will not overwrite any modified settings, accounts, or sequences.

### Option B: One-Shot CLI Execution

Run the API host with `--bootstrap` after applying database migrations to execute `SystemBootstrapService.RunAsync` and exit with code `0`:

```bash
dotnet OpenFlowErp.Api.dll --bootstrap
```
