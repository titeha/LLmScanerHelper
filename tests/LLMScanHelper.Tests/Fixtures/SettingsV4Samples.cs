namespace LlmScanHelper.Tests.Fixtures;

/// <summary>
/// Реалистичные образы settings.json v4 для тестов миграции. Это НЕ реальный файл пользователя —
/// сгенерированные строки, которые хранятся только во временных файлах тестов (см. стоп-условия §11).
/// </summary>
public static class SettingsV4Samples
{
  /// <summary>
  /// Богатый v4-файл: каталоги (через ModelsRoot как строку), два профиля с ReasoningChecked,
  //  alias, MTP, jinja, mmproj, KV-типами и sampling. Резервы заданы мостами v4.
  /// </summary>
  public static string RichV4WithReserves() => """
    {
      "SettingsVersion": "4.0",
      "ModelsRoot": "W:\\LLStudio\\Models",
      "SelectedCatalogIndex": 0,
      "LastModelPath": "W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf",
      "Global": {
        "Host": "127.0.0.1",
        "Port": 12345,
        "Devices": "CUDA0,CUDA1",
        "ReserveV100GiB": 0.5,
        "ReserveRtxGiB": 3.0,
        "ModeIndex": 0,
        "SplitMode": "layer",
        "Batch": 2048,
        "UBatch": 512,
        "Slots": 2,
        "Threads": 8,
        "ThreadsBatch": 4,
        "PromptCache": true,
        "CacheReuse": 0,
        "SsePing": 15,
        "Timeout": 7200,
        "Perf": true,
        "SamplingEnabled": true,
        "Temp": 0.7,
        "TopK": 30,
        "TopP": 0.9,
        "MinP": 0.05,
        "RepeatPenalty": 1.1,
        "RepeatLastN": 64,
        "PresencePenalty": 0.1,
        "FrequencyPenalty": 0.05,
        "Seed": -1
      },
      "ReasonBudgetMessages": [
        "Your reasoning budget is exhausted. Provide your final answer now."
      ],
      "PerModel": {
        "W:\\LLStudio\\Models\\qwen3-vl-4b.Q4_K_M.gguf": {
          "Alias": "Qwen3-VL-4B",
          "Context": 16384,
          "KvK": "q8_0",
          "KvV": "q4_0",
          "Flash": "auto",
          "MtpChecked": true,
          "DraftMax": 5,
          "DraftMin": 2,
          "DraftP": 0.1,
          "DraftK": "q8_0",
          "DraftV": "q8_0",
          "ReasoningChecked": true,
          "ReasonBudget": 8192,
          "ReasonBudgetMessage": "",
          "UseJinja": true,
          "MmprojPath": "W:\\LLStudio\\Models\\mmproj-qwen3.gguf",
          "MmprojEnabled": true
        },
        "W:\\LLStudio\\Models\\gpt-oss-20b.Q4_K_M.gguf": {
          "Alias": "GPT-OSS-20B",
          "Context": 0,
          "KvK": "q8_0",
          "KvV": "q8_0",
          "Flash": "auto",
          "MtpChecked": false,
          "DraftMax": 3,
          "ReasoningChecked": false,
          "ReasonBudget": 4096,
          "UseJinja": false,
          "MmprojPath": "",
          "MmprojEnabled": false
        }
      }
    }
  """;

  /// <summary>
  /// v4-файл без резервов (мостов ReserveV100GiB/ReserveRtxGiB нет) — должны подставиться дефолты
  /// из AppDefaults при миграции.
  /// </summary>
  public static string RichV4WithoutReserves() => """
    {
      "SettingsVersion": "4.0",
      "ModelsRoot": "W:\\LLStudio\\Models",
      "Global": {
        "Host": "127.0.0.1",
        "Port": 12345,
        "Devices": "CUDA0,CUDA1",
        "ModeIndex": 1,
        "SplitMode": "layer",
        "ManualNgl": 33,
        "Slots": 1,
        "Threads": 0,
        "PromptCache": true,
        "SamplingEnabled": false
      },
      "PerModel": {
        "W:\\LLStudio\\Models\\phi-4.1Q3_K_S.gguf": {
          "Alias": "Phi-4.1",
          "Context": 32768,
          "KvK": "q4_0",
          "KvV": "q4_0",
          "ReasoningChecked": true
        }
      }
    }
  """;

  /// <summary>Почти пустой валидный v4 — только версия и пустые структуры.</summary>
  public static string MinimalV4() => """
    {
      "SettingsVersion": "4.0",
      "Catalogs": [],
      "Global": {},
      "ReasonBudgetMessages": [],
      "PerModel": {},
      "Devices": []
    }
  """;

  /// <summary>Абсолютно пустой объект — версия отсутствует, должен запуститься миграция + дефолты.</summary>
  public static string EmptyObject() => "{}";

  /// <summary>Чужая, более новая версия — приложение не должно роняться и не должно понижать версию.</summary>
  public static string FutureVersion60() => """
    {
      "SettingsVersion": "6.0",
      "Global": { "Host": "127.0.0.1", "Port": 12345 },
      "PerModel": {}
    }
  """;

  /// <summary>Перемодельная часть битая (непарсный JSON внутри PerModel), корень валиден.</summary>
  public static string PartialCorruptionPerModel() => """
    {
      "SettingsVersion": "4.0",
      "Global": { "Host": "127.0.0.1", "Port": 9999, "Slots": 5 },
      "PerModel": { "W:\\Models\\a.gguf": { "KvK": "q8_0", BROKEN } }
    }
  """;

  /// <summary>Битый корень целиком — должен уйти в .bad и дефолты.</summary>
  public static string BrokenRoot() => "{ this is not json at all ][";

  /// <summary>JSON-массив вместо объекта (враждебный ввод от Critic C).</summary>
  public static string JsonArrayInsteadOfObject() => "[]";
}
