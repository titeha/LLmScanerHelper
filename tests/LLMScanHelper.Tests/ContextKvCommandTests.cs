using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// S2: эмиссия флагов контекста / слотов / unified KV / кэша и фикс D5 (--jinja).
/// Покрывает матрицу из карточки S2 (§5.2), tri-state-флаги, ComputedTotalContext, quoting и
/// регрессию baseline-строки. GgufInfo создаётся в памяти — тестируем логику сборки, а не парсер GGUF.
/// </summary>
public class ContextKvCommandTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf(bool hasChatTemplate = false, bool hasReasoning = false) => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072,
    FileSize = 10_000_000_000L, HasReasoning = hasReasoning, HasChatTemplate = hasChatTemplate,
  };

  // ── Хелперы ────────────────────────────────────────────────────────────────

  private static LlamaServerParams Params(ContextConfig? ctx = null) => new()
  {
    ContextConfig = ctx,
    // Чтобы new-флаги по умолчанию не появлялись, как в baseline.
    DevicesText = "",
  };

  private static string Build(ContextConfig? ctx = null, GgufInfo? gguf = null)
    => LlamaServerCommandBuilder.Build(Params(ctx), gguf ?? Gguf(), ModelPath);

  // ==================== Матрица S2 §5.2 (каждый кейс — отдельный тест) ==========

  [Fact]
  public void Case1_Slots1_TotalPool32768_Emits_NpAndC_NoUnified()
  {
    string cmd = Build(new ContextConfig { Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 32768 });

    Assert.Contains("-np 1", cmd);
    Assert.Contains("-c 32768", cmd);
    Assert.DoesNotContain("--kv-unified", cmd);
    Assert.DoesNotContain("--kv-unified-per-slot", cmd);
  }

  [Fact]
  public void Case2_Slots2_UnifiedOn_TotalPool73728_Emits_NpUnifiedC()
  {
    string cmd = Build(new ContextConfig { Slots = 2, UnifiedKv = TriStateFlag.On, Mode = ContextMode.TotalPool, TotalContext = 73728 });

    Assert.Contains("-np 2", cmd);
    Assert.Contains("--kv-unified", cmd);
    Assert.Contains("-c 73728", cmd);
  }

  [Fact]
  public void Case3_Slots2_PerSlotLimit32768_NoCtxSize()
  {
    string cmd = Build(new ContextConfig { Slots = 2, UnifiedKv = TriStateFlag.On, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 32768 });

    Assert.Contains("-np 2", cmd);
    Assert.Contains("--kv-unified", cmd);
    Assert.Contains("--kv-unified-per-slot 32768", cmd);
    // B1: в PerSlotLimit -c НЕ эмитируется (сервер сам считает общий пул n_parallel × per-slot);
    // ComputedTotalContext остается только для предупреждения, но не для эмиссии (-c).
    Assert.DoesNotContain("-c ", cmd);
  }

  [Fact]
  public void Case4_Slots4_PerSlotLimit8192_ComputedPoolAndWarning()
  {
    var cfg = new ContextConfig { Slots = 4, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 8192 };
    string cmd = Build(cfg);
    var warnings = LlamaServerCommandBuilder.BuildWarnings(Params(cfg), Gguf());

    Assert.Equal(32768L, cfg.ComputedTotalContext);
    Assert.Contains("-np 4", cmd);
    Assert.Contains("--kv-unified-per-slot 8192", cmd);
    // B1: в PerSlotLimit -c НЕ эмитируется (пул считает сервер); ComputedTotalContext — только
    // для предупреждения.
    Assert.DoesNotContain("-c ", cmd);
    // В предупреждениях виден расчёт вычисляемого пула.
    Assert.Contains(warnings, x => x.Contains("32768") && x.Contains("вычисляется"));
  }

  [Fact]
  public void Case5_CacheRam0_IdleSlotsOn_EmitsFlagsAndWarning()
  {
    var cfg = new ContextConfig { Slots = 1, CacheRam = 0, CacheIdleSlots = TriStateFlag.On };
    string cmd = Build(cfg);
    var warnings = LlamaServerCommandBuilder.BuildWarnings(Params(cfg), Gguf());

    Assert.Contains("--cache-ram 0", cmd);
    Assert.Contains("--cache-idle-slots", cmd);
    Assert.Contains(warnings, x => x.Contains("cache-idle-slots"));
  }

  [Fact]
  public void Case6_KvOffloadOff_EmitsNoKvOffloadAndWarning()
  {
    var cfg = new ContextConfig { Slots = 1, KvOffload = TriStateFlag.Off };
    string cmd = Build(cfg);
    var warnings = LlamaServerCommandBuilder.BuildWarnings(Params(cfg), Gguf());

    Assert.Contains("--no-kv-offload", cmd);
    Assert.Contains(warnings, x => x.Contains("--no-kv-offload") && x.Contains("CPU"));
  }

  [Fact]
  public void Case7_UnifiedOff_Slots3_EmitsNoKvUnifiedAndPoolDivides()
  {
    var cfg = new ContextConfig { Slots = 3, UnifiedKv = TriStateFlag.Off };
    string cmd = Build(cfg);
    var warnings = LlamaServerCommandBuilder.BuildWarnings(Params(cfg), Gguf());

    Assert.Contains("--no-kv-unified", cmd);
    // Пул делится на слоты (CONTEXT §3.4).
    Assert.Contains(warnings, x => x.Contains("делится") && x.Contains("слот"));
  }

  [Fact]
  public void Case8_SlotsAuto_OmitsNpAndUnified()
  {
    var cfg = new ContextConfig { Slots = null, UnifiedKv = TriStateFlag.Default };
    string cmd = Build(cfg);

    Assert.DoesNotContain("-np", cmd);
    Assert.DoesNotContain("--kv-unified", cmd);
    Assert.DoesNotContain(" --kv-unified", cmd);
  }

  [Fact]
  public void Case9_JinjaOff_EmitsNoJinja()
  {
    // JinjaChecked по умолчанию false → --no-jinja независимо от наличия шаблона.
    var p = new LlamaServerParams { JinjaChecked = false };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(hasChatTemplate: true), ModelPath);

    Assert.Contains("--no-jinja", cmd);
    Assert.DoesNotContain(" --jinja", cmd);
  }

  [Fact]
  public void Case10_JinjaOn_WithTemplate_EmitsJinja()
  {
    var p = new LlamaServerParams { JinjaChecked = true };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(hasChatTemplate: true), ModelPath);

    Assert.Contains(" --jinja", cmd);
    Assert.DoesNotContain("--no-jinja", cmd);
  }

  [Fact]
  public void Case10b_JinjaOn_WithoutTemplate_EmitsNoJinja()
  {
    var p = new LlamaServerParams { JinjaChecked = true };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(hasChatTemplate: false), ModelPath);

    Assert.Contains("--no-jinja", cmd);
  }

  [Fact]
  public void Case11_CtxCheckpointsAndMinStep_EmitsBoth()
  {
    var cfg = new ContextConfig { Slots = 1, CtxCheckpoints = 8, CheckpointMinStep = 4096 };
    string cmd = Build(cfg);

    Assert.Contains("--ctx-checkpoints 8", cmd);
    Assert.Contains("--checkpoint-min-step 4096", cmd);
  }

  [Fact]
  public void Case12_AdvancedAllNull_NoNewFlags_MatchesBaseline()
  {
    // Дефолтный LlamaServerParams (ContextConfig = null → legacy): эмитируется только -c и -np,
    // новые S2-флаги отсутствуют; строка совпадает с baseline (с учётом фикса D5: --no-jinja).
    string cmd = Build();

    Assert.Contains("-c 32768", cmd);
    Assert.Contains("-np 1", cmd);
    Assert.DoesNotContain("--kv-unified", cmd);
    Assert.DoesNotContain("--kv-unified-per-slot", cmd);
    Assert.DoesNotContain("--cache-ram", cmd);
    Assert.DoesNotContain("--cache-idle-slots", cmd);
    Assert.DoesNotContain("--no-cache-idle-slots", cmd);
    Assert.DoesNotContain("--kv-offload", cmd);
    Assert.DoesNotContain("--no-kv-offload", cmd);
    Assert.DoesNotContain("--ctx-checkpoints", cmd);
    Assert.DoesNotContain("--checkpoint-min-step", cmd);

    // Полная регрессия: дефолтная строка побайтово равна ожидаемой baseline-команде.
    string expected =
      "llama-server -m \"" + ModelPath + "\" --no-jinja --split-mode layer --fit on" +
      " -c 32768 --cache-type-k q8_0 --cache-type-v q8_0 -b 2048 -ub 512 -np 1" +
      " --host 127.0.0.1 --port 12345 -fa auto --timeout 7200" +
      " --sse-ping-interval 15 --cache-prompt --perf";
    Assert.Equal(expected, cmd);
  }

  // ==================== ComputedTotalContext ==================================

  [Fact]
  public void ComputedTotalContext_Slots2_Limit32768()
    => Assert.Equal(65536L, new ContextConfig { Mode = ContextMode.PerSlotLimit, Slots = 2, PerSlotContextLimit = 32768 }.ComputedTotalContext);

  [Fact]
  public void ComputedTotalContext_Slots4_Limit8192()
    => Assert.Equal(32768L, new ContextConfig { Mode = ContextMode.PerSlotLimit, Slots = 4, PerSlotContextLimit = 8192 }.ComputedTotalContext);

  [Fact]
  public void ComputedTotalContext_TotalPool_IsNull()
    => Assert.Null(new ContextConfig { Mode = ContextMode.TotalPool, TotalContext = 32768 }.ComputedTotalContext);

  [Fact]
  public void ComputedTotalContext_LargeValues_NoOverflow()
  {
    // slots*limit > int.MaxValue — вычисление в long не должно переполняться (задача Critic C).
    var cfg = new ContextConfig { Mode = ContextMode.PerSlotLimit, Slots = 100_000, PerSlotContextLimit = 100_000 };

    Assert.Equal(10_000_000_000L, cfg.ComputedTotalContext);
  }

  // ================= Отступление -c в PerSlotLimit: явный запрос =============

  [Fact]
  public void PerSlotLimit_WithExplicitC_EmitsC()
  {
    string cmd = Build(new ContextConfig { Slots = 2, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 32768, TotalContext = 65536 });

    Assert.Contains("-c 65536", cmd);
    Assert.Contains("--kv-unified-per-slot 32768", cmd);
  }

  [Fact]
  public void PerSlotLimit_NoCtxSize_EvenWithSlots()
  {
    string cmd = Build(new ContextConfig { Slots = 2, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 32768 });

    // B1: в PerSlotLimit -c НЕ эмитируется даже при явных слотах — пул считает сервер
    // (n_parallel × per-slot); явный -c возможен только через TotalContext (см.
    // PerSlotLimit_WithExplicitC_EmitsC).
    Assert.Contains("--kv-unified-per-slot 32768", cmd);
    Assert.DoesNotContain("-c ", cmd);
  }

  // ==================== B1: эмиссия флагов по режиму (главная жалоба) ==========

  // (a) TotalPool + унаследованный лимит на слот: эмитится только -c; --kv-unified-per-slot
  // НЕ должен попадать в строку (иначе n_ctx_slot режется до лимита — модель в 1k-контексте).
  [Fact]
  public void B1_TotalPool_PerSlotLimit_NotEmitted()
  {
    string cmd = Build(new ContextConfig
    {
      Slots = 1, Mode = ContextMode.TotalPool, TotalContext = 262144, PerSlotContextLimit = 1024,
    });

    Assert.Contains("-c 262144", cmd);
    Assert.DoesNotContain("--kv-unified-per-slot", cmd);
  }

  // (b) PerSlotLimit: эмитится --kv-unified-per-slot, -c НЕ должен (сервер сам считает пул
  // n_parallel × N; явный -c отключает авто-размерение и даёт oversize пула в slots раз).
  [Fact]
  public void B1_PerSlotLimit_NoCtxSize()
  {
    string cmd = Build(new ContextConfig
    {
      Slots = 1, Mode = ContextMode.PerSlotLimit, PerSlotContextLimit = 65536,
    });

    Assert.Contains("--kv-unified-per-slot 65536", cmd);
    Assert.DoesNotContain("-c ", cmd);
  }

  // (c) ModelDefault: ни -c, ни --kv-unified-per-slot (контекст из модели, лимит не применяется).
  [Fact]
  public void B1_ModelDefault_NoContextFlags()
  {
    string cmd = Build(new ContextConfig
    {
      Slots = 1, Mode = ContextMode.ModelDefault, PerSlotContextLimit = 1024,
    });

    Assert.DoesNotContain("-c ", cmd);
    Assert.DoesNotContain("--kv-unified-per-slot", cmd);
  }

  // ==================== Tri-state: три состояния для каждого флага =============

  [Fact]
  public void UnifiedKv_On_EmitsForward()
  {
    string cmd = Build(new ContextConfig { Slots = 1, UnifiedKv = TriStateFlag.On });
    Assert.Contains("--kv-unified", cmd);
    Assert.DoesNotContain("--no-kv-unified", cmd);
  }

  [Fact]
  public void UnifiedKv_Off_EmitsNegation()
  {
    string cmd = Build(new ContextConfig { Slots = 1, UnifiedKv = TriStateFlag.Off });
    Assert.Contains("--no-kv-unified", cmd);
  }

  [Fact]
  public void UnifiedKv_Default_OmitsBoth()
  {
    string cmd = Build(new ContextConfig { Slots = 1, UnifiedKv = TriStateFlag.Default });
    Assert.DoesNotContain("--no-kv-unified", cmd);
    Assert.DoesNotContain(" --kv-unified", cmd);
  }

  [Fact]
  public void CacheIdleSlots_TriState()
  {
    Assert.Contains("--cache-idle-slots", Build(new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.On }));
    Assert.Contains("--no-cache-idle-slots", Build(new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.Off }));

    string def = Build(new ContextConfig { Slots = 1, CacheIdleSlots = TriStateFlag.Default });
    Assert.DoesNotContain("--cache-idle-slots", def);
    Assert.DoesNotContain("--no-cache-idle-slots", def);
  }

  [Fact]
  public void KvOffload_TriState()
  {
    Assert.Contains("--kv-offload", Build(new ContextConfig { Slots = 1, KvOffload = TriStateFlag.On }));
    Assert.Contains("--no-kv-offload", Build(new ContextConfig { Slots = 1, KvOffload = TriStateFlag.Off }));

    string def = Build(new ContextConfig { Slots = 1, KvOffload = TriStateFlag.Default });
    Assert.DoesNotContain("--kv-offload", def);
    Assert.DoesNotContain("--no-kv-offload", def);
  }

  [Fact]
  public void CacheRam_Null_OmitsFlag_NonZero_Emits()
  {
    Assert.DoesNotContain("--cache-ram", Build(new ContextConfig { Slots = 1, CacheRam = null }));
    Assert.Contains("--cache-ram 16384", Build(new ContextConfig { Slots = 1, CacheRam = 16384 }));
  }

  // ==================== Quoting не сломан (§6) =================================

  [Fact]
  public void Quoting_ModelPathWithSpaces()
  {
    string spaced = @"W:\LLStudio\My Models\model.gguf";
    string cmd = LlamaServerCommandBuilder.Build(Params(), Gguf(), spaced);

    Assert.Contains("-m \"" + spaced + "\"", cmd);
  }

  [Fact]
  public void Quoting_AliasWithSpaces()
  {
    var p = Params();
    p = new LlamaServerParams { AliasText = "My Cool Model" };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(), ModelPath);

    Assert.Contains("--alias \"My Cool Model\"", cmd);
  }

  [Fact]
  public void Quoting_MmprojPathWithSpaces()
  {
    var p = Params();
    p = new LlamaServerParams
    {
      MmprojAvailable = true,
      MmprojChecked = true,
      SelectedMmproj = new MmprojEntry { FullPath = @"W:\LLStudio\My Proj\mmproj.gguf", FileSize = 2_000_000_000L },
    };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(), ModelPath);

    Assert.Contains("--mmproj \"W:\\LLStudio\\My Proj\\mmproj.gguf\"", cmd);
  }

  [Fact]
  public void Quoting_BudgetMessageWithQuotes()
  {
    var raw = "say \"hi\"";
    var escaped = raw.Replace("\"", "\\\"");
    var p = new LlamaServerParams
    {
      ReasoningMode = "on",
      ReasonBudget = 4096,
      ReasonBudgetMessage = raw,
    };

    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(hasReasoning: true), ModelPath);

    Assert.Contains("--reasoning-budget-message \"" + escaped + "\"", cmd);
  }

  // ==================== Регрессия: baseline без новых настроек =================

  [Fact]
  public void Baseline_DefaultParams_ProducesBaselineString()
  {
    // Существующие BuildCommandTests полагаются на эту строку — проверяем, что дефолты её дают
    // (с учётом фикса D5: при выключенной галочке теперь эмитируется --no-jinja).
    var gguf = new GgufInfo
    {
      Arch = "llama", BlockCount = 48, ContextLength = 131072, KvHeads = 8, HeadDim = 128,
      FileSize = 10_000_000_000L, HasReasoning = false, HasChatTemplate = false,
    };
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, gguf, ModelPath);

    Assert.Contains("-c 32768", cmd);
    Assert.Contains("-np 1", cmd);
    Assert.Contains("--split-mode layer", cmd);
    Assert.Contains("--fit on", cmd);
    Assert.Contains("--no-jinja", cmd);
    Assert.DoesNotContain(" --jinja", cmd);
    Assert.DoesNotContain("--kv-unified-per-slot", cmd);
  }
}
