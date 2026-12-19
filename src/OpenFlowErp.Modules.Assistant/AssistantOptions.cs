namespace OpenFlowErp.Modules.Assistant;

public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";

    public bool Enabled { get; set; } = true;

    public string DefaultMode { get; set; } = "Hybrid";

    public double LiteConfidenceThreshold { get; set; } = 0.65;

    public string LocalNlpEndpoint { get; set; } = "http://localhost:11434/api/chat";

    public string LocalNlpFormat { get; set; } = "Ollama";

    public string ModelName { get; set; } = "qwen3:0.6b";

    public string ModelPath { get; set; } = @"C:\Users\suraj\Downloads\Qwen3-0.6B-Q4_K_M.gguf";

    public int RequestTimeoutSeconds { get; set; } = 15;

    public int MaxOutputTokens { get; set; } = 256;

    public int QueryTimeoutSeconds { get; set; } = 10;

    public int MaxRows { get; set; } = 25;
}
