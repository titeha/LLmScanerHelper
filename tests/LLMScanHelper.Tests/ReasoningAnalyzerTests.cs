using System.Linq;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Tests.Fixtures;

using Xunit;

namespace LlmScanHelper.Tests
{
  /// <summary>
  /// Золотая таблица (CONTEXT.md §4.4) на реальных шаблонах + граничные случаи ТЗ (§5/§6).
  /// Каждый шаблон — отдельный тест с утверждением по всем четырём полям.
  /// </summary>
  public class ReasoningAnalyzerTests
  {
    [Fact]
    public void Ornith_1_5_9B_Reasoning_Yes_Preserve_No_Effort_No()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Ornith15_9B);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsReasoningEffort.State);
      Assert.Empty(c.SupportedEfforts);
    }

    [Fact]
    public void Ornith_1_5_35B_Preserve_Yes()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Ornith15_35B);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsReasoningEffort.State);
      Assert.Empty(c.SupportedEfforts);
    }

    [Fact]
    public void Qwen3_6_CoderX_Preserve_Yes()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Qwen36_CoderX);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsReasoningEffort.State);
      Assert.Empty(c.SupportedEfforts);
    }

    [Fact]
    public void GLM_4_7_Flash_Preserve_Yes_Through_clear_thinking()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.GLM47_Flash);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      // Наивный поиск только preserve_thinking дал бы ложный No — здесь работает clear_thinking.
      Assert.Equal(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsReasoningEffort.State);
      Assert.Empty(c.SupportedEfforts);
      Assert.Contains(c.SupportsPreserveReasoning.Evidence, e => e.Marker == "clear_thinking");
    }

    [Fact]
    public void Qwen3_8_27B_Effort_Yes_SupportedEfforts_xhigh_medium_low()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Qwen38_27B);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.Yes, c.SupportsReasoningEffort.State);

      var efforts = c.SupportedEfforts.OrderBy(x => x).ToArray();
      Assert.Equal(new[] { "low", "medium", "xhigh" }, efforts);
    }

    [Fact]
    public void GptOss_20B_Effort_Yes_List_Unknown_Reasoning_Yes_Preserve_Unknown()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.GptOss20B);

      // reasoning_effort реально прочитана в коде → reasoning Yes (обосновано effort).
      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      // Список допустимых значений не определён — это НЕ «effort не поддерживается».
      Assert.Equal(CapabilityState.Yes, c.SupportsReasoningEffort.State);
      Assert.Empty(c.SupportedEfforts);
      // reasoning_content в шаблоне нет, preserve-механики нет → честный Unknown.
      Assert.Equal(CapabilityState.Unknown, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Reasoning_Differs_From_Preserve_On_Ornith_9B()
    {
      // ТЗ §5.3: reasoning Yes, но preserve No на одной и той же модели.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Ornith15_9B);

      Assert.NotEqual(c.SupportsReasoning.State, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Thinking_Tags_Only_Do_Not_Prove_Preserve()
    {
      // ТЗ §5.4 / 4.10: <think> сам по себе НЕ доказывает preserve.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.ThinkingTagsOnly);

      Assert.NotEqual(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.Unknown, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Marker_Only_In_Comment_Does_Not_Count()
    {
      // ТЗ §4.3 / §5.5: reasoning_content только в Jinja-комментарии не влияет на вердикт.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.ReasoningContentInComment);

      Assert.NotEqual(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.Unknown, c.SupportsReasoning.State);
    }

    [Fact]
    public void Reasoning_Content_Only_In_String_Does_Not_Count()
    {
      // reasoning_content внутри строкового literalа — это просто текст.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.ReasoningContentInString);

      Assert.NotEqual(CapabilityState.Yes, c.SupportsReasoning.State);
    }

    [Fact]
    public void Effort_Only_In_Comment_Is_Not_Yes()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.EffortOnlyInComment);

      Assert.Equal(CapabilityState.Unknown, c.SupportsReasoningEffort.State);
      Assert.NotEqual(CapabilityState.Yes, c.SupportsReasoningEffort.State);
    }

    [Fact]
    public void Preserve_Var_In_RaiseException_Does_Not_Give_Yes()
    {
      // ТЗ критик #1: preserve_переменная только в тексте ошибки → не Yes-with-high-confidence.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.PreserveVarInRaiseException);

      Assert.NotEqual(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Preserve_Var_Without_Deep_Is_Unknown_Not_No()
    {
      //preserve-переменная есть, но «глубже последнего» не ищется → Unknown (не No).
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.PreserveVarNoDeep);

      Assert.Equal(CapabilityState.Unknown, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Enable_Thinking_Without_Preserve()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.EnableThinkingNoPreserve);

      Assert.Equal(CapabilityState.Yes, c.SupportsReasoning.State);
      Assert.NotEqual(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Plain_Template_No_Reasoning()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.PlainInstruct);

      Assert.Equal(CapabilityState.No, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.No, c.SupportsReasoningEffort.State);
    }

    [Fact]
    public void No_Template_Is_Unknown_Not_No()
    {
      // ТЗ §5.2 / §7: отсутствие шаблона → Unknown (не No), сервер подберёт встроенный.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Empty);

      Assert.Equal(CapabilityState.Unknown, c.SupportsReasoning.State);
      Assert.Equal(CapabilityState.Unknown, c.SupportsPreserveReasoning.State);
      Assert.Equal(CapabilityState.Unknown, c.SupportsReasoningEffort.State);
    }

    [Fact]
    public void Every_Yes_And_No_Verdict_Has_Evidence()
    {
      // ТЗ §5.6 / §4.1: вердикт без evidence запрещён.
      foreach (var tpl in new[]
               {
                 ChatTemplates.Ornith15_9B,
                 ChatTemplates.Ornith15_35B,
                 ChatTemplates.GLM47_Flash,
                 ChatTemplates.Qwen38_27B,
                 ChatTemplates.GptOss20B,
                 ChatTemplates.PlainInstruct,
               })
      {
        var c = ReasoningAnalyzer.Analyze(tpl);
        AssertNonEmpty(c.SupportsReasoning);
        AssertNonEmpty(c.SupportsPreserveReasoning);
        AssertNonEmpty(c.SupportsReasoningEffort);
      }

      static void AssertNonEmpty(CapabilityVerdict v)
      {
        if (v.State == CapabilityState.Yes || v.State == CapabilityState.No)
          Assert.NotEmpty(v.Evidence);
      }
    }

    [Fact]
    public void Unknown_Is_Never_Degraded_To_No()
    {
      // ТЗ §5.7: Unknown нигде не приводится к No автоматически.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.GptOss20B);
      Assert.Equal(CapabilityState.Unknown, c.SupportsPreserveReasoning.State);

      // Даже агрегат с противоречащими шаблонами не должен «сворачивать» Unknown в No.
      var contra = ReasoningAnalyzer.Analyze(ChatTemplates.ContradictingPreserve());
      Assert.NotEqual(CapabilityState.No, contra.SupportsPreserveReasoning.State);
    }

    [Fact]
    public void Contradicting_Templates_Provide_Explainable_Evidence()
    {
      // ТЗ критик #6: противоречащие шаблоны — итог объясним через evidence.
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.ContradictingPreserve());

      // preserve=Yes (победил шаблон с preserve_thinking); evidence показывает оба шаблона.
      Assert.Equal(CapabilityState.Yes, c.SupportsPreserveReasoning.State);
      Assert.Contains(c.Templates, n => n == "preserve_yes");
      Assert.Contains(c.Templates, n => n == "preserve_no");
      Assert.NotEmpty(c.SupportsPreserveReasoning.Evidence);
    }

    [Fact]
    public void Templates_Track_Input_Names()
    {
      var c = ReasoningAnalyzer.Analyze(ChatTemplates.Ornith15_35B);

      Assert.Equal(new[] { "template" }, c.Templates);
    }
  }
}
