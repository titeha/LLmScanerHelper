using System.Text.RegularExpressions;

namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Статический анализатор способностей шаблона к reasoning (CONTEXT.md §3.8).
  /// Работает на строках — не знает о GGUF, UI и команде сервера.
  ///
  /// Принцип: Jinja не исполняется, поэтому вердикты tri-state с доказательствами.
  /// Ключевые запреты ТЗ:
  /// • <c><think></c> сам по себе НЕ доказывает preserve;
  /// • маркер только в Jinja-комментарии (и в строковом literalе) не считается признаком;
  /// • <see cref="CapabilityState.Unknown"/> НИГДЕ не сводится к <see cref="CapabilityState.No"/>;
  /// • нет харкод по имени семейства модели — только анализ текста шаблона.
  /// </summary>
  public static class ReasoningAnalyzer
  {
    // Сильные маркеры reasoning в исполняемой части.
    private static readonly string[] s_reasoningMarkers =
    {
      "reasoning_content", "enable_thinking", "<think>", "</thinking>",
    };

    // Все маркеры reasoning (в т.ч. effort) — для проверки «маркер был, но в комментарии».
    private static readonly string[] s_reasoningAnyMarkers =
    {
      "reasoning_content", "enable_thinking", "<think>", "</thinking>",
      "reasoning_effort", "reasoning_strength",
    };

    // Четыре переменные из caps_apply_preserve_reasoning (три — инвертированные).
    private static readonly string[] s_preserveVars =
    {
      "preserve_thinking", "clear_thinking", "truncate_history_thinking", "drop_thinking",
    };

    // «Глубже последнего» — повторная вставка для сообщений за пределами последнего запроса.
    private static readonly Regex s_deepPattern =
      new Regex(@"loop\.index0\s*>\s*ns\.last_\w+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Любое упоминание переменной усилия в «сыром» тексте (для проверки «только в комментарии»).
    private static readonly Regex s_anyEffortVar =
      new Regex(@"\b\w*reasoning_(?:effort|strength)\w*\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Анализирует набор именованных шаблонов (все <c>tokenizer.chat_template*</c>).</summary>
    public static ReasoningCapabilities Analyze(IReadOnlyDictionary<string, string> templates)
    {
      var ordered = templates != null
        ? templates.Where(kv => kv.Value != null).ToList()
        : new List<KeyValuePair<string, string>>();

      // Имена шаблонов для evidence (пустое/дублирующееся имя — по индексу).
      var names = new string[ordered.Count];
      var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      for (int i = 0; i < ordered.Count; i++)
      {
        string name = ordered[i].Key;
        if (string.IsNullOrEmpty(name) || !seenNames.Add(name)) name = $"template[{i}]";
        names[i] = name;
      }

      bool hasTemplate = ordered.Any(kv => !string.IsNullOrWhiteSpace(kv.Value));
      if (!hasTemplate)
        return UnknownForEmpty();

      var reasoningVerdicts = new List<CapabilityVerdict>();
      var preserveVerdicts = new List<CapabilityVerdict>();
      var effortVerdicts = new List<CapabilityVerdict>();
      var evidence = new List<EvidenceItem>();
      var supportedEfforts = new List<string>();
      bool anyEffortValues = false;

      for (int i = 0; i < ordered.Count; i++)
      {
        string name = names[i];
        string raw = ordered[i].Value!;
        string code = JinjaText.StripComments(raw);

        var r = AnalyzeReasoning(code, raw, name);
        var p = AnalyzePreserve(code, name);
        var e = AnalyzeEffort(raw, code, name);

        reasoningVerdicts.Add(r);
        preserveVerdicts.Add(p);
        effortVerdicts.Add(e);

        evidence.AddRange(r.Evidence);
        evidence.AddRange(p.Evidence);
        evidence.AddRange(e.Evidence);

        var parsed = ReasoningEffortParser.Analyze(raw);
        if (parsed.ReferencesEffort && parsed.Values.Count > 0)
        {
          anyEffortValues = true;
          supportedEfforts.AddRange(parsed.Values);
        }
      }

      CapabilityVerdict reasoning = Combine(reasoningVerdicts);
      CapabilityVerdict preserve = Combine(preserveVerdicts);
      CapabilityVerdict effort = Combine(effortVerdicts);
      ConfidenceLevel confidence = MinConfidence(reasoning, preserve, effort);

      IReadOnlyList<string> efforts = anyEffortValues
        ? ReasoningEffortParser.OrderDistinct(supportedEfforts)
        : Array.Empty<string>();

      var templateNames = ordered.Select(kv => kv.Key).ToArray();
      return new ReasoningCapabilities(
        reasoning, preserve, effort, efforts, evidence, confidence, templateNames);
    }

    /// <summary>Анализирует единственный шаблон (удобно для точечных тестов).</summary>
    public static ReasoningCapabilities Analyze(string singleTemplate) =>
      Analyze(new Dictionary<string, string> { ["template"] = singleTemplate ?? "" });

    // ============================ Отдельные способности ============================

    private static CapabilityVerdict AnalyzeReasoning(string code, string raw, string name)
    {
      // Затираем строки: «reasoning_content» в тексте ошибки/вывода не считается маркером.
      string codeClean = JinjaText.BlankStringLiterals(code);

      var found = new List<EvidenceItem>();
      foreach (var m in s_reasoningMarkers)
        if (FindVar(codeClean, m))
          found.Add(new EvidenceItem(m, name));

      if (found.Count > 0)
        return new CapabilityVerdict(CapabilityState.Yes, found, ConfidenceLevel.High);

      // Слабый признак: effort-переменная реально прочитана в коде → reasoning всё равно да.
      if (FindVar(codeClean, "reasoning_effort") || FindVar(codeClean, "reasoning_strength"))
        return new CapabilityVerdict(
          CapabilityState.Yes,
          new[] { new EvidenceItem("reasoning_effort", name) },
          ConfidenceLevel.Medium);

      // Маркер был, но только в комментарии → честный Unknown, не No.
      if (s_reasoningAnyMarkers.Any(m => FindVar(raw, m) && !FindVar(code, m)))
        return new CapabilityVerdict(
          CapabilityState.Unknown,
          new[] { new EvidenceItem("reasoning-marker", $"только в комментарии ({name})") },
          ConfidenceLevel.Low);

      return new CapabilityVerdict(
        CapabilityState.No,
        new[] { new EvidenceItem("(no reasoning marker)", name) },
        ConfidenceLevel.Medium);
    }

    private static CapabilityVerdict AnalyzePreserve(string code, string name)
    {
      // Строки стираем: preserve_thinning внутри raise_exception(...) не считается маркером.
      string codeClean = JinjaText.BlankStringLiterals(code);
      bool hasDeep = s_deepPattern.IsMatch(codeClean);
      string? preserveVarFound = s_preserveVars.FirstOrDefault(m => FindVar(codeClean, m));

      // Сильный признак: preserve-переменная участвует в условии «глубже последнего» →
      // reasoning реально вставляется в глубину истории (Ornith-35B, GLM-4.7, Qwen3.8).
      if (preserveVarFound != null && hasDeep)
        return new CapabilityVerdict(
          CapabilityState.Yes,
          new[]
          {
            new EvidenceItem(preserveVarFound, name),
            new EvidenceItem("loop.index0 > ns.last_*", name),
          },
          ConfidenceLevel.High);

      // Узнаваемый паттерн « последнего кадра » без preserve-переменной (напр. Ornith-1.5-9B):
      // reasoning выводится только для сообщений после последнего запроса → не сохраняется.
      if (hasDeep && preserveVarFound == null)
        return new CapabilityVerdict(
          CapabilityState.No,
          new[] { new EvidenceItem("loop.index0 > ns.last_* без preserve-переменной", name) },
          ConfidenceLevel.High);

      // Иначе характер повторной вставки не распознан → честный Unknown (не No).
      // Покрыто: gpt-oss-20b (нет reasoning_content и preserve-механики), а также случаи,
      // когда preserve-переменная есть, но «глубже последнего » не ищется.
      return new CapabilityVerdict(
        CapabilityState.Unknown,
        preserveVarFound != null
          ? new[] { new EvidenceItem($"{preserveVarFound}: логика истории не распознана", name) }
          : new[] { new EvidenceItem("механика сохранения reasoning не распознана", name) },
        ConfidenceLevel.Low);
    }

    private static CapabilityVerdict AnalyzeEffort(string raw, string code, string name)
    {
      // Исполняемая часть (строки затерты): любая прочитая переменная усилия = Yes.
      string codeClean = JinjaText.BlankStringLiterals(code);
      bool references = FindVar(codeClean, "reasoning_effort") || FindVar(codeClean, "reasoning_strength");
      if (references)
      {
        var parsed = ReasoningEffortParser.Analyze(raw);
        return new CapabilityVerdict(
          CapabilityState.Yes,
          parsed.Values.Count > 0
            ? new[] { new EvidenceItem("reasoning_effort", name) }
            : new[] { new EvidenceItem("reasoning_effort (список не определён)", name) },
          ConfidenceLevel.High);
      }

      // Переменная была, но только в комментарии (в code её уже нет) → Unknown.
      if (s_anyEffortVar.IsMatch(raw) && !s_anyEffortVar.IsMatch(code))
        return new CapabilityVerdict(
          CapabilityState.Unknown,
          new[] { new EvidenceItem("reasoning_effort (только в комментарии)", name) },
          ConfidenceLevel.Low);

      return new CapabilityVerdict(
        CapabilityState.No,
        new[] { new EvidenceItem("(no reasoning_effort)", name) },
        ConfidenceLevel.Medium);
    }

    // ============================ Комбинация по шабнам ============================

    private static CapabilityVerdict Combine(IReadOnlyList<CapabilityVerdict> verdicts)
    {
      var yes = verdicts.Where(v => v.State == CapabilityState.Yes).ToList();
      if (yes.Count > 0)
      {
        // Доказательства — из всех «Yes» шаблонов.
        return new CapabilityVerdict(
          CapabilityState.Yes,
          yes.SelectMany(v => v.Evidence).ToArray(),
          yes.Min(v => v.Confidence));
      }

      bool anyUnknown = verdicts.Any(v => v.State == CapabilityState.Unknown);
      if (anyUnknown)
      {
        // Ничего не Yes: Unknown, если хоть один Unknown, иначе No.
        var unknowns = verdicts.Where(v => v.State == CapabilityState.Unknown).ToList();
        return new CapabilityVerdict(
          CapabilityState.Unknown,
          unknowns.SelectMany(v => v.Evidence).ToArray(),
          unknowns.Min(v => v.Confidence));
      }

      // Все No.
      var allNo = verdicts.Where(v => v.State == CapabilityState.No).ToList();
      return new CapabilityVerdict(
        CapabilityState.No,
        allNo.SelectMany(v => v.Evidence).ToArray(),
        allNo.Min(v => v.Confidence));
    }

    private static ConfidenceLevel MinConfidence(
      CapabilityVerdict a, CapabilityVerdict b, CapabilityVerdict c) =>
      new[] { a.Confidence, b.Confidence, c.Confidence }.Min();

    private static ReasoningCapabilities UnknownForEmpty()
    {
      var evidence = new[]
      {
        new EvidenceItem("(no chat template)", "tokenizer.chat_template*"),
      };
      return new ReasoningCapabilities(
        new CapabilityVerdict(CapabilityState.Unknown, evidence, ConfidenceLevel.Low),
        new CapabilityVerdict(CapabilityState.Unknown, evidence, ConfidenceLevel.Low),
        new CapabilityVerdict(CapabilityState.Unknown, evidence, ConfidenceLevel.Low),
        Array.Empty<string>(),
        evidence,
        ConfidenceLevel.Low,
        Array.Empty<string>());
    }

    private static bool FindVar(string text, string variable) =>
      Regex.IsMatch(text, @"\b" + Regex.Escape(variable) + @"\b", RegexOptions.IgnoreCase);
  }
}
