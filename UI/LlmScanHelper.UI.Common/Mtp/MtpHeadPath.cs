using System.IO;

namespace LlmScanHelper.Mtp;

/// <summary>
/// Превращает полный путь к внешней MTP-голове в короткое отображение для интерфейса:
/// только имя файла без расширения (каталог и «.gguf» отпадают). Единая логика для WPF и
/// Avalonia — оба конвертера опираются на этот помощник, а не дублируют логику.
/// </summary>
public static class MtpHeadPath
{
  public static string DisplayName(string? fullPath)
  {
    if (string.IsNullOrWhiteSpace(fullPath))
      return "";
    return Path.GetFileNameWithoutExtension(fullPath);
  }
}
