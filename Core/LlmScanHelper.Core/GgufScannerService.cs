using System.IO;
using System.Text.RegularExpressions;

namespace LlmScanHelper.Models
{
  /// <summary>
  /// Сканер папки моделей: .gguf (кроме mmproj*) + publisher из пути + mmproj-файлы.
  /// Шарды одного набора (`stem-0000N-of-0000M.gguf` в одной папке) — одна запись каталога.
  /// Содержимое файлов не читается: только имена и размеры.
  /// </summary>
  public static class GgufScannerService
  {
    // Единственная схема имён, которую порождает llama.cpp (src/llama.cpp:544-593).
    private static readonly Regex ShardRx = new(
      @"^(?<stem>.+)-(?<no>\d{5})-of-(?<count>\d{5})\.gguf$",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public sealed class ScanResult
    {
      public List<ModelEntry> Models { get; init; } = new();

      public string? Error { get; init; }

      // Нефатальные предупреждения (например, не удалось прочитать один из каталогов).
      // Модели из успешно прочитанных каталогов всё равно возвращаются.
      public List<string> Warnings { get; init; } = new();
    }

    /// <summary>Сканирует все каталоги и объединяет найденные модели (логика «и»).
    /// Пустые/пробельные каталоги пропускаются. Ошибка чтения одного каталога не скрывает
    /// модели, успешно найденные в остальных — они попадают в Warnings.
    /// <see cref="ScanResult.Error"/> устанавливается, только если не задано ни одного
    /// непустого каталога или ни один каталог не прочитался.</summary>
    public static ScanResult ScanCatalogs(IEnumerable<string>? roots)
    {
      var models = new List<ModelEntry>();
      var warnings = new List<string>();
      var errors = new List<string>();
      bool anyRoot = false;
      bool readable = false;

      foreach (var root in roots ?? Enumerable.Empty<string>())
      {
        if (string.IsNullOrWhiteSpace(root)) continue;
        anyRoot = true;
        var res = Scan(root);
        if (res.Error != null)
        {
          warnings.Add(root + ": " + res.Error);
          errors.Add(root + ": " + res.Error);
        }
        else
        {
          readable = true;
          models.AddRange(res.Models);
          // E4: предупреждения внутреннего Scan() (например «потерянные MTP-головы») —
          // не фатальны, но должны дойти до UI, а не потеряться на уровне каталога.
          warnings.AddRange(res.Warnings);
        }
      }

      if (!anyRoot)
        return new ScanResult { Error = "Каталог с моделями не указан" };

      models.Sort((x, y) =>
      {
        int c = string.Compare(x.DisplayName, y.DisplayName, StringComparison.OrdinalIgnoreCase);
        return c != 0 ? c : string.Compare(x.FullPath, y.FullPath, StringComparison.OrdinalIgnoreCase);
      });

      if (!readable && errors.Count > 0)
        return new ScanResult { Error = "Не прочитать каталоги моделей: " + string.Join("; ", errors) };

      return new ScanResult { Models = models, Warnings = warnings };
    }

    public static ScanResult Scan(string root)
    {
      try
      {
        var models = new List<ModelEntry>();
        // локальные (нефатальные) предупреждения: «потерянные головы» и др.;
        // модели из прочитанного каталога всё равно возвращаются.
        var warnings = new List<string>();
        // папка (без регистра) -> (stem -> группа mmproj)
        var mmprojByDir = new Dictionary<string, Dictionary<string, MmprojGroup>>(StringComparer.OrdinalIgnoreCase);
        // папка + "\0" + stem (без регистра) -> группа шардов (одинаковый stem в разных папках не сливается)
        var groups = new Dictionary<string, SplitGroup>(StringComparer.OrdinalIgnoreCase);
        // папка -> найденные в ней головы (draft): путь-представитель + имя файла для ранжирования.
        // E4 (§13.3): привязка по папке, а не по имени — голова идёт ко всем Main той же папки.
        var headsByDir = new Dictionary<string, List<HeadRef>>(StringComparer.OrdinalIgnoreCase);
        // папка -> имена файлов голов — для предупреждения «потерянные головы».
        var headFilesByDir = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(root, "*.gguf", SearchOption.AllDirectories))
        {
          var name = Path.GetFileName(path);
          var dir = Path.GetDirectoryName(path) ?? "";

          if (name.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase))
          {
            AddMmproj(mmprojByDir, dir, name, path);
            continue;
          }

          if (TryParseShard(name, out var stem, out int no, out int count))
          {
            string key = dir + "\0" + stem.ToLowerInvariant();
            if (!groups.TryGetValue(key, out var grp))
              groups[key] = grp = new SplitGroup { Stem = stem };
            grp.Shards[no] = path;
            grp.Counts[no] = count;
          }
          else if (IsDraftName(Path.GetFileNameWithoutExtension(name)))
          {
            AddHead(headsByDir, headFilesByDir, dir, name, path);
          }
          else
          {
            models.Add(MakeSingle(path, name));
          }
        }

        // Шардовые наборы: draft-набор — одна голова (запись со split), обычный — модель.
        foreach (var grp in groups.Values)
        {
          if (IsDraftName(grp.Stem))
            AddHead(headsByDir, headFilesByDir, Path.GetDirectoryName(grp.Shards.Values.First()) ?? "", grp.Stem, grp.Shards.Values.First());
          else
            models.Add(grp.ToEntry());
        }

        models.Sort((x, y) =>
        {
          int c = string.Compare(x.DisplayName, y.DisplayName, StringComparison.OrdinalIgnoreCase);
          return c != 0 ? c : string.Compare(x.FullPath, y.FullPath, StringComparison.OrdinalIgnoreCase);
        });

        // E4: привязка внешних MTP-голов к моделям по папке + «потерянные головы».
        // Изоляция (m-2): падение привязки не должно стирать каталог — модели из этого каталога
        // всё равно возвращаются, о проблеме пишется предупреждение. Общий catch Scan() — как есть.
        try
        {
          AttachMtpHeads(models, headsByDir, headFilesByDir, warnings);
        }
        catch (Exception ex)
        {
          warnings.Add("привязка MTP-голов не выполнена: " + ex.Message);
        }

        // Локальные mmproj из той же папки: в LocalMmproj — по одному представителю на набор,
        // полный список шардов — в MmprojShardPaths.
        foreach (var m in models)
        {
          var dir = Path.GetDirectoryName(m.FullPath) ?? "";
          if (!mmprojByDir.TryGetValue(dir, out var gs)) continue;

          var ordered = gs.Values.OrderBy(g => g.Stem, StringComparer.OrdinalIgnoreCase).ToList();
          m.LocalMmproj.AddRange(ordered.Select(g => g.RepresentativePath));
          foreach (var g in ordered) m.MmprojShardPaths.AddRange(g.OrderedPaths);
        }

        // Внешние MTP-головы привязаны к родительской модели по папке выше (AttachMtpHeads с
        // warnings); «потерянные головы» тоже собраны в warnings. Warnings передаются дальше.
        return new ScanResult { Models = models, Warnings = warnings };
      }
      catch (Exception ex)
      {
        return new ScanResult { Error = ex.Message };
      }
    }

    private static ModelEntry MakeSingle(string path, string name)
    {
      string fileName = Path.GetFileNameWithoutExtension(name);
      string publisher = DetectPublisher(path);
      string display = string.IsNullOrEmpty(publisher) ? fileName : $"{fileName} [{publisher}]";

      return new ModelEntry
      {
        FullPath = path,
        FileName = fileName,
        Publisher = publisher,
        DisplayName = display,
        IsSplit = false,
        ShardPaths = new[] { path },
        ShardCount = 1,
        MissingShards = Array.Empty<int>(),
        TotalSizeBytes = FileSizeOrZero(path),
        Kind = ModelKind.Main
      };
    }

    /// <summary>Путь-представитель и имя файла одной привязанной головы (§13.3).</summary>
    private sealed class HeadRef
    {
      public required string Name { get; init; }
      public required string Path { get; init; }
    }

    private static void AddHead(Dictionary<string, List<HeadRef>> headsByDir,
      Dictionary<string, List<string>> headFilesByDir, string dir, string name, string path)
    {
      string fileName = Path.GetFileNameWithoutExtension(name);
      if (!headsByDir.TryGetValue(dir, out var heads))
        headsByDir[dir] = heads = new List<HeadRef>();
      heads.Add(new HeadRef { Name = fileName, Path = path });

      if (!headFilesByDir.TryGetValue(dir, out var files))
        headFilesByDir[dir] = files = new List<string>();
      files.Add(name);
    }

    /// <summary>
    /// E4 (§13.3): привязывает головы к моделям по папке. В папке с хотя бы одной Main-записью
    /// каждая голова попадает во все модели той же папки (ранжирование — «похожая» первой через
    /// E1); в папке без моделей головы нигде не показываются и о предупреждаются как «потерянные».
    /// Привязанные головы НЕ попадают в Models — они лежат в ExternalMtpHeads модели (F3: с типом).
    /// </summary>
    private static void AttachMtpHeads(List<ModelEntry> models,
      Dictionary<string, List<HeadRef>> headsByDir,
      Dictionary<string, List<string>> headFilesByDir,
      List<string> warnings)
    {
      foreach (var dir in headsByDir.Keys)
      {
        var heads = headsByDir[dir];
        if (heads.Count == 0) continue;

        // Ключи словарей — OrdinalIgnoreCase, поэтому и сравнение папок — без учёта регистра,
        // иначе при расхождении регистра головы объявляются «потерянными» (m-1).
        var mains = models.Where(m => SameDir(Path.GetDirectoryName(m.FullPath) ?? "", dir)).ToList();
        if (mains.Count == 0)
        {
          var files = string.Join(", ", headFilesByDir.TryGetValue(dir, out var f) ? f : new List<string>());
          warnings.Add($"потерянные MTP-головы (в папке нет ни одной модели): {files}");
          continue;
        }

        // F3/E2: тип — НА КАЖДУЮ голову (m-3): классифицируем по заголовку GGUF и храним в
        // ExternalMtpHead {Path,Kind}. Смесь типов в папке больше не глушит эмиссию — у каждой
        // головы свой тип; нечитаемая голова получает Unknown и о ней пишется warning.
        var headKinds = new Dictionary<string, ExternalMtpHeadKind>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in heads)
        {
          var kind = ClassifyHeadKind(h.Path);
          headKinds[h.Name] = kind;
          if (kind == ExternalMtpHeadKind.Unknown)
            warnings.Add($"нечитаемый тип внешней MTP-головы (заголовок GGUF не прочитался): {Path.GetFileName(h.Path)}");
        }

        foreach (var main in mains)
        {
          string modelStem = string.IsNullOrEmpty(main.FileName)
            ? Path.GetFileNameWithoutExtension(main.FullPath)
            : main.FileName;
          // Ранжирование имён («похожая» первой, E1), затем маппинг имени → ExternalMtpHead.
          var ordered = RankHeadsForModel(modelStem, heads);
          foreach (var h in ordered)
            main.ExternalMtpHeads.Add(new ExternalMtpHead { Path = h.Path, Kind = headKinds[h.Name] });
        }
      }
    }

    /// <summary>
    /// E2: тип одной головы по её GGUF-заголовку (header-only, веса не читаются). Есть
    /// <c>blk.&lt;block_count-1&gt;.nextn.eh_proj.weight</c> → <see cref="ExternalMtpHeadKind.Mtp"/>
    /// (draft-mtp); иначе <see cref="ExternalMtpHeadKind.Draft"/>. Исключение при чтении, неполный
    /// набор (<see cref="GgufInfo.MissingShardPaths"/>) или note о порче (<see cref="GgufInfo.IntegrityNote"/>)
    /// → <see cref="ExternalMtpHeadKind.Unknown"/> (скан не падает).
    /// </summary>
    private static ExternalMtpHeadKind ClassifyHeadKind(string headPath)
    {
      // Сигнатуры GGUF нет (пустой / не-GGUF / случайные байты) — голова просто без типа.
      if (!HasGgufMagic(headPath))
        return ExternalMtpHeadKind.Unknown;

      // Сигнатура есть, но заголовок не читается — порча: не глушим в Unknown молча, а бросаем
      // исключение, чтобы изоляция в AttachMtpHeads (m-2) вернула модели и сообщила о причине.
      GgufInfo g = GgufInfo.Read(headPath);

      // Неполный или нечистый набор не даёт права утверждать Draft — только Mtp подтверждён точно.
      if (g.MissingShardPaths.Count > 0 || (g.IntegrityNote ?? "").Length > 0)
        return ExternalMtpHeadKind.Unknown;

      return g.HasNextnEhProj ? ExternalMtpHeadKind.Mtp : ExternalMtpHeadKind.Draft;
    }

    // Считает первые 4 байта и сверяет с сигнатурой GGUF («GGUF», 0x47 0x47 0x55 0x46).
    // Нужно, чтобы отличить «заголовка просто нет» (Unknown, тихо) от «сигнатура есть, но порча»
    // (падение, которое изолируется в AttachMtpHeads, а не скрывается в Unknown).
    private static bool HasGgufMagic(string headPath)
    {
      try
      {
        using var fs = File.OpenRead(headPath);
        if (fs.Length < 4) return false;
        var magic = new byte[4];
        if (fs.Read(magic, 0, 4) != 4) return false;
        return magic[0] == 0x47 && magic[1] == 0x47 && magic[2] == 0x55 && magic[3] == 0x46;
      }
      catch
      {
        return false;
      }
    }

    // Сравнение папок без учёта регистра (ключи словарей — OrdinalIgnoreCase).
    private static bool SameDir(string a, string b) =>
      string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ранжирует головы папки под модель: «похожая» (после нормализации E1) — первой, затем
    /// остальные по убыванию общего префикса. Реюз RankCandidates: голова как кандидат, имя
    /// модели — эталон. Порядок голов при равенстве — как в каталоге (стабильно).
    /// </summary>
    private static IReadOnlyList<HeadRef> RankHeadsForModel(string modelStem, IEnumerable<HeadRef> heads)
    {
      var orderedNames = ModelNameNormalizer.RankCandidates(modelStem, heads.Select(h => h.Name));
      // Головы могут иметь одинаковые имена (например mtp-foo.gguf + shard-набор mtp-foo-*).
      // GroupBy по имени (OrdinalIgnoreCase) сохраняет дубликаты внутри группы — ToDictionary бы
      // бросил ArgumentException при коллизии и стер каталог (m-2). Порядок в группе — как в каталоге.
      var byGroup = heads
        .GroupBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
      var ordered = new List<HeadRef>();
      foreach (var name in orderedNames.Distinct(StringComparer.OrdinalIgnoreCase))
        if (byGroup.TryGetValue(name, out var group))
          ordered.AddRange(group);
      return ordered;
    }

    private static void AddMmproj(Dictionary<string, Dictionary<string, MmprojGroup>> byDir,
      string dir, string name, string path)
    {
      if (!byDir.TryGetValue(dir, out var gs))
        byDir[dir] = gs = new Dictionary<string, MmprojGroup>(StringComparer.OrdinalIgnoreCase);

      if (TryParseShard(name, out var stem, out int no, out _))
      {
        if (!gs.TryGetValue(stem, out var g)) gs[stem] = g = new MmprojGroup { Stem = stem };
        g.Paths[no] = path;
      }
      else
      {
        string stem2 = Path.GetFileNameWithoutExtension(name);
        if (!gs.TryGetValue(stem2, out var g)) gs[stem2] = g = new MmprojGroup { Stem = stem2 };
        g.Paths[0] = path; // одиночный проектор — без номера шарда
      }
    }

    private static bool TryParseShard(string fileName, out string stem, out int no, out int count)
    {
      stem = "";
      no = 0;
      count = 0;
      var m = ShardRx.Match(fileName);
      if (!m.Success) return false;
      if (!int.TryParse(m.Groups["no"].Value, out no)) return false;
      if (!int.TryParse(m.Groups["count"].Value, out count)) return false;
      stem = m.Groups["stem"].Value;
      return true;
    }

    /// <summary>Draft-модель (`--model-draft`): `mtp-…`, `draft-…` или `…-mtp…`/`…-draft…`.</summary>
    private static bool IsDraftName(string name)
    {
      if (name.StartsWith("mtp-", StringComparison.OrdinalIgnoreCase)) return true;
      if (name.StartsWith("draft-", StringComparison.OrdinalIgnoreCase)) return true;
      if (name.IndexOf("-draft", StringComparison.OrdinalIgnoreCase) >= 0) return true;
      if (name.IndexOf("-mtp", StringComparison.OrdinalIgnoreCase) >= 0) return true;
      return false;
    }

    /// <summary>
    private static long FileSizeOrZero(string path)
    {
      try { return new FileInfo(path).Length; } catch { return 0; }
    }

    private static string DetectPublisher(string path)
    {
      var dirs = Path.GetDirectoryName(path)?.Split(Path.DirectorySeparatorChar);
      if (dirs == null) return "";

      foreach (var d in dirs.Reverse())
      {
        if (d.Equals("models", StringComparison.OrdinalIgnoreCase) ||
          d.Equals("llstudio", StringComparison.OrdinalIgnoreCase))
          continue;

        if (d.Contains("unsloth", StringComparison.OrdinalIgnoreCase) ||
          d.Contains("lmstudio", StringComparison.OrdinalIgnoreCase) ||
          d.Contains("community", StringComparison.OrdinalIgnoreCase) ||
          d.Contains("mradermacher", StringComparison.OrdinalIgnoreCase) ||
          d.Contains("ornith", StringComparison.OrdinalIgnoreCase))
          return d;
      }
      return "";
    }

    /// <summary>Набор шардов одного stem в одной папке.</summary>
    private sealed class SplitGroup
    {
      public string Stem = "";
      public readonly SortedDictionary<int, string> Shards = new();
      public readonly Dictionary<int, int> Counts = new();

      public ModelEntry ToEntry()
      {
        int firstNo = Shards.Keys.First();
        int declaredCount = Counts[firstNo];

        var shardPaths = new List<string>(Shards.Count);
        long total = 0;
        foreach (var kv in Shards)
        {
          shardPaths.Add(kv.Value);
          total += FileSizeOrZero(kv.Value);
        }

        // Полный список отсутствующих номеров 1..ShardCount. count — 5 цифр, поэтому список ограничен.
        var missing = new List<int>();
        for (int i = 1; i <= declaredCount; i++)
          if (!Shards.ContainsKey(i)) missing.Add(i);

        string fullPath = Shards.TryGetValue(1, out var p1) ? p1 : Shards[firstNo];
        string publisher = DetectPublisher(fullPath);
        string display = string.IsNullOrEmpty(publisher) ? Stem : $"{Stem} [{publisher}]";

        return new ModelEntry
        {
          FullPath = fullPath,
          FileName = Stem,
          Publisher = publisher,
          DisplayName = display,
          IsSplit = true,
          ShardPaths = shardPaths,
          ShardCount = declaredCount,
          MissingShards = missing,
          TotalSizeBytes = total,
          Kind = ModelKind.Main
        };
      }
    }

    /// <summary>Набор mmproj-файлов одного stem в одной папке (может быть одиночным).</summary>
    private sealed class MmprojGroup
    {
      public string Stem = "";
      public readonly SortedDictionary<int, string> Paths = new();

      public string RepresentativePath =>
        Paths.TryGetValue(1, out var p1) ? p1 : (Paths.Count > 0 ? Paths.Values.First() : "");

      public IEnumerable<string> OrderedPaths => Paths.Values;
    }
  }
}
