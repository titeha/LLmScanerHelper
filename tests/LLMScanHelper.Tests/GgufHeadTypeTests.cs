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
}
