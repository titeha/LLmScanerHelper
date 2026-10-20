using System.Linq;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Tests.Fixtures;

using Xunit;

namespace LlmScanHelper.Tests
{
  /// <summary>Единицы: парсер допустимых значений усилия (CONTEXT.md §4.4 / ТЗ §4.5).</summary>
  public class ReasoningEffortParserTests
  {
    [Fact]
    public void NotIn_Parens_SingleQuotes()
    {
      var r = ReasoningEffortParser.Analyze(
        "{%- if reasoning_effort not in ('low', 'medium', 'high') %}x{%- endif %}");

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "low", "medium", "high" }, r.Values);
    }

    [Fact]
    public void In_Brackets_DoubleQuotes()
    {
      var r = ReasoningEffortParser.Analyze(@"{%- if reasoning_effort in [""low"", ""high""] %}x{%- endif %}");

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "low", "high" }, r.Values);
    }

    [Fact]
    public void Equality_SingleQuote()
    {
      var r = ReasoningEffortParser.Analyze("{%- if reasoning_effort == 'minimal' %}x{%- endif %}");

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "minimal" }, r.Values);
    }

    [Fact]
    public void Default_Filter_Value()
    {
      var r = ReasoningEffortParser.Analyze(
        "{%- set re = reasoning_effort|default('xhigh') %}");

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "xhigh" }, r.Values);
    }

    [Fact]
    public void Intermediate_Variable_With_Default()
    {
      // resolved_reasoning_effort — промежуточная переменная, default связан с reasoning_effort.
      var r = ReasoningEffortParser.Analyze(
        "{%- set resolved_reasoning_effort = reasoning_effort|default('xhigh') %}" +
        "{%- if resolved_reasoning_effort not in ('xhigh', 'medium', 'low') %}x{%- endif %}");

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "low", "medium", "xhigh" }, r.Values);
    }

    [Fact]
    public void Multiline_With_Extra_Spaces()
    {
      var r = ReasoningEffortParser.Analyze(ChatTemplates.EffortMultiline);

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "low", "medium", "high" }, r.Values);
    }

    [Fact]
    public void Mixed_Quoting()
    {
      var r = ReasoningEffortParser.Analyze(ChatTemplates.EffortMixedQuoting);

      Assert.True(r.ReferencesEffort);
      Assert.Equal(new[] { "high", "low", "medium" }, r.Values.OrderBy(x => x).ToArray());
    }

    [Fact]
    public void No_Enumerations_BUT_Refers_Effort()
    {
      // gpt-oss-20b: effort реально используется, но список значений не определён.
      var r = ReasoningEffortParser.Analyze(ChatTemplates.GptOss20B);

      Assert.True(r.ReferencesEffort);
      Assert.Empty(r.Values);
    }

    [Fact]
    public void Words_In_Error_String_Are_Not_Values()
    {
      // Слова low/medium/xhigh внутри текста raise_exception — не допустимые значения.
      var r = ReasoningEffortParser.Analyze(
        "{{- raise_exception('expected low, medium or high') }}");

      Assert.False(r.ReferencesEffort);
      Assert.Empty(r.Values);
    }

    [Fact]
    public void Empty_Parens_Yield_No_Values()
    {
      var r = ReasoningEffortParser.Analyze("{%- if reasoning_effort not in () %}x{%- endif %}");

      // Переменная не прочитана как список; membership с пустым набором — значений нет.
      Assert.Empty(r.Values);
    }

    [Fact]
    public void Order_Is_Deterministic_Server_Then_Alphabet()
    {
      var ordered = ReasoningEffortParser.OrderDistinct(
        new[] { "high", "low", "xhigh", "apple", "low", "medium", "MEDIUM" });

      // Порядок сервера (low, medium, high, xhigh), затем прочие по алфавиту (apple);
      // дубль MEDIUM убран регистронезависимо.
      Assert.Equal(new[] { "low", "medium", "high", "xhigh", "apple" }, ordered);
    }

    [Fact]
    public void Empty_Template()
    {
      var r = ReasoningEffortParser.Analyze("");

      Assert.False(r.ReferencesEffort);
      Assert.Empty(r.Values);
    }
  }
}
