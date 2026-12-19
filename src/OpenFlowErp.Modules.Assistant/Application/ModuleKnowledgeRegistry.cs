using OpenFlowErp.Core.AI;

namespace OpenFlowErp.Modules.Assistant.Application;

public sealed class ModuleKnowledgeRegistry
{
    private readonly IReadOnlyList<IAiModuleMetadataProvider> _metadataProviders;
    private readonly IReadOnlyList<IModuleQueryHandler> _queryHandlers;

    public ModuleKnowledgeRegistry(
        IEnumerable<IAiModuleMetadataProvider> metadataProviders,
        IEnumerable<IModuleQueryHandler> queryHandlers)
    {
        ArgumentNullException.ThrowIfNull(metadataProviders);
        ArgumentNullException.ThrowIfNull(queryHandlers);

        _metadataProviders = metadataProviders.ToList();
        _queryHandlers = queryHandlers.ToList();
    }

    public IReadOnlyList<ModuleMetadata> GetEnabledModules()
    {
        return _metadataProviders
            .Select(provider => provider.GetMetadata())
            .Where(metadata => metadata.IsEnabled)
            .OrderBy(metadata => metadata.ModuleName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IModuleQueryHandler? GetHandler(string moduleId, string intent)
    {
        if (string.IsNullOrWhiteSpace(moduleId) || string.IsNullOrWhiteSpace(intent))
        {
            return null;
        }

        return _queryHandlers.FirstOrDefault(handler =>
            string.Equals(handler.ModuleId, moduleId, StringComparison.OrdinalIgnoreCase) &&
            handler.CanHandle(intent));
    }

    public IReadOnlyList<ModuleMetadata> SelectRelevantModules(
        string question,
        IReadOnlyList<ModuleMetadata> enabledModules,
        int maxModules = 3)
    {
        ArgumentNullException.ThrowIfNull(enabledModules);

        if (enabledModules.Count == 0 || maxModules <= 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(question))
        {
            return enabledModules.Take(maxModules).ToList();
        }

        var normalizedQuestion = question.ToLowerInvariant();
        var tokens = normalizedQuestion
            .Split([' ', '\t', '\r', '\n', ',', '.', '?', '!', ':', ';', '-', '_', '/', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var scored = enabledModules
            .Select(module => (Module: module, Score: ScoreModuleRelevance(normalizedQuestion, tokens, module)))
            .Where(entry => entry.Score > 0)
            .OrderByDescending(entry => entry.Score)
            .ThenBy(entry => entry.Module.ModuleName, StringComparer.OrdinalIgnoreCase)
            .Take(maxModules)
            .Select(entry => entry.Module)
            .ToList();

        if (scored.Count > 0)
        {
            return scored;
        }

        return enabledModules.Take(maxModules).ToList();
    }

    private static int ScoreModuleRelevance(
        string normalizedQuestion,
        HashSet<string> tokens,
        ModuleMetadata module)
    {
        var score = 0;

        if (normalizedQuestion.Contains(module.ModuleId, StringComparison.OrdinalIgnoreCase) ||
            normalizedQuestion.Contains(module.ModuleName, StringComparison.OrdinalIgnoreCase))
        {
            score += 5;
        }

        foreach (var term in module.BusinessTerms)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                continue;
            }

            if (normalizedQuestion.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                score += 3;
            }
        }

        foreach (var entity in module.Entities)
        {
            if (!string.IsNullOrWhiteSpace(entity.Name) &&
                normalizedQuestion.Contains(entity.Name, StringComparison.OrdinalIgnoreCase))
            {
                score += 2;
            }
        }

        foreach (var intent in module.SupportedIntents)
        {
            foreach (var synonym in intent.Synonyms)
            {
                if (string.IsNullOrWhiteSpace(synonym))
                {
                    continue;
                }

                if (normalizedQuestion.Contains(synonym, StringComparison.OrdinalIgnoreCase))
                {
                    score += 4;
                }
                else
                {
                    var synonymTokens = synonym.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    score += synonymTokens.Count(t => tokens.Contains(t));
                }
            }
        }

        return score;
    }
}
