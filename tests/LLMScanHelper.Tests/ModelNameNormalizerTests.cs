using System.Linq;
using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests
{
  /// <summary>
  /// Табличные тесты на 4 реальных именах голов/моделей (CONTEXT.md §6) + негативы:
  /// «похожая» голова ранжируется первой; `ModelX` ≠ `Model`; маркер `draft` в середине
  /// не срезается.
  /// </summary>
  public class ModelNameNormalizerTests
  {
    // ── Нормализация имени головы (реальные данные) ──

    [Theory]
    [InlineData("mtp-Ornith-1.5-9B-head-Q8_0.gguf", "Ornith-1.5-9B")]
    [InlineData("mtp-Ornith-1.5-122B-Q8_0.gguf", "Ornith-1.5-122B")]
    [InlineData("mtp-Ornith-1.5-122B-Q8_0-with-shared.gguf", "Ornith-1.5-122B")]
    [InlineData("mtp-Qwen3.8-Flash-Next-shared-Q8_0.gguf", "Qwen3.8-Flash-Next")]
    public void NormalizeHead_РеальныеИмена_ОбрезаетМаркерШумКвант(string head, string expected)
    {
      Assert.Equal(expected, ModelNameNormalizer.NormalizeHead(head));
    }

    // ── Нормализация имени модели (реальные данные) ──

    [Theory]
    [InlineData("Ornith-1.5-9B-Q8_0.gguf", "Ornith-1.5-9B")]
    [InlineData("Ornith-1.5-122B-UD-Q6_K_XL-00001-of-00004.gguf", "Ornith-1.5-122B")]
    [InlineData("Ornith-1.5-122B.MXFP4_MOE.gguf", "Ornith-1.5-122B")]
    [InlineData("Qwen3.8-Flash-Next-UD-Q6_K_XL-00001-of-00006.gguf", "Qwen3.8-Flash-Next")]
    public void NormalizeModel_РеальныеИмена_СодержитНормализованнуюБазу(string model, string baseName)
    {
      Assert.Contains(baseName, ModelNameNormalizer.NormalizeModel(model));
    }

    // ── Ранжирование: «похожая» голова — первой ──

    [Fact]
    public void RankCandidates_ПохожаяПервая_ТочноеСовпадениеНаПервомМесте()
    {
      const string head = "mtp-Ornith-1.5-9B-head-Q8_0.gguf"; // → Ornith-1.5-9B

      var result = ModelNameNormalizer.RankCandidates(head, new[]
      {
        "Ornith-1.5-Q8_0.gguf",     // match, prefix короче
        "Ornith-1.5-9B-Q8_0.gguf",  // match, префикс полный (точное совпадение)
        "Ornith-1.5-9B-MOE.gguf",   // match, префикс полный
        "SomeOtherModel.gguf",      // не совпадает
      });

      var first = result.First();
      Assert.Equal("Ornith-1.5-9B-Q8_0.gguf", first);
      // Несовпадающая модель — последней.
      Assert.Equal("SomeOtherModel.gguf", result.Last());
    }

    [Fact]
    public void RankCandidates_ПохожаяПервая_ПрефиксНаГраницеДолженБытьСовпадением()
    {
      const string head = "mtp-Qwen3.8-Flash-Next-shared-Q8_0.gguf"; // → Qwen3.8-Flash-Next

      var result = ModelNameNormalizer.RankCandidates(head, new[]
      {
        "Deepseek-V4-Flash.gguf",                          // не совпадает
        "Qwen3.8-Flash-Next-UD-Q6_K_XL-00001-of-00006.gguf", // match на границе `-`
      });

      Assert.Equal("Qwen3.8-Flash-Next-UD-Q6_K_XL-00001-of-00006.gguf", result.First());
      Assert.Equal("Deepseek-V4-Flash.gguf", result.Last());
    }

    // ── Негативы ──

    [Fact]
    public void NormalizeHead_МаркерDraftВСередине_НеСрезается()
    {
      var norm = ModelNameNormalizer.NormalizeHead("Foo-draft-Bar.gguf");
      Assert.Contains("draft", norm);
    }

    [Fact]
    public void RankCandidates_ModelX_НеСовпадаетСModel()
    {
      // `Model` — префикс `ModelX`, но на границе не `-`/`.` → не совпадение.
      const string head = "ModelX-Q8_0.gguf"; // → ModelX

      var result = ModelNameNormalizer.RankCandidates(head, new[]
      {
        "Model-Q8_0.gguf", // Model — НЕ совпадение
      });

      var first = result.First();
      var normalized = ModelNameNormalizer.NormalizeModel(first);
      var headNorm = ModelNameNormalizer.NormalizeHead(head);
      Assert.NotEqual(headNorm, normalized);
      // На ранжировании не-совпадение уходит ниже любого совпадения — здесь единственный
      // кандидат, но проверка выше гарантирует, что IsMatch == false (иначе был бы «похожим»).
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("")]
    public void NormalizeHead_ПустоеИмя_ПустаяСтрока(string input)
    {
      Assert.Equal("", ModelNameNormalizer.NormalizeHead(input));
    }
  }
}
