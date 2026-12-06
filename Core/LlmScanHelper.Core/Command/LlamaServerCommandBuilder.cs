using System.Text;
using LlmScanHelper.Models.Gpu;

namespace LlmScanHelper.Models.Command;

/// <summary>
/// Сборка строки запуска llama-server и списка предупреждений.
/// Перенесено из MainViewModel (UI.Common) 1:1 — поведение не меняется.
/// </summary>
public static class LlamaServerCommandBuilder
{
  // Имена флагов бюджета reasoning гуляют между билдами — правятся в ОДНОМ месте.
  private const string ReasoningBudgetFlag = "--reasoning-budget";
  private const string ReasonBudgetMessageFlag = "--reasoning-budget-message";

  private const double MiB = 1024.0 * 1024.0;

  private static string Num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

  // ── Общие вспомогательные для эмиссии флагов (S2), чтобы логика «когда эмитировать» не
  //     дублировалась для трёх tri-state флагов и всех числовых опций. Имена — только из ServerFlags. ──

  /// <summary>Эмитирует прямой флаг (On), отрицание (Off) или ничего (Default).</summary>
  private static void AppendTri(StringBuilder sb, TriStateFlag state, string on, string off)
  {
    switch (state)
    {
      case TriStateFlag.On:   sb.Append(' ').Append(on); break;
      case TriStateFlag.Off:  sb.Append(' ').Append(off); break;
      default:
        // Default — не эмитируем, решение оставляет серверу (комментарий для читателя).
        break;
    }
  }

  /// <summary>Эмитирует «flag значение», если значение задано (null →).</summary>
  private static void AppendValue(StringBuilder sb, int? v, string flag)
  {
    if (v.HasValue)
      sb.Append(' ').Append(flag).Append(' ').Append(v.Value);
  }

  /// <summary>Эмитирует «flag значение» для double, если значение задано (null → «ничего»). Для продвинутых YaRN-флагов.</summary>
  private static void AppendYarn(StringBuilder sb, double? v, string flag)
  {
    if (v.HasValue)
      sb.Append(' ').Append(flag).Append(' ').Append(Num(v.Value));
  }

  public static string Build(LlamaServerParams p, GgufInfo? g, string modelPath)
  {
    if (g == null) return "(сначала выбери модель)";

    string host = string.IsNullOrWhiteSpace(p.Host) ? AppDefaults.DefaultHost : p.Host.Trim();
    string devices = p.DevicesText.Trim();

    var sb = new StringBuilder();
    sb.Append("llama-server -m \"").Append(modelPath.Replace("\"", "\\\"")).Append("\"");

    if (!string.IsNullOrWhiteSpace(p.AliasText))
      sb.Append(" --alias \"").Append(p.AliasText.Trim()).Append("\"");

    // D5-fix: дефолт сервера — enabled (CONTEXT §2). Галочка «вкл» и шаблон есть → --jinja;
    // иначе — явно --no-jinja. Раньше при выключенной галочке ничего не эмитировалось, что
    // означало «jinja включён» — переключатель не работал (ниже эмитируем оба положения).
    // Родной chat-шаблон GGUF без него сервер не отдаст модели tools и не распарсит ответ в
    // OpenAI-совместимые tool_calls (агентная работа); без шаблона в GGUF флаг бессмысленен.
    if (p.JinjaChecked && g.HasChatTemplate)
      sb.Append(" ").Append(ServerFlags.Jinja);
    else
      sb.Append(" ").Append(ServerFlags.NoJinja);

    // Мультимодальность: --mmproj (переключатель + выбранный файл)
    if (p.MmprojAvailable && p.MmprojChecked && p.SelectedMmproj != null)
      sb.Append(" --mmproj \"").Append(p.SelectedMmproj.FullPath.Replace("\"", "\\\"")).Append("\"");

    if (!string.IsNullOrWhiteSpace(devices))
      sb.Append(" --device ").Append(devices);

    // ── Загрузка модели (по-модельно, Q4): --load-mode / --lazy-mode, только при непустом.
    // Нейтральный дефолт "" не эмитируется (CONTEXT §5.3: строка baseline не меняется).
    if (!string.IsNullOrEmpty(p.LoadMode))
      sb.Append(" ").Append(ServerFlags.LoadMode).Append(' ').Append(p.LoadMode);
    if (!string.IsNullOrEmpty(p.LazyMode))
      sb.Append(" ").Append(ServerFlags.LazyMode).Append(' ').Append(p.LazyMode);

    if (p.ModeIndex == 0)
    {
      // AUTO: НЕ задаём точный -ngl и НЕ задаём --tensor-split.
      sb.Append(" --split-mode layer");
      sb.Append(" --fit on");

      var targets = FitTargets.CurrentFitTargetsMiB(p.Gpus, p.DevicesText, p.ReserveComputeGiB, p.ReserveDesktopGiB);
      if (targets.Count > 0)
        sb.Append(" --fit-target ").Append(string.Join(",", targets));
    }
    else
    {
      // MANUAL: --fit off, явный -ngl, --tensor-split — ПРОПОРЦИИ, не слои.
      string sm = p.SplitMode;
      sb.Append(" --fit off");
      sb.Append(" --split-mode ").Append(sm);
      sb.Append(" -ngl ").Append(p.ManualNgl);

      if (!sm.Equals("none", StringComparison.OrdinalIgnoreCase))
      {
        int a = p.Split0, b = p.Split1;
        if (a > 0 || b > 0)
          sb.Append(" --tensor-split ").Append(a).Append(",").Append(b);
      }
    }

    // D3: кэш MoE-экспертов в CPU (common/arg.cpp:2711-2736). В блоке устройств/раскладки, чтобы
    // «cpu-moe / n-cpu-moe / moe-cache-mib» шли вместе с раскладкой -ngl/--tensor-split. Нейтральны:
    //   --moe-cache-mib: только при mib > 0 (0 / null → дефолт — без лимита, не эмитируем);
    //   --cpu-moe: только при true (false → серверный дефолт, не эмитируем);
    //   --n-cpu-moe: только при заданном N (null → не эмитируем).
    // Дефолты → «ничего», строка baseline не меняется (инвариант CONTEXT §5.3).
    if (p.MoeCacheMiB is { } moeCacheMiB && moeCacheMiB > 0)
      sb.Append(" ").Append(ServerFlags.MoeCacheMiB).Append(" ").Append(moeCacheMiB);
    if (p.CpuMoe)
      sb.Append(" ").Append(ServerFlags.CpuMoe);
    if (p.NCpuMoe is { } nCpuMoe)
      sb.Append(" ").Append(ServerFlags.NCpuMoe).Append(" ").Append(nCpuMoe);

    // ── RoPE / YaRN (common/arg.cpp:2285-2348) ──
    // Нейтральные дефолты → «ничего», строка baseline не меняется (инвариант CONTEXT §5.3).
    //   --rope-scaling: при пустом типе (сервер берёт из GGUF/дефолт linear) — не эмитировать,
    //     кроме случая с заданным масштабом (RopeScale): тогда подставляем yarn, иначе --rope-scale
    //     при linear/дефолте не даёт YaRN. При явном типе — передать его как есть.
    //   --rope-scale: только при заданном N (null → не эмитировать). Не поднимает -c (см. ToolTips).
    //   --yarn-orig-ctx: только при N > 0. Продвинутые: только при не-null.
    string ropeScaling = p.RopeScaling?.Trim() ?? "";
    double? ropeScale = p.RopeScale;
    if (ropeScale.HasValue)
    {
      string type = ropeScaling.Length > 0 ? ropeScaling : "yarn";
      sb.Append(" ").Append(ServerFlags.RopeScaling).Append(' ').Append(type);
      sb.Append(" ").Append(ServerFlags.RopeScale).Append(' ').Append(Num(ropeScale.Value));
    }
    else if (ropeScaling.Length > 0)
    {
      sb.Append(" ").Append(ServerFlags.RopeScaling).Append(' ').Append(ropeScaling);
    }
    if (p.YarnOrigCtx > 0)
      sb.Append(" ").Append(ServerFlags.YarnOrigCtx).Append(' ').Append(p.YarnOrigCtx);
    AppendYarn(sb, p.YarnExtFactor, ServerFlags.YarnExtFactor);
    AppendYarn(sb, p.YarnAttnFactor, ServerFlags.YarnAttnFactor);
    AppendYarn(sb, p.YarnBetaSlow, ServerFlags.YarnBetaSlow);
    AppendYarn(sb, p.YarnBetaFast, ServerFlags.YarnBetaFast);

    // Контекст / слоты / unified KV (S2). При пустом ContextConfig — вывод из плоских полей
    // (совместимость с VM: дефолты воспроизводят baseline — всегда -c и -np).
    ContextConfig cc = p.ContextConfig ?? ContextConfig.FromLegacy(p.Slots, p.Context);

    // -c в том же месте, что и раньше — чтобы baseline-строка не менялась.
    // Политика B1 (решение Q1): -c эмитируется только при явном TotalContext.
    //   TotalPool → явный TotalContext (из UI).
    //   PerSlotLimit → -c НЕ эмитируется: сервер сам считает общий пул n_parallel × per-slot
    //     (tools/server/server.cpp:136-143); явный -c отключает авто-размерение и даёт oversize
    //     пула в slots раз. Вычисленный общий контекст (Slots × PerSlot) здесь больше не участвует.
    //   ModelDefault → -c не эмитируется (контекст из модели).
    int? ctxSize = cc.TotalContext;
    if (cc.Mode != ContextMode.ModelDefault && ctxSize is { } totalCtx)
      sb.Append(" ").Append(ServerFlags.CtxSizeShort).Append(' ').Append(totalCtx);

    sb.Append(" --cache-type-k ").Append(p.KvK);
    sb.Append(" --cache-type-v ").Append(p.KvV);
    sb.Append(" -b ").Append(p.Batch);
    sb.Append(" -ub ").Append(p.UBatch);

    // -np: только при явном числе слотов; auto (null) → не эмитируем — сервер сам поставит 4
    // и включит unified KV (CONTEXT §3.1).
    if (cc.Slots is { } slots && slots > 0)
      sb.Append(" ").Append(ServerFlags.ParallelShort).Append(' ').Append(slots);

    // ── Unified KV (tri-state) — единый буфер на все последовательности ──
    AppendTri(sb, cc.UnifiedKv, ServerFlags.KvUnified, ServerFlags.NoKvUnified);
    // ── Лимит контекста на слот (tools/server/server.cpp:136-143, tools/server/server-context.cpp:5066-5073) ──
    // B1: эмитится только в PerSlotLimit; в TotalPool/ModelDefault — не передаём (лимит не
    // применяется, иначе n_ctx_slot режется до него). Контроль по режиму — в билдере, чтобы запрет
    // работал на любом пути (не только через VM).
    if (cc.Mode == ContextMode.PerSlotLimit && cc.PerSlotContextLimit is { } perSlot && perSlot > 0)
      sb.Append(" ").Append(ServerFlags.KvUnifiedPerSlot).Append(' ').Append(perSlot);
    // ── Кэш / idle slots / offload KV ──
    AppendValue(sb, cc.CacheRam, ServerFlags.CacheRam);
    AppendTri(sb, cc.CacheIdleSlots, ServerFlags.CacheIdleSlots, ServerFlags.NoCacheIdleSlots);
    AppendTri(sb, cc.KvOffload, ServerFlags.KvOffload, ServerFlags.NoKvOffload);
    // ── Advanced: контекстные чекпоинты на слот ──
    AppendValue(sb, cc.CtxCheckpoints, ServerFlags.CtxCheckpoints);
    AppendValue(sb, cc.CheckpointMinStep, ServerFlags.CheckpointMinStep);

    if (p.Threads > 0) sb.Append(" -t ").Append(p.Threads);
    if (p.ThreadsBatch > 0) sb.Append(" -tb ").Append(p.ThreadsBatch);
    if (p.CpuMaskBatch > 0) sb.Append(" --cpu-mask-batch ").Append(p.CpuMaskBatch);
    if (p.CpuStrictBatch > 0) sb.Append(" --cpu-strict-batch ").Append(p.CpuStrictBatch);

    sb.Append(" --host ").Append(host);
    sb.Append(" --port ").Append(p.Port);
    sb.Append(" -fa ").Append(p.Flash);
    sb.Append(" --timeout ").Append(p.Timeout);
    sb.Append(" --sse-ping-interval ").Append(p.SsePing);
    sb.Append(p.PromptCache ? " --cache-prompt" : " --no-cache-prompt");
    if (p.PromptCache && p.CacheReuse > 0)
      sb.Append(" --cache-reuse ").Append(p.CacheReuse);
    if (p.Perf)
      sb.Append(" --perf");

    // Sampling — параметры разработчика (дефолты сервера)
    if (p.SamplingEnabled)
    {
      sb.Append(" --temp ").Append(Num(p.Temp));
      sb.Append(" --top-k ").Append(p.TopK);
      sb.Append(" --top-p ").Append(Num(p.TopP));
      sb.Append(" --min-p ").Append(Num(p.MinP));
      sb.Append(" --repeat-penalty ").Append(Num(p.RepeatPenalty));
      sb.Append(" --repeat-last-n ").Append(p.RepeatLastN);
      sb.Append(" --presence-penalty ").Append(Num(p.PresencePenalty));
      sb.Append(" --frequency-penalty ").Append(Num(p.FrequencyPenalty));
      sb.Append(" --seed ").Append(p.Seed);
    }

    // Спекулятивное декодирование. Внешняя MTP-голова (standalone-файл) и встроенная MTP целевой модели.
    // F3: --spec-type выбирается по ВЫБРАННОЙ голове (SelectedExternalMtpHead — {Path,Kind}), а не по
    // всей папке (m-3). Тип — из заголовка GGUF головы (E2):
    //   Mtp    → draft-mtp + --spec-draft-model <head> + KV-типы (--spec-draft-type-k/-v,
    //            обязательны для draft-mtp: draft-контекст хранится в cache_type_k/v);
    //   Draft  → draft-simple + --spec-draft-model <head> (обычный draft, без KV-типов);
    //   Unknown→ ничего не эмитим (warning — правило ExternalMtpHeadTypeUnknown).
    // Эмиссия только при MtpChecked (гейт L1) и непустом выборе; для ЛЮБОЙ эмитируемой головы
    // возвращаются -n-max/-n-min/-p-min (F2 их потерял — B-4). Дефолт (голова не выбрана) не меняет
    // строку (инвариант CONTEXT §5.3). Имена флагов — только ServerFlags.* (m-4): нет литералов --spec-.
    if (p.MtpChecked && p.SelectedExternalMtpHead is { } head && !string.IsNullOrWhiteSpace(head.Path))
    {
      string type = head.Kind == ExternalMtpHeadKind.Mtp
        ? ServerFlags.SpecTypeDraftMtp
        : (head.Kind == ExternalMtpHeadKind.Draft ? ServerFlags.SpecTypeDraftSimple : "");
      // Unknown (type == "") → ничего не эмитим; warning — валидатор (ExternalMtpHeadTypeUnknown).
      if (type.Length > 0)
      {
        sb.Append(' ').Append(ServerFlags.SpecType).Append(' ').Append(type);
        sb.Append(' ').Append(ServerFlags.SpecDraftModel).Append(" \"").Append(head.Path.Replace("\"", "\\\"")).Append('"');
        if (head.Kind == ExternalMtpHeadKind.Mtp)
        {
          sb.Append(' ').Append(ServerFlags.SpecDraftTypeK).Append(' ').Append(p.DraftK);
          sb.Append(' ').Append(ServerFlags.SpecDraftTypeV).Append(' ').Append(p.DraftV);
        }
        AppendDraftCount(sb, p);
      }
    }
    // Встроенная MTP целевой модели (MTP/nextn-тензоры в самой модели): draft-mtp без --spec-draft-model.
    else if (p.MtpAvailable && p.MtpChecked && g.HasMtp)
    {
      sb.Append(' ').Append(ServerFlags.SpecType).Append(' ').Append(ServerFlags.SpecTypeDraftMtp);
      AppendDraftCount(sb, p);
      sb.Append(' ').Append(ServerFlags.SpecDraftTypeK).Append(' ').Append(p.DraftK);
      sb.Append(' ').Append(ServerFlags.SpecDraftTypeV).Append(' ').Append(p.DraftV);
    }

    if (g.HasReasoning)
    {
      // ТЗ2: on → --reasoning on, off → --reasoning off, auto → флаг не передаём
      // (дефолт runtime — auto, решает по чат-шаблону).
      if (p.ReasoningMode == "on") sb.Append(" --reasoning on");
      else if (p.ReasoningMode == "off") sb.Append(" --reasoning off");

      // --reasoning-preserve: сохраняем trace во всей истории, когда пользователь явно
      // выбрал положение (On/Off). Default → не эмитируем (дефолт runtime — enabled).
      // Решение владельца: привязки к on/auto нет — эмитируется при tri-state ≠ Default.
      AppendTri(sb, p.ReasoningPreserve, ServerFlags.ReasoningPreserve, ServerFlags.NoReasoningPreserve);

      // Бюджет и сообщение — при on и auto (не off).
      if (p.ReasoningMode != "off")
      {
        // Семантика --reasoning-budget по help cd959bae9: -1 = unrestricted (дефолт),
        // 0 = немедленный конец, N>0 = бюджет в токенах. Ниже — ПОЛИТИКА ПРИЛОЖЕНИЯ, а не
        // семантика сервера: при явном режиме «on» и 0 подставляем минимальный бюджет.
        int budget = p.ReasonBudget;
        if (p.ReasoningMode == "on" && budget == 0)
          budget = AppDefaults.DefaultReasonBudgetMinimum;

        if (budget > 0)
        {
          sb.Append(" ").Append(ReasoningBudgetFlag).Append(" ").Append((long)budget);
          // Сообщение — обязательно при budget > 0. Если поле пустое, ставим дефолт.
          var msg = p.ReasonBudgetMessage?.Trim();
          if (string.IsNullOrWhiteSpace(msg))
            msg = AppDefaults.DefaultReasonBudgetMessage;
          sb.Append(" ").Append(ReasonBudgetMessageFlag)
            .Append(" \"").Append(msg.Replace("\"", "\\\"")).Append("\"");
        }
        else
        {
          // budget = 0 (только auto) → не передаём ни budget, ни message.
        }
      }
    }

    // --op-offload / --no-op-offload: выгрузка хост-тензоров (эмбеддинги/output_norm) на GPU.
    // Default → не эмитируем (дефолт llama.cpp — включён); On/Off → явно передать положение.
    // common/arg.cpp:2908-2914. По-модельно (TriStateFlag в LlamaServerParams.OpOffload).
    AppendTri(sb, p.OpOffload, ServerFlags.OpOffload, ServerFlags.NoOpOffload);

    return sb.ToString();
  }

  // -n-max/-n-min/-p-min: общие для внешней головы и встроенной MTP. dMin ≤ dMax (L1-формула);
  // dP = 0 → флаг не эмитится (дефолт). Имена флагов — только ServerFlags.* (m-4).
  private static void AppendDraftCount(StringBuilder sb, LlamaServerParams p)
  {
    int dMax = p.DraftMax;
    int dMin = Math.Min(p.DraftMin, dMax);
    sb.Append(' ').Append(ServerFlags.SpecDraftNMax).Append(' ').Append(dMax);
    sb.Append(' ').Append(ServerFlags.SpecDraftNMin).Append(' ').Append(dMin);
    if (p.DraftP > 0)
      sb.Append(' ').Append(ServerFlags.SpecDraftPMin).Append(' ').Append(p.DraftP.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
  }

  public static List<string> BuildWarnings(LlamaServerParams p, GgufInfo? g)
    // S2: тело вынесено в CommandWarnings (отдельный тестируемый класс). Сигнатура сохранена —
    // UI.Common (MainViewModel.Output.cs) и тесты продолжают вызывать её без изменений.
    => CommandWarnings.Build(p, g);
}
