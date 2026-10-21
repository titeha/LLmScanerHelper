namespace LlmScanHelper.Models.Settings
{
  /// <summary>
  /// Одна запись каталога обнаруанных видеокарт (раздел <see cref="AppSettings.Devices"/>).
  /// Схема закреплена в плане v5 (§3.2) и в задании S07 (§4.3 п.11).
  ///
  /// Раздел только ХРАНИТСЯ: обнаружение, сопоставление с профилями и резолюция резерва —
  /// отдельные шаги (S8b/S9), не залезают сюда с логикой.
  /// </summary>
  public sealed class DeviceSettings
  {
    /// <summary>Идентификатор устройства на момент опроса (CUDA0 / Vulkan0 / …). Меняется между запусками — не ключ сопоставления.</summary>
    public string Id { get; set; } = "";

    /// <summary>Читаемое имя карты — стабильный ключ сопоставления между запусками.</summary>
    public string Name { get; set; } = "";

    /// <summary>Объём в MiB по последнему опросу (null-совместимо: 0, если неизвестно).</summary>
    public int TotalMiB { get; set; }

    /// <summary>Роль карты: "compute" (вычислительная), "desktop" (с рабочим столом) или "" (не определена). Строка — стабильная сериализация.</summary>
    public string Role { get; set; } = "";

    /// <summary>Пользовательский резерв VRAM в GiB для этой карты.</summary>
    public double ReserveGiB { get; set; }

    /// <summary>Ровно true, если резерв правился вручную — авто- подстановка роли не переопределяет.</summary>
    public bool ReserveEdited { get; set; }

    /// <summary>Когда карта последний раз обнаружена (ISO 8601, UTC). Пусто, если опрос ещё не проводился.</summary>
    public string LastSeenUtc { get; set; } = "";
  }
}
