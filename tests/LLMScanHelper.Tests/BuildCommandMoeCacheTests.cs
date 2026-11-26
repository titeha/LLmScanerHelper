using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// D3: эмиссия --moe-cache-mib / --cpu-moe / --n-cpu-moe (MoE-кэш в CPU, common/arg.cpp:2711-2736).
///   MoeCacheMiB > 0 → --moe-cache-mib N ; 0 / <=0 / null → ничего (дефолт — без лимита);
///   CpuMoe = true  → --cpu-moe ; false / null-аналог (false) → ничего;
///   NCpuMoe != null → --n-cpu-moe N ; null → ничего.
/// Нейтральные дефолты ничего не эмитируют — строка baseline не меняется (CONTEXT §5.3).
/// </summary>
public class BuildCommandMoeCacheTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072,
    FileSize = 10_000_000_000L, HasReasoning = false,
  };

  [Fact]
  public void MoeCacheMiB_Positive_EmitsMiB()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { MoeCacheMiB = 4096 }, Gguf(), ModelPath);

    Assert.Contains("--moe-cache-mib 4096", cmd);
  }

  [Fact]
  public void MoeCacheMiB_Zero_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { MoeCacheMiB = 0 }, Gguf(), ModelPath);

    Assert.DoesNotContain("--moe-cache-mib", cmd);
  }

  [Fact]
  public void MoeCacheMiB_Negative_EmitsNothing()
  {
    // Отрицательное — невалидно (MoeCacheNegative в валидации); билдер его не эмитит.
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { MoeCacheMiB = -1 }, Gguf(), ModelPath);

    Assert.DoesNotContain("--moe-cache-mib", cmd);
  }

  [Fact]
  public void MoeCacheMiB_Null_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { MoeCacheMiB = null }, Gguf(), ModelPath);

    Assert.DoesNotContain("--moe-cache-mib", cmd);
  }

  [Fact]
  public void CpuMoe_True_EmitsCpuMoe()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { CpuMoe = true }, Gguf(), ModelPath);

    Assert.Contains("--cpu-moe", cmd);
  }

  [Fact]
  public void CpuMoe_False_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { CpuMoe = false }, Gguf(), ModelPath);

    Assert.DoesNotContain("--cpu-moe", cmd);
  }

  [Fact]
  public void NCpuMoe_Set_EmitsN()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { NCpuMoe = 5 }, Gguf(), ModelPath);

    Assert.Contains("--n-cpu-moe 5", cmd);
  }

  [Fact]
  public void NCpuMoe_Null_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { NCpuMoe = null }, Gguf(), ModelPath);

    Assert.DoesNotContain("--n-cpu-moe", cmd);
  }

  [Fact]
  public void AllNeutral_DefaultsDoNotChangeBaseline()
  {
    // Нейтральные дефолты (null/0/false) → эмиссия «ничего»: строка не отличается от этлона.
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(), ModelPath);

    Assert.DoesNotContain("--moe-cache-mib", cmd);
    Assert.DoesNotContain("--cpu-moe", cmd);
    Assert.DoesNotContain("--n-cpu-moe", cmd);
  }
}
