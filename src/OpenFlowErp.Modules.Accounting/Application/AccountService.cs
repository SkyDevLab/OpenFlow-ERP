using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;

namespace OpenFlowErp.Modules.Accounting.Application;

internal sealed class AccountService : IAccountingQueryService
{
    private readonly AccountingDbContext _db;

    public AccountService(AccountingDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<AccountDto>> GetAccountsAsync(
        string? search,
        string? type,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _db.Accounts.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a => a.Code.ToLower().Contains(term) || a.Name.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(type))
        {
            var parsed = ParseEnum<AccountType>(type, "account type");
            query = query.Where(a => a.Type == parsed);
        }

        if (isActive.HasValue)
        {
            query = query.Where(a => a.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(a => a.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var parentIds = await ParentIdsAsync(ct);
        return new PagedResult<AccountDto>(
            items.Select(a => ToDto(a, parentIds.Contains(a.Id))).ToList(), page, pageSize, total);
    }

    public async Task<IReadOnlyList<AccountTreeNodeDto>> GetTreeAsync(CancellationToken ct)
    {
        var accounts = await _db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync(ct);
        var byParent = accounts.ToLookup(a => a.ParentAccountId);
        var ids = accounts.Select(a => a.Id).ToHashSet();

        AccountTreeNodeDto Build(Account a)
        {
            var children = byParent[a.Id].Select(Build).ToList();
            var dto = ToDto(a, children.Count > 0);
            return new AccountTreeNodeDto(
                dto.Id, dto.Code, dto.Name, dto.Description, dto.Type, dto.NormalBalance, dto.ParentAccountId,
                dto.IsActive, dto.IsControlAccount, dto.ControlAccountType, dto.HasChildren, dto.IsPostable,
                children);
        }

        return accounts
            .Where(a => a.ParentAccountId is null || !ids.Contains(a.ParentAccountId.Value))
            .Select(Build)
            .ToList();
    }

    public async Task<AccountDto?> GetAccountByIdAsync(Guid id, CancellationToken ct)
    {
        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return null;
        }

        var hasChildren = await _db.Accounts.AnyAsync(a => a.ParentAccountId == id, ct);
        return ToDto(account, hasChildren);
    }

    public async Task<AccountDto> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct)
    {
        var type = ParseEnum<AccountType>(request.Type, "account type");
        var code = Account.NormalizeCode(request.Code);

        if (await _db.Accounts.AnyAsync(a => a.Code == code, ct))
        {
            throw new AccountingDomainException(
                $"An account with code '{code}' already exists.", AccountingErrorKind.Conflict);
        }

        await ValidateParentAsync(null, request.ParentAccountId, type, ct);

        var account = Account.Create(
            code,
            request.Name,
            request.Description,
            type,
            request.ParentAccountId,
            request.IsControlAccount,
            ParseControlType(request.ControlAccountType));

        _db.Accounts.Add(account);
        await SaveAsync(ct);
        return ToDto(account, false);
    }

    public async Task<AccountDto> UpdateAccountAsync(Guid id, UpdateAccountRequest request, CancellationToken ct)
    {
        var account = await GetTrackedAsync(id, ct);
        var controlType = ParseControlType(request.ControlAccountType);
        var hasChildren = await _db.Accounts.AnyAsync(a => a.ParentAccountId == id, ct);

        if (request.IsControlAccount && hasChildren)
        {
            throw new AccountingDomainException(
                "Group accounts with child accounts cannot be marked as control accounts.",
                AccountingErrorKind.Conflict);
        }

        await ValidateParentAsync(account, request.ParentAccountId, account.Type, ct);
        account.Update(request.Name, request.Description, request.ParentAccountId, request.IsControlAccount, controlType);

        await SaveAsync(ct);
        return ToDto(account, hasChildren);
    }

    public async Task SetActiveAsync(Guid id, bool isActive, CancellationToken ct)
    {
        var account = await GetTrackedAsync(id, ct);

        if (isActive && account.ParentAccountId is { } parentId)
        {
            var parentActive = await _db.Accounts.AnyAsync(a => a.Id == parentId && a.IsActive, ct);
            if (!parentActive)
            {
                throw new AccountingDomainException(
                    "Cannot activate an account whose parent is inactive.", AccountingErrorKind.Conflict);
            }
        }

        if (!isActive && await _db.Accounts.AnyAsync(a => a.ParentAccountId == id && a.IsActive, ct))
        {
            throw new AccountingDomainException(
                "Cannot deactivate an account that has active child accounts.", AccountingErrorKind.Conflict);
        }

        account.SetActive(isActive);
        await SaveAsync(ct);
    }

    public async Task<AccountSummaryDto?> GetAccountByCodeAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var normalized = code.Trim().ToUpperInvariant();
        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Code == normalized, ct);
        if (account is null)
        {
            return null;
        }

        var hasChildren = await _db.Accounts.AnyAsync(a => a.ParentAccountId == account.Id, ct);
        return new AccountSummaryDto(
            account.Id, account.Code, account.Name, account.Type.ToString(), account.IsActive, !hasChildren);
    }

    public async Task<AccountSummaryDto?> GetControlAccountAsync(string controlAccountType, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(controlAccountType))
        {
            return null;
        }

        var parsed = ParseControlType(controlAccountType);
        if (parsed is null)
        {
            return null;
        }

        var account = await _db.Accounts.AsNoTracking()
            .Where(a => a.IsActive && a.IsControlAccount && a.ControlAccountType == parsed)
            .OrderBy(a => a.Code)
            .FirstOrDefaultAsync(ct);

        if (account is null)
        {
            return null;
        }

        var hasChildren = await _db.Accounts.AsNoTracking().AnyAsync(a => a.ParentAccountId == account.Id, ct);
        return new AccountSummaryDto(
            account.Id, account.Code, account.Name, account.Type.ToString(), account.IsActive, !hasChildren);
    }

    private async Task<Account> GetTrackedAsync(Guid id, CancellationToken ct) =>
        await _db.Accounts.FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new AccountingDomainException("Account was not found.", AccountingErrorKind.NotFound);

    private async Task ValidateParentAsync(Account? account, Guid? parentId, AccountType type, CancellationToken ct)
    {
        if (parentId is null)
        {
            return;
        }

        var parent = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == parentId, ct)
            ?? throw new AccountingDomainException("Parent account was not found.");

        if (parent.Type != type)
        {
            throw new AccountingDomainException("A child account must have the same account type as its parent.");
        }

        if (!parent.IsActive)
        {
            throw new AccountingDomainException("Parent account is inactive.");
        }

        if (parent.IsControlAccount)
        {
            throw new AccountingDomainException(
                "Control accounts cannot have child accounts.",
                AccountingErrorKind.Conflict);
        }

        if (await _db.JournalEntryLines.AnyAsync(l => l.AccountId == parent.Id, ct))
        {
            throw new AccountingDomainException(
                "Parent account already has journal lines and cannot become a group account.",
                AccountingErrorKind.Conflict);
        }

        if (account is null)
        {
            return;
        }

        // Walk up from the proposed parent: reaching the account itself means a cycle.
        var cursor = parent;
        var guard = 0;
        while (cursor.ParentAccountId is { } next && guard++ < 100)
        {
            if (next == account.Id)
            {
                throw new AccountingDomainException("Moving the account here would create a circular hierarchy.");
            }

            cursor = await _db.Accounts.AsNoTracking().FirstAsync(a => a.Id == next, ct);
        }

        if (parent.Id == account.Id)
        {
            throw new AccountingDomainException("An account cannot be its own parent.");
        }
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw new AccountingDomainException(
                "An account with this code already exists.", AccountingErrorKind.Conflict);
        }
    }

    private async Task<HashSet<Guid>> ParentIdsAsync(CancellationToken ct) =>
        (await _db.Accounts.AsNoTracking()
            .Where(a => a.ParentAccountId != null)
            .Select(a => a.ParentAccountId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();

    private static ControlAccountType? ParseControlType(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : ParseEnum<ControlAccountType>(value, "control account type");

    private static T ParseEnum<T>(string value, string label)
        where T : struct, Enum
    {
        if (Enum.TryParse<T>(value?.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            && !int.TryParse(value, out _))
        {
            return parsed;
        }

        throw new AccountingDomainException($"'{value}' is not a valid {label}.");
    }

    internal static AccountDto ToDto(Account a, bool hasChildren) => new(
        a.Id,
        a.Code,
        a.Name,
        a.Description,
        a.Type.ToString(),
        a.NormalBalance.ToString(),
        a.ParentAccountId,
        a.IsActive,
        a.IsControlAccount,
        a.ControlAccountType?.ToString(),
        hasChildren,
        !hasChildren);
}
