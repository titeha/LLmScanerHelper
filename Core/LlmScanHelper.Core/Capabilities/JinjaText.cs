using System.Text.RegularExpressions;

namespace LlmScanHelper.Capabilities
{
  /// <summary>
  /// Независимые от домена преобразования джанжа-шаблонов для статического анализа.
  /// Чистые функции: регулярки созданы один раз (<see cref="RegexOptions.Compiled"/>),
  /// состояние отсутствует.
  /// </summary>
  internal static class JinjaText
  {
    // {# ... #} и {#- … -#} — одно- и многострочные. Дефисы контроля whitespaces
    // уже внутри совпадения, поэтому вместе с комментарием уходит всё тело.
    private static readonly RegexOptions Comment =
      RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase;

    /// <summary>
    /// Убирает Jinja-комментарии {# … #} (в т.ч. многострочные). Вхождение маркера
    /// только в комментарии не является признаком поддержки (напр. gpt-oss-20b).
    /// </summary>
    public static string StripComments(string text) =>
      string.IsNullOrEmpty(text) ? text : s_comment.Replace(text, " ");

    /// <summary>
    /// Затирает строковые литералы ('…' и «…») пробелами, сохраняя длину строки
    /// для корректных индексов. В Jinга переменные всегда вне кавычек (через
    /// {{ var }} / var.strip()), поэтому после затирания в строке не остаётся
    /// прочитанных переменных: маркер «в строковом литерале/тексте ошибки» не считается.
    /// </summary>
    public static string BlankStringLiterals(string text) =>
      string.IsNullOrEmpty(text)
        ? text
        : s_quoted.Replace(text, m => new string(' ', m.Value.Length));

    // {# ... #} — одноронный комментарий (multiline).
    private static readonly Regex s_comment =
      new Regex(@"\{#[\s\S]*?#\}", Comment);

    // Пара одинаковых кавычек: '…' или «…». Разделитель должен совпадать.
    private static readonly Regex s_quoted =
      new Regex("(')(.*?)\\1|(\\\")(.*?)\\2", RegexOptions.Compiled | RegexOptions.Singleline);
  }
}
