using LlmScanHelper.Models.Command;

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
  ///   3. <see cref="Migrate4To5"/>      — версия 4.0→5.0, мосты резервов VRAM (ReserveV100/Rtx → Compute/Desktop);
  ///   4. <see cref="MigratePerModel"/>  — версия 5.0→5.1, по-модельные серверные параметры
  ///     (Batch/UBatch/Slots/Threads, кэш/KV, режим/лимит контекста, sampling) переносятся
  ///     из Global в профиль модели, если профиль ещё не задавал это поле (маркер — дефолт AppDefaults).
  ///
  /// Каждый шаг идемпотентен: повторный прогон по уже мигрированным данным ничего не ломает
  /// (мостики уже null → переносить нечего, версии уже повышены, а копирование дефолта в дефолт — без изменений).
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

    /// <summary>
    /// Миграция схемы 5.0 → 5.1: по-модельные серверные параметры.
    ///
    /// Ранее Batch/UBatch/Slots/Threads, кэш/KV-механики, режим и перслотный лимит контекста,
    /// а также sampling хранились в Global (один набор на всё приложение). F6 делает их
    /// индивидуальными: значения из Global переносятся в каждый существующий профиль модели,
    /// если профиль не задавало это поле явно (маркер «не задано» — дефолт из AppDefaults).
    /// Глобальные поля остаются в схеме как шаблон дефолтов для новых моделей.
    ///
    /// Шаг идемпотентен: для уже мигрированного профиля переносимые поля уже не равны дефолту
    /// (или равны дефолту в обоих случаях — копирование без изменений), версия уже «5.1».
    /// </summary>
    public static void MigratePerModel(AppSettings s)
    {
      // Для каждого существующего профиля «запекаем» глобальные дефолты в переносимые поля,
      // если профиль их не задавал. Версию поднимаем последним шагом.
      foreach (var ms in s.PerModel.Values)
        ApplyGlobalDefaultsToModel(ms, s.Global);

      // Помечаем схему как 5.1. Не пишем вниз, если файл изначально был новее (this делает Load).
      s.SettingsVersion = "5.1";
    }

    /// <summary>
    /// Копирует переносимые (по-модельные) поля из глобального шаблона в профиль, только если
    /// профиль не задавал поле явно (маркер «не задано» — дефолт из AppDefaults / Default / null).
    /// Общий для <see cref="MigratePerModel"/> (существующие профили) и новых моделей
    /// (<c>SettingsStore.GetOrCreateModel</c>): для новой модели все поля на дефолте → копируются все.
    /// Импотентен: повторяное вызов с уже заданными полями ничего не меняет.
    /// </summary>
    internal static void ApplyGlobalDefaultsToModel(ModelSettings ms, GlobalParams g)
    {
      // Режим/лимит/кэш/KV (аналогично GlobalParams: Default/null = «не задано»).
      if (ms.Mode == ContextMode.TotalPool) ms.Mode = g.Mode;
      if (ms.PerSlotContextLimit == null) ms.PerSlotContextLimit = g.PerSlotContextLimit;
      if (ms.KvOffload == TriStateFlag.Default) ms.KvOffload = g.KvOffload;
      if (ms.CacheRamMiB == null) ms.CacheRamMiB = g.CacheRamMiB;
      if (ms.CacheIdleSlots == TriStateFlag.Default) ms.CacheIdleSlots = g.CacheIdleSlots;

      // Нагрузка под модель (дефолт AppDefaults = «не задано»).
      if (ms.Batch == AppDefaults.DefaultBatch) ms.Batch = g.Batch;
      if (ms.UBatch == AppDefaults.DefaultUBatch) ms.UBatch = g.UBatch;
      if (ms.Slots == AppDefaults.DefaultSlots) ms.Slots = g.Slots;
      if (ms.Threads == 0) ms.Threads = g.Threads;

      // Sampling (дефолты нейтральны, эмитятся только при активации).
      if (ms.SamplingEnabled == AppDefaults.DefaultSamplingEnabled) ms.SamplingEnabled = g.SamplingEnabled;
      if (ms.Temp == AppDefaults.DefaultTemp) ms.Temp = g.Temp;
      if (ms.TopK == AppDefaults.DefaultTopK) ms.TopK = g.TopK;
      if (ms.TopP == AppDefaults.DefaultTopP) ms.TopP = g.TopP;
      if (ms.MinP == AppDefaults.DefaultMinP) ms.MinP = g.MinP;
      if (ms.RepeatPenalty == AppDefaults.DefaultRepeatPenalty) ms.RepeatPenalty = g.RepeatPenalty;
      if (ms.RepeatLastN == AppDefaults.DefaultRepeatLastN) ms.RepeatLastN = g.RepeatLastN;
      if (ms.PresencePenalty == AppDefaults.DefaultPresencePenalty) ms.PresencePenalty = g.PresencePenalty;
      if (ms.FrequencyPenalty == AppDefaults.DefaultFrequencyPenalty) ms.FrequencyPenalty = g.FrequencyPenalty;
      if (ms.Seed == AppDefaults.DefaultSeed) ms.Seed = g.Seed;
    }
  }
}
