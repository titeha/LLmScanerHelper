using System;
using System.Collections.Generic;
using System.IO;

using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// S05 / D1: чтение числа голов из метаданных GGUF. Реальные ключи — <c>{arch}.attention.head_count[_kv]</c>;
/// legacy <c>{arch}.head_count[_kv]</c> — только fallback. До фикса читались только legacy-ключи,
/// поэтому KvHeads всегда был 1 (default). Фикстуры — синтетические через <see cref="GgufFixtures"/>.
/// </summary>
public class GgufMetadataKeysTests
{
    private static string WriteModel(TempDir tmp, string arch,
        params (string key, int type, object value)[] extra)
    {
        var kv = new Dictionary<string, (int, object)>
        {
            ["general.architecture"] = (8, arch),
            [arch + ".block_count"] = (4, 32u),
        };
        foreach (var e in extra) kv[e.key] = (e.type, e.value);

        var path = Path.Combine(tmp.Dir, "model.gguf");
        GgufFixtures.Write(path, kv, new List<GgufFixtures.TensorInfo>());
        return path;
    }

    [Theory]
    [InlineData("qwen35", 4)]
    [InlineData("qwen3vl", 8)]
    public void AttentionHeadCountKv_с_префиксом_читается(string arch, int expected)
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, arch,
            (arch + ".attention.head_count", 4, (uint)8),
            (arch + ".attention.head_count_kv", 4, (uint)expected));

        var g = GgufInfo.Read(path);

        Assert.Equal(expected, g.KvHeads);
    }

    [Fact]
    public void HeadCountKv_без_префикса_читается_как_fallback()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama",
            ("llama.head_count", 4, (uint)8),
            ("llama.head_count_kv", 4, (uint)2));

        var g = GgufInfo.Read(path);

        Assert.Equal(2, g.KvHeads);
    }

    [Fact]
    public void HeadCountKv_отсутствует_равен_head_count()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama", ("llama.attention.head_count", 4, (uint)12));

        var g = GgufInfo.Read(path);

        Assert.Equal(12, g.KvHeads);
    }

    [Fact]
    public void Оба_head_count_отсутствуют_равны_1()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama");

        var g = GgufInfo.Read(path);

        Assert.Equal(1, g.KvHeads);
    }

    [Fact]
    public void HeadCount_ноль_не_делит_на_ноль()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama",
            ("llama.head_count", 4, (uint)0),
            ("llama.embedding_length", 4, (uint)4096));

        var g = GgufInfo.Read(path);

        Assert.Equal(1, g.KvHeads);
        Assert.Equal(4096, g.HeadDim); // emb / heads = 4096 / 1, без деления на ноль
    }

    [Fact]
    public void HeadCountKv_отрицательный_падает_на_head_count()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama",
            ("llama.attention.head_count", 4, (uint)8),
            ("llama.attention.head_count_kv", 5, -3));

        var g = GgufInfo.Read(path);

        Assert.Equal(8, g.KvHeads);
    }

    [Fact]
    public void HeadCountKv_как_массив_берёт_первый_элемент()
    {
        using var tmp = new TempDir();
        // array: первый элемент — id типа значения (4 = uint32), затем сами значения.
        var path = WriteModel(tmp, "llama",
            ("llama.head_count_kv", 9, new object[] { 4, (uint)5, (uint)5, (uint)5 }));

        var g = GgufInfo.Read(path);

        Assert.Equal(5, g.KvHeads);
    }

    [Fact]
    public void KeyLength_отсутствует_равен_emb_на_head_count()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama",
            ("llama.attention.head_count", 4, (uint)8),
            ("llama.embedding_length", 4, (uint)1024));

        var g = GgufInfo.Read(path);

        Assert.Equal(128, g.HeadDim); // 1024 / 8
    }

    [Fact]
    public void AttentionHeadCount_имеет_приоритет_над_legacy()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "llama",
            ("llama.attention.head_count", 4, (uint)4),
            ("llama.head_count", 4, (uint)32));

        var g = GgufInfo.Read(path);

        Assert.Equal(4, g.KvHeads); // head_count_kv отсутствует → равен attention.head_count
    }
}
