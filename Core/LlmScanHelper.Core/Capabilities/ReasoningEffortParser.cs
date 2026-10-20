using System.Text.RegularExpressions;

namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Результат разбора допустимых значений усилия.
  /// <see cref="ReferencesEffort"/> — переменная усилия реально прочитана в шаблоне
  /// (признак <c>SupportsReasoningEffort = Yes</c>);
  /// <see cref="Values"/> — явный список значений (может быть пустым, если точный список
  /// нельзя определить — напр. gpt-oss-20b; это НЕ «не поддерживается»).
  /// </summary>
  public sealed class SupportedEffortsResult
  {
    public bool ReferencesEffort { get; }
    public IReadOnlyList<string> Values { get; }

    public SupportedEffortsResult(bool referencesEffort, IReadOnlyList<string> values)
    {
      ReferencesEffort = referencesEffort;
      Values = values ?? Array.Empty<string>();
    }
  }

  /// <summary>
  /// Извлекает допустимые values усилия (<c>reasoning_effort</c>/<c>reasoning_strength</c>)
  /// из шаблона. Поддерживает формы: membership <c>in / not in (...)/[...]</c>, явные
  /// <c>==</c>-сравнения и <c>|default('…')</c> (в т.ч. через промежуточную переменную).
  /// Порядок значений детерминирован: порядок сервера, затем по алфавиту.
  ///
  /// Не интерпретирует произвольные строки рядом с <c>reasoning_effort</c> как значения
  /// (т.е. слова внутри сообщения об ошибке или строкового литерала не извлекаются).
  /// </summary>
  public static class ReasoningEffortParser
  {
    /// <summary>Порядок значений усилия, принятый llama-server (CONTEXT.md §2/§4.4).</summary>
    public static readonly List<string> ServerOrder = new() {
      "default", "minimal", "low", "medium", "high", "xhigh", "max",
    };

    private static readonly Regex s_var =
      new Regex(@"\b\w*reasoning_(?:effort|strength)\w*\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // reasoning_effort (not) in (...) / [ ... ]  — ловим содержимое скобок/квадратов.
    private static readonly Regex s_membership =
      new Regex(
        @"(\b\w*reasoning_(?:effort|strength)\b)\s+(?:not\s+)?in\s*([(\[])([\s\S]*?)([\])])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // reasoning_effort == '…' / "…"  — явное сравнение со значением (обычный литерал).
    private static readonly Regex s_equality =
      new Regex(
        "(\\b\\w*reasoning_(?:effort|strength)\\b)\\s*(?:==|!=)\\s*(['\"])(.*?)\\2",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    // reasoning_effort|default('…')  — значение по умолчанию, привязанное к переменной.
    private static readonly Regex s_default =
      new Regex(
        "(\\b\\w*reasoning_(?:effort|strength)\\b)\\s*\\|\\s*default\\s*\\(\\s*(['\"])(.*?)\\2",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    // Любое упоминание переменной усилия в «сыром» тексте (для проверки «только в комментарии»).
    private static readonly Regex s_any_var =
      new Regex(@"\b\w*reasoning_(?:effort|strength)\w*\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Строковые литералы внутри содержимого скобок: "…" или '…'.
    private static readonly Regex s_literal =
      new Regex("\"([^\"]*)\"|'([^']*)'", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Разбирает один шаблон. Возвращает, читается ли переменная усилия, и явный список значений.
    /// </summary>
    public static SupportedEffortsResult Analyze(string template)
    {
      if (string.IsNullOrEmpty(template))
        return new SupportedEffortsResult(false, Array.Empty<string>());

      string code = JinjaText.StripComments(template);

      // 1) Наличие переменной усилия в исполняемой части (вне строк и комментариев).
      bool references = s_any_var.IsMatch(JinjaText.BlankStringLiterals(code));

      var raw = new List<string>();

      // 2) Membership in/not in (...) / [ ... ] → строковые литералы из содержимого.
      foreach (Match m in s_membership.Matches(code))
        foreach (Match lit in s_literal.Matches(m.Groups[3].Value))
          raw.Add(lit.Value.Trim('\'', '"'));

      // 3) Явные == / != сравнения.
      foreach (Match m in s_equality.Matches(code))
        raw.Add(m.Groups[3].Value);

      // 4) |default('…').
      foreach (Match m in s_default.Matches(code))
        raw.Add(m.Groups[3].Value);

      return new SupportedEffortsResult(references, OrderDistinct(raw));
    }

    /// <summary>Объединяет, убирает дубли (регистронезависимо) и упорядочивает:
    /// порядок сервера, затем прочие по алфавиту.</summary>
    public static IReadOnlyList<string> OrderDistinct(IEnumerable<string> values)
    {
      var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var unique = new List<string>();
      foreach (var v in values)
      {
        if (string.IsNullOrWhiteSpace(v)) continue;
        if (!seen.Add(v.Trim())) continue;
        unique.Add(v.Trim());
      }

      return unique.OrderBy(Compare).ToList();
    }

    private static int Compare(string a)
    {
      int idx = ServerOrder.FindIndex(s => string.Equals(s, a, StringComparison.OrdinalIgnoreCase));
      return idx >= 0 ? idx : 1_000 + a.ToLowerInvariant().CompareTo("z");
    }
  }
}
