using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Organization;

public static class OrganizationPermissions
{
    public const string ModuleName = "organization";

    public const string CompanyRead = "organization.company.read";
    public const string CompanyManage = "organization.company.manage";

    public const string FiscalCalendarRead = "organization.fiscal_calendar.read";
    public const string FiscalCalendarManage = "organization.fiscal_calendar.manage";

    public const string SequencesRead = "organization.sequences.read";
    public const string SequencesManage = "organization.sequences.manage";
    public const string SequencesAllocate = "organization.sequences.allocate";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(CompanyRead, ModuleName, "Read Company Profile & Settings", "View company profile and global settings."),
        new(CompanyManage, ModuleName, "Manage Company Profile & Settings", "Create or update company profile and settings."),
        new(FiscalCalendarRead, ModuleName, "Read Fiscal Calendar", "View fiscal years and accounting periods."),
        new(FiscalCalendarManage, ModuleName, "Manage Fiscal Calendar", "Create fiscal years and close or reopen periods."),
        new(SequencesRead, ModuleName, "Read Number Sequences", "View document numbering sequence configurations."),
        new(SequencesManage, ModuleName, "Manage Number Sequences", "Create and configure document numbering sequences."),
        new(SequencesAllocate, ModuleName, "Allocate Document Numbers", "Allocate next numbers from document sequences.")
    ];
}
