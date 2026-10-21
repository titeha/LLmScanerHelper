using System.Collections.Generic;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Gpu;
using LlmScanHelper.Models.Settings;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Резолюция резерва по карте (GpuReserveResolver): три уровня приоритета, случай Unknown,
/// сопоставление записи каталога по Id и по Name, отсутствие дубликатов.
/// </summary>
public class GpuReserveResolverTests
{
  private const double Compute = AppDefaults.SafeReserveComputeGiB;   // 0.5
  private const double Desktop = AppDefaults.SafeReserveDesktopGiB;    // 3.0
  private const double MinDesktop = AppDefaults.MinDesktopReserveGiB;  // 2.0

  private static GpuDeviceInfo Gpu(string id, string name, int total = 1000, int free = 500)
    => new() { Id = id, Name = name, TotalMiB = total, FreeMiB = free };

  private static DeviceSettings Entry(string id, string name, string role, double reserve, bool edited = false)
    => new() { Id = id, Name = name, Role = role, ReserveGiB = reserve, ReserveEdited = edited };

  private static DeviceReserveResolution One(List<GpuDeviceInfo> gpus, List<DeviceSettings> catalog)
    => GpuReserveResolver.Resolve(catalog, gpus, Compute, Desktop, MinDesktop)[0];

  [Fact]
  public void Сохранённый_Резерв_Побеждает_Дефолт_Роли()
  {
    var gpu = Gpu("CUDA0", "Tesla A100");
    var cat = new List<DeviceSettings> { Entry("CUDA0", "Tesla A100", "compute", 7.0) };
    var r = One(new[] { gpu }.ToList(), cat);
    Assert.Equal(7.0, r.ReserveGiB);
    Assert.Equal(GpuRole.Compute, r.Role);
    Assert.Equal("каталог", r.Basis);
  }

  [Fact]
  public void Дефолт_Роли_Побеждает_Консерративный_Фоллбэк()
  {
    // Карта с рабочим столом без записи в каталоге: дефолт по роли (3 GiB), а не консерративный Unknown (2 GiB).
    var gpu = Gpu("Vulkan0", "NVIDIA GeForce RTX 3060");
    var r = One(new[] { gpu }.ToList(), new List<DeviceSettings>());
    Assert.Equal(GpuRole.Desktop, r.Role);
    Assert.Equal(Desktop, r.ReserveGiB);
    Assert.False(r.RoleUnknown);
  }

  [Fact]
  public void ReserveEdited_Узается_Даже_Если_Низко()
  {
    var gpu = Gpu("CUDA0", "Tesla V100-SXM2-16GB");
    var cat = new List<DeviceSettings> { Entry("CUDA0", "Tesla V100-SXM2-16GB", "compute", 0.25, edited: true) };
    var r = One(new[] { gpu }.ToList(), cat);
    Assert.Equal(0.25, r.ReserveGiB);
    Assert.Equal("каталог", r.Basis);
  }

  [Fact]
  public void MinDesktop_Нижняя_Граница_Для_Desktop()
  {
    // Дефолт desktop (1 GiB) ниже нижней границы → поднимается до MinDesktop (2 GiB).
    var gpu = Gpu("CUDA1", "NVIDIA GeForce RTX 2060");
    var r = GpuReserveResolver.ResolveDevice(gpu, new List<DeviceSettings>(), Compute, 1.0, MinDesktop);
    Assert.Equal(MinDesktop, r.ReserveGiB);
  }

  [Fact]
  public void Отствие_Записи_Каталога_Дефолт_По_Роли_Compute()
  {
    var gpu = Gpu("HIP0", "NVIDIA A100");
    var r = One(new[] { gpu }.ToList(), new List<DeviceSettings>());
    Assert.Equal(GpuRole.Compute, r.Role);
    Assert.Equal(Compute, r.ReserveGiB);
  }

  [Fact]
  public void Unknown_Консерратно_И_Видимо()
  {
    var gpu = Gpu("SYCL0", "Some Weird Card XYZ");
    var r = One(new[] { gpu }.ToList(), new List<DeviceSettings>());
    Assert.Equal(GpuRole.Unknown, r.Role);
    Assert.True(r.RoleUnknown);
    // Консервативно: не ниже максимума из compute- и desktop-низов (= MinDesktop).
    Assert.Equal(MinDesktop, r.ReserveGiB);
    Assert.Contains("unknown", r.Basis);
  }

  [Fact]
  public void Сопоставление_По_Имям_При_Смене_Идентификатора()
  {
    // В каталоге запись с Id=CUDA0, но в этом запуске карта определилась как Vulkan2 (то же имя).
    var gpu = Gpu("Vulkan2", "Tesla V100-SXM2-16GB");
    var cat = new List<DeviceSettings> { Entry("CUDA0", "Tesla V100-SXM2-16GB", "compute", 4.0) };
    var r = One(new[] { gpu }.ToList(), cat);
    Assert.Equal(4.0, r.ReserveGiB); // резерв из записи, найденной по имени
    Assert.Equal("каталог", r.Basis);
  }

  [Fact]
  public void По_Ид_Победжает_По_Имям()
  {
    // Два записи с разным Id и ОДНИМ именем. Устройство сопоставляется по точному Id.
    var gpu = Gpu("CUDA1", "Shared Name");
    var cat = new List<DeviceSettings>
    {
      Entry("CUDA0", "Shared Name", "compute", 1.0),   // совпадает только по имени
      Entry("CUDA1", "Other Name", "desktop", 9.0),    // совпадает по Id
    };
    var r = One(new[] { gpu }.ToList(), cat);
    Assert.Equal(9.0, r.ReserveGiB);
  }

  [Fact]
  public void Запись_Отстствующей_Карты_Не_Участвует_В_Резолюции()
  {
    // Каталог содержит запись для карты, которой нет среди обнаруженных → она не появляется.
    var gpu = Gpu("CUDA0", "Tesla A100");
    var cat = new List<DeviceSettings>
    {
      Entry("CUDA9", "Absent Card", "compute", 4.0),
    };
    var res = GpuReserveResolver.Resolve(cat, new[] { gpu }.ToList(), Compute, Desktop, MinDesktop);
    Assert.Single(res);
    Assert.Equal("CUDA0", res[0].Id);
  }

  [Fact]
  public void Несколько_Устройств_Один_Результат_Без_Дублей()
  {
    var gpus = new List<GpuDeviceInfo>
    {
      Gpu("CUDA0", "Tesla A100"),
      Gpu("CUDA1", "NVIDIA GeForce RTX 3060"),
    };
    var res = GpuReserveResolver.Resolve(new List<DeviceSettings>(), gpus, Compute, Desktop, MinDesktop);
    Assert.Equal(2, res.Count);
    var ids = new HashSet<string>();
    foreach (var r in res) ids.Add(r.Id);
    Assert.Equal(2, ids.Count); // дубликатов нет
  }

  [Fact]
  public void Известное_ИмяС_Кириллицей_Не_Распознаётся_Консертивно()
  {
    var gpu = Gpu("CUDA0", "Видеокарта Супер");
    var r = One(new[] { gpu }.ToList(), new List<DeviceSettings>());
    Assert.Equal(GpuRole.Unknown, r.Role);
    Assert.True(r.RoleUnknown);
    Assert.Equal(MinDesktop, r.ReserveGiB);
  }
}
