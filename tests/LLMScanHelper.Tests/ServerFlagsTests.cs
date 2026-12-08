using System.Linq;
using System.Reflection;
using LlmScanHelper.Models.Command;

using Xunit;

namespace LlmScanHelper.Tests
{
    /// <summary>
    /// Тесты для ServerFlags: значения констант побайтово совпадают с `llama-server --help`
    /// (1.0.0 / build 12359 / commit b1b770d90), а инвариант класса защищает от copy-paste и пробелов.
    /// </summary>
    public class ServerFlagsTests
    {
        // Ожидаемое значение — литерал из help; константа — значение ServerFlags.
        // Если константу поправят с ошибкой, тест упадёт на несовпадении.

        [Theory]
        // ── Модель и сервер ──
        [InlineData("--model",              ServerFlags.Model)]
        [InlineData("-m",                   ServerFlags.ModelShort)]
        [InlineData("--alias",              ServerFlags.Alias)]
        [InlineData("--mmproj",             ServerFlags.Mmproj)]
        [InlineData("--host",               ServerFlags.Host)]
        [InlineData("--port",               ServerFlags.Port)]
        [InlineData("--timeout",            ServerFlags.Timeout)]
        [InlineData("--sse-ping-interval",  ServerFlags.SsePingInterval)]
        // ── Контекст и слоты ──
        [InlineData("--ctx-size",           ServerFlags.CtxSize)]
        [InlineData("-c",                   ServerFlags.CtxSizeShort)]
        [InlineData("--parallel",           ServerFlags.Parallel)]
        [InlineData("-np",                  ServerFlags.ParallelShort)]
        [InlineData("--kv-unified",         ServerFlags.KvUnified)]
        [InlineData("-kvu",                 ServerFlags.KvUnifiedShort)]
        [InlineData("--no-kv-unified",      ServerFlags.NoKvUnified)]
        [InlineData("-no-kvu",              ServerFlags.NoKvUnifiedShort)]
        [InlineData("--kv-unified-per-slot", ServerFlags.KvUnifiedPerSlot)]
        [InlineData("--cache-ram",          ServerFlags.CacheRam)]
        [InlineData("-cram",                ServerFlags.CacheRamShort)]
        [InlineData("--cache-idle-slots",   ServerFlags.CacheIdleSlots)]
        [InlineData("--no-cache-idle-slots", ServerFlags.NoCacheIdleSlots)]
        [InlineData("--kv-offload",         ServerFlags.KvOffload)]
        [InlineData("-kvo",                 ServerFlags.KvOffloadShort)]
        [InlineData("--no-kv-offload",      ServerFlags.NoKvOffload)]
        [InlineData("-nkvo",                ServerFlags.NoKvOffloadShort)]
        [InlineData("--op-offload",         ServerFlags.OpOffload)]
        [InlineData("--no-op-offload",      ServerFlags.NoOpOffload)]
        [InlineData("--moe-cache-mib",      ServerFlags.MoeCacheMiB)]
        [InlineData("--cpu-moe",            ServerFlags.CpuMoe)]
        [InlineData("--n-cpu-moe",          ServerFlags.NCpuMoe)]
        [InlineData("--ctx-checkpoints",    ServerFlags.CtxCheckpoints)]
        [InlineData("-ctxcp",               ServerFlags.CtxCheckpointsShort)]
        [InlineData("--swa-checkpoints",    ServerFlags.SwaCheckpoints)]
        [InlineData("--checkpoint-min-step", ServerFlags.CheckpointMinStep)]
        [InlineData("-cms",                 ServerFlags.CheckpointMinStepShort)]
        // ── Типы KV-кэша ──
        [InlineData("--cache-type-k",       ServerFlags.CacheTypeK)]
        [InlineData("-ctk",                 ServerFlags.CacheTypeKShort)]
        [InlineData("--cache-type-v",       ServerFlags.CacheTypeV)]
        [InlineData("-ctv",                 ServerFlags.CacheTypeVShort)]
        // ── Устройства и раскладка ──
        [InlineData("--device",             ServerFlags.Device)]
        [InlineData("-dev",                 ServerFlags.DeviceShort)]
        [InlineData("--list-devices",       ServerFlags.ListDevices)]
        [InlineData("--gpu-layers",         ServerFlags.GpuLayers)]
        [InlineData("-ngl",                 ServerFlags.GpuLayersShort)]
        [InlineData("--split-mode",         ServerFlags.SplitMode)]
        [InlineData("-sm",                  ServerFlags.SplitModeShort)]
        [InlineData("--tensor-split",       ServerFlags.TensorSplit)]
        [InlineData("-ts",                  ServerFlags.TensorSplitShort)]
        [InlineData("--fit",                ServerFlags.Fit)]
        [InlineData("-fit",                 ServerFlags.FitShort)]
        [InlineData("--fit-target",         ServerFlags.FitTarget)]
        [InlineData("-fitt",                ServerFlags.FitTargetShort)]
        [InlineData("--fit-ctx",            ServerFlags.FitCtx)]
        [InlineData("-fitc",                ServerFlags.FitCtxShort)]
        [InlineData("--flash-attn",         ServerFlags.FlashAttn)]
        [InlineData("-fa",                  ServerFlags.FlashAttnShort)]
        // ── Батчи и потоки ──
        [InlineData("--batch-size",         ServerFlags.BatchSize)]
        [InlineData("-b",                   ServerFlags.BatchSizeShort)]
        [InlineData("--ubatch-size",        ServerFlags.UBatchSize)]
        [InlineData("-ub",                  ServerFlags.UBatchSizeShort)]
        [InlineData("--threads",            ServerFlags.Threads)]
        [InlineData("-t",                   ServerFlags.ThreadsShort)]
        [InlineData("--threads-batch",      ServerFlags.ThreadsBatch)]
        [InlineData("-tb",                  ServerFlags.ThreadsBatchShort)]
        [InlineData("--cpu-mask-batch",     ServerFlags.CpuMaskBatch)]
        [InlineData("--cpu-strict-batch",   ServerFlags.CpuStrictBatch)]
        // ── Кэш и производительность ──
        [InlineData("--cache-prompt",       ServerFlags.CachePrompt)]
        [InlineData("--no-cache-prompt",    ServerFlags.NoCachePrompt)]
        [InlineData("--cache-reuse",        ServerFlags.CacheReuse)]
        [InlineData("--perf",               ServerFlags.Perf)]
        [InlineData("--no-perf",            ServerFlags.NoPerf)]
        // ── Sampling ──
        [InlineData("--temp",               ServerFlags.Temp)]
        [InlineData("--top-k",              ServerFlags.TopK)]
        [InlineData("--top-p",              ServerFlags.TopP)]
        [InlineData("--min-p",              ServerFlags.MinP)]
        [InlineData("--repeat-penalty",     ServerFlags.RepeatPenalty)]
        [InlineData("--repeat-last-n",      ServerFlags.RepeatLastN)]
        [InlineData("--presence-penalty",   ServerFlags.PresencePenalty)]
        [InlineData("--frequency-penalty",  ServerFlags.FrequencyPenalty)]
        [InlineData("--seed",               ServerFlags.Seed)]
        // ── Speculative decoding ──
        [InlineData("--spec-type",          ServerFlags.SpecType)]
        [InlineData("--spec-draft-n-max",   ServerFlags.SpecDraftNMax)]
        [InlineData("--spec-draft-n-min",   ServerFlags.SpecDraftNMin)]
        [InlineData("--spec-draft-p-min",   ServerFlags.SpecDraftPMin)]
        [InlineData("--spec-draft-type-k",  ServerFlags.SpecDraftTypeK)]
        [InlineData("--spec-draft-type-v",  ServerFlags.SpecDraftTypeV)]
        // ── Jinja и reasoning ──
        [InlineData("--jinja",              ServerFlags.Jinja)]
        [InlineData("--no-jinja",           ServerFlags.NoJinja)]
        [InlineData("--reasoning",          ServerFlags.Reasoning)]
        [InlineData("-rea",                 ServerFlags.ReasoningShort)]
        [InlineData("--reasoning-effort",   ServerFlags.ReasoningEffort)]
        [InlineData("--reasoning-budget",   ServerFlags.ReasoningBudget)]
        [InlineData("--reasoning-budget-message", ServerFlags.ReasoningBudgetMessage)]
        [InlineData("--reasoning-preserve", ServerFlags.ReasoningPreserve)]
        [InlineData("--no-reasoning-preserve", ServerFlags.NoReasoningPreserve)]
        [InlineData("--reasoning-format",   ServerFlags.ReasoningFormat)]
        public void FlagConstants_MatchHelpValues(string expected, string actual)
        {
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void AllFlags_HaveNoWhitespaceAndNoDuplicates()
        {
            // Защита от copy-paste: перебираем ВСЕ публичные const string поля ServerFlags
            // (не полагаясь на ручной список выше) и проверяем два инварианта.
            var values = typeof(ServerFlags)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetValue(null)!)
                .ToList();

            Assert.NotEmpty(values);

            foreach (var v in values)
                Assert.Equal(v, v.Trim());

            Assert.Equal(values.Count, values.Distinct(System.StringComparer.Ordinal).Count());
        }
    }
}
