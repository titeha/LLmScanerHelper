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

  // ==================== Внешняя MTP-голова (standalone draft) ====================

  [Fact]
  public void Includes_ExternalMtpHead_When_Chosen()
  {
    // Внешняя голова работает и без встроенной MTP (mtpSize = 0 → HasMtp = false).
    var gguf = Gguf(mtpSize: 0);
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      ExternalMtpHeadPath = @"W:\LLStudio\Models\head-mtp.gguf",
      DraftMax = 5,
      DraftMin = 2,
      DraftP = 0.5,
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-simple", cmd);
    Assert.Contains("--spec-draft-model \"W:\\LLStudio\\Models\\head-mtp.gguf\"", cmd);
    Assert.Contains("--spec-draft-n-max 5", cmd);
    Assert.Contains("--spec-draft-n-min 2", cmd);
    Assert.Contains("--spec-draft-p-min 0.50", cmd);
    // KV-типы черновика специфичны для draft-mtp — у standalone черновика их нет.
    Assert.DoesNotContain("--spec-draft-type-k", cmd);
    Assert.DoesNotContain("--spec-draft-type-v", cmd);
    // Встроенная MTP не эмитится — пути взаимно исключающиеся.
    Assert.DoesNotContain("--spec-type draft-mtp", cmd);
  }

  [Fact]
  public void ExternalMtpHead_Takes_Priority_Over_Builtin_Mtp()
  {
    // И голова выбрана, и встроенная MTP есть: приоритет у головы (см. решение владельца).
    var gguf = Gguf(mtpSize: 1);
    var p = new LlamaServerParams
    {
      MtpAvailable = true,
      MtpChecked = true,
      ExternalMtpHeadPath = @"W:\LLStudio\Models\head-mtp.gguf",
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-simple", cmd);
    Assert.DoesNotContain("--spec-type draft-mtp", cmd);
  }

  [Fact]
  public void DraftMtp_Still_Emitted_When_No_ExternalHead()
  {
    // Регрессия: встроенная MTP без внешней головы эмитится как раньше.
    var gguf = Gguf(mtpSize: 1);
    var p = new LlamaServerParams { MtpAvailable = true, MtpChecked = true, DraftMax = 3, DraftMin = 0 };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-mtp", cmd);
    Assert.Contains("--spec-draft-type-k q8_0", cmd);
    Assert.DoesNotContain("--spec-draft-model", cmd);
  }

  [Fact]
  public void No_Mtp_Flags_When_ExternalHeadButMtpOff()
  {
    var gguf = Gguf(mtpSize: 0);
    var p = new LlamaServerParams { MtpChecked = false, ExternalMtpHeadPath = @"W:\head.gguf" };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain("--spec-type", cmd);
    Assert.DoesNotContain("--spec-draft-model", cmd);
  }
}
