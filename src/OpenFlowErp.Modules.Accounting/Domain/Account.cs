using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Accounting.Domain;

public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

public enum NormalBalance
{
    Debit = 1,
    Credit = 2
}

public enum ControlAccountType
{
    AccountsReceivable = 1,
    AccountsPayable = 2,
    Inventory = 3,
    Other = 4
}

public sealed class Account : EntityBase
{
    private Account()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public AccountType Type { get; private set; }

    public Guid? ParentAccountId { get; private set; }

    public bool IsActive { get; private set; } = true;

    public bool IsControlAccount { get; private set; }

    public ControlAccountType? ControlAccountType { get; private set; }

    public NormalBalance NormalBalance => NormalBalanceFor(Type);

    public static NormalBalance NormalBalanceFor(AccountType type) =>
        type is AccountType.Asset or AccountType.Expense ? NormalBalance.Debit : NormalBalance.Credit;

    public static Account Create(
        string code,
        string name,
        string? description,
        AccountType type,
        Guid? parentAccountId,
        bool isControlAccount,
        ControlAccountType? controlAccountType)
    {
        var account = new Account
        {
            Id = Guid.NewGuid(),
            Code = NormalizeCode(code),
            Type = type,
            IsActive = true
        };
        account.Update(name, description, parentAccountId, isControlAccount, controlAccountType);
        return account;
    }

    public void Update(
        string name,
        string? description,
        Guid? parentAccountId,
        bool isControlAccount,
        ControlAccountType? controlAccountType)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new AccountingDomainException("Account name is required.");
        }

        if (name.Trim().Length > 200)
        {
            throw new AccountingDomainException("Account name must not exceed 200 characters.");
        }

        if (parentAccountId == Id)
        {
            throw new AccountingDomainException("An account cannot be its own parent.");
        }

        if (isControlAccount && controlAccountType is null)
        {
            throw new AccountingDomainException("A control account requires a control account type.");
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ParentAccountId = parentAccountId;
        IsControlAccount = isControlAccount;
        ControlAccountType = isControlAccount ? controlAccountType : null;
    }

    public void ChangeCodeAndType(string code, AccountType type)
    {
        Code = NormalizeCode(code);
        Type = type;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    public static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new AccountingDomainException("Account code is required.");
        }

        var normalized = code.Trim().ToUpperInvariant();
        if (normalized.Length > 30)
        {
            throw new AccountingDomainException("Account code must not exceed 30 characters.");
        }

        foreach (var ch in normalized)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not '-' and not '.' and not '_')
            {
                throw new AccountingDomainException(
                    "Account code may only contain letters, digits, '-', '.' and '_'.");
            }
        }

        return normalized;
    }
}
