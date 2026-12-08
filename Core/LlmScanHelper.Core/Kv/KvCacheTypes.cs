using System.Collections.Generic;

namespace LlmScanHelper.Models.Kv
{
  /// <summary>
  /// Каталог допустимых типов KV-кэша для -ctk/-ctv и байты на элемент.
  /// Список значений — побайтово из `llama-server --help`, 1.0.0 / build 12359 / commit b1b770d90
  /// (9 значений в том же порядке). Размеры элементов не дублируются: они вычисляются из
  /// существующей таблицы <see cref="GgmlTypes"/> как type_size / blck_size.
  /// </summary>
  public static class KvCacheTypes
  {
    // Пары «имя из help -ctk/-ctv → id ggml-типа». id — только ключ для поиска в GgmlTypes;
    // сами размеры (type_size/blck_size) берутся оттуда, а не зашиваются здесь.
    // Что: отображение имени на id вместо хранения чисел размера.
    // Почему: единственный авторитетный источник размеров — GgmlTypes; дублирование
    //   чисел привело бы к расхождению двух таблиц.
    // Что выиграли: изменение таблицы ggml-типов автоматически отражается на KV-байтах.
    private static readonly (string Name, uint TypeId)[] Catalog =
    {
      ("f32",    0),
      ("f16",    1),
      ("bf16",   30),
      ("q8_0",   8),
      ("q4_0",   2),
      ("q4_1",   3),
      ("iq4_nl", 20),
      ("q5_0",   6),
      ("q5_1",   7),
    };

    /// <summary>Допустимые значения -ctk/-ctv в порядке help.</summary>
    public static IReadOnlyList<string> Allowed { get; } = Array.ConvertAll(Catalog, e => e.Name);

    // Дефолт для неизвестного типа = f16; значение тоже берётся из GgmlTypes, а не литералом.
    private static readonly double DefaultBytesPerElement =
        TryGetBytesPerElement("f16", out var f16Bytes) ? f16Bytes : 0.0;

    /// <summary>
    /// Приводит значение к сравнимому виду: null/пусто/пробелы → null, иначе trim.
    /// Регистр не меняется — сравнение ниже регистронезависимое.
    /// </summary>
    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Входит ли значение в каталог (регистронезависимо; null/пусто → false).</summary>
    public static bool IsAllowed(string? value)
    {
      string? n = Normalize(value);
      if (n == null) return false;
      foreach (string name in Allowed)
        if (string.Equals(name, n, System.StringComparison.OrdinalIgnoreCase))
          return true;
      return false;
    }

    /// <summary>
    /// Байты на элемент KV-типа из GgmlTypes (type_size / blck_size).
    /// Неизвестный тип (или тип без записи в GgmlTypes) → false — потребитель обязан обработать.
    /// </summary>
    public static bool TryGetBytesPerElement(string? value, out double bytes)
    {
      bytes = 0.0;
      string? n = Normalize(value);
      if (n == null) return false;

      foreach (var (name, typeId) in Catalog)
      {
        if (string.Equals(name, n, System.StringComparison.OrdinalIgnoreCase))
        {
          if (!GgmlTypes.TryGet(typeId, out var info))
            return false;
          bytes = info.TypeSize / (double)info.BlckSize;
          return true;
        }
      }
      return false;
    }

    /// <summary>true, если тип не удаётся точно перевести в байты через GgmlTypes.</summary>
    public static bool IsApproximate(string? value) => !TryGetBytesPerElement(value, out _);

    /// <summary>Байты на элемент; для неизвестного типа возвращает f16 (см. IsApproximate).</summary>
    public static double BytesPerElementOrDefault(string? value) =>
        TryGetBytesPerElement(value, out var bytes) ? bytes : DefaultBytesPerElement;
  }
}
