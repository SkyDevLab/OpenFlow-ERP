using System.Diagnostics;
using System.Reflection;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Infrastructure.Security;

namespace OpenFlowErp.Modules.Assistant.Application;

public sealed record AssistantCapabilitiesModule(
    string ModuleId,
    string ModuleName,
    string Description,
    IReadOnlyList<AssistantCapabilitiesIntent> SupportedIntents,
    bool IsEnabled = true);

public sealed record AssistantCapabilitiesIntent(
    string IntentId,
    string Description,
    IReadOnlyList<string> ExampleQuestions,
    IReadOnlyList<string> AllowedFilters,
    IReadOnlyList<string> AllowedGroupByFields);

public sealed record AssistantCapabilitiesResponse(
    bool Enabled,
    string DefaultMode,
    string ModelName,
    string LocalNlpFormat,
    IReadOnlyList<AssistantCapabilitiesModule> Modules,
    int EnabledModulesCount = 0,
    bool LocalModelAvailable = false,
    string LocalModelStatus = "Offline");

public sealed class AssistantOrchestrator
{
    private readonly ModuleKnowledgeRegistry _registry;
    private readonly RuleBasedQueryProvider _ruleBasedProvider;
    private readonly LocalNlpQueryProvider _localNlpProvider;
    private readonly QueryPlanValidator _validator;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptions<AssistantOptions> _options;
    private readonly ILogger<AssistantOrchestrator> _logger;

    public AssistantOrchestrator(
        ModuleKnowledgeRegistry registry,
        RuleBasedQueryProvider ruleBasedProvider,
        LocalNlpQueryProvider localNlpProvider,
        QueryPlanValidator validator,
        IPermissionChecker permissionChecker,
        IServiceProvider serviceProvider,
        IOptions<AssistantOptions> options,
        ILogger<AssistantOrchestrator> logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(ruleBasedProvider);
        ArgumentNullException.ThrowIfNull(localNlpProvider);
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(permissionChecker);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _registry = registry;
        _ruleBasedProvider = ruleBasedProvider;
        _localNlpProvider = localNlpProvider;
        _validator = validator;
        _permissionChecker = permissionChecker;
        _serviceProvider = serviceProvider;
        _options = options;
        _logger = logger;
    }

    public async Task<AssistantCapabilitiesResponse> GetCapabilitiesAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var opts = _options.Value;
        var enabledModules = _registry.GetEnabledModules();
        var userPermissions = await ResolveUserPermissionsAsync(user, enabledModules, cancellationToken)
            .ConfigureAwait(false);

        var modules = enabledModules
            .Select(m => new AssistantCapabilitiesModule(
                m.ModuleId,
                m.ModuleName,
                m.Description,
                m.SupportedIntents
                    .Where(i => string.IsNullOrWhiteSpace(i.RequiredPermission) ||
                                userPermissions.Contains(i.RequiredPermission))
                    .Select(i => new AssistantCapabilitiesIntent(
                        i.IntentId,
                        i.Description,
                        i.ExampleQuestions,
                        i.AllowedFilters,
                        i.AllowedGroupByFields))
                    .ToList()))
            .Where(m => m.SupportedIntents.Count > 0)
            .ToList();

        var localConfigured = !string.IsNullOrWhiteSpace(opts.LocalNlpEndpoint);

        return new AssistantCapabilitiesResponse(
            Enabled: opts.Enabled,
            DefaultMode: NormalizeMode(opts.DefaultMode),
            ModelName: opts.ModelName,
            LocalNlpFormat: opts.LocalNlpFormat,
            Modules: modules,
            EnabledModulesCount: enabledModules.Count,
            LocalModelAvailable: localConfigured,
            LocalModelStatus: localConfigured ? $"Local NLP ({opts.ModelName})" : "Lite Mode Only");
    }

    public async Task<AiResponse> AskAsync(
        string question,
        string? requestedMode,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var stopwatch = Stopwatch.StartNew();
        var opts = _options.Value;
        var activeMode = NormalizeMode(string.IsNullOrWhiteSpace(requestedMode) ? opts.DefaultMode : requestedMode);

        if (!opts.Enabled)
        {
            return FailureResponse(
                activeMode,
                "Orchestrator",
                "AI Assistant is currently disabled.",
                stopwatch.ElapsedMilliseconds);
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            return FailureResponse(
                activeMode,
                "Orchestrator",
                "Please enter a question to query the assistant.",
                stopwatch.ElapsedMilliseconds);
        }

        var trimmedQuestion = question.Trim();
        var context = await BuildContextAsync(user, opts, cancellationToken).ConfigureAwait(false);

        // Always run fast deterministic Lite provider first
        var liteResult = await _ruleBasedProvider
            .UnderstandAsync(trimmedQuestion, context, cancellationToken)
            .ConfigureAwait(false);

        QueryUnderstandingResult selectedResult;
        string? warning = null;

        if (string.Equals(activeMode, "Lite", StringComparison.OrdinalIgnoreCase))
        {
            selectedResult = liteResult;
        }
        else if (string.Equals(activeMode, "Smart", StringComparison.OrdinalIgnoreCase))
        {
            var smartResult = await _localNlpProvider
                .UnderstandAsync(trimmedQuestion, context, cancellationToken)
                .ConfigureAwait(false);

            if (smartResult.IsUnderstood && smartResult.Plan is not null)
            {
                selectedResult = smartResult;
            }
            else if (liteResult.IsUnderstood && liteResult.Plan is not null)
            {
                selectedResult = liteResult;
                warning = "Local NLP was unavailable or could not parse the query; fell back to Lite Mode.";
            }
            else
            {
                selectedResult = !string.IsNullOrWhiteSpace(liteResult.UnsupportedReason)
                    ? liteResult
                    : smartResult;
            }
        }
        else // Hybrid
        {
            if (liteResult.IsUnderstood &&
                liteResult.Plan is not null &&
                liteResult.Confidence >= opts.LiteConfidenceThreshold)
            {
                selectedResult = liteResult;
            }
            else if (!string.IsNullOrWhiteSpace(liteResult.UnsupportedReason))
            {
                selectedResult = liteResult;
            }
            else
            {
                var smartResult = await _localNlpProvider
                    .UnderstandAsync(trimmedQuestion, context, cancellationToken)
                    .ConfigureAwait(false);

                if (smartResult.IsUnderstood && smartResult.Plan is not null)
                {
                    selectedResult = smartResult;
                }
                else if (liteResult.IsUnderstood && liteResult.Plan is not null)
                {
                    selectedResult = liteResult;
                    warning = "Local NLP was unavailable or uncertain; fell back to Lite Mode.";
                }
                else
                {
                    selectedResult = liteResult;
                }
            }
        }

        if (!selectedResult.IsUnderstood || selectedResult.Plan is null)
        {
            if (string.IsNullOrWhiteSpace(selectedResult.UnsupportedReason) &&
                !QueryPlanValidator.ContainsForbiddenSql(trimmedQuestion))
            {
                string? freeReply = null;
                var freeProvider = "RuleBased (FreeChat)";

                if (!string.Equals(activeMode, "Lite", StringComparison.OrdinalIgnoreCase))
                {
                    freeReply = await _localNlpProvider
                        .GenerateConversationalReplyAsync(trimmedQuestion, context, cancellationToken)
                        .ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(freeReply))
                    {
                        freeProvider = $"{_localNlpProvider.ProviderName} (FreeChat)";
                    }
                }

                freeReply ??= BuildConversationalFallback(trimmedQuestion, context);
                if (!string.IsNullOrWhiteSpace(freeReply))
                {
                    return new AiResponse(
                        Success: true,
                        Mode: activeMode,
                        Provider: freeProvider,
                        Confidence: 0.5,
                        ModuleId: null,
                        IntentId: "general_chat",
                        Data: new AiResponseData(AiResponseType.Text, freeReply),
                        ElapsedMs: stopwatch.ElapsedMilliseconds,
                        Warning: warning);
                }
            }

            var message = selectedResult.UnsupportedReason
                ?? selectedResult.ClarificationMessage
                ?? "Could not understand the question. Please rephrase or be more specific.";

            return FailureResponse(
                activeMode,
                selectedResult.ProviderName,
                message,
                stopwatch.ElapsedMilliseconds,
                confidence: selectedResult.Confidence,
                warning: warning);
        }

        var validation = _validator.Validate(selectedResult.Plan, context);
        if (!validation.IsValid &&
            !string.Equals(selectedResult.ProviderName, _ruleBasedProvider.ProviderName, StringComparison.OrdinalIgnoreCase) &&
            liteResult.IsUnderstood &&
            liteResult.Plan is not null)
        {
            var liteValidation = _validator.Validate(liteResult.Plan, context);
            if (liteValidation.IsValid)
            {
                selectedResult = liteResult;
                validation = liteValidation;
                warning ??= "Local NLP plan was outside module constraints; fell back to Lite Mode.";
            }
        }

        if (!validation.IsValid || validation.SanitizedPlan is null || validation.IntentMetadata is null || validation.Handler is null)
        {
            return FailureResponse(
                activeMode,
                selectedResult.ProviderName,
                validation.ErrorMessage ?? "The generated query plan is not valid.",
                stopwatch.ElapsedMilliseconds,
                confidence: selectedResult.Confidence,
                moduleId: selectedResult.Plan.Module,
                intentId: selectedResult.Plan.Intent,
                warning: warning);
        }

        var requiredPermission = validation.IntentMetadata.RequiredPermission;
        if (!string.IsNullOrWhiteSpace(requiredPermission))
        {
            var hasPermission = await _permissionChecker
                .HasPermissionAsync(user, requiredPermission, cancellationToken)
                .ConfigureAwait(false);

            if (!hasPermission)
            {
                return FailureResponse(
                    activeMode,
                    selectedResult.ProviderName,
                    $"You do not have permission ({requiredPermission}) to access this information.",
                    stopwatch.ElapsedMilliseconds,
                    confidence: selectedResult.Confidence,
                    moduleId: validation.SanitizedPlan.Module,
                    intentId: validation.SanitizedPlan.Intent,
                    warning: warning);
            }
        }

        try
        {
            using var queryCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var queryTimeout = Math.Clamp(opts.QueryTimeoutSeconds, 1, 60);
            queryCts.CancelAfter(TimeSpan.FromSeconds(queryTimeout));

            var data = await validation.Handler
                .ExecuteAsync(validation.SanitizedPlan, context, queryCts.Token)
                .ConfigureAwait(false);

            stopwatch.Stop();

            return new AiResponse(
                Success: true,
                Mode: activeMode,
                Provider: selectedResult.ProviderName,
                Confidence: selectedResult.Confidence,
                ModuleId: validation.SanitizedPlan.Module,
                IntentId: validation.SanitizedPlan.Intent,
                Data: data,
                ElapsedMs: stopwatch.ElapsedMilliseconds,
                Warning: warning);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Query handler {Module}.{Intent} timed out after {TimeoutSeconds}s.",
                validation.SanitizedPlan.Module,
                validation.SanitizedPlan.Intent,
                opts.QueryTimeoutSeconds);

            return FailureResponse(
                activeMode,
                selectedResult.ProviderName,
                "The query timed out before completing. Please try a narrower question.",
                stopwatch.ElapsedMilliseconds,
                confidence: selectedResult.Confidence,
                moduleId: validation.SanitizedPlan.Module,
                intentId: validation.SanitizedPlan.Intent,
                warning: warning);
        }
    }

    private async Task<AssistantContext> BuildContextAsync(
        ClaimsPrincipal user,
        AssistantOptions opts,
        CancellationToken cancellationToken)
    {
        var enabledModules = _registry.GetEnabledModules();
        var userPermissions = await ResolveUserPermissionsAsync(user, enabledModules, cancellationToken)
            .ConfigureAwait(false);
        var currencyCode = await ResolveCurrencyCodeAsync(cancellationToken).ConfigureAwait(false);

        var userIdRaw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        Guid? userId = Guid.TryParse(userIdRaw, out var parsedId) ? parsedId : null;
        var userEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email");

        return new AssistantContext(
            UserId: userId,
            UserEmail: userEmail,
            UserPermissions: userPermissions,
            EnabledModules: enabledModules,
            TodayUtc: DateOnly.FromDateTime(DateTime.UtcNow),
            CurrencyCode: currencyCode,
            MaxRows: Math.Max(1, opts.MaxRows));
    }

    private async Task<HashSet<string>> ResolveUserPermissionsAsync(
        ClaimsPrincipal user,
        IReadOnlyList<ModuleMetadata> enabledModules,
        CancellationToken cancellationToken)
    {
        var distinctPermissions = enabledModules
            .SelectMany(m => m.SupportedIntents)
            .Select(i => i.RequiredPermission)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var permission in distinctPermissions)
        {
            if (await _permissionChecker.HasPermissionAsync(user, permission, cancellationToken).ConfigureAwait(false))
            {
                granted.Add(permission);
            }
        }

        return granted;
    }

    private async Task<string> ResolveCurrencyCodeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var orgServiceType = Type.GetType(
                "OpenFlowErp.Modules.Organization.Contracts.IOrganizationQueryService, OpenFlowErp.Modules.Organization.Contracts",
                throwOnError: false);

            if (orgServiceType is null)
            {
                return "USD";
            }

            var orgService = _serviceProvider.GetService(orgServiceType);
            if (orgService is null)
            {
                return "USD";
            }

            var method = orgServiceType.GetMethod(
                "GetCompanySettingsAsync",
                BindingFlags.Public | BindingFlags.Instance,
                [typeof(CancellationToken)]);

            if (method is null)
            {
                return "USD";
            }

            if (method.Invoke(orgService, [cancellationToken]) is not Task task)
            {
                return "USD";
            }

            await task.ConfigureAwait(false);

            var resultProp = task.GetType().GetProperty("Result");
            var settings = resultProp?.GetValue(task);
            if (settings is null)
            {
                return "USD";
            }

            var currencyProp = settings.GetType().GetProperty("BaseCurrencyCode");
            var currency = currencyProp?.GetValue(settings) as string;

            return string.IsNullOrWhiteSpace(currency) ? "USD" : currency.Trim();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Could not resolve company base currency; defaulting to USD.");
            return "USD";
        }
    }

    private static string NormalizeMode(string? mode)
    {
        if (string.Equals(mode, "Lite", StringComparison.OrdinalIgnoreCase))
        {
            return "Lite";
        }

        if (string.Equals(mode, "Smart", StringComparison.OrdinalIgnoreCase))
        {
            return "Smart";
        }

        return "Hybrid";
    }

    private static string? BuildConversationalFallback(string question, AssistantContext context)
    {
        var lower = question.Trim().ToLowerInvariant();
        var modules = string.Join(", ", context.EnabledModules.Select(m => m.ModuleName));

        if (lower is "hi" or "hii" or "hiii" or "hello" or "hey" or "good morning" or "good afternoon" or "good evening")
        {
            return $"Hi! I'm the OpenFlow ERP Assistant. I can help you query live data across {modules}. What would you like to check today?";
        }

        if (lower.Contains("thank", StringComparison.Ordinal))
        {
            return "You're welcome! Let me know anytime you need insights on inventory, sales, purchasing, or accounting.";
        }

        if (lower.Contains("who are you", StringComparison.Ordinal) ||
            lower.Contains("what can you do", StringComparison.Ordinal) ||
            lower == "help")
        {
            return $"I'm the OpenFlow ERP Assistant with access to {modules}. Ask me about stock value, low stock, top products, receivables, payables, cash balance, or trial balance.";
        }

        return null;
    }

    private static AiResponse FailureResponse(
        string mode,
        string provider,
        string summary,
        long elapsedMs,
        double confidence = 0.0,
        string? moduleId = null,
        string? intentId = null,
        string? warning = null) =>
        new(
            Success: false,
            Mode: mode,
            Provider: provider,
            Confidence: confidence,
            ModuleId: moduleId,
            IntentId: intentId,
            Data: new AiResponseData(AiResponseType.Text, summary),
            ElapsedMs: elapsedMs,
            Warning: warning);
}
