using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Assistant;

public static class AssistantPermissions
{
    public const string ModuleName = "assistant";

    public const string Query = "assistant.query";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(
            Query,
            ModuleName,
            "Query AI Assistant",
            "Ask natural-language business questions and view AI assistant capabilities.")
    ];
}
