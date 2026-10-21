namespace LlmScanHelper.Models.Gpu;

/// <summary>
/// Роль видеокарты в контексте раскладки по GPU:
/// <see cref="Compute"/> — вычислительная карта без рабочего стола/WDDM,
/// <see cref="Desktop"/> — карта с рабочим столом (WDDM),
/// <see cref="Unknown"/> — роль не определена.
/// </summary>
public enum GpuRole
{
  Unknown = 0,
  Compute = 1,
  Desktop = 2,
}
