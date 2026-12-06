using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// S3: группировка шардов в сканере каталога. Работает только по именам и размерам,
/// содержимое файлов не читается. Каталоги — временные (<see cref="TempDir"/>).
/// </summary>
public class GgufScannerGroupingTests
{
    private static string MakeFile(string dir, string name, int size = 0)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    // ===================== группировка шардов =====================

    [Fact]
    public void Шесть_шардов_дают_одну_запись()
    {
        using var tmp = new TempDir();
        for (int i = 1; i <= 6; i++)
            MakeFile(tmp.Dir, $"model-{i:D5}-of-{6:D5}.gguf", i);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        var m = Assert.Single(res.Models);
        Assert.True(m.IsSplit);
        Assert.Equal("model", m.FileName);
        Assert.Equal(6, m.ShardCount);
        Assert.Equal(6, m.ShardPaths.Count);
        Assert.Equal(21L, m.TotalSizeBytes);
        Assert.Empty(m.MissingShards);
        Assert.Equal(ModelKind.Main, m.Kind);

        // FullPath — именно шард 00001 (его грузит llama.cpp), ShardPaths упорядочены.
        Assert.Equal(Path.Combine(tmp.Dir, "model-00001-of-00006.gguf"), m.FullPath);
        Assert.Equal("model-00001-of-00006.gguf", Path.GetFileName(m.ShardPaths[0]));
        Assert.Equal("model-00006-of-00006.gguf", Path.GetFileName(m.ShardPaths[5]));
    }

    [Fact]
    public void Неполный_набор_называет_отсутствующие_номера()
    {
        using var tmp = new TempDir();
        foreach (int i in new[] { 1, 3, 4 })
            MakeFile(tmp.Dir, $"model-{i:D5}-of-{6:D5}.gguf", 1);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        var m = Assert.Single(res.Models);
        Assert.Equal(6, m.ShardCount);
        Assert.Equal(new[] { 2, 5, 6 }, m.MissingShards);
        Assert.Equal(3, m.ShardPaths.Count);
        Assert.Equal(3L, m.TotalSizeBytes);
    }

    [Fact]
    public void Отсутствие_шарда_1_не_ломает_запись()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "model-00002-of-00004.gguf", 1);
        MakeFile(tmp.Dir, "model-00003-of-00004.gguf", 1);

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.True(m.IsSplit);
        // FullPath = минимальный найденный шард, а отсутствие 1 видно в MissingShards.
        Assert.Equal(Path.Combine(tmp.Dir, "model-00002-of-00004.gguf"), m.FullPath);
        Assert.Equal(new[] { 1, 4 }, m.MissingShards);
    }

    [Fact]
    public void Смешанная_папка_группирует_шарды_и_mmproj()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "alpha-00001-of-00002.gguf", 10);
        MakeFile(tmp.Dir, "alpha-00002-of-00002.gguf", 20);
        MakeFile(tmp.Dir, "beta-00001-of-00003.gguf", 5);
        MakeFile(tmp.Dir, "lonely.gguf", 7);
        MakeFile(tmp.Dir, "mmproj-BF16.gguf", 3);
        MakeFile(tmp.Dir, "mmproj-proj-00001-of-00002.gguf", 1);
        MakeFile(tmp.Dir, "mmproj-proj-00002-of-00002.gguf", 2);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        Assert.Equal(3, res.Models.Count); // alpha, beta, lonely — mmproj не модели
        Assert.DoesNotContain(res.Models, m => m.FileName.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase));

        var alpha = res.Models.Single(m => m.FileName == "alpha");
        Assert.Equal(30L, alpha.TotalSizeBytes);

        // В LocalMmproj — по одному представителю на набор проектора (первый шард).
        Assert.Equal(2, alpha.LocalMmproj.Count);
        Assert.Contains(Path.Combine(tmp.Dir, "mmproj-BF16.gguf"), alpha.LocalMmproj);
        Assert.Contains(Path.Combine(tmp.Dir, "mmproj-proj-00001-of-00002.gguf"), alpha.LocalMmproj);
        Assert.DoesNotContain(Path.Combine(tmp.Dir, "mmproj-proj-00002-of-00002.gguf"), alpha.LocalMmproj);

        // Полный список (все шарды проекторов) доступен отдельно.
        Assert.Equal(3, alpha.MmprojShardPaths.Count);
        Assert.Contains(Path.Combine(tmp.Dir, "mmproj-proj-00002-of-00002.gguf"), alpha.MmprojShardPaths);

        var beta = res.Models.Single(m => m.FileName == "beta");
        Assert.Equal(new[] { 2, 3 }, beta.MissingShards);
    }

    // ===================== привязка MTP-голов (E4: привязка по папке + ранжирование) =====================

    [Fact]
    public void Голова_без_совпадения_имени_в_той_же_папке_привязывается()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "SomeModel-Q8_0.gguf", 100);
        MakeFile(tmp.Dir, "mtp-Ornith-head-Q8_0.gguf", 50); // имя не связано с моделью

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        // Привязанная голова НЕ в каталоге моделей.
        Assert.Single(res.Models);
        var m = res.Models[0];
        Assert.Equal("SomeModel-Q8_0", m.FileName);
        Assert.Single(m.ExternalMtpHeads);
        Assert.Equal(Path.Combine(tmp.Dir, "mtp-Ornith-head-Q8_0.gguf"), m.ExternalMtpHeads[0].Path);
    }

    [Fact]
    public void Похожие_голова_ранжируется_первой()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Alpha-Q8_0.gguf", 100);
        MakeFile(tmp.Dir, "mtp-Beta-head-Q8_0.gguf", 30);   // не совпадает с именем модели
        MakeFile(tmp.Dir, "mtp-Alpha-shared-Q8_0.gguf", 40); // совпадает с именем модели

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Equal(2, m.ExternalMtpHeads.Count);
        // «похожая» (mtp-Alpha-…) первее, чем несвязанная (mtp-Beta-…).
        Assert.Equal("mtp-Alpha-shared-Q8_0.gguf", Path.GetFileName(m.ExternalMtpHeads[0].Path));
        Assert.Equal("mtp-Beta-head-Q8_0.gguf", Path.GetFileName(m.ExternalMtpHeads[1].Path));
    }

    [Fact]
    public void По_папке_голова_идут_ко_всем_моделям_и_не_в_каталоге()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "ModelA-Q8_0.gguf", 100);
        MakeFile(tmp.Dir, "ModelB-Q8_0.gguf", 100);
        MakeFile(tmp.Dir, "mtp-Head-Q8_0.gguf", 40);
        MakeFile(tmp.Dir, "mtp-Head-shared-Q8_0.gguf", 40);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Equal(2, res.Models.Count);
        Assert.All(res.Models, m => Assert.Equal(2, m.ExternalMtpHeads.Count));
        // голов в каталоге моделей нет вообще.
        Assert.DoesNotContain(res.Models, m => IsExternalHead(m.FileName));
    }

    [Fact]
    public void Draft_шард_набор_привязывается_одной_записью_к_моделям_папки()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model-Q8_0.gguf", 100);
        MakeFile(tmp.Dir, "mtp-Model-00001-of-00002.gguf", 30);
        MakeFile(tmp.Dir, "mtp-Model-00002-of-00002.gguf", 30);

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Equal("Model-Q8_0", m.FileName);
        Assert.Single(m.ExternalMtpHeads);
        // представитель — шард 00001.
        Assert.Equal(Path.Combine(tmp.Dir, "mtp-Model-00001-of-00002.gguf"), m.ExternalMtpHeads[0].Path);
    }

    [Fact]
    public void Папка_только_с_головой_даёт_предупреждение_и_ноль_моделей()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "mtp-Ornith-head-Q8_0.gguf", 50);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        Assert.Empty(res.Models);
        var w = Assert.Single(res.Warnings);
        Assert.Contains("потерянные MTP-головы", w);
        Assert.Contains("mtp-Ornith-head-Q8_0.gguf", w);
    }

    [Fact]
    public void Голова_из_подпапки_к_модели_родителя_не_привязывается()
    {
        using var tmp = new TempDir();
        var sub = Path.Combine(tmp.Dir, "sub");
        MakeFile(tmp.Dir, "Model-Q8_0.gguf", 100);
        MakeFile(sub, "mtp-Ornith-head-Q8_0.gguf", 50);

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Empty(m.ExternalMtpHeads);
        // голова из подпапки — потерянная (в подпапке нет модели).
        var w = Assert.Single(res.Warnings);
        Assert.Contains("потерянные MTP-головы", w);
    }

    [Fact]
    public void Предупреждение_потерянных_голов_доходит_через_ScanCatalogs()
    {
        using var a = new TempDir(); // папка только с головой
        using var b = new TempDir();
        MakeFile(b.Dir, "ok.gguf", 4);
        MakeFile(a.Dir, "mtp-Ornith-head-Q8_0.gguf", 50);

        var res = GgufScannerService.ScanCatalogs(new[] { a.Dir, b.Dir });

        Assert.Null(res.Error);
        // модель из второго каталога на месте...
        Assert.Single(res.Models);
        // ...и потерянные головы доходят до UI через ScanCatalogs, а не теряются.
        var w = Assert.Single(res.Warnings);
        Assert.Contains("потерянные MTP-головы", w);
        Assert.Contains("mtp-Ornith-head-Q8_0.gguf", w);
    }

    private static bool IsExternalHead(string fileName)
    {
        return fileName.StartsWith("mtp-", StringComparison.OrdinalIgnoreCase) ||
              fileName.StartsWith("draft-", StringComparison.OrdinalIgnoreCase) ||
              fileName.Contains("-mtp", StringComparison.OrdinalIgnoreCase) ||
              fileName.Contains("-draft", StringComparison.OrdinalIgnoreCase);
    }

    // ===================== F4 — надёжность привязки MTP-голов (m-1, m-2)

    // m-1: сравнение папок — OrdinalIgnoreCase (не «==»), иначе головы «теряются» при расхождении
    // регистра. На тестовой ФС EnumerateFiles возвращает регистр с диска, поэтому реального
    // расхождения для одной папки не бывает — OrdinalIgnoreCase здесь защитный инвариант, а тест
    // проверяет симптом бага: глава в папке модели привязана, «потерянных» предупреждений нет.
    [Fact]
    public void Голова_привязывается_к_модели_в_той_же_папке_без_предупреждений()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "SomeModel-Q8_0.gguf", 100);
        // Валидная голова (заголовок читается, без nextn.eh_proj → Draft): без «нечитаемого» warning.
        var kv = new Dictionary<string, (int typeId, object value)>
        {
            ["general.architecture"] = (8, "llama"),
            ["llama.block_count"] = (5, 4),
        };
        GgufFixtures.Write(Path.Combine(tmp.Dir, "mtp-Ornith-head-Q8_0.gguf"), kv, new List<GgufFixtures.TensorInfo>());

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Equal("SomeModel-Q8_0", m.FileName);
        Assert.Single(m.ExternalMtpHeads);
        Assert.Empty(res.Warnings); // ни «потерянных голов», ни «нечитаемого типа»
    }

    // m-2 (коллизия): головы с одинаковыми именами (mtp-foo.gguf + shard-набор mtp-foo-*-of-*) не
    // должны ронять скан ArgumentException из ToDictionary и не должны теряться.
    [Fact]
    public void Две_голова_с_одним_именем_обе_привязаны_без_ошибки()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model-Q8_0.gguf", 100);            // одна модель
        MakeFile(tmp.Dir, "mtp-foo.gguf", 30);                // голова, stem mtp-foo
        MakeFile(tmp.Dir, "mtp-foo-00001-of-00002.gguf", 40); // shard-набор того же stem mtp-foo

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error); // не ArgumentException из ToDictionary
        var m = Assert.Single(res.Models);
        Assert.Equal("Model-Q8_0", m.FileName);
        Assert.Equal(2, m.ExternalMtpHeads.Count); // обе головы на месте
    }

    // m-2 (изоляция отказа): падение привязки голов (порча — сигнатура GGUF есть, заголовок нет)
    // не стирает каталог: модели возвращаются, о проблеме пишется предупреждение с причиной.
    [Fact]
    public void Падение_прязки_голов_не_стирает_модели_и_не_молчит()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model-Q8_0.gguf", 100);
        // Сигнатура GGUF есть, но заголовок оборван на первой KV (kvCount=1, дальше нет байтов)
        // → чтение бросает и ClassifyHeadKind не глушит её в Unknown.
        var corrupt = new byte[]
        {
            0x47, 0x47, 0x55, 0x46,                    // «GGUF»
            0x03, 0x00, 0x00, 0x00,                    // версия 3
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,   // tensorCount = 0
            0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,   // kvCount = 1
        };
        File.WriteAllBytes(Path.Combine(tmp.Dir, "mtp-corrupt.gguf"), corrupt);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error); // модели на месте, каталог не потерян
        var m = Assert.Single(res.Models);
        Assert.Equal("Model-Q8_0", m.FileName);
        var w = Assert.Single(res.Warnings);
        // Причина в сообщении исключения (EndOfStream — заголовок оборван), имя файла не несёт.
        Assert.Contains("привязка MTP-голов не выполнена", w);
    }

    // ===================== ложная группировка =====================

    [Fact]
    public void Имя_с_дефисами_и_цифрами_не_группируется()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Qwen3.6-27B-A3B-CoderX-Q6_K_L.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.False(m.IsSplit);
        Assert.Equal("Qwen3.6-27B-A3B-CoderX-Q6_K_L", m.FileName);
        Assert.Equal(1, m.ShardCount);
        Assert.Single(m.ShardPaths);
    }

    [Fact]
    public void Суффикс_copy_и_простое_имя_не_группируются()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "model-00001-of-00006 copy.gguf");
        MakeFile(tmp.Dir, "model.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Equal(2, res.Models.Count);
        Assert.All(res.Models, m => Assert.False(m.IsSplit));
    }

    [Fact]
    public void Патологический_номер_шарда_не_падает()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "model-12345-of-67890.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        var m = Assert.Single(res.Models);
        Assert.True(m.IsSplit);
        Assert.Contains(1, m.MissingShards);
        Assert.Equal(67889, m.MissingShards.Count);
    }

    [Fact]
    public void Одинаковый_stem_в_разных_папках_не_сливается()
    {
        using var tmp = new TempDir();
        var a = Path.Combine(tmp.Dir, "a");
        var b = Path.Combine(tmp.Dir, "b");
        MakeFile(a, "x-00001-of-00002.gguf");
        MakeFile(a, "x-00002-of-00002.gguf");
        MakeFile(b, "x-00001-of-00002.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Equal(2, res.Models.Count);
        Assert.All(res.Models, m => Assert.True(m.IsSplit));

        var setA = res.Models.Single(m => m.FullPath == Path.Combine(a, "x-00001-of-00002.gguf"));
        var setB = res.Models.Single(m => m.FullPath == Path.Combine(b, "x-00001-of-00002.gguf"));
        Assert.Empty(setA.MissingShards);
        Assert.Equal(new[] { 2 }, setB.MissingShards);
    }

    // ===================== прочее =====================

    [Fact]
    public void Скан_не_читает_содержимое_файла()
    {
        using var tmp = new TempDir();
        // Заведомо не-GGUF содержимое: скан обязан выдать запись, не пытаясь разобрать файл.
        File.WriteAllBytes(Path.Combine(tmp.Dir, "broken.gguf"), new byte[] { 1, 2, 3, 4, 5 });

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        Assert.Equal(5L, Assert.Single(res.Models).TotalSizeBytes);
    }

    [Fact]
    public void Регресс_одиночные_файлы_список_не_изменился()
    {
        using var tmp = new TempDir();
        var names = new[] { "aaa.gguf", "bbb.gguf", "ccc.gguf" };
        foreach (var n in names) MakeFile(tmp.Dir, n, 4);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        Assert.Equal(names.Length, res.Models.Count);
        foreach (var n in names)
        {
            var stem = Path.GetFileNameWithoutExtension(n);
            var m = res.Models.Single(x => x.FileName == stem);
            Assert.Equal(Path.Combine(tmp.Dir, n), m.FullPath);
            Assert.False(m.IsSplit);
            Assert.Equal(1, m.ShardCount);
            Assert.Equal(4L, m.TotalSizeBytes);
            Assert.Equal("", m.Publisher);
            Assert.Equal(stem, m.DisplayName);
            Assert.Equal(Path.Combine(tmp.Dir, n), Assert.Single(m.ShardPaths));
        }

        // сортировка по DisplayName
        Assert.Equal(new[] { "aaa", "bbb", "ccc" }, res.Models.Select(m => m.FileName));
    }

    // ===================== сканирование нескольких каталогов (логика «и») =====================

    [Fact]
    public void Скан_объединяет_модели_из_нескольких_каталогов()
    {
        using var a = new TempDir();
        using var b = new TempDir();
        MakeFile(a.Dir, "alpha.gguf", 4);
        MakeFile(b.Dir, "beta.gguf", 8);

        var res = GgufScannerService.ScanCatalogs(new[] { a.Dir, b.Dir });

        Assert.Null(res.Error);
        Assert.Empty(res.Warnings);
        Assert.Equal(2, res.Models.Count);

        // все модели из обоих каталогов на месте
        Assert.Contains(res.Models, m => m.FileName == "alpha" && m.FullPath == Path.Combine(a.Dir, "alpha.gguf"));
        Assert.Contains(res.Models, m => m.FileName == "beta" && m.FullPath == Path.Combine(b.Dir, "beta.gguf"));

        // объединённый список отсортирован по DisplayName
        Assert.Equal(new[] { "alpha", "beta" }, res.Models.Select(m => m.FileName));
    }

    [Fact]
    public void Скан_объединяет_наборы_шардов_из_разных_каталогов_отдельно()
    {
        using var a = new TempDir();
        using var b = new TempDir();
        // один и тот же stem разложен по двум каталогам — это два разных набора.
        for (int i = 1; i <= 2; i++) MakeFile(a.Dir, $"model-{i:D5}-of-{2:D5}.gguf", i);
        for (int i = 1; i <= 2; i++) MakeFile(b.Dir, $"model-{i:D5}-of-{2:D5}.gguf", i + 10);

        var res = GgufScannerService.ScanCatalogs(new[] { a.Dir, b.Dir });

        Assert.Null(res.Error);
        Assert.Equal(2, res.Models.Count);
        foreach (var m in res.Models)
        {
            Assert.True(m.IsSplit);
            Assert.Equal("model", m.FileName);
            Assert.Equal(2, m.ShardCount);
        }
        // пути из обоих каталогов представлены: 2 модели × по 2 шарда = 4 уникальных пути
        Assert.Equal(4, res.Models.SelectMany(m => m.ShardPaths).Distinct().Count());
    }

    [Fact]
    public void Скан_пропускает_пустые_и_пробельные_каталоги()
    {
        using var a = new TempDir();
        MakeFile(a.Dir, "alpha.gguf", 4);

        var res = GgufScannerService.ScanCatalogs(new[] { "", "   ", a.Dir });

        Assert.Null(res.Error);
        Assert.Single(res.Models);
        Assert.Equal("alpha", res.Models[0].FileName);
    }

    [Fact]
    public void Скан_без_каталогов_даёт_ошибку()
    {
        var res = GgufScannerService.ScanCatalogs(new string[0]);

        Assert.NotNull(res.Error);
        Assert.Empty(res.Models);
    }

    [Fact]
    public void Скан_предупреждает_о_непрочитанном_каталоге_но_возвращает_модели()
    {
        using var a = new TempDir();
        MakeFile(a.Dir, "alpha.gguf", 4);
        string missing = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder-" + Guid.NewGuid().ToString("N"));

        var res = GgufScannerService.ScanCatalogs(new[] { a.Dir, missing });

        // модели из рабочего каталога не теряются...
        Assert.Single(res.Models);
        Assert.Equal("alpha", res.Models[0].FileName);
        // ...
        // ошибка несуществующего каталога — в предупреждениях
        string warning = Assert.Single(res.Warnings);
        Assert.Contains(missing, warning);
    }

    [Fact]
    public void Скан_c_null_даёт_ошибку()
    {
        var res = GgufScannerService.ScanCatalogs(null);

        Assert.NotNull(res.Error);
        Assert.Equal("Каталог с моделями не указан", res.Error);
        Assert.Empty(res.Models);
    }

    [Fact]
    public void Скан_полный_провал_всех_каталогов_даёт_ошибку()
    {
        string missing1 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder-" + Guid.NewGuid().ToString("N"));
        string missing2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-folder-" + Guid.NewGuid().ToString("N"));

        var res = GgufScannerService.ScanCatalogs(new[] { missing1, missing2 });

        Assert.NotNull(res.Error);
        Assert.StartsWith("Не прочитать каталоги моделей: ", res.Error);
        Assert.Contains(missing1, res.Error);
        Assert.Contains(missing2, res.Error);
        Assert.Empty(res.Models);
    }

    [Fact]
    public void Скан_пустой_список_даёт_ошибку_каталог_не_указан()
    {
        var res = GgufScannerService.ScanCatalogs(new List<string>());

        Assert.NotNull(res.Error);
        Assert.Equal("Каталог с моделями не указан", res.Error);
        Assert.Empty(res.Models);
    }
}
