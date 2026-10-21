using System.Collections.Generic;
using LlmScanHelper.Models;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// Парсер вывода --list-devices (GpuService.Parse): обобщённые бэкенды, регрессия на фактическом
/// CUDA-выводе, мусорный/пустой вывод, шум, разный регистр MiB/free. Парсинг без запуска процесса.
/// </summary>
public class GpuServiceParsingTests
{
  [Fact]
  public void Регрессия_Реальный_CUDA_Вывод_Владельца()
  {
    const string output =
      "Available devices:\n" +
      "  CUDA0: Tesla V100-SXM2-16GB (16383 MiB, 15072 MiB free)\n" +
      "  CUDA1: NVIDIA GeForce RTX 3060 (12287 MiB, 11245 MiB free)\n";

    var r = GpuService.Parse(output);

    Assert.True(r.Ok);
    Assert.Equal(2, r.Devices.Count);
    var v100 = r.Devices[0];
    Assert.Equal("CUDA0", v100.Id);
    Assert.Equal("Tesla V100-SXM2-16GB", v100.Name);
    Assert.Equal(16383, v100.TotalMiB);
    Assert.Equal(15072, v100.FreeMiB);
    var rtx = r.Devices[1];
    Assert.Equal("CUDA1", rtx.Id);
    Assert.Equal("NVIDIA GeForce RTX 3060", rtx.Name);
    Assert.Equal(12287, rtx.TotalMiB);
    Assert.Equal(11245, rtx.FreeMiB);
  }

  [Fact]
  public void Распознаются_Все_Бэкенды()
  {
    const string output =
      "Vulkan0: NVIDIA GeForce RTX 3060 (12287 MiB, 11000 MiB free)\n" +
      "HIP0: AMD Radeon RX 7900 XTX (24576 MiB, 24000 MiB free)\n" +
      "SYCL0: Intel Arc B580 (12288 MiB, 12000 MiB free)\n" +
      "Metal0: Apple M3 Max (15360 MiB, 15000 MiB free)\n" +
      "CPU0: Xeon (32768 MiB, 32000 MiB free)\n";

    var r = GpuService.Parse(output);

    Assert.True(r.Ok);
    Assert.Equal(5, r.Devices.Count);
    Assert.Equal("Vulkan0", r.Devices[0].Id);
    Assert.Equal("HIP0", r.Devices[1].Id);
    Assert.Equal("SYCL0", r.Devices[2].Id);
    Assert.Equal("Metal0", r.Devices[3].Id);
    Assert.Equal("CPU0", r.Devices[4].Id);
  }

  [Fact]
  public void Общее_Имя_Устройства_Без_Бэкенда()
  {
    var r = GpuService.Parse("MyComputeCard: Tesla A100 (16384 MiB, 16000 MiB free)\n");
    Assert.True(r.Ok);
    Assert.Equal("MyComputeCard", r.Devices[0].Id);
    Assert.Equal("Tesla A100", r.Devices[0].Name);
  }

  [Fact]
  public void FreeMiB_Ноль_Распознаётся()
  {
    var r = GpuService.Parse("CUDA0: Tesla V100 (16384 MiB, 0 MiB free)\n");
    Assert.True(r.Ok);
    Assert.Equal(0, r.Devices[0].FreeMiB);
  }

  [Fact]
  public void Разный_Регистр_MiB_Free()
  {
    var r = GpuService.Parse("CUDA0: Tesla V100 (16384 mib, 8000 mib FREE)\n");
    Assert.True(r.Ok);
    Assert.Equal(16384, r.Devices[0].TotalMiB);
    Assert.Equal(8000, r.Devices[0].FreeMiB);
  }

  [Fact]
  public void Мусорный_Вывод_Не_Распознаётся()
  {
    var r = GpuService.Parse("this is not a device line\nrandom text\n");
    Assert.False(r.Ok);
    Assert.Contains("not a device line", r.Message);
  }

  [Fact]
  public void Пустой_Вывод_Не_Распонаётся()
  {
    var r = GpuService.Parse("");
    Assert.False(r.Ok);
    Assert.Empty(r.Devices);
  }

  [Fact]
  public void Вывод_Шум_Парсит_Только_Устройства()
  {
    const string output =
      "ggml_build_commit = b49650adb\n" +
      "ggml_build_index = 11026\n" +
      "[llama-server] warning: some CUDA warning here\n" +
      "\n" +
      "Available devices:\n" +
      "  CUDA0: Tesla V100-SXM2-16GB (16383 MiB, 15072 MiB free)\n" +
      "  CUDA1: NVIDIA GeForce RTX 3060 (12287 MiB, 11245 MiB free)\n" +
      "Server listening on http://0.0.0.0:12345\n";

    var r = GpuService.Parse(output);

    Assert.True(r.Ok);
    Assert.Equal(2, r.Devices.Count);
    Assert.Equal("CUDA0", r.Devices[0].Id);
    Assert.Equal("CUDA1", r.Devices[1].Id);
  }
}
