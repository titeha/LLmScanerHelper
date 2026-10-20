using System;
using System.Collections.Generic;
using System.IO;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Models;
using LlmScanHelper.Tests.Fixtures;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// S05: D9 (output.weight / output_norm → отдельная статья учёта, а не «не учтённые байты»)
/// и подключение S4-анализаторов способностей к метаданным GGUF (все tokenizer.chat_template*).
/// </summary>
public class GgufCapabilityTests
{
    private static string WriteModel(TempDir tmp, IDictionary<string, (int, object)> kv,
        IList<GgufFixtures.TensorInfo>? tensors = null)
    {
        var path = Path.Combine(tmp.Dir, "model.gguf");
        GgufFixtures.Write(path, kv, tensors ?? new List<GgufFixtures.TensorInfo>());
        return path;
    }

    private static GgufFixtures.TensorInfo T(string name, int typeId, params ulong[] dims) =>
        new() { Name = name, TypeId = typeId, Dims = dims };

    private static Dictionary<string, (int, object)> BaseKv(string arch = "llama", uint blocks = 1)
    {
        var kv = new Dictionary<string, (int, object)>
        {
            ["general.architecture"] = (8, arch),
            [arch + ".block_count"] = (4, blocks),
        };
        return kv;
    }

    // ===================== D9: lm_head / output_norm =====================

    [Fact]
    public void OutputWeight_учитывается_отдельно_не_в_UnknownBytes()
    {
        using var tmp = new TempDir();
        var g = GgufInfo.Read(WriteModel(tmp, BaseKv(),
            new List<GgufFixtures.TensorInfo> { T("output.weight", 0, 100) })); // f32: 100*4 = 400 Б

        Assert.Equal(400L, g.OutputHeadSize);
        Assert.Equal(0L, g.UnknownBytes);
        Assert.Equal(0, g.UnknownTensors);
    }

    [Fact]
    public void OutputNorm_учитывается_отдельно_не_в_UnknownBytes()
    {
        using var tmp = new TempDir();
        var g = GgufInfo.Read(WriteModel(tmp, BaseKv(),
            new List<GgufFixtures.TensorInfo> { T("output_norm.weight", 0, 50) })); // f32: 200 Б

        Assert.Equal(200L, g.OutputHeadSize);
        Assert.Equal(0L, g.UnknownBytes);
    }

    [Fact]
    public void PerLayerTokenEmbd_остаётся_в_UnknownBytes()
    {
        using var tmp = new TempDir();
        var g = GgufInfo.Read(WriteModel(tmp, BaseKv(),
            new List<GgufFixtures.TensorInfo> { T("per_layer_token_embd.weight", 8, 32) })); // q8_0: 34 Б

        Assert.Equal(34L, g.UnknownBytes);
        Assert.Equal(1, g.UnknownTensors);
        Assert.Equal(0L, g.OutputHeadSize);
    }

    // ===================== Подключение способностей S4 =====================

    [Fact]
    public void Ornith_шаблон_даёт_Reasoning_Yes_и_Preserve_No()
    {
        using var tmp = new TempDir();
        var kv = BaseKv("qwen35", 32);
        kv["tokenizer.chat_template"] = (8, ChatTemplates.Ornith15_9B);

        var g = GgufInfo.Read(WriteModel(tmp, kv));

        Assert.Equal(CapabilityState.Yes, g.Reasoning.SupportsReasoning.State);
        Assert.Equal(CapabilityState.No, g.Reasoning.SupportsPreserveReasoning.State);
        Assert.True(g.HasReasoning); // совместимость: HasReasoning == (SupportsReasoning == Yes)
    }

    [Fact]
    public void Два_chat_template_оба_передаются_в_анализатор()
    {
        using var tmp = new TempDir();
        var kv = BaseKv();
        // tools — только в первом, reasoning-маркеры — только во втором: если оба дошли до
        // анализаторов, вердикты по tools и по reasoning одновременно Yes.
        kv["tokenizer.chat_template"] =
            (8, "{% if tools %}{{ tools[0].function.name }}{% endif %}{{ messages[0].content }}");
        kv["tokenizer.chat_template.tool_use"] =
            (8, "{% if enable_thinking %}{{ reasoning_content }}{% endif %}{{ messages[0].content }}");

        var g = GgufInfo.Read(WriteModel(tmp, kv));

        Assert.Equal(ToolSupportKind.Yes, g.ToolSupport);
        Assert.Equal(CapabilityState.Yes, g.Reasoning.SupportsReasoning.State);
    }

    [Fact]
    public void Без_шаблона_Reasoning_Unknown_и_HasReasoning_false()
    {
        using var tmp = new TempDir();
        var g = GgufInfo.Read(WriteModel(tmp, BaseKv()));

        Assert.Equal(CapabilityState.Unknown, g.Reasoning.SupportsReasoning.State);
        Assert.False(g.HasReasoning);
    }
}
