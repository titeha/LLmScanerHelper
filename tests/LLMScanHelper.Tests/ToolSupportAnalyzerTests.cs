using System.Collections.Generic;

using LlmScanHelper.Capabilities;
using LlmScanHelper.Models;

using Xunit;

namespace LlmScanHelper.Tests
{
  /// <summary>
  /// Регрессионные тесты ToolSupportAnalyzer: поведение должно совпадать с прежним
  /// <see cref="GgufInfo.DetectToolSupport"/> (те же маркеры, спец-токены, четыре исхода и
  /// evidence-строки). Все входы — строки в памяти, файлы не создаются.
  /// </summary>
  public class ToolSupportAnalyzerTests
  {
    [Fact]
    public void Tools_Marker_Gives_Yes()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "{{ tools }} and tool_calls here" });

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("tools", r.Markers);
      Assert.Contains("tool_calls", r.Markers);
      Assert.StartsWith("chat-шаблон: ", r.Evidence);
    }

    [Fact]
    public void ToolCallId_And_RoleTool()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "{{ tool_call_id }} if role == 'tool' then" });

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("tool_call_id", r.Markers);
      Assert.Contains("role==tool", r.Markers);
    }

    [Fact]
    public void Functions_Marker()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "use functions or function_call" });

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("functions", r.Markers);
    }

    [Fact]
    public void Tool_Tags_Case_Insensitive()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "<tool_call> end" });

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("tool-теги", r.Markers);
    }

    [Fact]
    public void Template_Without_Tools_Is_No()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "just plain {{ content }}" });

      Assert.Equal(ToolSupportKind.No, r.Support);
      Assert.Equal("в chat-шаблоне нет работы с tools", r.Evidence);
    }

    [Fact]
    public void No_Template_Without_Tokens_Is_Unknown()
    {
      var r = ToolSupportAnalyzer.Analyze(new List<string>(), null);

      Assert.Equal(ToolSupportKind.Unknown, r.Support);
      Assert.Equal("шаблона в GGUF нет — llama-server подберёт встроенный по семейству", r.Evidence);
    }

    [Fact]
    public void Special_Tokens_Without_Template_Give_Unknown()
    {
      var tokens = new List<string> { "<|tool_call|>", "something_tool_use_here" };
      var r = ToolSupportAnalyzer.Analyze(new List<string>(), tokens);

      Assert.Equal(ToolSupportKind.Unknown, r.Support);
      Assert.Contains("<|tool_call|>", r.Evidence); // спец-токены вставлены в evidence
    }

    [Fact]
    public void Common_Word_Tools_Does_Not_Count()
    {
      // Обычное слово «tools» в словаре не спец-токен.
      var tokens = new List<string> { "tools" };
      var r = ToolSupportAnalyzer.Analyze(new List<string>(), tokens);

      Assert.Equal(ToolSupportKind.Unknown, r.Support);
    }

    [Fact]
    public void Tools_Marker_Only_In_Comment_Does_Not_Count()
    {
      var tpl = "{# here we talk about tools and tool_calls #}{{ content }}";
      var r = ToolSupportAnalyzer.Analyze(new[] { tpl });

      Assert.Equal(ToolSupportKind.No, r.Support);
    }

    [Fact]
    public void Multiple_Templates_Are_Concatenated()
    {
      var r = ToolSupportAnalyzer.Analyze(new[] { "plain one", "{{ tool_calls }}" });

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("tool_calls", r.Markers);
    }

    [Fact]
    public void Empty_Templates_List_Gives_Unknown()
    {
      var r = ToolSupportAnalyzer.Analyze(new string[] { });

      Assert.Equal(ToolSupportKind.Unknown, r.Support);
    }

    [Fact]
    public void Behavior_Matches_Historical_DetectToolSupport_On_Same_Input()
    {
      // ТЗ §4.19: регрессия на том же входе, что использовался в GgufParsingTests.
      var tpl =
        "{% for tool in tools %}{{ tool.id }}{{ tool_calls[0].tool_call_id }}{% endfor %}";
      var tokens = new List<string> { "<|tools▁list▁begin|" };

      var r = ToolSupportAnalyzer.Analyze(new[] { tpl }, tokens);

      Assert.Equal(ToolSupportKind.Yes, r.Support);
      Assert.Contains("tools", r.Markers);
      Assert.Contains("tool_calls", r.Markers);
      Assert.Contains("tool_call_id", r.Markers);
      // evidence включает и маркеры шаблона, и спец-токены — как в старом коде.
      Assert.StartsWith("chat-шаблон: ", r.Evidence);
      Assert.Contains("токены", r.Evidence);
    }
  }
}
