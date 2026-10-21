namespace LlmScanHelper.Models.Gpu;

/// <summary>
/// Математика --fit-target: разбор устройств, перевод резервов GiB→MiB.
/// Перенесено из MainViewModel (UI.Common) — чистая доменная логика.
/// Резерв на устройство идёт через единую точку резолюции GpuReserveResolver — без брендовой
/// эвристики и без позиционного fallback «первая карта = compute, вторая = desktop».
/// </summary>
public static class FitTargets
{
  // Тело MainViewModel.SelectedDevices()
  public static List<string> ParseDevices(string devicesText) => (devicesText ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Where(x => x.Length > 0)
    .ToList();

  // Тело MainViewModel.GiBToMiB()
  public static int GiBToMiB(double gib) => (int)Math.Round(gib * 1024.0, MidpointRounding.AwayFromZero);

  // Резерв на одно устройство — через GpuReserveResolver (каталог пуст: роль по предложению).
  public static double ReserveForDeviceGiB(
    IReadOnlyList<GpuDeviceInfo> gpus, string deviceId,
    double reserveComputeGiB, double reserveDesktopGiB)
  {
    var gpu = gpus.FirstOrDefault(x => x.Id.Equals(deviceId, StringComparison.OrdinalIgnoreCase));
    if (gpu == null)
      // Устройство не обнаружено — консерративный дефолт (не ниже desktop-низа).
      return Math.Max(reserveComputeGiB, AppDefaults.MinDesktopReserveGiB);

    var resolution = GpuReserveResolver.ResolveDevice(
      gpu, Array.Empty<LlmScanHelper.Models.Settings.DeviceSettings>(),
      reserveComputeGiB, reserveDesktopGiB, AppDefaults.MinDesktopReserveGiB);
    return resolution.ReserveGiB;
  }

  // Текущие --fit-target в MiB (по одному резерву на устройство). Сигнатура совместима:
  // два последних аргумента — ролевые дефолты reserveComputeGiB / reserveDesktopGiB.
  public static List<int> CurrentFitTargetsMiB(
    IReadOnlyList<GpuDeviceInfo> gpus, string devicesText,
    double reserveComputeGiB, double reserveDesktopGiB)
  {
    var devs = ParseDevices(devicesText);
    var result = new List<int>();
    for (int i = 0; i < devs.Count; i++)
      result.Add(GiBToMiB(ReserveForDeviceGiB(gpus, devs[i], reserveComputeGiB, reserveDesktopGiB)));
    return result;
  }
}
