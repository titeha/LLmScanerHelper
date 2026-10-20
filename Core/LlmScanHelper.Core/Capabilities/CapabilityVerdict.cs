namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Tri-state вердикт способности модели/шаблона.
  ///
  /// Источник истины по семантике —instrumentированное выполнение Jinja в
  /// common/jinja/caps.cpp (llama.cpp): C# Jinja не исполняет, поэтому любой
  /// статический анализ — приближение. Отсюда три состояния, а не bool:
  /// <see cref="Yes"/> — маркер найден в исполняемой части шаблона;
  /// <see cref="No"/> — шаблон есть, но маркера точно нет;
  /// <see cref="Unknown"/> — шаблона нет (сервер подберёт встроенный) или характер
  /// поведения не распознан. <see cref="Unknown"/> НИГДЕ не сводится к <see cref="No"/>.
  /// </summary>
  public enum CapabilityState
  {
    /// <summary>Шаблон нет или поведение не распознано — сервер подберёт по семейству.</summary>
    Unknown = 0,

    /// <summary>Шаблон есть, но нужного маркера в нём точно нет.</summary>
    No = 1,

    /// <summary>Маркер найден в исполняемой части шаблона.</summary>
    Yes = 2,
  }

  /// <summary>Уверенность вердикта. Используется UI для оценки «можно доверять».</summary>
  public enum ConfidenceLevel
  {
    Low = 0,
    Medium = 1,
    High = 2,
  }

  /// <summary>
  /// Один найденный маркер с указанием места: <see cref="Marker"/> — имя переменной/фрагмента
  /// (напр. <c>reasoning_content</c>, <c>loop.index0 &gt; ns.last_query_index</c>),
  /// <see cref="Location"/> — где именно найден (имя шаблона или контекст, напр. «if-условие»).
  /// </summary>
  public readonly record struct EvidenceItem(string Marker, string Location);

  /// <summary>
  /// Вердикт одной способности: состояние, объяснимые доказательства и уверенность.
  /// Вердикт без <see cref="Evidence"/> запрещён ТЗ — UI обязан объяснить «почему».
  /// </summary>
  public sealed class CapabilityVerdict
  {
    /// <summary>Tri-state вердикт способности.</summary>
    public CapabilityState State { get; }

    /// <summary>Найденные маркеры с указанием места. Для <see cref="CapabilityState.Unknown"/>
    /// может быть пустым (например, «шаблона нет») — это честный Unknown, а не скрытый No.</summary>
    public IReadOnlyList<EvidenceItem> Evidence { get; }

    /// <summary>Уверенность вердикта.</summary>
    public ConfidenceLevel Confidence { get; }

    /// <summary>Создаёт вердикт. Для <see cref="CapabilityState.Yes"/> и <see cref="CapabilityState.No"/>
    /// <paramref name="evidence"/> должен быть непустым (ТЗ).</summary>
    public CapabilityVerdict(
      CapabilityState state,
      IReadOnlyList<EvidenceItem> evidence,
      ConfidenceLevel confidence)
    {
      State = state;
      Evidence = evidence ?? Array.Empty<EvidenceItem>();
      Confidence = confidence;
    }

    /// <summary>Фабрика для явного маркера с местом.</summary>
    public static CapabilityVerdict Of(
      CapabilityState state,
      string marker,
      string location,
      ConfidenceLevel confidence) =>
      new(state, new[] { new EvidenceItem(marker, location) }, confidence);

    /// <inheritdoc/>
    public override string ToString() =>
      $"{State} ({Confidence})[{string.Join("; ", Evidence.Select(e => e.Marker))}]";
  }
}
