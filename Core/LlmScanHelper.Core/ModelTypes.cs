namespace LlmScanHelper.Models
{
  /// <summary>Роль GGUF-файла в каталоге моделей: основная модель. Standalone draft-файлы
  /// (E4) в каталог `Models` не попадают — внешние MTP-головы живут в
  /// <see cref="ModelEntry.ExternalMtpHeads" />, поэтому значения ModelKind, отличного от
  /// <see cref="Main" />, в приложении не возникает.</summary>
  public enum ModelKind
  {
    Main = 0
  }

  /// <summary>
  /// E2: тип внешней MTP-головы, определённый по её GGUF-заголовку (заполняется при скане в
  /// <c>GgufScannerService.AttachMtpHeads</c>, кэшируется здесь — не в LoadModelAsync). Соответствует
  /// выбору --spec-type в E3: <see cref="Mtp"/> → <c>draft-mtp</c> (есть blk.&lt;last&gt;.nextn.eh_proj.weight),
  /// <see cref="Draft"/> → <c>draft-simple</c>, <see cref="Unknown"/> → не эмитить + warning
  /// (голова не прочиталась / нечитаема). F3: тип — НА КАЖДУЮ голову (m-3: смесь голов в папке
  /// больше не глушит эмиссию).
  /// </summary>
  public enum ExternalMtpHeadKind
  {
    Unknown = 0,
    Mtp = 1,
    Draft = 2
  }

  /// <summary>
  /// F3: одна внешняя MTP-голова (standalone draft-файл) с её типом, определённым по заголовку GGUF.
  /// Тип хранится НА ГОЛОВУ, а не на папку (m-3): в папке могут лежать головы разного типа, и каждая
  /// эмитит свой <c>--spec-type</c> независимо. <see cref="Path"/> — абсолютный путь к файлу (ключ
  /// выбора пользователя и персистентности); <see cref="Kind"/> — тип спекуляции для этой головы.
  /// </summary>
  public sealed record ExternalMtpHead
  {
    public required string Path { get; init; }
    public ExternalMtpHeadKind Kind { get; init; } = ExternalMtpHeadKind.Unknown;
  }

  /// <summary>
  /// Модель в списке (найденный .gguf, не mmproj). Шарды одного набора — одна запись:
  /// `FullPath`/`FileName` указывают на шард `00001` и stem соответственно.
  /// </summary>
  public sealed class ModelEntry
  {
    public string FullPath { get; init; } = "";   // для split — шард 00001 (или минимальный найденный)
    public string FileName { get; init; } = "";   // для split — stem без суффикса шарда
    public string Publisher { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public List<string> LocalMmproj { get; init; } = new(); // пути-представители mmproj рядом с моделью

    // E4/F3: внешние MTP-головы, привязанные к этой модели по папке (см. GgufScannerService).
    // Пустой список, если голов в папке нет. Каждая голова несёт свой тип (m-3): ExternalMtpHead
    // = { Path, Kind }. Упорядочены ранжировщиком E1 («похожая» первой). Работает как LocalMmproj:
    // список мутабельный, заполняется сканером через AddRange.
    public List<ExternalMtpHead> ExternalMtpHeads { get; init; } = new();

    // S3: группировка шардов (работает только по именам и размерам, содержимое не читается)
    public bool IsSplit { get; init; }
    public IReadOnlyList<string> ShardPaths { get; init; } = Array.Empty<string>(); // упорядочены по номеру
    public int ShardCount { get; init; } = 1;                  // из имени файла, не из метаданных
    public IReadOnlyList<int> MissingShards { get; init; } = Array.Empty<int>(); // 1-based номера
    public long TotalSizeBytes { get; init; }                  // сумма размеров найденных файлов
    public ModelKind Kind { get; init; } = ModelKind.Main;
    // Полный список mmproj-файлов рядом (включая все шарды проекторов); LocalMmproj — по одному на набор.
    public List<string> MmprojShardPaths { get; init; } = new();

    public override string ToString() => DisplayName;
  }

  /// <summary>mmproj-файл (мультимодальный проектор).</summary>
  public sealed class MmprojEntry
  {
    public string FullPath { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public long FileSize { get; init; }

    public override string ToString() => DisplayName;
  }

  /// <summary>Информация об одном GPU из llama-server --list-devices.</summary>
  public sealed class GpuDeviceInfo
  {
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int TotalMiB { get; set; }
    public int FreeMiB { get; set; }

    public override string ToString() => $"{Id}: {Name} ({FreeMiB}/{TotalMiB} MiB free)";

    public bool IsComputeClass() => Name.Contains("V100", StringComparison.OrdinalIgnoreCase);
    public bool IsDesktopClass() => Name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                    Name.Contains("RTX", StringComparison.OrdinalIgnoreCase);
  }

  /// <summary>Результат опроса llama-server --list-devices.</summary>
  public sealed class GpuQueryResult
  {
    public bool Ok { get; init; }
    public string Message { get; init; } = "";   // сообщение об ошибке / нераспарсенный вывод
    public List<GpuDeviceInfo> Devices { get; init; } = new();
  }
}
