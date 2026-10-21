using System.Collections.Generic;
using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using LlmScanHelper.Models.Gpu;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Динамические предупреждения (CommandWarnings): строятся из фактически обнаруженных GPU и их
/// VRAM, а не из хардкода железа. Наборы: 0/1/2 (одинаковых/разных)/3 GPU, FreeMiB=0, неизвестное
/// имя, роль Unknown, AGGRESSIVE/BALANCED/SAFE, «GPU не опрошены».
/// </summary>
public class GpuWarningsTests
{
  private const long GiB = 1024L * 1024L * 1024L;

  private static GgufInfo Gguf(long gib, bool q8 = true)
    => new()
    {
      Arch = "llama",
      BlockCount = 1,
      ContextLength = 131072,
      KvHeads = 8,
      HeadDim = 128,
      FileSize = gib * GiB,
      HasChatTemplate = true,
      ToolSupport = ToolSupportKind.No,
    };

  private const string Q8Model = "Ornith-1.5-9B-Q8_0";

  private static LlamaServerParams Params(List<GpuDeviceInfo> gpus, string devices,
      string model = Q8Model, double compute = AppDefaults.SafeReserveComputeGiB,
      double desktop = AppDefaults.SafeReserveDesktopGiB)
    => new()
    {
      ModeIndex = 0,
      DevicesText = devices,
      Gpus = gpus,
      SelectedModelDisplayName = model,
      ReserveComputeGiB = compute,
      ReserveDesktopGiB = desktop,
      SplitMode = "layer",
      JinjaChecked = false,
    };

  private static List<string> W(List<GpuDeviceInfo> gpus, string devices, Extra? e = null)
  {
    var p = Params(gpus, devices, e?.Model ?? Q8Model, e?.Compute ?? AppDefaults.SafeReserveComputeGiB,
      e?.Desktop ?? AppDefaults.SafeReserveDesktopGiB);
    return CommandWarnings.Build(p, Gguf(e?.GiB ?? 20L));
  }

  private static GpuDeviceInfo Gpu(string id, string name, int total, int free)
    => new() { Id = id, Name = name, TotalMiB = total, FreeMiB = free };

  // реальные числа владельца
  private static List<GpuDeviceInfo> OwnerGpus() => new()
  {
    Gpu("CUDA0", "Tesla V100-SXM2-16GB", 16383, 15072),
    Gpu("CUDA1", "NVIDIA GeForce RTX 3060", 12287, 11245),
  };

  [Fact]
  public void Q8_Без_Данных_GPU_Не_Утверждает_Железо()
  {
    var ws = W(new List<GpuDeviceInfo>(), "CUDA0,CUDA1");
    Assert.Contains(ws, x => x.Contains("CPU offload"));
    // Никаких утверждений о конкретном железе пользователя.
    Assert.All(ws, x => { Assert.DoesNotContain("16+12", x); Assert.DoesNotContain("V100 + RTX", x); });
  }

  [Fact]
  public void Q8_С_Двумя_Устройствами_Перечисляет_Фактические_Имя()
  {
    var ws = W(OwnerGpus(), "CUDA0,CUDA1");
    Assert.Contains(ws, x => x.Contains("CPU offload") && x.Contains("Tesla"));
    Assert.Contains(ws, x => x.Contains("GeForce"));
  }

  [Fact]
  public void Бюджет_Предупреждение_С_Перечислением_Устройств_И_VRAM()
  {
    // 30 GiB модель > бюджета после fit-target → предупреждение с перечислением устройств.
    var ws = W(OwnerGpus(), "CUDA0,CUDA1", e: new() { GiB = 30 });
    Assert.Contains(ws, x => x.Contains("больше доступного GPU-бюджета после fit-target"));
    Assert.Contains(ws, x => x.Contains("16383"));
    Assert.Contains(ws, x => x.Contains("12287"));
  }

  [Fact]
  public void AGGRESSIVE_По_Фактическому_Резерву_Дesktop()
  {
    var ws = W(OwnerGpus(), "CUDA0,CUDA1", e: new() { Desktop = AppDefaults.AggressiveReserveDesktopGiB });
    Assert.Contains(ws, x => x.Contains("AGGRESSIVE:"));
    Assert.Contains(ws, x => x.Contains("hard-cap"));
  }

  [Fact]
  public void BALANCED_По_Фактическому_Резерву_Дesktop()
  {
    var ws = W(OwnerGpus(), "CUDA0,CUDA1", e: new() { Desktop = AppDefaults.BalancedReserveDesktopGiB });
    Assert.Contains(ws, x => x.Contains("BALANCED:"));
  }

  [Fact]
  public void SAFE_Не_Выдаёт_AGGRESSIVE_И_BALANCED()
  {
    var ws = W(OwnerGpus(), "CUDA0,CUDA1"); // desktop = SafeReserveDesktopGiB = 3.0
    Assert.All(ws, x => { Assert.DoesNotContain("AGGRESSIVE:", x); Assert.DoesNotContain("BALANCED:", x); });
  }

  [Fact]
  public void Desktop_Не_Включена_Предупреждение_По_Роли()
  {
    var gpus = new List<GpuDeviceInfo> { Gpu("CUDA0", "Tesla V100-SXM2-16GB", 16383, 15072) };
    var ws = W(gpus, "CUDA0");
    Assert.Contains(ws, x => x.Contains("без рабочего стола"));
  }

  [Fact]
  public void ГПUE_Не_Опрошены_Упоминает_Обновление()
  {
    var ws = W(new List<GpuDeviceInfo>(), "CUDA0,CUDA1");
    Assert.Contains(ws, x => x.Contains("ещё не"));
    Assert.Contains(ws, x => x.Contains("GPU"));
  }

  [Fact]
  public void Роль_Unknown_Видимо_В_Предупреждении()
  {
    var gpus = new List<GpuDeviceInfo> { Gpu("CUDA0", "Some Unknown Chip 9999", 8000, 7000) };
    var ws = W(gpus, "CUDA0", e: new() { GiB = 30 });
    Assert.Contains(ws, x => x.Contains("не определена"));
  }

  [Fact]
  public void FreeMiB_Ноль_Не_Роняет_Парсинг_Предупреждений()
  {
    var gpus = new List<GpuDeviceInfo>
    {
      Gpu("CUDA0", "Tesla V100-SXM2-16GB", 16383, 15072),
      Gpu("CUDA1", "NVIDIA GeForce RTX 3060", 12287, 0),
    };
    var ws = W(gpus, "CUDA0,CUDA1");
    // Предупреждения строятся без исключений; margin обнуляется (Math.Max(0, ...)).
    Assert.NotEmpty(ws);
  }

  [Fact]
  public void Три_Устройства_Перечислены_Все()
  {
    var gpus = new List<GpuDeviceInfo>
    {
      Gpu("CUDA0", "Tesla A100", 16384, 16000),
      Gpu("CUDA1", "NVIDIA GeForce RTX 3060", 12287, 11000),
      Gpu("CUDA2", "NVIDIA GeForce RTX 3060", 12287, 11000),
    };
    var ws = W(gpus, "CUDA0,CUDA1,CUDA2", e: new() { GiB = 30 });
    Assert.Contains(ws, x => x.Contains("Tesla A100"));
    Assert.Contains(ws, x => x.Contains("GeForce RTX 3060"));
  }

  // Вспомогательный параметр для тестов (null-совместимо).
  private sealed record Extra(long? GiB = null, string? Model = null, double? Compute = null, double? Desktop = null);
}
