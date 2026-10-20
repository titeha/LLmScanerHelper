using LlmScanHelper.Capabilities;

namespace LlmScanHelper.Models.Gguf
{
  /// <summary>Результат анализа способностей модели по метаданным GGUF (S4-анализаторы).</summary>
  internal sealed class ModelCapabilityResult
  {
    public ReasoningCapabilities Reasoning { get; }
    public ToolSupportResult Tools { get; }
    public bool HasChatTemplate { get; }

    public ModelCapabilityResult(ReasoningCapabilities reasoning, ToolSupportResult tools, bool hasChatTemplate)
    {
      Reasoning = reasoning;
      Tools = tools;
      HasChatTemplate = hasChatTemplate;
    }
  }

  /// <summary>
  /// Подключает анализаторы S4 (<see cref="ReasoningAnalyzer"/>, <see cref="ToolSupportAnalyzer"/>)
  /// к метаданным GGUF: все ключи <c>tokenizer.chat_template*</c> и спец-токены словаря.
  /// Работает на строках из <see cref="GgufMetadata"/>, не знает про UI и не читает tensor payload.
  /// </summary>
  internal static class ModelCapabilityAnalyzer
  {
    public static ModelCapabilityResult Analyze(GgufMetadata meta)
    {
      // Все ключи tokenizer.chat_template* (не только точное имя) — через GgufMetadata.
      var templates = meta.GetStringsByPrefix("tokenizer.chat_template");

      var templatesDict = new Dictionary<string, string>(StringComparer.Ordinal);
      foreach (var kv in templates)
        templatesDict[kv.Key] = kv.Value;

      var templateValues = templates.Select(kv => kv.Value).ToList();
      var specialTokens = meta.GetStringArray("tokenizer.ggml.tokens");

      var reasoning = ReasoningAnalyzer.Analyze(templatesDict);
      var tools = ToolSupportAnalyzer.Analyze(templateValues, specialTokens);
      bool hasTemplate = templateValues.Any(v => !string.IsNullOrEmpty(v));

      return new ModelCapabilityResult(reasoning, tools, hasTemplate);
    }
  }
}
