using System.Text;
using System.Text.RegularExpressions;
using LlmScanHelper.Models;

namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Результат анализа поддержки инструментов моделью (перенос из
  /// <see cref="GgufInfo.DetectToolSupport"/> без изменения поведения).
  /// </summary>
  public sealed class ToolSupportResult
  {
    /// <summary>Tri-state вердикт поддержки инструментов.</summary>
    public ToolSupportKind Support { get; }

    /// <summary>Объясняющая строка (такая же, как в прежней логике GgufInfo).</summary>
    public string Evidence { get; }

    /// <summary>Найденные в шаблоне маркеры (для UI/доказательств).</summary>
    public IReadOnlyList<string> Markers { get; }

    public ToolSupportResult(ToolSupportKind support, string evidence, IReadOnlyList<string> markers)
    {
      Support = support;
      Evidence = evidence;
      Markers = markers;
    }
  }

  /// <summary>
  /// Эвристика поддержки инструментов на основе chat-шаблона + спец-токенов словаря.
  /// Это прокси, не гарантия: реальное поведение зависит от сервера и обучения модели.
  /// Перенос из <see cref="GgufInfo.DetectToolSupport"/>: те же маркеры, тот же учёт
  /// спец-токенов, те же четыре исхода и такие же evidence-строки. Вход — строки, не GGUF.
  /// </summary>
  public static class ToolSupportAnalyzer
  {
    private static readonly Regex s_tools =
      new Regex(@"\btools\b", RegexOptions.Compiled);
    private static readonly Regex s_tool_calls =
      new Regex(@"\btool_calls\b", RegexOptions.Compiled);
    private static readonly Regex s_tool_call_id =
      new Regex(@"\btool_call_id\b", RegexOptions.Compiled);
    private static readonly Regex s_tool_call =
      new Regex(@"\btool_call\b", RegexOptions.Compiled);
    private static readonly Regex s_tool_choice =
      new Regex(@"\btool_choice\b", RegexOptions.Compiled);
    private static readonly Regex s_functions =
      new Regex(@"\bfunction_call\b|\bfunctions\b", RegexOptions.Compiled);
    private static readonly Regex s_role_tool =
      new Regex("role\\s*==\\s*['\"]tool", RegexOptions.Compiled);
    private static readonly Regex s_tool_tags =
      new Regex(@"\[TOOL_CALLS\]|<tool_call>|<\|tool|</tool>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Вторичный сигнал: спец-токены словаря, содержащие tool_call/tool_use/<|…tool|>[TOOL.
    private static readonly Regex s_token_marker =
      new Regex(@"tool_call|tool_use|^<\|?[^>]*tool|^\[\s*TOOL", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Анализирует шаблоны <c>tokenizer.chat_template*</c> (входной параметр — то, что
    /// ранее давал ключи мета GGUF) и опционально спец-токены словаря. Поведение такое же, как у
    /// прежнего <see cref="GgufInfo.DetectToolSupport"/>.
    /// </summary>
    public static ToolSupportResult Analyze(
      IReadOnlyList<string> templates,
      IReadOnlyList<string>? specialTokens = null)
    {
      var tpl = new StringBuilder();
      bool hasTemplate = false;
      if (templates != null)
        foreach (var t in templates)
          if (!string.IsNullOrEmpty(t))
          {
            hasTemplate = true;
            if (tpl.Length > 0) tpl.Append('\n');
            tpl.Append(t);
          }

      // Маркеры только в Jinja-комментарии не считаются (как и у reasoning-анализатора).
      string tplText = JinjaText.StripComments(tpl.ToString());
      var markers = new List<string>();
      void Mark(string m) { if (!markers.Contains(m)) markers.Add(m); }

      if (tplText.Length > 0)
      {
        if (s_tools.IsMatch(tplText)) Mark("tools");
        if (s_tool_calls.IsMatch(tplText)) Mark("tool_calls");
        if (s_tool_call_id.IsMatch(tplText)) Mark("tool_call_id");
        if (s_tool_call.IsMatch(tplText)) Mark("tool_call");
        if (s_tool_choice.IsMatch(tplText)) Mark("tool_choice");
        if (s_functions.IsMatch(tplText)) Mark("functions");
        if (s_role_tool.IsMatch(tplText)) Mark("role==tool");
        if (s_tool_tags.IsMatch(tplText)) Mark("tool-теги");
      }

      // Вторичный сигнал: спец-токены словаря.
      var toolTokens = new List<string>();
      if (specialTokens != null)
        foreach (var ts in specialTokens)
          if (!string.IsNullOrEmpty(ts)
              && ts.Contains("tool", StringComparison.OrdinalIgnoreCase)
              && s_token_marker.IsMatch(ts)
              && !toolTokens.Contains(ts)
              && toolTokens.Count < 3)
            toolTokens.Add(ts);

      if (hasTemplate && markers.Count > 0)
      {
        var evidence = "chat-шаблон: " + string.Join(", ", markers);
        if (toolTokens.Count > 0) evidence += "; токены: " + string.Join(" ", toolTokens);
        return new ToolSupportResult(ToolSupportKind.Yes, evidence, markers);
      }

      if (hasTemplate)
      {
        var evidence = "в chat-шаблоне нет работы с tools";
        if (toolTokens.Count > 0) evidence += ", но в словаре есть " + string.Join(" ", toolTokens);
        return new ToolSupportResult(ToolSupportKind.No, evidence, markers);
      }

      if (toolTokens.Count > 0)
      {
        var evidence = "шаблона в GGUF нет; в словаре есть " + string.Join(" ", toolTokens) +
                       " — llama-server подберёт встроенный шаблон";
        return new ToolSupportResult(ToolSupportKind.Unknown, evidence, markers);
      }

      return new ToolSupportResult(
        ToolSupportKind.Unknown,
        "шаблона в GGUF нет — llama-server подберёт встроенный по семейству",
        markers);
    }
  }
}
