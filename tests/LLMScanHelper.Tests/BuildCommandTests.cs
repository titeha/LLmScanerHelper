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

  // ==================== F6 s4: интеграционный baseline-тест (OLD reference) ====================
  // Точная строка нейтрального состояния (все новые поля v6 в дефолте) совпадает с командой
  // до F3. Зафиксируем её как OLD reference — страховка от регрессии: любое случайное
  // добавление/удаление/перестановка флага в нейтральном состоянии ломает Equal.

  private const string NeutralCommandReference =
      @"llama-server -m ""W:\LLStudio\Models\test\model.gguf"" --no-jinja --device CUDA0,CUDA1 " +
      @"--split-mode layer --fit on --fit-target 2048,2048 -c 32768 " +
      @"--cache-type-k q8_0 --cache-type-v q8_0 -b 2048 -ub 512 -np 1 " +
      @"--host 127.0.0.1 --port 12345 -fa auto --timeout 7200 " +
      @"--sse-ping-interval 15 --cache-prompt --perf";

  [Fact]
  public void Neutral_State_Matches_Old_Reference_BaselineUnchanged()
  {
    // Нейтральное состояние (все новые поля v6 в дефолте) даёт в точности ту же строку, что и до F3.
    var gguf = Gguf();
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Equal(NeutralCommandReference, cmd);
  }

  [Fact]
  public void Flag_On_Differs_From_Old_Reference()
  {
    // Анти-расслабление: при включённом новое поле строка должна отличаться от OLD reference
    // и содержать новый флаг. Иначе тест «проходит вхолостую» и не ловит регрессию.
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead
      {
        Path = @"W:\Models\test\head-mtp.gguf",
        Kind = ExternalMtpHeadKind.Mtp,
      },
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.NotEqual(NeutralCommandReference, cmd);
    Assert.Contains("--spec-type draft-mtp", cmd);
  }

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

  // ==================== Внешняя MTP-голова (standalone draft) — эмиссия по типу головы (E3) ====================
  // Контракт (F3): --spec-type выбирается по SelectedExternalMtpHead ({Path,Kind}): Mtp→draft-mtp+KV-
  // типы, Draft→draft-simple, Unknown→ничего. Эмиссия только при MtpChecked (гейт L1) и непустом
  // выборе; для любой эмитируемой головы -n-max/-n-min/-p-min (B-4: возвращены). Дефолты (null /
  // MtpChecked=false) не меняют строку (инвариант CONTEXT §5.3).

  [Fact]
  public void ExternalHead_Mtp_EmitsDraftMtpWithDraftModelAndKvTypes()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\bartowski\Ornith-1.5-9B\mtp-Ornith-1.5-9B-head-Q8_0.gguf", Kind = ExternalMtpHeadKind.Mtp },
      DraftMax = 5,
      DraftMin = 2,
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-type draft-mtp", cmd);
    Assert.Contains("--spec-draft-model \"G:\\Models\\bartowski\\Ornith-1.5-9B\\mtp-Ornith-1.5-9B-head-Q8_0.gguf\"", cmd);
    Assert.Contains("--spec-draft-type-k q8_0", cmd);
    Assert.Contains("--spec-draft-type-v q8_0", cmd);
    Assert.Contains("--spec-draft-n-max 5", cmd);
    Assert.Contains("--spec-draft-n-min 2", cmd);
  }

  [Fact]
  public void ExternalHead_Draft_EmitsDraftSimpleWithoutKvTypes()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\my-draft-head.gguf", Kind = ExternalMtpHeadKind.Draft },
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
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\unreadable-head.gguf", Kind = ExternalMtpHeadKind.Unknown },
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain("--spec-type", cmd);
    Assert.DoesNotContain("--spec-draft-model", cmd);
  }

  [Fact]
  public void ExternalHead_MtpGateOff_When_MtpUnchecked_EmitsNothing()
  {
    // Гейт L1: даже при Mtp-голове без MtpChecked эмиссия не идёт (MtpChecked обязателен).
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = false,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\head-mtp.gguf", Kind = ExternalMtpHeadKind.Mtp },
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.DoesNotContain("--spec-type", cmd);
    Assert.DoesNotContain("--spec-draft-model", cmd);
  }

  [Fact]
  public void ExternalHead_Takes_Priority_Over_Builtin_Mtp()
  {
    // И внешняя Mtp-голова, и встроенная MTP есть: приоритет у внешней головы (эмитит --spec-draft-model,
    // встроенная ветка его не даёт — присутствие флага доказывает, что выбрана внешняя).
    var gguf = Gguf(mtpSize: 1);
    var p = new LlamaServerParams
    {
      MtpAvailable = true,
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\head-mtp.gguf", Kind = ExternalMtpHeadKind.Mtp },
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-draft-model", cmd);
  }

  // F3 (acceptance п.1): в папке с двумя головами в строке путь именно ВЫБРАННОЙ (не первой).
  [Fact]
  public void ExternalHead_SelectedSecondHead_EmitsItsPath()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\mtp-head-B.gguf", Kind = ExternalMtpHeadKind.Mtp },
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-draft-model \"G:\\Models\\test\\mtp-head-B.gguf\"", cmd);
    Assert.DoesNotContain("mtp-head-A", cmd);
  }

  // F3 (acceptance п.3): Draft-голова эмитит -n-max/-n-min/-p-min (B-4), но без KV-типов.
  [Fact]
  public void ExternalHead_Draft_EmitsDraftCountWithoutKvTypes()
  {
    var gguf = Gguf();
    var p = new LlamaServerParams
    {
      MtpChecked = true,
      SelectedExternalMtpHead = new ExternalMtpHead { Path = @"G:\Models\test\my-draft-head.gguf", Kind = ExternalMtpHeadKind.Draft },
      DraftMax = 4,
      DraftMin = 1,
      DraftP = 0.5,
    };
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("--spec-draft-n-max 4", cmd);
    Assert.Contains("--spec-draft-n-min 1", cmd);
    Assert.Contains("--spec-draft-p-min 0.50", cmd);
    Assert.DoesNotContain("--spec-draft-type-k", cmd);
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
