using System;
using System.Collections.Generic;
using System.IO;

using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// D5: чтение «что заявлено в GGUF» для RoPE/YaRN. Реальные ключи — <c>{arch}.rope.scaling.type</c>,
/// <c>{arch}.rope.scaling.original_context_length</c>, <c>{arch}.rope.freq_base</c> (llama-arch.cpp:370-378),
/// namespaced архитектурой. Нейтральные дефолты: null (ключ нет) / 0 (число нечитаемо). Фикстуры —
/// синтетические через <see cref="GgufFixtures"/>.
/// </summary>
public class GgufRopeInfoTests
{
    private static string WriteModel(TempDir tmp, string arch,
        params (string key, int type, object value)[] extra)
    {
        var kv = new Dictionary<string, (int, object)>
        {
            ["general.architecture"] = (8, arch),
            [arch + ".block_count"] = (4, 32u),
            [arch + ".context_length"] = (10, 262144u),
        };
        foreach (var e in extra) kv[e.key] = (e.type, e.value);

        var path = Path.Combine(tmp.Dir, "model.gguf");
        GgufFixtures.Write(path, kv, new List<GgufFixtures.TensorInfo>());
        return path;
    }

    [Fact]
    public void Без_rope_scaling_поля_null_и_0()
    {
        // Критерий приёмки: фикстура без rope.scaling.* → поля null/0.
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "qwen35");

        var g = GgufInfo.Read(path);

        Assert.Null(g.RopeScalingType);
        Assert.Null(g.RopeOrigCtx);
        Assert.Equal(0, g.RopeFreqBase);
        // context_length читается отдельно (не из rope.scaling.*).
        Assert.Equal(262144, g.ContextLength);
    }

    [Fact]
    public void Все_ключи_читаются()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "qwen35",
            ("qwen35.rope.scaling.type", 8, "yarn"),
            ("qwen35.rope.scaling.original_context_length", 11, 123456L),
            ("qwen35.rope.freq_base", 12, 1e7));

        var g = GgufInfo.Read(path);

        Assert.Equal("yarn", g.RopeScalingType);
        Assert.Equal(123456, g.RopeOrigCtx);
        Assert.Equal(1e7, g.RopeFreqBase);
    }

    [Fact]
    public void Частично_как_у_моделей_владельца_scaling_отсутствует_freq_base_есть()
    {
        // В GGUF владельцев есть rope.freq_base=1e7, но нет *.rope.scaling.* → тип дефолтит linear.
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "qwen35", ("qwen35.rope.freq_base", 12, 1e7));

        var g = GgufInfo.Read(path);

        Assert.Null(g.RopeScalingType);
        Assert.Null(g.RopeOrigCtx);
        Assert.Equal(1e7, g.RopeFreqBase);
    }

    [Fact]
    public void RopeFreqBase_читается_как_double()
    {
        using var tmp = new TempDir();
        var path = WriteModel(tmp, "qwen35", ("qwen35.rope.freq_base", 12, 2.5));

        var g = GgufInfo.Read(path);

        Assert.Equal(2.5, g.RopeFreqBase);
    }
}
