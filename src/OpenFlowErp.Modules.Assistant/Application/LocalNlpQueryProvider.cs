using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;

namespace OpenFlowErp.Modules.Assistant.Application;

public sealed class LocalNlpQueryProvider : IQueryUnderstandingProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;
    private readonly IOptions<AssistantOptions> _options;
    private readonly ModuleKnowledgeRegistry _registry;
    private readonly ILogger<LocalNlpQueryProvider> _logger;

    public LocalNlpQueryProvider(
        HttpClient httpClient,
        IOptions<AssistantOptions> options,
        ModuleKnowledgeRegistry registry,
        ILogger<LocalNlpQueryProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);

        _httpClient = httpClient;
        _options = options;
        _registry = registry;
        _logger = logger;
    }

    public string ProviderName => "LocalNlp";

    public async Task<QueryUnderstandingResult> UnderstandAsync(
        string question,
        AssistantContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(question) ||
            string.IsNullOrWhiteSpace(opts.LocalNlpEndpoint) ||
            context.EnabledModules.Count == 0)
        {
            return Failure("Local NLP is not configured or no enabled modules are available.");
        }

        var relevantModules = _registry.SelectRelevantModules(question, context.EnabledModules, maxModules: 3);
        if (relevantModules.Count == 0)
        {
            return Failure("No relevant modules found for this question.");
        }

        var systemPrompt = BuildCompactSystemPrompt(relevantModules, context);
        var userPrompt = $"Question: {question.Trim()}";

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeoutSeconds = Math.Clamp(opts.RequestTimeoutSeconds, 1, 120);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            var isOpenAiFormat = string.Equals(opts.LocalNlpFormat, "OpenAI", StringComparison.OrdinalIgnoreCase);

            object payload = isOpenAiFormat
                ? new
                {
                    model = opts.ModelName,
                    max_tokens = opts.MaxOutputTokens,
                    temperature = 0,
                    messages = new[]
                    {
                        new { role = "system", content = $"/no_think\n{systemPrompt}" },
                        new { role = "user", content = userPrompt }
                    }
                }
                : new
                {
                    model = opts.ModelName,
                    stream = false,
                    think = false,
                    format = "json",
                    options = new
                    {
                        num_predict = opts.MaxOutputTokens,
                        temperature = 0
                    },
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = userPrompt }
                    }
                };

            using var response = await _httpClient.PostAsJsonAsync(
                opts.LocalNlpEndpoint,
                payload,
                timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Local NLP endpoint {Endpoint} returned HTTP {StatusCode}.",
                    opts.LocalNlpEndpoint,
                    (int)response.StatusCode);
                return Failure("Local NLP endpoint returned an error response.");
            }

            var rawBody = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var contentText = ExtractContentText(rawBody, isOpenAiFormat);

            if (string.IsNullOrWhiteSpace(contentText))
            {
                return Failure("Local NLP returned an empty response.");
            }

            var jsonText = StripCodeFences(contentText);
            if (QueryPlanValidator.ContainsForbiddenSql(jsonText))
            {
                _logger.LogWarning("Rejected Local NLP output containing SQL-like tokens.");
                return Failure("Local NLP output was rejected by safety validation.");
            }

            var parsed = JsonSerializer.Deserialize<RawNlpQueryPlan>(jsonText, JsonOptions);
            if (parsed is null ||
                string.IsNullOrWhiteSpace(parsed.Module) ||
                string.IsNullOrWhiteSpace(parsed.Intent))
            {
                return Failure("Local NLP could not map the question to a supported module and intent.");
            }

            var matchedModule = context.EnabledModules.FirstOrDefault(m =>
                string.Equals(m.ModuleId, parsed.Module.Trim(), StringComparison.OrdinalIgnoreCase));
            var matchedIntent = matchedModule?.SupportedIntents.FirstOrDefault(i =>
                string.Equals(i.IntentId, parsed.Intent.Trim(), StringComparison.OrdinalIgnoreCase));

            var filters = new List<QueryFilter>();
            if (parsed.Filters is not null)
            {
                foreach (var f in parsed.Filters)
                {
                    if (string.IsNullOrWhiteSpace(f.Field))
                    {
                        continue;
                    }

                    if (QueryPlanValidator.ContainsForbiddenSql(f.Field) ||
                        QueryPlanValidator.ContainsForbiddenSql(f.Operator) ||
                        QueryPlanValidator.ContainsForbiddenSql(f.Value))
                    {
                        return Failure("Local NLP filter output was rejected by safety validation.");
                    }

                    var trimmedField = f.Field.Trim();
                    if (matchedIntent is not null &&
                        !matchedIntent.AllowedFilters.Contains(trimmedField, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    filters.Add(new QueryFilter(
                        trimmedField,
                        string.IsNullOrWhiteSpace(f.Operator) ? "eq" : f.Operator.Trim(),
                        f.Value?.Trim() ?? string.Empty));
                }
            }

            var fromDate = ParseDateOnly(parsed.FromDate);
            var toDate = ParseDateOnly(parsed.ToDate);

            var groupBy = string.IsNullOrWhiteSpace(parsed.GroupBy) ? null : parsed.GroupBy.Trim();
            if (groupBy is not null &&
                matchedIntent is not null &&
                !matchedIntent.AllowedGroupByFields.Contains(groupBy, StringComparer.OrdinalIgnoreCase))
            {
                groupBy = null;
            }

            var plan = new QueryPlan(
                Module: parsed.Module.Trim(),
                Intent: parsed.Intent.Trim(),
                Filters: filters,
                GroupBy: groupBy,
                SortBy: string.IsNullOrWhiteSpace(parsed.SortBy) ? null : parsed.SortBy.Trim(),
                SortDirection: string.IsNullOrWhiteSpace(parsed.SortDirection) ? null : parsed.SortDirection.Trim(),
                Limit: parsed.Limit,
                Period: string.IsNullOrWhiteSpace(parsed.Period) ? null : parsed.Period.Trim(),
                FromDate: fromDate,
                ToDate: toDate);

            return new QueryUnderstandingResult(
                IsUnderstood: true,
                Confidence: 0.85,
                ProviderName: ProviderName,
                Plan: plan);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Local NLP request timed out after {TimeoutSeconds}s.", opts.RequestTimeoutSeconds);
            return Failure("Local NLP request timed out.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Local NLP endpoint {Endpoint} is unreachable.", opts.LocalNlpEndpoint);
            return Failure("Local NLP endpoint is unreachable.");
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse JSON from Local NLP response.");
            return Failure("Local NLP returned invalid JSON.");
        }
    }

    private QueryUnderstandingResult Failure(string message) =>
        new(
            IsUnderstood: false,
            Confidence: 0.0,
            ProviderName: ProviderName,
            ClarificationMessage: message);

    private static string BuildCompactSystemPrompt(
        IReadOnlyList<ModuleMetadata> modules,
        AssistantContext context)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are an ERP query planner. Convert the user's question into strict JSON matching this schema:");
        sb.AppendLine("{\"module\":\"\",\"intent\":\"\",\"filters\":[{\"field\":\"\",\"operator\":\"eq\",\"value\":\"\"}],\"groupBy\":null,\"sortBy\":null,\"sortDirection\":null,\"limit\":null,\"period\":null,\"fromDate\":null,\"toDate\":null}");
        sb.Append("TodayUTC: ").AppendLine(context.TodayUtc.ToString("yyyy-MM-dd"));
        sb.Append("MaxRows: ").AppendLine(context.MaxRows.ToString(System.Globalization.CultureInfo.InvariantCulture));
        sb.AppendLine("Allowed modules & intents:");

        foreach (var module in modules)
        {
            var permittedIntents = context.UserPermissions.Count == 0
                ? module.SupportedIntents
                : module.SupportedIntents
                    .Where(i => string.IsNullOrEmpty(i.RequiredPermission) ||
                                context.UserPermissions.Contains(i.RequiredPermission))
                    .ToList();

            if (permittedIntents.Count == 0)
            {
                continue;
            }

            sb.Append("- module: ").Append(module.ModuleId).Append(" (").Append(module.ModuleName).AppendLine(")");
            foreach (var intent in permittedIntents)
            {
                sb.Append("  * intent: ").Append(intent.IntentId)
                    .Append(" | ").Append(intent.Description);

                if (intent.AllowedFilters.Count > 0)
                {
                    sb.Append(" | filters=[").Append(string.Join(",", intent.AllowedFilters)).Append(']');
                }

                if (intent.AllowedGroupByFields.Count > 0)
                {
                    sb.Append(" | groupBy=[").Append(string.Join(",", intent.AllowedGroupByFields)).Append(']');
                }

                sb.AppendLine();
            }
        }

        sb.AppendLine("Rules: Use ONLY listed module and intent IDs. Return ONLY valid JSON, no markdown, no SQL.");
        return sb.ToString();
    }

    private static string? ExtractContentText(string rawBody, bool isOpenAiFormat)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;

        if (isOpenAiFormat)
        {
            if (root.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == JsonValueKind.Array &&
                choices.GetArrayLength() > 0)
            {
                var first = choices[0];
                if (first.TryGetProperty("message", out var msg) &&
                    msg.TryGetProperty("content", out var content))
                {
                    return content.GetString();
                }
            }

            return null;
        }

        if (root.TryGetProperty("message", out var ollamaMsg) &&
            ollamaMsg.TryGetProperty("content", out var ollamaContent))
        {
            return ollamaContent.GetString();
        }

        if (root.TryGetProperty("response", out var responseProp))
        {
            return responseProp.GetString();
        }

        return null;
    }

    public async Task<string?> GenerateConversationalReplyAsync(
        string question,
        AssistantContext context,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.LocalNlpEndpoint) || string.IsNullOrWhiteSpace(question))
        {
            return null;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeoutSeconds = Math.Clamp(opts.RequestTimeoutSeconds, 1, 120);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            var isOpenAiFormat = string.Equals(opts.LocalNlpFormat, "OpenAI", StringComparison.OrdinalIgnoreCase);
            var enabledList = string.Join(", ", context.EnabledModules.Select(m => m.ModuleName));
            var systemPrompt =
                "You are OpenFlow ERP Assistant, a friendly and concise ERP chatbot. " +
                $"Enabled modules in this ERP: {enabledList}. " +
                "Reply naturally in 1-3 short sentences. You can greet the user, explain ERP concepts, or suggest business questions to ask. " +
                "Never invent or fabricate company numbers, stock counts, invoice totals, or financial balances.";

            var maxTokens = Math.Min(Math.Max(opts.MaxOutputTokens, 96), 192);
            object payload = isOpenAiFormat
                ? new
                {
                    model = opts.ModelName,
                    max_tokens = maxTokens,
                    temperature = 0.4,
                    messages = new[]
                    {
                        new { role = "system", content = $"/no_think\n{systemPrompt}" },
                        new { role = "user", content = question.Trim() }
                    }
                }
                : new
                {
                    model = opts.ModelName,
                    stream = false,
                    think = false,
                    options = new
                    {
                        num_predict = maxTokens,
                        temperature = 0.4
                    },
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = question.Trim() }
                    }
                };

            using var response = await _httpClient.PostAsJsonAsync(
                opts.LocalNlpEndpoint,
                payload,
                timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var rawBody = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var contentText = ExtractContentText(rawBody, isOpenAiFormat);
            if (string.IsNullOrWhiteSpace(contentText))
            {
                return null;
            }

            var cleaned = StripThinkBlocks(contentText).Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or JsonException)
        {
            _logger.LogDebug(ex, "Local NLP conversational reply unavailable.");
            return null;
        }
    }

    private static string StripThinkBlocks(string text)
    {
        var idxEnd = text.IndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (idxEnd >= 0)
        {
            return text[(idxEnd + "</think>".Length)..];
        }

        return text;
    }

    private static string StripCodeFences(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline >= 0)
        {
            trimmed = trimmed[(firstNewline + 1)..];
        }

        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        if (lastFence >= 0)
        {
            trimmed = trimmed[..lastFence];
        }

        return trimmed.Trim();
    }

    private static DateOnly? ParseDateOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateOnly.TryParse(value.Trim(), out var parsed) ? parsed : null;
    }

    private sealed record RawNlpFilter(
        string? Field,
        string? Operator,
        string? Value);

    private sealed record RawNlpQueryPlan(
        string? Module,
        string? Intent,
        List<RawNlpFilter>? Filters,
        string? GroupBy,
        string? SortBy,
        string? SortDirection,
        int? Limit,
        string? Period,
        string? FromDate,
        string? ToDate);
}
