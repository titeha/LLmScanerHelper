using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LlmScanHelper.Models
{
  /// <summary>Опрос GPU через llama-server --list-devices (как в LINQPad-версии).</summary>
  public static class GpuService
  {
    // Идентификатор устройства — токен до двоеточия (CUDA0, Vulkan0, HIP0, SYCL0, Metal0, CPU0
    // или просто имя устройства «NAME:»). Формат строки: «ID: Name (Total MiB, Free MiB free)».
    // IgnoreCase — чтобы ловить «mib»/«free» в другом регистре; CultureInvariant — без влияния локали.
    private static readonly Regex DeviceLine = new(
      @"^\s*(\S+?):\s*(.+?)\s*\((\d+)\s+MiB,\s*(\d+)\s+MiB\s+free\)\s*$",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Task<GpuQueryResult> QueryAsync() => Task.Run(Query);

    /// <summary>Запускает llama-server --list-devices и парсит вывод.</summary>
    public static GpuQueryResult Query()
    {
      try
      {
        var psi = new ProcessStartInfo
        {
          FileName = "llama-server",
          Arguments = "--list-devices",
          UseShellExecute = false,
          RedirectStandardOutput = true,
          RedirectStandardError = true,
          CreateNoWindow = true
        };

        using var p = Process.Start(psi);
        if (p == null)
          return new GpuQueryResult { Ok = false, Message = "не удалось запустить llama-server" };

        string output = p.StandardOutput.ReadToEnd() + "\n" + p.StandardError.ReadToEnd();
        p.WaitForExit(15000);

        return Parse(output);
      }
      catch (Exception ex)
      {
        // Без исключений вовне — см. задание: нераспознанный вывод → Ok=false с сообщением.
        return new GpuQueryResult { Ok = false, Message = ex.Message };
      }
    }

    /// <summary>
    /// Парсинг вывода --list-devices в отдельную тестируемую функцию (без запуска процесса).
    /// Распознавает любой бэкенд (CUDA/Vulkan/HIP/SYCL/Metal/CPU/имя); формат числа MiB сохранён.
    /// Строки без формата устройства (логи ggml, предупреждения, пустые строки) пропускаются.
    /// Пустой/нераспорозанный вывод → Ok=false с сообщением, без исключений.
    /// </summary>
    public static GpuQueryResult Parse(string output)
    {
      var gpus = new List<GpuDeviceInfo>();
      foreach (string raw in (output ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
      {
        var m = DeviceLine.Match(raw);
        if (!m.Success) continue;

        gpus.Add(new GpuDeviceInfo
        {
          Id = m.Groups[1].Value.Trim(),
          Name = m.Groups[2].Value.Trim(),
          TotalMiB = int.Parse(m.Groups[3].Value),
          FreeMiB = int.Parse(m.Groups[4].Value)
        });
      }

      if (gpus.Count == 0)
        return new GpuQueryResult { Ok = false, Message = (output ?? "").Trim() };

      return new GpuQueryResult { Ok = true, Devices = gpus };
    }
  }
}
