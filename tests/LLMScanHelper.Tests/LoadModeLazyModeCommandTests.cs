using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Эмиссия флагов загрузки модели (--load-mode / --lazy-mode, D1). Флаги по-модельные
/// (Q4): значение в LlamaServerParams, строка собирается билдером из GgufInfo в памяти
/// (без парсинга файла).
/// </summary>
public class LoadModeLazyModeCommandTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072, FileSize = 10_000_000_000L,
  };

  [Theory]
  [InlineData("--load-mode auto")]
  [InlineData("--load-mode none")]
  [InlineData("--load-mode mmap")]
  [InlineData("--load-mode mlock")]
  [InlineData("--load-mode mmap+mlock")]
  [InlineData("--load-mode dio")]
  public void Emits_LoadMode_ForEachValue(string value)
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams { LoadMode = value }, Gguf(), ModelPath);
    Assert.Contains(value, cmd);
  }

  [Theory]
  [InlineData("--lazy-mode on")]
  [InlineData("--lazy-mode auto")]
  [InlineData("--lazy-mode off")]
  public void Emits_LazyMode_ForEachValue(string value)
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams { LazyMode = value }, Gguf(), ModelPath);
    Assert.Contains(value, cmd);
  }

  [Fact]
  public void No_Emision_When_Empty()
  {
    string cmd = LlamaServerCommandBuilder.Build(new LlamaServerParams(), Gguf(), ModelPath);
    Assert.DoesNotContain("--load-mode", cmd);
    Assert.DoesNotContain("--lazy-mode", cmd);
  }

  [Fact]
  public void LoadMode_And_LazyMode_Together()
  {
    string cmd = LlamaServerCommandBuilder.Build(
      new LlamaServerParams { LoadMode = "mmap", LazyMode = "on" }, Gguf(), ModelPath);
    Assert.Contains("--load-mode mmap", cmd);
    Assert.Contains("--lazy-mode on", cmd);
  }

  [Fact]
  public void No_Emision_When_Empty_Does_Not_Change_Baseline()
  {
    // Нейтральный дефолт ("" → не эмитировать): строка с пустыми полями = строка baseline.
    string empty = LlamaServerCommandBuilder.Build(new LlamaServerParams(), Gguf(), ModelPath);
    string withDefaults = LlamaServerCommandBuilder.Build(
      new LlamaServerParams { LoadMode = "", LazyMode = "" }, Gguf(), ModelPath);
    Assert.Equal(empty, withDefaults);
  }
}
