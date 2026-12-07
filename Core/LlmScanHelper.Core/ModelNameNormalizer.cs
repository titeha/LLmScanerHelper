using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LlmScanHelper.Models
{
  /// <summary>
  /// Нормализатор имён голов и моделей — <b>ранжировщик</b>, а не фильтр (E1).
  ///
  /// Нормализует имя так, чтобы голову можно было сопоставить основной модели
  /// независимо от кванта, маркеров головы (`mtp-`/`-head`), publisher-мусора и
  /// шардов. Дальше E4 привязает голову ко всем записям в той же папке и
  /// ранжирует кандидатов: «похожая» (после нормализации) — первой.
  /// </summary>
  public static class ModelNameNormalizer
  {
    // Маркер головы: префикс `mtp-`/`draft-` или суффикс `-mtp`/`-draft`.
    // В середине строки (например `Foo-draft-Bar`) маркером не является —
    // значит, и нормализатором не срезается.
    private static readonly Regex HeadMarker = new Regex(
        @"^(?:mtp|draft)-|-(?:mtp|draft)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // «Шум» головы + publisher-мусор. `with-shared` — до `shared`, иначе
    // съест только общую часть и оставит `with-`.
    private static readonly Regex Noise = new Regex(
        @"(?<=[\-_.\s]|^)(?:with-shared|head|shared|side|gguf|unsloth|mradermacher|bartowski|lmstudio|community)(?=[\-_.\s]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Квант-теги/теги точности — реюз из AliasBuilder.
    private static readonly Regex Separators = new Regex(@"([\-_.\s]){2,}", RegexOptions.CultureInvariant);

    // Схлопывание повторов разделителей и обрезка мусора по краям.
    private static readonly char[] EdgeTrim = { ' ', '-', '_', '.' };

    /// <summary>Нормализованное имя головы (без маркеров, кванта и «шума»).</summary>
    public static string NormalizeHead(string name)
    {
      if (string.IsNullOrWhiteSpace(name)) return "";

      var s = StripGguf(name.Trim());
      s = HeadMarker.Replace(s, "");
      s = Noise.Replace(s, "");
      s = AliasBuilder.QuantTokens.Replace(s, "");

      return Cleanup(s);
    }

    /// <summary>Нормализованное имя модели (без кванта и publisher-мусора).</summary>
    public static string NormalizeModel(string name)
    {
      if (string.IsNullOrWhiteSpace(name)) return "";

      var s = StripGguf(name.Trim());
      s = Noise.Replace(s, "");
      s = AliasBuilder.QuantTokens.Replace(s, "");

      return Cleanup(s);
    }

    /// <summary>
    /// Ранжирует модели под данной головой: совпадающие («похожие») — первыми,
    /// остальные — по убыванию длины общего префикса. Тяжа — по исходному порядку
    /// аргумента (стабильно), чтобы результат был детерминированным.
    /// </summary>
    public static IReadOnlyList<string> RankCandidates(string headName, IEnumerable<string> modelNames)
    {
      var head = NormalizeHead(headName);

      var scored = new List<(string Model, bool Match, int Prefix, int Order)>();
      var order = 0;
      foreach (var raw in modelNames)
      {
        if (string.IsNullOrWhiteSpace(raw)) continue;
        var model = NormalizeModel(raw);
        if (model.Length == 0) continue;

        var (match, prefix) = MatchScore(head, model);
        scored.Add((raw, match, prefix, order++));
      }

      // Совпадения первыми, затем — по убыванию общего префикса, затем — по порядку.
      scored.Sort((a, b) =>
      {
        int m = b.Match.CompareTo(a.Match);
        if (m != 0) return m;
        int p = b.Prefix.CompareTo(a.Prefix);
        if (p != 0) return p;
        return a.Order.CompareTo(b.Order);
      });

      return scored.Select(x => x.Model).ToArray();
    }

    private static string StripGguf(string s) =>
        s.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) ? s[..^5] : s;

    private static string Cleanup(string s)
    {
      s = Separators.Replace(s, "$1");
      return s.Trim(EdgeTrim);
    }

    // Match = равенство или одно имя — префикс другого на границе -/./_/пробел
    // (с учётом регистра); Prefix = длина общего префикса (для ранжирования).
    private static (bool Match, int Prefix) MatchScore(string head, string model)
    {
      var prefix = CommonPrefixLength(head, model);
      bool match = head.Length <= model.Length
        ? IsPrefixBoundary(head, model)
        : IsPrefixBoundary(model, head);
      return (match, prefix);
    }

    // Является ли `prefix` префиксом `whole` с разделителем (-/./_/пробел) на границе
    // (или полным равенством). Сравнение с учётом регистра.
    private static bool IsPrefixBoundary(string prefix, string whole)
    {
      if (whole.Length < prefix.Length) return false;
      if (!whole.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
      if (whole.Length == prefix.Length) return true;
      var c = whole[prefix.Length];
      return c == '-' || c == '.' || c == '_' || c == ' ';
    }

    // Длина общего префикса с учётом регистра (OrdinalIgnoreCase).
    private static int CommonPrefixLength(string a, string b)
    {
      var n = Math.Min(a.Length, b.Length);
      var i = 0;
      while (i < n && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) i++;
      return i;
    }
  }
}
