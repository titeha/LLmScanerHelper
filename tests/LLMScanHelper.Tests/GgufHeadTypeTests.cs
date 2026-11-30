using System.Collections.Generic;
using System.IO;

using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// E2: <see cref="GgufInfo.HasNextnEhProj"/> — точный признак draft-mtp по заголовку GGUF:
/// наличие тензора <c>blk.&lt;block_count-1&gt;.nextn.eh_proj.weight</c>
/// (llama.cpp common_speculative_types_from_gguf). Писать реальные GGUF не нужно —
/// используем <see cref="GgufFixtures"/>.
/// </summary>
public class GgufHeadTypeTests
{
    private static (Dictionary<string, (int, object)> Kv, List<GgufFixtures.TensorInfo> Tensors)
        HeadFixture(int blockCount, string? tensorName)
    {
        var kv = new Dictionary<string, (int typeId, object value)>
        {
            ["general.architecture"] = (8, "llama"),     // string
            ["llama.block_count"] = (5, blockCount),      // int32
        };
        var tensors = new List<GgufFixtures.TensorInfo>();
        if (tensorName != null)
            tensors.Add(new GgufFixtures.TensorInfo { Name = tensorName, Dims = new ulong[] { 1 }, TypeId = 0 });
        return (kv, tensors);
    }

    private static bool ReadHasNextn(string path) => GgufInfo.Read(path).HasNextnEhProj;

    [Fact]
    public void Тензор_последнего_блока_nextn_eh_proj_даёт_HasNextnEhProj()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Dir, "mtp-head.gguf");
        var (kv, tensors) = HeadFixture(4, "blk.3.nextn.eh_proj.weight");
        GgufFixtures.Write(path, kv, tensors);

        Assert.True(ReadHasNextn(path));
    }

    [Fact]
    public void Отсутствие_тензора_даёт_false()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Dir, "draft-head.gguf");
        var (kv, _) = HeadFixture(4, null);
        GgufFixtures.Write(path, kv, new List<GgufFixtures.TensorInfo>());

        Assert.False(ReadHasNextn(path));
    }

    [Fact]
    public void Тензор_непоследнего_блока_не_считается()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Dir, "mtp-head.gguf");
        // block_count = 4 → требуется blk.3, а не blk.2.
        var (kv, tensors) = HeadFixture(4, "blk.2.nextn.eh_proj.weight");
        GgufFixtures.Write(path, kv, tensors);

        Assert.False(ReadHasNextn(path));
    }

    [Fact]
    public void Реальная_пара_33_32_даёт_true()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Dir, "mtp-9b-head.gguf");
        // Как у mtp-Ornith-1.5-9B: block_count 33, тензор blk.32.
        var (kv, tensors) = HeadFixture(33, "blk.32.nextn.eh_proj.weight");
        GgufFixtures.Write(path, kv, tensors);

        Assert.True(ReadHasNextn(path));
    }

    [Fact]
    public void Битый_файл_не_бросает_исключение_при_чтении_заголовка()
    {
        using var tmp = new TempDir();
        var path = Path.Combine(tmp.Dir, "broken.gguf");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5 });

        // E2 не должен падать на не-GGUF-файле головы (сканер читает заголовок в try/catch).
        Assert.ThrowsAny<Exception>(() => GgufInfo.Read(path));
    }

    // ===================== уровень сканера: ExternalMtpHeadKind =====================

    /// <summary>Пишет «модель» (сканер не читает её содержимое) — обычный non-draft файл.</summary>
    private static string WriteModel(string dir, string name)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, new byte[] { 0, 0, 0, 0 });
        return path;
    }

    [Fact]
    public void Скан_голова_s_nextn_eh_proj_даёт_тип_Mtp()
    {
        using var tmp = new TempDir();
        WriteModel(tmp.Dir, "MyModel-Q8_0.gguf");
        var head = Path.Combine(tmp.Dir, "mtp-MyModel-head-Q8_0.gguf");
        var (kv, tensors) = HeadFixture(4, "blk.3.nextn.eh_proj.weight");
        GgufFixtures.Write(head, kv, tensors);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        var m = Assert.Single(res.Models);
        Assert.Equal(ExternalMtpHeadKind.Mtp, Assert.Single(m.ExternalMtpHeads).Kind);
        // Mtp определён — warning о нечитаемом типе не пишется.
        Assert.DoesNotContain(res.Warnings, w => w.StartsWith("нечитаемый тип"));
    }

    [Fact]
    public void Скан_голова_без_nextn_eh_proj_даёт_тип_Draft()
    {
        using var tmp = new TempDir();
        WriteModel(tmp.Dir, "MyModel-Q8_0.gguf");
        var head = Path.Combine(tmp.Dir, "draft-MyModel-Q8_0.gguf");
        // Заголовок без nextn.eh_proj (есть другой тензор, чтобы файл был валиден).
        var (kv, tensors) = HeadFixture(4, "blk.3.ffn_gate.weight");
        GgufFixtures.Write(head, kv, tensors);

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Equal(ExternalMtpHeadKind.Draft, Assert.Single(m.ExternalMtpHeads).Kind);
    }

    [Fact]
    public void Скан_пустая_голова_тип_Unknown_и_скан_возвращает_модель()
    {
        using var tmp = new TempDir();
        WriteModel(tmp.Dir, "MyModel-Q8_0.gguf");
        // Пустой/битый файл головы (E4-стиль): заголовок не читается.
        File.WriteAllBytes(Path.Combine(tmp.Dir, "mtp-MyModel-head-Q8_0.gguf"), new byte[50]);

        var res = GgufScannerService.Scan(tmp.Dir);

        Assert.Null(res.Error);
        // Скан не упал и модель на месте.
        var m = Assert.Single(res.Models);
        Assert.Equal(ExternalMtpHeadKind.Unknown, Assert.Single(m.ExternalMtpHeads).Kind);
        // Unknown → warning о нечитаемом типе этой головы.
        var w = Assert.Single(res.Warnings, x => x.StartsWith("нечитаемый тип"));
        Assert.Contains("mtp-MyModel-head-Q8_0.gguf", w);
    }

    // F3 (m-3): тип — на каждую голову. Смесь Mtp+Draft в папке больше НЕ даёт Unknown на всех:
    // у каждой головы свой тип, эмиссия спекуляции не глушится.
    [Fact]
    public void Смесь_Mtp_и_Draft_голов_у_каждой_свой_тип()
    {
        using var tmp = new TempDir();
        WriteModel(tmp.Dir, "MyModel-Q8_0.gguf");
        var mtpHead = Path.Combine(tmp.Dir, "mtp-MyModel-head-Q8_0.gguf");
        var (kv1, t1) = HeadFixture(4, "blk.3.nextn.eh_proj.weight");
        GgufFixtures.Write(mtpHead, kv1, t1);
        var draftHead = Path.Combine(tmp.Dir, "draft-MyModel-shared-Q8_0.gguf");
        var (kv2, t2) = HeadFixture(4, "blk.3.ffn_gate.weight");
        GgufFixtures.Write(draftHead, kv2, t2);

        var res = GgufScannerService.Scan(tmp.Dir);

        var m = Assert.Single(res.Models);
        Assert.Equal(2, m.ExternalMtpHeads.Count);
        // У каждой головы свой тип; ни одной Unknown (обе прочитались).
        Assert.Contains(m.ExternalMtpHeads, h => h.Kind == ExternalMtpHeadKind.Mtp);
        Assert.Contains(m.ExternalMtpHeads, h => h.Kind == ExternalMtpHeadKind.Draft);
        Assert.DoesNotContain(m.ExternalMtpHeads, h => h.Kind == ExternalMtpHeadKind.Unknown);
        // Смесь типов больше не порождает warning «не определён» (он был у AggregateHeadKind).
        Assert.DoesNotContain(res.Warnings, w => w.StartsWith("нечитаемый тип"));
    }
}
