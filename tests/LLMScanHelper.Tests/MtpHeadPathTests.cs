using LlmScanHelper.Mtp;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Отображение пути к внешней MTP-голове в combobox: из полного пути остаётся только имя
// файла без расширения (каталог и «.gguf» отпадают). Конвертеры WPF и Avalonia опираются
// на этот помощник, поэтому проверка одна на оба фронтенда.
/// </summary>
public class MtpHeadPathTests
{
  [Theory]
  [InlineData(@"W:\LLStudio\Models\Qwen3.8-Flash-Next-mtp.gguf", "Qwen3.8-Flash-Next-mtp")]
  [InlineData("/home/u/models/draft-head.gguf", "draft-head")]
  [InlineData("head-mtp.gguf", "head-mtp")]
  public void DisplayName_Only_FileName_Without_Extension(string fullPath, string expected)
  {
    Assert.Equal(expected, MtpHeadPath.DisplayName(fullPath));
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void DisplayName_Empty_For_NullOrWhitespace(string? fullPath)
  {
    Assert.Equal("", MtpHeadPath.DisplayName(fullPath));
  }
}
