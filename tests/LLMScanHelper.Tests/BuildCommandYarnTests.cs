using LlmScanHelper.Models;
using LlmScanHelper.Models.Command;
using Xunit;

namespace LlmScanHelper.Tests;

/// <summary>
/// D4: эмиссия YaRN-группы (--rope-scaling / --rope-scale / --yarn-orig-ctx / 4 продвинутых,
/// common/arg.cpp:2285-2348).
///   --rope-scaling: пустой тип → не эмитировать (сервер берёт из GGUF/дефолт linear);
///     при заданном масштабе без явного типа подставляем yarn (иначе --rope-scale не даёт YaRN);
///     при явном типе — передать как есть.
///   --rope-scale: null → не эмитировать; иначе N (не поднимает -c, см. ToolTips).
///   --yarn-orig-ctx: 0 → не эмитировать; иначе N.
///   продвинутые (ext/attn/beta-slow/beta-fast): null → не эмитировать; иначе N.
///   Тестовое значение 2.0 эмитируется как «2» (Num «0.##»).
/// Нейтральные дефолты ничего не эмитируют — строка baseline не меняется (CONTEXT §5.3).
/// </summary>
public class BuildCommandYarnTests
{
  private const string ModelPath = @"W:\LLStudio\Models\test\model.gguf";

  private static GgufInfo Gguf() => new()
  {
    Arch = "llama", BlockCount = 48, ContextLength = 131072,
    FileSize = 10_000_000_000L, HasReasoning = false,
  };

  // ── --rope-scaling ────────────────────────────────────────────────────────────────────

  [Fact]
  public void RopeScaling_Yarn_EmitsYarn()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScaling = "yarn" }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling yarn", cmd);
  }

  [Fact]
  public void RopeScaling_Linear_EmitsLinear()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScaling = "linear" }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling linear", cmd);
  }

  [Fact]
  public void RopeScaling_None_EmitsNone()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScaling = "none" }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling none", cmd);
  }

  [Fact]
  public void RopeScaling_Empty_NoScale_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScaling = "" }, Gguf(), ModelPath);
    Assert.DoesNotContain("--rope-scaling", cmd);
    Assert.DoesNotContain("--rope-scale", cmd);
  }

  // ── --rope-scale + подстановка типа ───────────────────────────────────────────────────

  [Fact]
  public void RopeScale_NoScaling_EmitsYarnAndScale()
  {
    // Логика подстановки типа (acceptance п.2): масштаб задан, тип нет → yarn + scale.
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScale = 2.0 }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling yarn", cmd);
    Assert.Contains("--rope-scale 2", cmd);
  }

  [Fact]
  public void RopeScale_WithScaling_EmitsBothTypes()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScaling = "yarn", RopeScale = 3.0 }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling yarn", cmd);
    Assert.Contains("--rope-scale 3", cmd);
  }

  [Fact]
  public void RopeScale_PointValue_EmitsPoint()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { RopeScale = 1.5 }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling yarn", cmd);
    Assert.Contains("--rope-scale 1.5", cmd);
  }

  // ── --yarn-orig-ctx ───────────────────────────────────────────────────────────────────

  [Fact]
  public void YarnOrigCtx_Positive_EmitsOrigCtx()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnOrigCtx = 32768 }, Gguf(), ModelPath);
    Assert.Contains("--yarn-orig-ctx 32768", cmd);
  }

  [Fact]
  public void YarnOrigCtx_Zero_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnOrigCtx = 0 }, Gguf(), ModelPath);
    Assert.DoesNotContain("--yarn-orig-ctx", cmd);
  }

  // ── продвинутые ───────────────────────────────────────────────────────────────────────

  [Fact]
  public void YarnExtFactor_Set_EmitsExtFactor()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnExtFactor = 1.0 }, Gguf(), ModelPath);
    Assert.Contains("--yarn-ext-factor 1", cmd);
  }

  [Fact]
  public void YarnExtFactor_Null_EmitsNothing()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnExtFactor = null }, Gguf(), ModelPath);
    Assert.DoesNotContain("--yarn-ext-factor", cmd);
  }

  [Fact]
  public void YarnAttnFactor_Set_EmitsAttnFactor()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnAttnFactor = 2.0 }, Gguf(), ModelPath);
    Assert.Contains("--yarn-attn-factor 2", cmd);
  }

  [Fact]
  public void YarnBetaSlow_Set_EmitsBetaSlow()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnBetaSlow = -1.0 }, Gguf(), ModelPath);
    Assert.Contains("--yarn-beta-slow -1", cmd);
  }

  [Fact]
  public void YarnBetaFast_Set_EmitsBetaFast()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams { YarnBetaFast = 20.0 }, Gguf(), ModelPath);
    Assert.Contains("--yarn-beta-fast 20", cmd);
  }

  [Fact]
  public void AllAdvanced_EmitsAllFour()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams
        {
          YarnExtFactor = 1.0, YarnAttnFactor = 2.0, YarnBetaSlow = -1.0, YarnBetaFast = 20.0
        }, Gguf(), ModelPath);
    Assert.Contains("--yarn-ext-factor 1", cmd);
    Assert.Contains("--yarn-attn-factor 2", cmd);
    Assert.Contains("--yarn-beta-slow -1", cmd);
    Assert.Contains("--yarn-beta-fast 20", cmd);
  }

  // ── комбинация из приёмки + нейтральные дефолты ──────────────────────────────────────

  [Fact]
  public void FullSet_EmitsYarnScaleOrigCtx()
  {
    string cmd = LlamaServerCommandBuilder.Build(
        new LlamaServerParams
        {
          RopeScaling = "yarn", RopeScale = 2.0, YarnOrigCtx = 32768
        }, Gguf(), ModelPath);
    Assert.Contains("--rope-scaling yarn", cmd);
    Assert.Contains("--rope-scale 2", cmd);
    Assert.Contains("--yarn-orig-ctx 32768", cmd);
  }

  [Fact]
  public void AllNeutral_DefaultsDoNotChangeBaseline()
  {
    // Нейтральные дефолты ("" / null / 0) → эмиссия «ничего»: строка не отличается от этлона.
    var p = new LlamaServerParams();
    string cmd = LlamaServerCommandBuilder.Build(p, Gguf(), ModelPath);

    Assert.DoesNotContain("--rope-scaling", cmd);
    Assert.DoesNotContain("--rope-scale", cmd);
    Assert.DoesNotContain("--yarn-orig-ctx", cmd);
    Assert.DoesNotContain("--yarn-ext-factor", cmd);
    Assert.DoesNotContain("--yarn-attn-factor", cmd);
    Assert.DoesNotContain("--yarn-beta-slow", cmd);
    Assert.DoesNotContain("--yarn-beta-fast", cmd);
  }
}
