using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Globalization;

using LlmScanHelper.Models;
using LlmScanHelper.Models.Gpu;
using LlmScanHelper.Models.Settings;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Частичный класс: GPU layout (режим, устройства, резервы, разкладка) и опрос устройств.
  /// </summary>
  public sealed partial class MainViewModel
  {
    // ==================== GPU layout ====================

    private int _modeIndex = 0;
    public int ModeIndex
    {
      get => _modeIndex;
      set
      {
        if (Set(ref _modeIndex, value))
        {
          OnPropertyChanged(nameof(AutoModeActive));
          OnPropertyChanged(nameof(ManualModeActive));
          UpdateFitTargets();
          SaveSoon();
        }
      }
    }

    /// <summary>AUTO-режим (--fit on) — резервы активны, MANUAL-поля выключены.</summary>
    public bool AutoModeActive => ModeIndex == 0;

    /// <summary>MANUAL-режим — активны -ngl/--tensor-split/split-mode.</summary>
    public bool ManualModeActive => ModeIndex != 0;

    private string _devicesText = AppDefaults.DefaultDevices;
    public string DevicesText
    {
      get => _devicesText;
      set { if (Set(ref _devicesText, value)) { UpdateFitTargets(); SaveSoon(); } }
    }

    private string _splitMode = "layer";
    public string SplitMode { get => _splitMode; set { if (Set(ref _splitMode, value)) SaveSoon(); } }

    private double _reserveComputeGiB = AppDefaults.SafeReserveComputeGiB;
    public double ReserveComputeGiB
    {
      get => _reserveComputeGiB;
      set { if (Set(ref _reserveComputeGiB, value)) { UpdateFitTargets(); SaveSoon(); } }
    }

    private double _reserveDesktopGiB = AppDefaults.SafeReserveDesktopGiB;
    public double ReserveDesktopGiB
    {
      get => _reserveDesktopGiB;
      set
      {
        value = Math.Max(value, AppDefaults.MinDesktopReserveGiB); // ниже 2 GiB UI не предлагает
        if (Set(ref _reserveDesktopGiB, value))
        { UpdateFitTargets(); SaveSoon(); }
      }
    }

    private string _fitTargetsText = "fit-target: -";
    public string FitTargetsText { get => _fitTargetsText; private set => Set(ref _fitTargetsText, value); }

    // Каталога обнаруженных GPU для привязки (S9 §4.6.19). Строится заново после каждого опроса.
    public ObservableCollection<DeviceItemViewModel> CatalogItems { get; } = new();

    /// <summary>
    /// Причина, почему пресет не мог подобрать устройство по роли (пусто — устройство выбрано).
    /// По образцу MtpLockReason: роль-ориентированный пресет не подставляет устройство молча (§4.6.21).
    /// </summary>
    private string _presetsLockedReason = "";
    public string PresetsLockedReason { get => _presetsLockedReason; private set => Set(ref _presetsLockedReason, value); }

    private int _manualNglMax = 512;
    public int ManualNglMax
    {
      get => _manualNglMax;
      private set { if (Set(ref _manualNglMax, value)) OnPropertyChanged(nameof(ManualNgl)); }
    }

    private int _manualNgl = 0;
    public int ManualNgl
    {
      get => _manualNgl;
      set { value = Math.Clamp(value, 0, ManualNglMax); if (Set(ref _manualNgl, value)) SaveSoon(); }
    }

    private int _split0 = 3;
    public int Split0 { get => _split0; set { if (Set(ref _split0, value)) SaveSoon(); } }

    private int _split1 = 1;
    public int Split1 { get => _split1; set { if (Set(ref _split1, value)) SaveSoon(); } }

    // ==================== GPU ====================

    private string _gpuSummaryText = "GPU: не опрошены";
    public string GpuSummaryText { get => _gpuSummaryText; private set => Set(ref _gpuSummaryText, value); }

    private async Task RefreshGpusAsync()
    {
      GpuSummaryText = "GPU: опрос llama-server --list-devices...";
      var r = await GpuService.QueryAsync();

      if (!r.Ok)
      {
        _gpus = new List<GpuDeviceInfo>();
        GpuSummaryText = "GPU: llama-server --list-devices не удалось распарсить.\n" + r.Message;
        UpdateLayerEstimate();
        return;
      }

      _gpus = r.Devices;
      GpuSummaryText = "GPU: " + string.Join(" | ", _gpus.Select(g => g.ToString()));

      // Реальные CUDA-id в строку устройств (резервы/профиль — из каталога, не позиционно).
      DevicesText = string.Join(",", _gpus.Select(g => g.Id));

      // S9 §4.6: обновить раздел Devices в настройках и перестроить bindable-каталог.
      UpdateCatalogFromDetected(_gpus);

      UpdateFitTargets();
      UpdateLayerEstimate();
    }

    // ==================== Каталога GPU (S9 §4.6) ====================

    /// <summary>Порог резерва по ролям — тот же, что у резолюции в FitTargets/предупреждениях.</summary>
    private static readonly (double Compute, double Desktop, double MinDesktop) ReserveDefaults =
      (AppDefaults.SafeReserveComputeGiB, AppDefaults.SafeReserveDesktopGiB, AppDefaults.MinDesktopReserveGiB);

    /// <summary>Резолюция резерва для обнаруженных устройств из каталога (единый источник, Core).</summary>
    private IReadOnlyList<DeviceReserveResolution> ResolveCatalog() =>
      GpuReserveResolver.Resolve(_store.Settings.Devices, _gpus, ReserveDefaults.Compute, ReserveDefaults.Desktop, ReserveDefaults.MinDesktop);

    /// <summary>
    /// Обновить раздел Devices в настройках по фактическому опросу (S9 §4.6.17-.20): новая карта
    /// добавляется, существующая обновляет TotalMiB/LastSeenUtc; при первом обнаружении предлагаются
    /// роль и резерв (эвристика S8b); обнаруженные ранее, но сейчас отсутствующие карты не удаляются —
    /// лишь помечаются «не обнаружена» в bindable-каталоге. Сохранение — отложенное (SaveSoon).
    /// </summary>
    internal void UpdateCatalogFromDetected(IReadOnlyList<GpuDeviceInfo> detected)
    {
      var catalog = _store.Settings.Devices;
      foreach (var gpu in detected)
      {
        var entry = catalog.FirstOrDefault(x => x.Id.Equals(gpu.Id, StringComparison.OrdinalIgnoreCase))
                 ?? catalog.FirstOrDefault(x => x.Name.Equals(gpu.Name, StringComparison.OrdinalIgnoreCase));
        if (entry == null)
        {
          entry = new DeviceSettings { Id = gpu.Id, Name = gpu.Name };
          catalog.Add(entry);
        }
        entry.TotalMiB = gpu.TotalMiB;
        entry.LastSeenUtc = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);

        // При первом обнаружении предлагаем роль (из каталога нет) и резерв (эвристика S8b).
        if (string.IsNullOrWhiteSpace(entry.Role))
          entry.Role = ProposeRoleString(GpuReserveResolver.ProposeRole(gpu));
        if (!entry.ReserveEdited && entry.ReserveGiB <= 0.0)
        {
          var res = GpuReserveResolver.ResolveDevice(gpu, catalog, ReserveDefaults.Compute, ReserveDefaults.Desktop, ReserveDefaults.MinDesktop);
          entry.ReserveGiB = res.ReserveGiB;
        }
      }

      RebuildCatalogItems(detected);
      SaveSoon();
    }

    /// <summary>
    /// Тестовый хук: задать обнаруженные устройства и пересчитать каталог без вызова GpuService
    /// (S9 §4.6): устанавливает _gpus и обновляет раздел Devices + bindable-каталог.
    /// </summary>
    internal void DetectGpusForTest(IReadOnlyList<GpuDeviceInfo> detected)
    {
      _gpus = detected.ToList();
      UpdateCatalogFromDetected(detected);
    }

    /// <summary>Перестроить bindable-каталог из настроек + резолюции (S9 §4.6.19-.20).</summary>
    private void RebuildCatalogItems(IReadOnlyList<GpuDeviceInfo> detected)
    {
      var detectedIds = new HashSet<string>(detected.Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
      var byId = ResolveCatalog().ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

      CatalogItems.Clear();
      foreach (var entry in _store.Settings.Devices)
      {
        var gpu = detected.FirstOrDefault(g => g.Id.Equals(entry.Id, StringComparison.OrdinalIgnoreCase));
        var res = byId.TryGetValue(entry.Id, out var r) ? r : null;
        var item = new DeviceItemViewModel
        {
          Id = entry.Id,
          Name = entry.Name,
          TotalMiB = gpu?.TotalMiB ?? entry.TotalMiB,
          FreeMiB = gpu?.FreeMiB ?? 0,
          Role = entry.Role,
          ReserveGiB = res?.ReserveGiB ?? entry.ReserveGiB,
          Detected = detectedIds.Contains(entry.Id),
        };
        item.OnChanged = () => OnCatalogItemChanged(item);
        CatalogItems.Add(item);
      }
    }

    /// <summary>Изменение роли/резерва в каталоге (S9 §4.6.22): фиксировать, пересчитать, сохранить.</summary>
    private void OnCatalogItemChanged(DeviceItemViewModel item)
    {
      var catalog = _store.Settings.Devices;
      var entry = catalog.FirstOrDefault(x => x.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase))
               ?? catalog.FirstOrDefault(x => x.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase));
      if (entry == null)
        return;
      entry.Role = item.Role ?? "";
      entry.ReserveGiB = item.ReserveGiB;
      entry.ReserveEdited = true;   // ручная правка — авто- подстановка роли/резерва больше не переопределяет
      UpdateFitTargets();
      SaveSoon();
    }

    /// <summary>Строковая роль из enum GpuRole для каталога («compute»/«desktop»/пусто).</summary>
    private static string ProposeRoleString(GpuRole role) => role switch
    {
      GpuRole.Compute => "compute",
      GpuRole.Desktop => "desktop",
      _ => "",
    };

    /// <summary>
    /// Устройство по роли из каталога (S9 §4.6.21): возвращает Id первой карты нужной роли или null,
    /// если роль не определена надёжно (предложение Unknown). Причина — в <paramref name="reason"/>.
    /// </summary>
    private string? FindDeviceByRole(GpuRole role, out string reason)
    {
      var match = ResolveCatalog().FirstOrDefault(x => x.Role == role);
      if (match != null)
      {
        reason = "";
        return match.Id;
      }
      reason = role == GpuRole.Compute
        ? "Не найдена вычислительная карта — выберите устройство вручную."
        : "Не найдена карта с рабочим столом — выберите устройство вручную.";
      return null;
    }

    private void UpdateFitTargets()
    {
      var devs = FitTargets.ParseDevices(DevicesText);
      if (devs.Count == 0)
      {
        FitTargetsText = "fit-target: устройства не заданы";
        return;
      }
      var targets = FitTargets.CurrentFitTargetsMiB(_gpus, DevicesText, ReserveComputeGiB, ReserveDesktopGiB);
      FitTargetsText = "--fit-target " + string.Join(",", targets) + " MiB";
    }
  }
}
