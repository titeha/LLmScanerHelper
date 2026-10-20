using System.Globalization;

namespace LlmScanHelper.Models.Gguf
{
  /// <summary>
  /// Типизированный доступ к KV-метаданным GGUF поверх словаря «ключ → значение».
  /// Не интерпретирует смысл ключей (arch/heads/шаблоны) — только единообразное чтение
  /// значений с fallback'ами. Значения массивов читаются как их первый элемент (как в прежнем
  /// <c>GgufInfo.Num</c>), что важно для per-layer ключей вида <c>{arch}.head_count_kv</c>.
  /// </summary>
  internal sealed class GgufMetadata
  {
    private readonly IReadOnlyDictionary<string, object> _kv;

    public GgufMetadata(IReadOnlyDictionary<string, object> kv) => _kv = kv;

    /// <summary>Сырое значение ключа (с сохранением типа — для строгих проверок типа).</summary>
    public bool TryGet(string key, out object? value) => _kv.TryGetValue(key, out value);

    /// <summary>Строковое значение ключа или <c>null</c>.</summary>
    public string? GetString(string key) =>
      _kv.TryGetValue(key, out var v) && v is string s ? s : null;

    /// <summary>Числовое значение (или первый элемент массива) как double, иначе <paramref name="def"/>.</summary>
    public double GetNumber(string key, double def = 0)
    {
      if (!_kv.TryGetValue(key, out var v)) return def;
      try
      {
        if (v is object[] arr) return arr.Length > 0 ? Convert.ToDouble(arr[0], CultureInfo.InvariantCulture) : def;
        return Convert.ToDouble(v, CultureInfo.InvariantCulture);
      }
      catch { return def; }
    }

    /// <summary>Целочисленное значение (или первый элемент массива) как long, иначе <paramref name="def"/>.</summary>
    public long GetInt64(string key, long def = 0)
    {
      if (!_kv.TryGetValue(key, out var v)) return def;
      try
      {
        if (v is object[] arr) return arr.Length > 0 ? Convert.ToInt64(arr[0], CultureInfo.InvariantCulture) : def;
        return Convert.ToInt64(v, CultureInfo.InvariantCulture);
      }
      catch { return def; }
    }

    /// <summary>Массив-значение ключа как <c>object[]</c> или <c>null</c>.</summary>
    public object[]? GetArray(string key) =>
      _kv.TryGetValue(key, out var v) && v is object[] arr ? arr : null;

    /// <summary>
    /// Все значения-строки по ключам с указанным префиксом (регистронезависимо), в порядке словаря.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> GetStringsByPrefix(string prefix)
    {
      var result = new List<KeyValuePair<string, string>>();
      foreach (var kv in _kv)
        if (kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && kv.Value is string s)
          result.Add(new KeyValuePair<string, string>(kv.Key, s));
      return result;
    }

    /// <summary>Массив строк по ключу (напр. <c>tokenizer.ggml.tokens</c>); не-строки пропускаются.</summary>
    public IReadOnlyList<string> GetStringArray(string key)
    {
      var arr = GetArray(key);
      if (arr == null) return Array.Empty<string>();
      var result = new List<string>(arr.Length);
      foreach (var item in arr)
        if (item is string s)
          result.Add(s);
      return result;
    }
  }
}
