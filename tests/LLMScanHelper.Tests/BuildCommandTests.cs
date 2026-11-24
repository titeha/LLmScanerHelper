using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Регрессионные тесты сборки строки запуска llama-server.
/// GgufInfo создаётся в памяти (без парсинга файла) — тестируем именно логику
/// сборки команды, а не парсер GGUF.
/// </summary>
public class BuildCommandTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf(bool hasReasoning = false, long mtpSize = 0, bool hasChatTemplate = false)
    => new()
    {
      Arch = "llama",
      BlockCount = 48,
      ContextLength = 131072,
      KvHeads = 8,
      HeadDim = 128,
      FileSize = 10_000_000_000L,
      HasReasoning = hasReasoning,
      MtpSize = mtpSize,          // HasMtp вычисляется как MtpSize > 0
      HasChatTemplate = hasChatTemplate,
    };

  // ==================== Структура команды (не reasoning) ====================

  [Fact]
  public void Builds_Basic_Auto_Command_Without_Reasoning()
  {
    var gguf = Gguf(hasReasoning: false);
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.StartsWith("llama-server -m \"" + ModelPath + "\"", cmd);

    // AUTO-режим: --fit on, без -ngl и --tensor-split
    Assert.Contains("--split-mode layer", cmd);
    Assert.Contains("--fit on", cmd);
    Assert.DoesNotContain("-ngl", cmd);
    Assert.DoesNotContain("--tensor-split", cmd);

    // Контекст / KV / attention
    Assert.Contains("-c 32768", cmd);
    Assert.Contains("--cache-type-k q8_0", cmd);
    Assert.Contains("--cache-type-v q8_0", cmd);
    Assert.Contains("-fa auto", cmd);

    // Производительность
    Assert.Contains("-b 2048", cmd);
    Assert.Contains("-ub 512", cmd);
    Assert.Contains("-np 1", cmd);

    // Сервер
    Assert.Contains("--host 127.0.0.1", cmd);
    Assert.Contains("--port 12345", cmd);
    Assert.Contains("--timeout 7200", cmd);
    Assert.Contains("--sse-ping-interval 15", cmd);
    Assert.Contains("--cache-prompt", cmd);
    Assert.Contains("--perf", cmd);

    // Отсутствующие по умолчанию
    Assert.DoesNotContain("--reasoning", cmd);
    Assert.DoesNotContain("--jinja", cmd);
    Assert.DoesNotContain("--mmproj", cmd);
    Assert.DoesNotContain("--alias", cmd);
    Assert.DoesNotContain("--spec-type", cmd);
    Assert.DoesNotContain("--temp", cmd);
  }

  [Fact]
  public void Omits_Optional_Flags_When_Zero()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams();
    // Threads/ThreadsBatch = 0 по умолчанию → флаги не выдаются
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain(" -t ", " " + cmd + " ");
    Assert.DoesNotContain(" -tb ", " " + cmd + " ");
    // CacheReuse = 0 → нет --cache-reuse
    Assert.DoesNotContain("--cache-reuse", cmd);
    // CpuMaskBatch/CpuStrictBatch = 0 по умолчанию → флаги не выдаются
    Assert.DoesNotContain("--cpu-mask-batch", cmd);
    Assert.DoesNotContain("--cpu-strict-batch", cmd);
  }

  [Fact]
  public void Includes_Batch_Cpu_Flags_When_Set()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      ThreadsBatch = 16,
      CpuMaskBatch = 0xFFFF,
      CpuStrictBatch = 1,
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("-tb 16", cmd);
    Assert.Contains("--cpu-mask-batch 65535", cmd);
    Assert.Contains("--cpu-strict-batch 1", cmd);
  }

  [Fact]
  public void Includes_Alias_When_Set()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams { AliasText = "My_Model" };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--alias \"My_Model\"", cmd);
  }

  // ==================== E3: внешняя MTP-голова (эмиссия по типу) ====================

  [Fact]
  public void ExternalHead_Mtp_EmitsDraftMtpWithDraftModelAndKvTypes()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      ExternalMtpHeadKind = ExternalMtpHeadKind.Mtp,
      ExternalMtpHeadPath = @"G:\Models\bartowski\Ornith-1.5-9B\mtp-Ornith-1.5-9B-head-Q8_0.gguf",
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-mtp", cmd);
    Assert.Contains("--spec-draft-model \"G:\\Models\\bartowski\\Ornith-1.5-9B\\mtp-Ornith-1.5-9B-head-Q8_0.gguf\"", cmd);
    Assert.Contains("--spec-draft-type-k q8_0", cmd);
    Assert.Contains("--spec-draft-type-v q8_0", cmd);
  }

  [Fact]
  public void ExternalHead_Draft_EmitsDraftSimpleWithoutKvTypes()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      ExternalMtpHeadKind = ExternalMtpHeadKind.Draft,
      ExternalMtpHeadPath = @"G:\Models\test\my-draft-head.gguf",
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-simple", cmd);
    Assert.Contains("--spec-draft-model \"G:\\Models\\test\\my-draft-head.gguf\"", cmd);
    // draft-simple не использует cache_type_k/v — KV-типов быть не должно.
    Assert.DoesNotContain("--spec-draft-type-k", cmd);
    Assert.DoesNotContain("--spec-draft-type-v", cmd);
  }

  [Fact]
  public void ExternalHead_Unknown_DoesNotEmitSpecFlags()
  {
    var gguf = Gguf();
    // Голова есть (путь непустой), но тип не определён (Unknown): эмиссии быть не должно.
    var p = new LlamaServerParams
    {
      ExternalMtpHeadKind = ExternalMtpHeadKind.Unknown,
      ExternalMtpHeadPath = @"G:\Models\test\unreadable-head.gguf",
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain("--spec-type", cmd);
    Assert.DoesNotContain("--spec-draft-model", cmd);
  }

  [Fact]
  public void NoExternalHead_Default_DoesNotEmitDraftModel_BaselineUnchanged()
  {
    // Инвариант CONTEXT §5.3: нейтральные дефолты (Unknown / пустой путь) не меняют строку.
    var gguf = Gguf();
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain("--spec-draft-model", cmd);
    Assert.DoesNotContain("--spec-type", cmd);
  }
}
