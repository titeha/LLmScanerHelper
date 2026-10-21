namespace LlmScanHelper.Models.Settings
{
  /// <summary>
  /// Явные шаги миграции схемы settings.json. Миграция — это отдельная тестируемая единица,
  /// а не ветвистый код внутри <c>SettingsStore.Load</c>: каждый шаг — изолированный метод,
  /// порядок применения зафиксирован тестом (<c>SettingsV5MigrationTests</c>).
  ///
  /// Порядок шагов (стабильный контракт):
  ///   1. <see cref="MigrateCatalogs"/>  — мостик ModelsRoot (строка → список каталогов);
  ///   2. <see cref="MigrateReasoning"/> — мостик ReasoningChecked (bool → ReasoningMode);
  ///   3. <see cref="Migrate4To5"/>      — версия 4.0→5.0, мосты резервов VRAM (ReserveV100/Rtx → Compute/Desktop).
  ///
  /// Каждый шаг идемпотентен: повторный прогон по уже мигрированным данным ничего не ломает
  /// (мостики уже null → переносить нечего, версия уже "5.0").
  /// </summary>
  public static class SettingsMigrations
  {
    /// <summary>
    /// Мостик #1: старые файлы хранили корневой каталог моделей как строку <c>ModelsRoot</c>.
    /// Новый список <c>Catalogs</c> пуст при десериализации старого файла — подтягиваем ModelsRoot
    /// как единственный каталог, а мостиковое поле обнуляем. Для пустого/незаполненного ModelsRoot
    /// подставляется дефолт из AppDefaults. Шаг идемпотентен (мостик уже null → без изменений).
    /// </summary>
    public static void MigrateCatalogs(AppSettings s)
    {
      if (s.Catalogs.Count == 0 && !string.IsNullOrEmpty(s.ModelsRoot))
      {
        s.Catalogs = [s.ModelsRoot];
        s.SelectedCatalogIndex = 0;
        s.ModelsRoot = null;
      }
    }

    /// <summary>
    /// Мостик #2: старые файлы хранили режим рассуждений как bool <c>ReasoningChecked</c>.
    /// Переносим в <c>ReasoningMode</c> (true → "on", false → "off") и обнуляем мостик.
    /// Шаг идемпотентен (мостик уже null → без изменений).
    /// </summary>
    public static void MigrateReasoning(AppSettings s)
    {
      foreach (var ms in s.PerModel.Values)
      {
        if (ms.ReasoningChecked.HasValue)
        {
          ms.ReasoningMode = ms.ReasoningChecked.Value ? "on" : "off";
          ms.ReasoningChecked = null;
        }
      }
    }

    /// <summary>
    /// Миграция схемы 4.0 → 5.0: перенос пользовательских резервов VRAM из мостов
    /// <c>ReserveV100GiB</c>/<c>ReserveRtxGiB</c> в новые поля
    /// <c>ReserveComputeGiB</c>/<c>ReserveDesktopGiB</c> и обнуление мостов. Раздел
    /// <c>Devices</c> остаётся пустым (в v4 каталога нет); никакие значения резервов не теряются.
    /// Шаг идемпотен: если мосты уже null — ничего не меняется, версия не переписывается вниз.
    /// </summary>
    public static void Migrate4To5(AppSettings s)
    {
      // Перенос резервов из мостов в новые поля (мосты nullable — null, если в файле их не было).
      if (s.Global.ReserveV100GiB.HasValue)
      {
        s.Global.ReserveComputeGiB = s.Global.ReserveV100GiB.Value;
        s.Global.ReserveV100GiB = null;
      }
      if (s.Global.ReserveRtxGiB.HasValue)
      {
        s.Global.ReserveDesktopGiB = s.Global.ReserveRtxGiB.Value;
        s.Global.ReserveRtxGiB = null;
      }

      // Каталог карт в v4 отсутствовал — оставляем пустым (по умолчанию он уже новый список).
      if (s.Devices == null)
        s.Devices = new List<DeviceSettings>();

      // Помечаем схему как пятёрку. Не пишем вниз, если файл изначально был новее (это делает Load).
      s.SettingsVersion = "5.0";
    }
  }
}
