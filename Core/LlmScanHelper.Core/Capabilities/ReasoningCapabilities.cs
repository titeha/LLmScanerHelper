namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Разделённая модель способностей шаблона к reasoning (заменяет старый bool
  /// <c>GgufInfo.HasReasoning</c>). Каждая способность — tri-state
  /// (<see cref="CapabilityVerdict"/>) с доказательствами и уверенностью:
  /// <see cref="SupportsReasoning"/> — модель генерирует trace рассуждений;
  /// <see cref="SupportsPreserveReasoning"/> — сохраняет его во всей истории, а не только в последнем assistant-сообщении;
  /// <see cref="SupportsReasoningEffort/> — читает переменную усилия (<c>reasoning_effort</c>/<c>reasoning_strength</c>).
  ///
  /// Модель работает на строках: ни GGUF, ни UI, ни сети. Семантика — по
  /// common/jinja/caps.cpp (llama.cpp), где способности определяются instrumentированным
  /// выполнением Jinja, поэтому статический анализ даёт tri-state, а не guarantees.
  /// </summary>
  public sealed class ReasoningCapabilities
  {
    /// <summary>Модель генерирует trace рассуждений (thinking).</summary>
    public CapabilityVerdict SupportsReasoning { get; }

    /// <summary>Сохранил reasoning во всей истории, а не только в последнем сообщении.</summary>
    public CapabilityVerdict SupportsPreserveReasoning { get; }

    /// <summary>Читает переменную усилия (reasoning_effort / reasoning_strength).</summary>
    public CapabilityVerdict SupportsReasoningEffort { get; }

    /// <summary>
    /// Упорядоченный список допустимых значений усилия, извлечённый из шаблона.
    /// Пуст при <see cref="SupportsReasoningEffort.State == Yes"/>, если точный список
    /// определить нельзя (напр. gpt-oss-20b) — это НЕ «effort не поддерживается».
    /// </summary>
    public IReadOnlyList<string> SupportedEfforts { get; }

    /// <summary>Объединённые доказательства по всем способностям (для UI).</summary>
    public IReadOnlyList<EvidenceItem> Evidence { get; }

    /// <summary>Общая уверенность = минимальная из трёх способностей.</summary>
    public ConfidenceLevel Confidence { get; }

    /// <summary>Имена <c>tokenizer.chat_template*</c>, из которых собран вывод (порядок входа).</summary>
    public IReadOnlyList<string> Templates { get; }

    public ReasoningCapabilities(
      CapabilityVerdict supportsReasoning,
      CapabilityVerdict supportsPreserveReasoning,
      CapabilityVerdict supportsReasoningEffort,
      IReadOnlyList<string> supportedEfforts,
      IReadOnlyList<EvidenceItem> evidence,
      ConfidenceLevel confidence,
      IReadOnlyList<string> templates)
    {
      SupportsReasoning = supportsReasoning;
      SupportsPreserveReasoning = supportsPreserveReasoning;
      SupportsReasoningEffort = supportsReasoningEffort;
      SupportedEfforts = supportedEfforts ?? Array.Empty<string>();
      Evidence = evidence ?? Array.Empty<EvidenceItem>();
      Confidence = confidence;
      Templates = templates ?? Array.Empty<string>();
    }

    /// <inheritdoc/>
    public override string ToString() =>
      $"reasoning={SupportsReasoning.State} preserve={SupportsPreserveReasoning.State} " +
      $"effort={SupportsReasoningEffort.State} efforts=[{string.Join(", ", SupportedEfforts)}]";
  }
}
