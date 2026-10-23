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

    // ===================== draft =====================

    [Fact]
    public void Draft_файлы_помечаются_но_остаются_в_списке()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model-Q8_0.gguf");
        MakeFile(tmp.Dir, "mtp-Model-shared-Q8_0.gguf");
        MakeFile(tmp.Dir, "draft-Model.gguf");
        MakeFile(tmp.Dir, "Foo-draft-Bar.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Equal(4, res.Models.Count); // скрытия нет
        Assert.Equal(ModelKind.Main, res.Models.Single(m => m.FileName == "Model-Q8_0").Kind);
        Assert.DoesNotContain("[draft]", res.Models.Single(m => m.FileName == "Model-Q8_0").DisplayName);
        Assert.Equal(ModelKind.Draft, res.Models.Single(m => m.FileName == "mtp-Model-shared-Q8_0").Kind);
        Assert.Equal(ModelKind.Draft, res.Models.Single(m => m.FileName == "draft-Model").Kind);
        Assert.Equal(ModelKind.Draft, res.Models.Single(m => m.FileName == "Foo-draft-Bar").Kind);
        // Q3 (S6): все draft-записи помечены суфксом [draft] в DisplayName.
        foreach (var d in new[] { "mtp-Model-shared-Q8_0", "draft-Model", "Foo-draft-Bar" })
            Assert.EndsWith(" [draft]", res.Models.Single(m => m.FileName == d).DisplayName);
    }

    [Fact]
    public void Draft_шард_помечается_по_stem()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "mtp-Model-00001-of-00002.gguf");
        MakeFile(tmp.Dir, "mtp-Model-00002-of-00002.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.True(m.IsSplit);
        Assert.Equal("mtp-Model", m.FileName);
        Assert.Equal(ModelKind.Draft, m.Kind);
        // Q3 (S6): draft-шард-набор тоже помечен суфксом [draft] в DisplayName.
        Assert.EndsWith(" [draft]", m.DisplayName);
    }

    // ===================== внешние MTP-головы =====================

    [Fact]
    public void Суфкс_голова_связывается_с_родителем_по_папке()
    {
        using var tmp = new TempDir();
        // У модели суфкс квантизации — у головы его нет: связь по границе разделителя.
        MakeFile(tmp.Dir, "Qwen3-8-Flash-Next.Q4_K_M.gguf");
        MakeFile(tmp.Dir, "Qwen3-8-Flash-Next-mtp.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Qwen3-8-Flash-Next.Q4_K_M");
        var head = res.Models.Single(m => m.FileName == "Qwen3-8-Flash-Next-mtp");
        Assert.Equal(ModelKind.Main, parent.Kind);
        Assert.Equal(ModelKind.Draft, head.Kind);
        // Голова осталась отдельной записью — скрытия нет.
        Assert.Equal(2, res.Models.Count);
        Assert.Single(parent.ExternalMtpHeadPaths);
        Assert.Equal(head.FullPath, parent.ExternalMtpHeadPaths[0]);
    }

    [Fact]
    public void Префкс_голова_связывается_с_родителем()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Qwen3-8-Flash-Next.Q4_K_M.gguf");
        MakeFile(tmp.Dir, "mtp-Qwen3-8-Flash-Next.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Qwen3-8-Flash-Next.Q4_K_M");
        var head = res.Models.Single(m => m.FileName == "mtp-Qwen3-8-Flash-Next");
        Assert.Single(parent.ExternalMtpHeadPaths);
        Assert.Equal(head.FullPath, parent.ExternalMtpHeadPaths[0]);
    }

    [Fact]
    public void Несколько_голов_даются_отсортированными_списком()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model.Q4_K_M.gguf");
        MakeFile(tmp.Dir, "mtp-Model.gguf");
        MakeFile(tmp.Dir, "Model-draft.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Model.Q4_K_M");
        Assert.Equal(2, parent.ExternalMtpHeadPaths.Count);
        // Сортировка по имени (InvariantCulture, без регистра): «Model-draft» < «mtp-Model».
        Assert.Equal("Model-draft.gguf", Path.GetFileName(parent.ExternalMtpHeadPaths[0]));
        Assert.Equal("mtp-Model.gguf", Path.GetFileName(parent.ExternalMtpHeadPaths[1]));
    }

    [Fact]
    public void Без_головы_список_пуст_даже_если_рядом_черновики()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model.Q4_K_M.gguf");
        MakeFile(tmp.Dir, "unrelated-draft.gguf"); // stem «unrelated» — не наш родитель

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Model.Q4_K_M");
        Assert.Empty(parent.ExternalMtpHeadPaths);
    }

    [Fact]
    public void Голова_из_чужой_папки_не_связывается()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model.Q4_K_M.gguf");
        var sub = Path.Combine(tmp.Dir, "heads");
        MakeFile(sub, "mtp-Model.gguf"); // та же папка, но не корень скана

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Model.Q4_K_M");
        Assert.Empty(parent.ExternalMtpHeadPaths);
    }

    [Fact]
    public void Срединная_форма_не_связывается_с_родителем()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "Model-Q4_K_M.gguf");
        MakeFile(tmp.Dir, "Foo-draft-Bar.gguf"); // «-draft» внутри — не маркер головы

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "Model-Q4_K_M");
        Assert.Empty(parent.ExternalMtpHeadPaths);
    }

    [Fact]
    public void Префкс_голова_не_сливается_соседней_моделью_без_разделителя()
    {
        using var tmp = new TempDir();
        MakeFile(tmp.Dir, "ModelX.Q4_K_M.gguf"); // «ModelX» — не начинается с границы «Model»
        MakeFile(tmp.Dir, "mtp-Model.gguf");

        var res = GgufScannerService.Scan(tmp.Dir);

        var parent = res.Models.Single(m => m.FileName == "ModelX.Q4_K_M");
        Assert.Empty(parent.ExternalMtpHeadPaths);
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
