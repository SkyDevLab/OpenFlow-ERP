namespace OpenFlowErp.Core.AI;

public enum AiResponseType
{
    Text = 0,
    Metric = 1,
    Table = 2,
    List = 3,
    Chart = 4
}

public sealed record QueryFilter(
    string Field,
    string Operator,
    string Value);

public sealed record QueryPlan(
    string Module,
    string Intent,
    IReadOnlyList<QueryFilter> Filters,
    string? GroupBy = null,
    string? SortBy = null,
    string? SortDirection = null,
    int? Limit = null,
    string? Period = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record QueryUnderstandingResult(
    bool IsUnderstood,
    double Confidence,
    string ProviderName,
    QueryPlan? Plan = null,
    string? ClarificationMessage = null,
    string? UnsupportedReason = null);

public sealed record EntityMetadata(
    string Name,
    string Description,
    IReadOnlyList<string> QueryableFields,
    IReadOnlyList<string> Relationships);

public sealed record SupportedIntentMetadata(
    string IntentId,
    string Description,
    string RequiredPermission,
    IReadOnlyList<string> Synonyms,
    IReadOnlyList<string> ExampleQuestions,
    IReadOnlyList<string> AllowedFilters,
    IReadOnlyList<string> AllowedGroupByFields,
    IReadOnlyList<string>? AllowedSortFields = null);

public sealed record ModuleMetadata(
    string ModuleId,
    string ModuleName,
    bool IsEnabled,
    string Description,
    IReadOnlyList<string> BusinessTerms,
    IReadOnlyList<EntityMetadata> Entities,
    IReadOnlyList<SupportedIntentMetadata> SupportedIntents,
    IReadOnlyList<string> BusinessRules);

public sealed record AssistantContext(
    Guid? UserId,
    string? UserEmail,
    IReadOnlyCollection<string> UserPermissions,
    IReadOnlyList<ModuleMetadata> EnabledModules,
    DateOnly TodayUtc,
    string CurrencyCode = "USD",
    int MaxRows = 25);

public sealed record AiMetricData(
    string Label,
    string Value,
    string? Subtext = null,
    string? Unit = null);

public sealed record AiTableData(
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    int TotalCount = 0,
    IReadOnlyList<string?>? RowLinks = null);

public sealed record AiListData(
    IReadOnlyList<string> Items);

public sealed record AiChartPoint(
    string Label,
    decimal Value);

public sealed record AiChartData(
    string Title,
    string SeriesLabel,
    IReadOnlyList<AiChartPoint> Points);

public sealed record AiResponseData(
    AiResponseType Type,
    string Summary,
    AiMetricData? Metric = null,
    AiTableData? Table = null,
    AiListData? List = null,
    AiChartData? Chart = null,
    string? ActionUrl = null,
    string? ActionLabel = null);

public sealed record AiResponse(
    bool Success,
    string Mode,
    string Provider,
    double Confidence,
    string? ModuleId,
    string? IntentId,
    AiResponseData Data,
    long ElapsedMs,
    string? Warning = null);

public interface IQueryUnderstandingProvider
{
    string ProviderName { get; }

    Task<QueryUnderstandingResult> UnderstandAsync(
        string question,
        AssistantContext context,
        CancellationToken cancellationToken = default);
}

public interface IAiModuleMetadataProvider
{
    ModuleMetadata GetMetadata();
}

public interface IModuleQueryHandler
{
    string ModuleId { get; }

    bool CanHandle(string intent);

    Task<AiResponseData> ExecuteAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken = default);
}
