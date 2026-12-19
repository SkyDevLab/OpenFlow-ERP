using OpenFlowErp.Core.AI;

namespace OpenFlowErp.Modules.Assistant.Application;

public sealed record QueryPlanValidationResult(
    bool IsValid,
    QueryPlan? SanitizedPlan = null,
    SupportedIntentMetadata? IntentMetadata = null,
    IModuleQueryHandler? Handler = null,
    string? ErrorMessage = null);

public sealed class QueryPlanValidator
{
    private static readonly string[] ForbiddenSqlTokens =
    [
        "SELECT ",
        "DROP ",
        "DELETE ",
        "INSERT ",
        "UPDATE ",
        "UNION ",
        "EXEC ",
        ";",
        "--"
    ];

    private static readonly HashSet<string> AllowedOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "eq",
        "neq",
        "gt",
        "gte",
        "lt",
        "lte",
        "contains",
        "in",
        "=",
        "!=",
        ">",
        ">=",
        "<",
        "<="
    };

    private readonly ModuleKnowledgeRegistry _registry;

    public QueryPlanValidator(ModuleKnowledgeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    public QueryPlanValidationResult Validate(QueryPlan? plan, AssistantContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (plan is null)
        {
            return new QueryPlanValidationResult(false, ErrorMessage: "No query plan was produced.");
        }

        if (string.IsNullOrWhiteSpace(plan.Module) || string.IsNullOrWhiteSpace(plan.Intent))
        {
            return new QueryPlanValidationResult(false, ErrorMessage: "Query plan must specify both module and intent.");
        }

        var moduleMetadata = context.EnabledModules.FirstOrDefault(m =>
            m.IsEnabled && string.Equals(m.ModuleId, plan.Module, StringComparison.OrdinalIgnoreCase));

        if (moduleMetadata is null)
        {
            return new QueryPlanValidationResult(
                false,
                ErrorMessage: $"Module '{plan.Module}' is not enabled or not supported.");
        }

        var intentMetadata = moduleMetadata.SupportedIntents.FirstOrDefault(i =>
            string.Equals(i.IntentId, plan.Intent, StringComparison.OrdinalIgnoreCase));

        if (intentMetadata is null)
        {
            return new QueryPlanValidationResult(
                false,
                ErrorMessage: $"Intent '{plan.Intent}' is not supported by module '{moduleMetadata.ModuleId}'.");
        }

        var handler = _registry.GetHandler(moduleMetadata.ModuleId, intentMetadata.IntentId);
        if (handler is null)
        {
            return new QueryPlanValidationResult(
                false,
                ErrorMessage: $"No query handler is registered for '{moduleMetadata.ModuleId}.{intentMetadata.IntentId}'.");
        }

        var allowedFilters = new HashSet<string>(intentMetadata.AllowedFilters, StringComparer.OrdinalIgnoreCase);
        var sanitizedFilters = new List<QueryFilter>();

        if (plan.Filters is not null)
        {
            foreach (var filter in plan.Filters)
            {
                if (string.IsNullOrWhiteSpace(filter.Field) ||
                    ContainsForbiddenSql(filter.Field) ||
                    ContainsForbiddenSql(filter.Operator) ||
                    ContainsForbiddenSql(filter.Value))
                {
                    return new QueryPlanValidationResult(
                        false,
                        ErrorMessage: "Query filter contains invalid or unsafe characters.");
                }

                if (!allowedFilters.Contains(filter.Field))
                {
                    return new QueryPlanValidationResult(
                        false,
                        ErrorMessage: $"Filter field '{filter.Field}' is not allowed for intent '{intentMetadata.IntentId}'.");
                }

                var normalizedOperator = string.IsNullOrWhiteSpace(filter.Operator) ? "eq" : filter.Operator.Trim();
                if (!AllowedOperators.Contains(normalizedOperator))
                {
                    return new QueryPlanValidationResult(
                        false,
                        ErrorMessage: $"Filter operator '{filter.Operator}' is not supported.");
                }

                sanitizedFilters.Add(new QueryFilter(
                    filter.Field.Trim(),
                    normalizedOperator,
                    filter.Value?.Trim() ?? string.Empty));
            }
        }

        string? sanitizedGroupBy = null;
        if (!string.IsNullOrWhiteSpace(plan.GroupBy))
        {
            if (ContainsForbiddenSql(plan.GroupBy))
            {
                return new QueryPlanValidationResult(false, ErrorMessage: "GroupBy contains unsafe characters.");
            }

            var allowedGroupBy = new HashSet<string>(intentMetadata.AllowedGroupByFields, StringComparer.OrdinalIgnoreCase);
            if (!allowedGroupBy.Contains(plan.GroupBy.Trim()))
            {
                return new QueryPlanValidationResult(
                    false,
                    ErrorMessage: $"GroupBy field '{plan.GroupBy}' is not allowed for intent '{intentMetadata.IntentId}'.");
            }

            sanitizedGroupBy = plan.GroupBy.Trim();
        }

        string? sanitizedSortBy = null;
        if (!string.IsNullOrWhiteSpace(plan.SortBy))
        {
            if (ContainsForbiddenSql(plan.SortBy))
            {
                return new QueryPlanValidationResult(false, ErrorMessage: "SortBy contains unsafe characters.");
            }

            var allowedSort = intentMetadata.AllowedSortFields is { Count: > 0 }
                ? new HashSet<string>(intentMetadata.AllowedSortFields, StringComparer.OrdinalIgnoreCase)
                : null;
            if (allowedSort is null || !allowedSort.Contains(plan.SortBy.Trim()))
            {
                return new QueryPlanValidationResult(
                    false,
                    ErrorMessage: $"SortBy field '{plan.SortBy}' is not allowed for intent '{intentMetadata.IntentId}'.");
            }

            sanitizedSortBy = plan.SortBy.Trim();
        }

        string? sanitizedSortDirection = null;
        if (!string.IsNullOrWhiteSpace(plan.SortDirection))
        {
            var dir = plan.SortDirection.Trim().ToLowerInvariant();
            sanitizedSortDirection = dir is "asc" or "desc" ? dir : "desc";
        }

        var maxRows = Math.Max(1, context.MaxRows);
        var clampedLimit = Math.Clamp(plan.Limit ?? maxRows, 1, maxRows);

        var sanitizedPlan = new QueryPlan(
            Module: moduleMetadata.ModuleId,
            Intent: intentMetadata.IntentId,
            Filters: sanitizedFilters,
            GroupBy: sanitizedGroupBy,
            SortBy: sanitizedSortBy,
            SortDirection: sanitizedSortDirection,
            Limit: clampedLimit,
            Period: string.IsNullOrWhiteSpace(plan.Period) ? null : plan.Period.Trim(),
            FromDate: plan.FromDate,
            ToDate: plan.ToDate);

        return new QueryPlanValidationResult(
            IsValid: true,
            SanitizedPlan: sanitizedPlan,
            IntentMetadata: intentMetadata,
            Handler: handler);
    }

    internal static bool ContainsForbiddenSql(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        foreach (var token in ForbiddenSqlTokens)
        {
            if (value.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
