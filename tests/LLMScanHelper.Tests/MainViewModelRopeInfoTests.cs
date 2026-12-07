using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// D5: инфо-строка «что заявлено в GGUF» для RoPE/YaRN в VM
/// (ApplyInfoSection → <c>InfoRope</c>). Формат:
/// «RoPE: scaling=<тип|нет в GGUF (→linear)>, orig_ctx=<ctx>, freq_base=<f>».
/// Дефолты сервера (llama.cpp): тип linear, freq_base 1e7, orig_ctx = context_length.
/// </summary>
public class MainViewModelRopeInfoTests
{
    [Fact]
    public void Без_rope_в_gguf_дефолты_servera()
    {
        var vm = TestVm.New();
        vm.RefreshModelInfoForTest(new GgufInfo { Arch = "qwen35", BlockCount = 32, ContextLength = 262144 }, "m.gguf");

        // m-9: freq_base absent (0) ≠ явно 1e7 → показываем «нет в GGUF (→1e7)».
        Assert.Equal(
          "RoPE: scaling=нет в GGUF (→linear), orig_ctx=262144, freq_base=нет в GGUF (→1e7)",
          vm.InfoRope);
    }

    [Fact]
    public void С_ключами_из_gguf()
    {
        var vm = TestVm.New();
        const double freq = 2.5;   // произвольное ненулевое значение rope.freq_base для проверки форматирования
        vm.RefreshModelInfoForTest(new GgufInfo
        {
            Arch = "qwen35", BlockCount = 32, ContextLength = 262144,
            RopeScalingType = "yarn", RopeOrigCtx = 123456, RopeFreqBase = freq,
        }, "m.gguf");

        Assert.Equal("RoPE: scaling=yarn, orig_ctx=123456, freq_base=2.5", vm.InfoRope);
    }

    [Fact]
    public void Owner_like_scaling_отсутствует_freq_base_1e7()
    {
        // Как у моделей владельца: *.rope.scaling.* нет, но rope.freq_base=1e7.
        var vm = TestVm.New();
        vm.RefreshModelInfoForTest(new GgufInfo
        {
            Arch = "qwen35", BlockCount = 32, ContextLength = 262144,
            RopeScalingType = null, RopeOrigCtx = null, RopeFreqBase = 1e7,
        }, "m.gguf");

        Assert.Equal(
          "RoPE: scaling=нет в GGUF (→linear), orig_ctx=262144, freq_base=1e7",
          vm.InfoRope);
    }

    // ── m-9: «нет в GGUF (→1e7)» ≠ «явно равно дефолту (1e7)», допуск для double ──

    [Fact]
    public void FormatRopeFreqBase_AbsentVsDefault_Different()
    {
        // Absent (0) и явный дефолт (1e7) дают разные строки.
        var absentVm = TestVm.New();
        absentVm.RefreshModelInfoForTest(new GgufInfo { Arch = "qwen35", BlockCount = 1, ContextLength = 4096 }, "m.gguf");
        Assert.EndsWith("freq_base=нет в GGUF (→1e7)", absentVm.InfoRope);

        var defaultVm = TestVm.New();
        defaultVm.RefreshModelInfoForTest(new GgufInfo { Arch = "qwen35", BlockCount = 1, ContextLength = 4096, RopeFreqBase = 1e7 }, "m.gguf");
        // freq_base=1e7, но не «нет в GGUF (→1e7)» — различие гарантировано.
        Assert.EndsWith("freq_base=1e7", defaultVm.InfoRope);
        Assert.DoesNotContain("freq_base=нет в GGUF", defaultVm.InfoRope);
    }

    [Theory]
    [InlineData(1e7, "1e7")]
    [InlineData(10000000.0001, "1e7")] // в пределах допуска → дефолт
    [InlineData(9999999.9999, "1e7")]  // в пределах допуска → дефолт
    [InlineData(400, "400")]
    [InlineData(2.5, "2.5")]
    public void FormatRopeFreqBase_Tolerance_AndValues(double v, string expected)
    {
        var vm = TestVm.New();
        vm.RefreshModelInfoForTest(new GgufInfo { Arch = "qwen35", BlockCount = 1, ContextLength = 4096, RopeFreqBase = v }, "m.gguf");
        // freq_base — последний токен строки, поэтому проверяем окончание.
        Assert.EndsWith($"freq_base={expected}", vm.InfoRope);
    }
}
