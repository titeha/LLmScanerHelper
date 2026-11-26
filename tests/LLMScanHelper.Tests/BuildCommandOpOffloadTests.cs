using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// D2: эмиссия --op-offload / --no-op-offload (tri-state, по-модельно).
///   On   → --op-offload
///   Off  → --no-op-offload
///   Default → ничего (дефолт llama.cpp — выгрузка хост-операций включена; common/arg.cpp:2908-2914).
/// AppendTri в LlamaServerCommandBuilder — тот же паттерн, что и для ReasoningPreserve.
/// GgufInfo создаётся в памяти (без парсинга файла).
/// </summary>
public class BuildCommandOpOffloadTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072,
    FileSize = 10_000_000_000L, HasReasoning = false,
  };

  [Fact]
  public void On_EmitsOpOffload()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { OpOffload = TriStateFlag.On }, Gguf(), ModelPath);

    Assert.Contains("--op-offload", cmd);
    Assert.DoesNotContain("--no-op-offload", cmd);
  }

  [Fact]
  public void Off_EmitsNoOpOffload()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { OpOffload = TriStateFlag.Off }, Gguf(), ModelPath);

    Assert.Contains("--no-op-offload", cmd);
    Assert.DoesNotContain("--op-offload", cmd);
  }

  [Fact]
  public void Default_OmitsBoth()
  {
    // Нейтральный дефолт не меняет строку baseline (инвариант CONTEXT §5.3).
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { OpOffload = TriStateFlag.Default }, Gguf(), ModelPath);

    Assert.DoesNotContain("--op-offload", cmd);
    Assert.DoesNotContain("--no-op-offload", cmd);
  }
}
