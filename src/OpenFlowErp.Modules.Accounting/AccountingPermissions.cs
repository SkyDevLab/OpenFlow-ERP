using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Accounting;

public static class AccountingPermissions
{
    public const string ModuleName = "accounting";

    public const string AccountsRead = "accounting.accounts.read";
    public const string AccountsManage = "accounting.accounts.manage";
    public const string JournalsRead = "accounting.journals.read";
    public const string JournalsManage = "accounting.journals.manage";
    public const string JournalsPost = "accounting.journals.post";
    public const string JournalsReverse = "accounting.journals.reverse";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(AccountsRead, ModuleName, "Read Chart of Accounts", "View accounts and the account hierarchy."),
        new(AccountsManage, ModuleName, "Manage Chart of Accounts", "Create, update, activate and deactivate accounts."),
        new(JournalsRead, ModuleName, "Read Journal Entries", "View journal entries and their lines."),
        new(JournalsManage, ModuleName, "Manage Journal Entries", "Create, edit and delete draft journal entries."),
        new(JournalsPost, ModuleName, "Post Journal Entries", "Submit, return to draft and post journal entries."),
        new(JournalsReverse, ModuleName, "Reverse Journal Entries", "Reverse posted journal entries.")
    ];
}
