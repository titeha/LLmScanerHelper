namespace LlmScanHelper.Tests.Fixtures
{
  /// <summary>
  /// Chat-шаблоны для анализаторов способностей. Золотые фикстуры (золотая таблица
  /// CONTEXT.md §4.4) воссозданы по реальным фрагментам из исходников llama.cpp: сохранена
  /// профиля маркеров (reasoning_content / preserve-переменные / reasoning_effort / паттерн
  /// «глубже последнего»), что и определяет вердикты. Синтетические шаблоны покрывают граничные
  /// случаи ТЗ (§6). Все входы — строки в памяти, файлы не нужны.
  /// </summary>
  public static class ChatTemplates
  {
    // ============================ Золотая таблица (CONTEXT.md §4.4) ============================

    /// <summary>Ornith-1.5-9B-Q8_0: reasoning=Yes, preserve=**No** (re-emit только после
    /// последнего запроса, без preserve-переменной), effort=No.</summary>
    public static string Ornith15_9B => @"{% if messages[0].role == 'system' %}
{%- set system_message = messages[0].content %}
{%- endif %}
{% for message in messages %}
{%- if message.role == 'user' %}
{{- system_message + '\n\n' }}
{%- else %}
{%- if loop.index0 > ns.last_query_index %}
{{- '' + message.role + '\n<think>\n' + reasoning_content + '\n
</think>

\n\n' + content }}
{%- else %}
{{- '' + message.role + '\n' + content }}
{%- endif %}
{%- endif %}
{%- endfor %}";

    /// <summary>Ornith-1.5-35B-A3B-Q6_K_L: reasoning=Yes, preserve=**Yes** (preserve_thinking),
    /// effort=No.</summary>
    public static string Ornith15_35B => @"{% if messages[0].role == 'system' %}
{%- set system_message = messages[0].content %}
{%- endif %}
{% for message in messages %}
{%- if (preserve_thinking is defined and preserve_thinking is true) or (loop.index0 > ns.last_query_index) %}
{{- '' + message.role + '\n<think>\n' + reasoning_content.strip() + '\n
</think>

\n\n' + content }}
{%- else %}
{{- '' + message.role + '\n' + content }}
{%- endif %}
{%- endfor %}";

    /// <summary>Qwen3.6-27B-A3B-CoderX-Q6_K_L: маркеры идентичны 35B → preserve=Yes, effort=No.</summary>
    public static string Qwen36_CoderX => @"{% if messages[0].role == 'system' %}
{%- set system_message = messages[0].content %}
{%- endif %}
{% for message in messages %}
{%- if (preserve_thinking is defined and preserve_thinking is true) or (loop.index0 > ns.last_query_index) %}
{{- '' + message.role + '\n<think>\n' + reasoning_content.strip() + '\n
</think>

\n\n' + content }}
{%- else %}
{{- '' + message.role + '\n' + content }}
{%- endif %}
{%- endfor %}";

    /// <summary>GLM-4.7-Flash-Q8_0: preserve=**Yes** через инвертированную clear_thinking,
    /// effort=No.</summary>
    public static string GLM47_Flash => @"{% for message in messages %}
{%- if ((clear_thinking is defined and not clear_thinking) or loop.index0 > ns.last_user_index) and reasoning_content -%}
{{ '<think>' + reasoning_content.strip() + '</think>'}}
{%- else %}
{{ message.content }}
{%- endif %}
{%- endfor %}";

    /// <summary>Qwen3.8-27B-Q6_K: preserve=Yes, effort=**Yes**, SupportedEfforts={xhigh,medium,low}.
    /// В raise_exception слова xhigh/medium/low — в строке ошибки, не должны извлекаться как
    /// membership (извлекается только not in ('xhigh','medium','low')).</summary>
    public static string Qwen38_27B => @"{%- set resolved_reasoning_effort = reasoning_effort|default('xhigh') %}
{%- if resolved_reasoning_effort not in ('xhigh', 'medium', 'low') %}
{{- raise_exception('Unexpected reasoning effort ' ~ reasoning_effort ~ '. Supported types are xhigh (default), medium, and low.') }}
{%- endif %}
{%- if resolved_reasoning_effort == 'xhigh' %}
{{- 'xhigh' }}
{%- elif resolved_reasoning_effort == 'low' %}
{{- 'low' }}
{%- endif %}
{% for message in messages %}
{%- if (preserve_thinking is defined and preserve_thinking is true) or (loop.index0 > ns.last_query_index) %}
{{- '' + message.role + '\n<think>\n' + reasoning_content + '\n
</think>

\n\n' + content }}
{%- else %}
{{- '' + message.role + '\n' + content }}
{%- endif %}
{%- endfor %}";

    /// <summary>gpt-oss-20b-MXFP4: effort=**Yes**, SupportedEfforts пуст (список не определён),
    /// preserve=Unknown, reasoning=Yes через реально прочитana reasoning_effort.
    /// reasoning_effort встречается и в комментарии {#- … #}, и в коде.</summary>
    public static string GptOss20B => @"{#- tokenizer_input: ""reasoning_effort"" is a string that describes the reasoning effort,
defaults to ""medium"". #}
{%- if reasoning_effort is not defined %}{%- set reasoning_effort = 'medium' %}{%- endif %}
{{- 'Reasoning: ' + reasoning_effort + '\n\n' }}
{% for message in messages %}{{ message.content }}{%- endfor %}";

    /// <summary>Обычный instruct-шаблон без reasoning вообще (для проверки No).</summary>
    public static string PlainInstruct => @"{% if messages[0].role == 'system' %}
{{- messages[0].content }}
{%- endif %}
{% for message in messages %}
{{- '\n' + message.role + ': ' + message.content }}
{%- endfor %}";

    /// <summary>Пустой / отсутствующий шаблон — сервер подберёт встроенный (Unknown).</summary>
    public static string Empty => "";

    // ============================ Синтетические граничные кейсы ============================

    /// <summary>reasoning_content только в Jinja-комментарии → не признак (Unknown/не Yes).</summary>
    public static string ReasoningContentInComment => @"{# этот шаблон использует reasoning_content для трейса #}
{% for message in messages %}{{ message.content }}{%- endfor %}";

    /// <summary>reasoning_content внутри строкового literalа (просто текст) → не признак.</summary>
    public static string ReasoningContentInString => @"{% for message in messages %}
{{ 'В этом шаблоне слово reasoning_content встречается только здесь.' + message.content }}
{%- endfor %}";

    /// <summary>enable_thinking без preserve → reasoning=Yes, preserve=No/Unknown.</summary>
    public static string EnableThinkingNoPreserve => @"{% for message in messages %}
{%- if enable_thinking %}
{{- '\n<think>\n' + 'thinking body' }}
{%- endif %}
{{- '\n' + message.role + ': ' + message.content }}
{%- endfor %}";

    /// <summary>preserve_thinking = false (инверсия) без глубины → не Yes-with-high.</summary>
    public static string PreserveFalse => @"{% for message in messages %}
{%- if preserve_thinking is defined and preserve_thinking is false %}
{{- message.content }}
{%- endif %}
{%- endfor %}";

    /// <summary><think> как обычный вывод (без reasoning_content и preserve) → preserve ≠ Yes.</summary>
    public static string ThinkingTagsOnly => @"{% for message in messages %}
{{ '<think>' + message.content + '</think>' }}
{%- endfor %}";

    /// <summary>preserve-переменная есть, но «глубже последнего» не ищется → Unknown (не No).</summary>
    public static string PreserveVarNoDeep => @"{% for message in messages %}
{%- if preserve_thinking is defined and preserve_thinking is true %}
{{- '<think>' + reasoning_content + '</think>' }}
{%- endif %}
{{ message.content }}
{%- endfor %}";

    /// <summary>preserve_переменная только в raise_exception (строка) → не должен быть Yes.</summary>
    public static string PreserveVarInRaiseException => @"{% for message in messages %}
{%- if loop.index0 > ns.last_query_index %}
{{- raise_exception('preserve_thinking is only referenced in this error text') }}
{%- endif %}
{{- reasoning_content + '\n' + message.content }}
{%- endfor %}";

    /// <summary>reasoning_effort только в комментарии → не Yes (Unknown).</summary>
    public static string EffortOnlyInComment => @"{# модель поддерживает reasoning_effort для тонкой настройки #}
{% for message in messages %}{{ message.content }}{%- endfor %}";

    /// <summary>reasoning_effort в membership, переносы строк и лишние пробелы.</summary>
    public static string EffortMultiline => @"{%- set resolved_reasoning_effort = reasoning_effort|default('medium') %}
{%- if resolved_reasoning_effort not in (
      'low',
      'medium',
      'high'
   ) %}
{{- raise_exception('bad effort') }}
{%- endif %}
{{ message.content }}";

    /// <summary>Противоречащие шаблоны: один preserve=Yes, другой No — итог объясним через evidence.</summary>
    public static IReadOnlyDictionary<string, string> ContradictingPreserve() => new Dictionary<string, string>
    {
      ["preserve_yes"] = Ornith15_35B,
      ["preserve_no"] = Ornith15_9B,
    };

    /// <summary>Пара синтетических шаблонов для парсера effort: in ["low","high"], ==, кавычки.</summary>
    public static string EffortMixedQuoting => @"{%- if reasoning_effort in [""low"", ""high""] %}
{{- 'quoted' }}
{%- elif reasoning_effort == 'medium' %}
{{- 'single' }}
{%- endif %}";
  }
}
