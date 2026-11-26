using LlmScanHelper.Models;
using LlmScanHelper.Models.Gpu;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Частичный класс: пресеты параметров (готовые профили запуска).
  /// </summary>
  public sealed partial class MainViewModel
  {
    // ==================== Пресеты ====================

    private enum PresetDevices { Combined, ComputeOnly, DesktopOnly }

    private void ApplyBaseAuto(double desktopReserveGiB, PresetDevices devices)
    {
      _suppressSave = true;
      try
      {
        Context = Math.Min(32768, MaxContext);
        KvK = "q8_0";
        KvV = "q8_0";
        Flash = "auto";
        ModeIndex = 0;
        // Выбор устройств по роли из каталога (S9 §4.6.21), а не поиском бренда в имени.
        SelectPresetDevices(devices);
        ReserveComputeGiB = AppDefaults.SafeReserveComputeGiB;
        ReserveDesktopGiB = Math.Max(desktopReserveGiB, AppDefaults.MinDesktopReserveGiB);
        Batch = 2048;
        UBatch = 512;
        Slots = 1;
        Threads = 0;
        ThreadsBatch = 0;
        CpuMaskBatch = 0;
        CpuStrictBatch = 0;
        CacheReuse = 256;
        SsePing = 15;
        Timeout = 7200;
        if (MtpAvailable)
          MtpChecked = false;
        // Пресет — общий шаблон: конкретную внешнюю голову не несём.
        ExternalMtpHeadPath = null;
        if (ReasoningAvailable)
        {
          ReasoningMode = "on";
          ReasonBudget = Math.Min(4096, 1_000_000);
        }
      }
      finally
      {
        _suppressSave = false;
      }

      UpdateFitTargets();
      SaveSoon();
    }

    /// <summary>
    /// Выбор устройств по пресету из каталога по роли (S9 §4.6.21): вычислительная / рабочий стол / обе.
    /// Если нужная роль не определена надёжно — устройство не подставляется молча, причина видна
    /// в <see cref="MainViewModel.Gpu.PresetsLockedReason"/> (по образцу MtpLockReason).
    /// </summary>
    private void SelectPresetDevices(PresetDevices devices)
    {
      switch (devices)
      {
        case PresetDevices.ComputeOnly:
          DevicesText = FindDeviceByRole(GpuRole.Compute, out var reason) ?? "";
          PresetsLockedReason = reason;
          break;
        case PresetDevices.DesktopOnly:
          DevicesText = FindDeviceByRole(GpuRole.Desktop, out reason) ?? "";
          PresetsLockedReason = reason;
          break;
        default:
        {
          var compute = FindDeviceByRole(GpuRole.Compute, out var cr);
          var desktop = FindDeviceByRole(GpuRole.Desktop, out var dr);
          if (compute == null || desktop == null)
          {
            DevicesText = "";
            PresetsLockedReason = cr ?? dr;
          }
          else
          {
            DevicesText = compute + "," + desktop;
            PresetsLockedReason = "";
          }
          break;
        }
      }
    }

    private void ApplyPresetDesktopOnly() => ApplyBaseAuto(AppDefaults.SafeReserveDesktopGiB, PresetDevices.DesktopOnly);

    private void ApplyPresetQ8()
    {
      ApplyBaseAuto(AppDefaults.SafeReserveDesktopGiB, PresetDevices.Combined);
      _suppressSave = true;
      try
      {
        Batch = 1024;
        UBatch = 256;
        CacheReuse = 256;
        SsePing = 10;
        Timeout = 10800;
      }
      finally { _suppressSave = false; }
      SaveSoon();
    }

    private void ApplyPresetComputeTuning()
    {
      ApplyBaseAuto(AppDefaults.SafeReserveDesktopGiB, PresetDevices.Combined);
      _suppressSave = true;
      try
      {
        Flash = "on";
        UBatch = 64; // ЭКСПЕРИМЕНТ: сравнить 64/128/256/512/1024
        CacheReuse = 0;
      }
      finally { _suppressSave = false; }
      SaveSoon();
    }
  }
}
