using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LlmScanHelper.Models.Gpu;
using LlmScanHelper.Models.Settings;

namespace LlmScanHelper.Models.Command;

/// <summary>
/// Предупреждения, порождённые набором параметров команды llama-server (S2).
/// Тело перенесено из LlamaServerCommandBuilder без переписывания текстов;
/// новые тексты, порождённые новыми флагами (контекст/KV/слоты).
///
/// S8b: предупреждения, ранее содержали жёсткий расчёт под конкретную пару карт владельца,
/// теперь строятся из фактически обнаруженных устройств (GpuDeviceInfo) и их VRAM, а резерв/роль
/// берутся через единую точку резолюции GpuReserveResolver. Никаких утверждений о конкретном железе
/// пользователя из константов — только фактические данные опроса.
/// </summary>
public static class CommandWarnings
{
  private const double MiB = 1024.0 * 1024.0;

  /// <summary>
  /// Список предупреждений для параметров. Публичный контракт не меняется: вызывается из
  /// LlamaServerCommandBuilder.BuildWarnings и MainViewModel (UI.Common), которые остаются совместимыми.
  /// </summary>
  public static List<string> Build(LlamaServerParams p, GgufInfo? g)
  {
    if (g == null) return new List<string>();

    // Единый вид конфига контекста: явный ContextConfig или вывод из плоских полей (совместимость).
    ContextConfig cc = p.ContextConfig ?? ContextConfig.FromLegacy(p.Slots, p.Context);

    var w = new List<string>();

    if (p.ModeIndex == 1)
      w.Add("MANUAL отключает --fit. --tensor-split — пропорции, а не точные слои. OOM в этом режиме — ответственность ручной раскладки.");

    if (cc.TotalContext is { } ctx && ctx >= 65536)
      w.Add("Контекст 64k+ заметно увеличивает KV/RS/scratch. Для Q8 сначала сравни тот же агент на 32k: больше весов может остаться на GPU.");

    if (p.KvK != "f16" || p.KvV != "f16")
    {
      if (p.Flash == "on")
        w.Add("FlashAttention принудительно ON + квантованный KV: если сборка без нужных CUDA FA kernels, возможен очень медленный fallback. При странной скорости сравни -fa auto и проверь лог.");
    }

    if (p.MtpAvailable && p.MtpChecked)
    {
      w.Add("MTP создаёт дополнительный speculative context/cache. На пограничной по VRAM модели сначала измерь baseline без MTP, потом MTP.");
      if (p.ModeIndex == 0 && p.ReserveComputeGiB < 1.00)
        w.Add("MTP добавляет speculative context/cache. На вычислительной карте запас <1 GiB может быть тесным; если увидишь OOM, первым делом увеличь резерв на ней.");
    }

    // ── S2: предупреждения по конфигу / unified KV / слотам ───────────────
    if (cc.Mode == ContextMode.PerSlotLimit)
    {
      if (cc.ComputedTotalContext is { } computed)
        w.Add($"Контекст задан лимитом на слот: пул вычисляется как {cc.Slots} × {cc.PerSlotContextLimit} = {computed} токенов. Это COMPUTED-значение (tools/server/server.cpp:136-143), а не отдельная настройка — увеличить пул можно ростом лимита на слот или явным -c.");
      if (cc.TotalContext is { } explicitCtx)
        w.Add($"Заданы и -c {explicitCtx}, и лимит на слот {cc.PerSlotContextLimit}. При явном -c сервер не рассчитывает пул автоматически: фактический пул = -c, а --kv-unified-per-slot только режет каждый слот под него (tools/server/server-context.cpp:5066-5073). Управляйте пулом через -c.");
    }

    if (cc.CacheRam is 0 && cc.CacheIdleSlots == TriStateFlag.On)
      w.Add("--cache-idle-slots запрашивается, но --cache-ram 0 отключает RAM-кэш. Серверу не во что сохранять слоты («requires cache-ram») — либо поднимите -cram, либо уберите -c 0.");

    if (cc.KvOffload == TriStateFlag.Off)
      w.Add("--no-kv-offload: активный KV-кэш будет держаться на CPU, а не в GPU. Оценка занятой VRAM (S6) это пока не учитывает — ожидайте больший out-of-model memory footprint и ниже tok/s.");

    if (cc.UnifiedKv == TriStateFlag.Off)
      w.Add("Unified KV выключен: общий пул контекста делится между слотами и округляется до кратного 256·n_seq_max (llama-context.cpp:290). На N слотам каждый получает лишь часть пула — для одного coding-agent обычно быстрее/предсказуемее -np 1.");

    // Tool-calls / агентная работа
    if (p.JinjaChecked && g.ToolSupport == ToolSupportKind.No)
      w.Add("Chat-шаблон GGUF без обработки tools: --jinja включён, но tool-calls через этот шаблон работать не будут — проверь карточку модели на HF.");
    if (!p.JinjaChecked && g.ToolSupport == ToolSupportKind.Yes)
      w.Add("Шаблон модели поддерживает tools, но --jinja выключен: для агентной работы с функциями включи --jinja.");

    if (cc.Slots is { } slots && slots > 1)
      w.Add($"Слотов {slots}: для одного coding-agent обычно быстрее/предсказуемее -np 1; параллельность делит ресурсы и контекст между слотами.");

    if (p.CacheReuse > 0)
      w.Add("cache-reuse полезен в реальной агентной работе, но для чистого сравнительного benchmark ставь 0 или начинай каждый прогон на чистом server/cache.");

    if (p.MmprojAvailable && p.MmprojChecked && p.SelectedMmproj != null)
      w.Add($"Мультимодальность включена: проектор {Path.GetFileName(p.SelectedMmproj.FullPath)} (~{p.SelectedMmproj.FileSize / MiB / 1024.0:F1} GiB) загрузится дополнительно. Для чистого benchmark отключи.");

    // Multi-file набор: llama грузит модель только целиком. Без первого/нужного шарда — ошибка runtime.
    if (g.SplitStatus == SplitStatus.Incomplete || g.SplitStatus == SplitStatus.Mismatch)
    {
      string missing = string.Join(", ", g.MissingShardPaths);
      w.Add(missing.Length > 0
        ? "Нужен весь набор шардов: " + missing +
          " — llama-server не загрузит модель, пока не будет на первом шарде (split.no == 0)."
        : "Набор шардов повреждён (расхождение split.no/контрольных чисел) — llama-server не загрузит модель. Проверьте целостность файла набора.");
    }

    // ── S8b: предупреждения по фактически обнаруженным GPU (динамика вместо хардкода железа) ──
    // Резерв и роль каждого устройства — через единую точку резолюции GpuReserveResolver.
    // В S8b каталog Devices ещё не подан в параметры, поэтому роль определяется предложением
    // по имени ( с видимостью Unknown); каталоговая ветка включится на S9.
    var resolutions = GpuReserveResolver.Resolve(
        Array.Empty<DeviceSettings>(),
        p.Gpus, p.ReserveComputeGiB, p.ReserveDesktopGiB, AppDefaults.MinDesktopReserveGiB);

    if (p.Gpus.Count > 0 && p.ModeIndex == 0)
    {
      long freeAfterMargin = 0;
      var devs = FitTargets.ParseDevices(p.DevicesText);
      var targets = FitTargets.CurrentFitTargetsMiB(p.Gpus, p.DevicesText, p.ReserveComputeGiB, p.ReserveDesktopGiB);
      for (int i = 0; i < devs.Count; i++)
      {
        var gi = resolutions.FirstOrDefault(x => x.Id.Equals(devs[i], StringComparison.OrdinalIgnoreCase));
        if (gi == null) continue;
        int margin = i < targets.Count ? targets[i] : 1024;
        freeAfterMargin += Math.Max(0, gi.FreeMiB - margin);
      }

      double fileMiB = g.FileSize / MiB;
      if (fileMiB > freeAfterMargin)
        w.Add($"GGUF ~{fileMiB / 1024.0:F1} GiB больше доступного GPU-бюджета после fit-target (~{freeAfterMargin / 1024.0:F1} GiB). " +
              $"Обнаруженные устройства: {DescribeDevices(resolutions)}. " +
              "Часть весов почти наверняка уйдёт на CPU — это главный кандидат на низкий tok/s.");
    }

    if (p.ModeIndex == 0)
    {
      var devs = FitTargets.ParseDevices(p.DevicesText);
      var selected = new HashSet<string>(devs, StringComparer.OrdinalIgnoreCase);
      var desktopSelected = resolutions
        .Where(r => selected.Contains(r.Id, StringComparer.OrdinalIgnoreCase) && r.Role == GpuRole.Desktop)
        .ToList();

      if (desktopSelected.Count > 0)
      {
        foreach (var d in desktopSelected)
        {
          if (d.ReserveGiB <= AppDefaults.AggressiveReserveDesktopGiB)
            w.Add($"AGGRESSIVE: {d.Name} оставляет только {d.ReserveGiB:F1} GiB целевого запаса. " +
                  "Не открывай новые GPU-приложения во время работы модели; --fit-target не является hard-cap.");
          else if (d.ReserveGiB < AppDefaults.SafeReserveDesktopGiB)
            w.Add($"BALANCED: запас {d.Name} меньше SAFE {AppDefaults.SafeReserveDesktopGiB:F1} GiB. " +
                  "Используй только при стабильном наборе уже открытых приложений.");
        }
      }
      else if (resolutions.Any(r => selected.Contains(r.Id, StringComparer.OrdinalIgnoreCase) && r.Role != GpuRole.Unknown))
      {
      // Выбраны устройства с определённой ролью, но среди них нет «рабочего стола» (одна вычислительная карта).
        w.Add("Выбранные устройства — без рабочего стола (или роли не определены): это самый безопасный режим для новой/подозрительной модели и исключает риск llama-offload на системное видеокарту.");
      }
      else
      {
        // Ни одного устройства с определённой ролью (роли не определены / GPU не опрошены).
        if (p.Gpus.Count > 0)
          w.Add("Среди выбранных устройств роли не определены — проверьте, что имени карт распознаны верно. " +
                "Карта с рабочим столом в --device повышает риск llama-offload на новую/подозрительную модель.");
        else
          w.Add("GPU ещё не опрошены. Нажми «Обновить GPU» перед запуском, чтобы оценка свободной VRAM соответствовала текущему состоянию системы.");
      }
    }

    string fn = p.SelectedModelDisplayName;
    if (fn.IndexOf("Q8", StringComparison.OrdinalIgnoreCase) >= 0)
    {
      if (p.Gpus.Count > 0)
        w.Add($"Q8 — кандидат на CPU offload. Обнаруженные устройства: {DescribeDevices(resolutions)}. " +
              "Для агента обязательно сравни Q6/Q4 на той же задаче: меньший квант может оказаться не только быстрее, но и фактически полезнее.");
      else
        w.Add("Q8 — кандидат на CPU offload. GPU ещё не проверены — нажми «Обновить GPU чтобы оценка памяти соответствовала реальному железу. " +
              "Для агента обязательно сравни Q6/Q4 на той же задаче: меньший квант может оказаться не только быстрее, но и факчески полезнее.");
    }

    if (p.UBatch > p.Batch)
      w.Add("ubatch не должен быть больше batch. Уменьши -ub или увеличь -b.");

    // S03: findings валидации (Error/Warning/Info) — перед эвристическими подсказками.
    // Добавляются только те, которые не покрыты уже сгенерированным baseline-сообщением
    // (дедупликация по тексту): порядок и состав baseline сохраняются побайтово,
    // дубли (ubatch, cache-ram) не повторяются.
    var baselineTexts = new HashSet<string>(w, StringComparer.Ordinal);
    var uniqueFindings = new List<string>();
    foreach (var f in CommandValidation.Validate(p, g, cc))
      if (baselineTexts.Add(f.Text))
        uniqueFindings.Add(f.Text);
    for (int i = uniqueFindings.Count - 1; i >= 0; i--)
      w.Insert(0, uniqueFindings[i]);

    return w;
  }

  /// <summary>
  /// Перечисление обнаруженных устройств с VRAM и ролью для предупреждений. Роль Unknown показывается
  /// открыто («роль не определена»), чтобы консерративный запас был видим, а не умолчанием.
  /// </summary>
  private static string DescribeDevices(IReadOnlyList<DeviceReserveResolution> res)
    => string.Join(", ", res.Select(r => r.RoleUnknown
      ? $"{r.Name} ({r.TotalMiB} MiB, роль не определена)"
      : $"{r.Name} ({r.TotalMiB} MiB, {RoleLabel(r.Role)})"));

  private static string RoleLabel(GpuRole role) => role switch
  {
    GpuRole.Compute => "вычислительная",
    GpuRole.Desktop => "рабочий стол",
    _ => "не определена",
  };
}
