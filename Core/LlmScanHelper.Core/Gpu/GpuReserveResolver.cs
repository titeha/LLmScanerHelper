using System.Collections.Generic;
using System.Linq;
using LlmScanHelper.Models.Settings;

namespace LlmScanHelper.Models.Gpu;

/// <summary>
/// Результат резолюции резерва для одного устройства. Поля <see cref="Role"/> /
/// <see cref="ReserveGiB"/> / <see cref="Basis"/> используются предупреждениями, чтобы
/// показывать не «бренд», а фактическую роль и откуда взят резерв (видимость Unknown).
/// </summary>
public sealed class DeviceReserveResolution
{
  public required string Id { get; init; }
  public required string Name { get; init; }
  public required GpuRole Role { get; init; }

  /// <summary>Резерв свободной VRAM на устройстве в GiB (после нижних границ роли).</summary>
  public required double ReserveGiB { get; init; }

  /// <summary>Объём VRAM на момент опроса (всего), MiB — для перечисления устройств в предупреждениях.
  /// </summary>
  public int TotalMiB { get; init; }

  /// <summary>Свободно VRAM на момент опроса, MiB — для расчёта бюджета после fit-target.
  /// </summary>
  public int FreeMiB { get; init; }

  /// <summary>
  /// Откуда взялся резерв — для видимости в предупреждении:
  /// «каталог» (сохранённое значение), «роль:compute/desktop» (дефолт по роли),
  /// «роль:unknown+консервативно» (предложение по имени → консерративный запас).
  /// </summary>
  public required string Basis { get; init; }

  /// <summary>Роль не определена надёжно (не из каталога) — нужен консерративный запас и уведомление.</summary>
  public bool RoleUnknown => Role == GpuRole.Unknown;
}

/// <summary>
/// Резолюция резерва VRAM на устройство. Чистая функция: принимает каталог настроек
/// (<see cref="AppSettings.Devices"/>) и фактический список обнаруженных устройств, без
/// обращений к файлам, VM и UI. Единая точка резолюции для <c>FitTargets</c> и предупреждений.
///
/// Порядок приоритета (план v5 §3.2):
///   1. сохранённый в каталоге резерв для устройства (сопоставление по Id, затем по Name);
///   2. дефолт по роли (вычислительная / с рабочим столом);
///   3. консерративный дефолт при <see cref="GpuRole.Unknown"/> — не ниже максимума из
///      compute- и desktop-низов, чтобы случайно не дать 0.5 GiB картой с рабочим столом.
/// Позиционный fallback «первая карта = compute, вторая = desktop» здесь не применяется.
/// </summary>
public static class GpuReserveResolver
{
  /// <summary>
  /// Резолюция резерва для всех устройств одним вызовом (сохраняет порядок <paramref name="gpus"/>).
  /// </summary>
  public static IReadOnlyList<DeviceReserveResolution> Resolve(
    IReadOnlyList<DeviceSettings> catalog,
    IReadOnlyList<GpuDeviceInfo> gpus,
    double computeDefaultGiB,
    double desktopDefaultGiB,
    double minDesktopGiB)
  {
    catalog ??= Array.Empty<DeviceSettings>();
    var result = new List<DeviceReserveResolution>(gpus.Count);
    foreach (var gpu in gpus)
      result.Add(ResolveDevice(gpu, catalog, computeDefaultGiB, desktopDefaultGiB, minDesktopGiB));
    return result;
  }

  /// <summary>Резолюция резерва для одного устройства.</summary>
  public static DeviceReserveResolution ResolveDevice(
    GpuDeviceInfo gpu,
    IReadOnlyList<DeviceSettings> catalog,
    double computeDefaultGiB,
    double desktopDefaultGiB,
    double minDesktopGiB)
  {
    var entry = MatchEntry(catalog, gpu);

    if (entry != null)
    {
      // Запись каталога существует для этого устройства: авторитетен сохранённый резерв.
      // Роль берём из каталога, если она задана, иначе — предложение по умолчанию (для предупреждений).
      GpuRole role = ParseRole(entry.Role) ?? ProposeRole(gpu);
      double reserve = entry.ReserveGiB;

      if (!entry.ReserveEdited && reserve <= 0.0)
      {
        // Резерв ещё не задавали вручную — берём дефолт по роли, но не ниже её нижней границы.
        reserve = RoleDefault(role, computeDefaultGiB, desktopDefaultGiB, minDesktopGiB);
      }

      return new DeviceReserveResolution
      {
        Id = gpu.Id,
        Name = gpu.Name,
        Role = role,
        ReserveGiB = Math.Max(0.0, reserve),
        TotalMiB = gpu.TotalMiB,
        FreeMiB = gpu.FreeMiB,
        Basis = "каталог",
      };
    }

    // Записи в каталоге нет — роль предлагаем по имени (это предположение, а не факт).
    GpuRole proposed = ProposeRole(gpu);
    double proposedReserve = RoleDefault(proposed, computeDefaultGiB, desktopDefaultGiB, minDesktopGiB);
    return new DeviceReserveResolution
    {
      Id = gpu.Id,
      Name = gpu.Name,
      Role = proposed,
      ReserveGiB = proposedReserve,
      TotalMiB = gpu.TotalMiB,
      FreeMiB = gpu.FreeMiB,
      Basis = proposed switch
      {
        GpuRole.Compute => "роль:compute",
        GpuRole.Desktop => "роль:desktop",
        _ => "роль:unknown+консервативно",
      },
    };
  }

  /// <summary>
  /// Дефолтовый резерв по роли. Desktop — не ниже <paramref name="minDesktopGiB"/>;
  /// Unknown — консерративный (не ниже максимума из compute- и desktop-низов).
  /// </summary>
  private static double RoleDefault(GpuRole role, double computeDefaultGiB, double desktopDefaultGiB, double minDesktopGiB)
    => role switch
    {
      GpuRole.Compute => computeDefaultGiB,
      GpuRole.Desktop => Math.Max(desktopDefaultGiB, minDesktopGiB),
      _ => Math.Max(computeDefaultGiB, minDesktopGiB), // Unknown — консерративный запас
    };

  /// <summary>
  /// Находит запись каталога для устройства: сначала по <c>Id</c> (точная идентификация),
  /// затем по <c>Name</c> (порядок перечисления/бэкенд могут меняться между запусками).
  /// Возвращает первую подходящую запись — дубликаты не создаём и не дублируем резоллинг.
  /// </summary>
  private static DeviceSettings? MatchEntry(IReadOnlyList<DeviceSettings> catalog, GpuDeviceInfo gpu)
  {
    if (gpu.Id.Length > 0)
    {
      var byId = catalog.FirstOrDefault(x =>
        x.Id.Equals(gpu.Id, StringComparison.OrdinalIgnoreCase));
      if (byId != null) return byId;
    }

    if (!string.IsNullOrWhiteSpace(gpu.Name))
      return catalog.FirstOrDefault(x =>
        x.Name.Equals(gpu.Name, StringComparison.OrdinalIgnoreCase));

    return null;
  }

  /// <summary>Распознает строковую роль из каталога («compute»/«desktop»). Пустая/неизвестная → null.</summary>
  private static GpuRole? ParseRole(string? role)
  {
    if (string.IsNullOrWhiteSpace(role)) return null;
    return role.Trim().ToLowerInvariant() switch
    {
      "compute" => GpuRole.Compute,
      "desktop" => GpuRole.Desktop,
      _ => null,
    };
  }

  /// <summary>
  /// ПРЕДЛОЖЕНИЕ роли по умолчанию (эвристика по имени карты), а не факт.
  /// Авторитетна роль из каталога <see cref="AppSettings.Devices"/>. Если предложение —
  /// <see cref="GpuRole.Unknown"/>, для устройства применяется консерративный резерв и об этом
  /// сообщается в предупреждении, а не молча ставится compute-запас. Эвристика намеренно
  /// осторожна: неизвестная/нераспознанная карта считается «с рабочим столом» по консервативности.
  /// </summary>
  public static GpuRole ProposeRole(GpuDeviceInfo gpu)
  {
    string name = gpu.Name;

    if (IsComputeName(name)) return GpuRole.Compute;
    if (IsDesktopName(name)) return GpuRole.Desktop;
    return GpuRole.Unknown;
  }

  private static bool HasAny(string name, params string[] tokens)
    => tokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase));

  /// <summary>Признаки вычислительной (headless) карты в имени. Только устойчивые маркеры.</summary>
  private static bool IsComputeName(string name)
    => HasAny(name, "Tesla", "A100", "H100", "H800", "H200", "V100", "MI300", "MI250", "MI210", "MI300X");

  /// <summary>Признаки карты с рабочим столом/WDDM в имени. Консерративная ветка (есть вывод).</summary>
  private static bool IsDesktopName(string name)
    => HasAny(name, "GeForce", "GTX", "RTX", "Radeon", "RX ", "Arc", "Quadro", "Titan");
}
