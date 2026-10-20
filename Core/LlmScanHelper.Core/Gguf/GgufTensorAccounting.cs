using System.Text.RegularExpressions;

namespace LlmScanHelper.Models.Gguf
{
  /// <summary>
  /// Результат классификации тензоров: байты по статьям учёта (слои / эмбеддинги / MTP /
  /// output head) и нераспознанные остатки. Чистый DTO — не знает про <c>GgufInfo</c>.
  /// </summary>
  internal sealed class TensorAccounting
  {
    public long EmbdSize { get; init; }
    public long MtpSize { get; init; }

    /// <summary>lm_head (<c>output.weight</c>) и выходная норма (<c>output_norm.*</c>) — отдельная статья (D9).</summary>
    public long OutputHeadSize { get; init; }

    public long UnknownBytes { get; init; }
    public int UnknownTensors { get; init; }
    public int UnknownTypeTensors { get; init; }
    public long PayloadBytes { get; init; }
    public string MtpKind { get; init; } = "";
    public int MtpTokens { get; init; }
    public long[] LayerSize { get; init; } = Array.Empty<long>();
  }

  /// <summary>
  /// Раскладывает тензоры по слоям / эмбеддингам / MTP / output head и считает нераспознанные
  /// байты. Используется и для одиночного файла, и для агрегата шардов. D9: <c>output.weight</c>
  /// (lm_head) и <c>output_norm.*</c> учитываются отдельно, а не как «не учтённые байты».
  /// </summary>
  internal static class GgufTensorAccounting
  {
    public static TensorAccounting Classify(int blockCount, IReadOnlyList<GgufTensorInfo> tensors)
    {
      long embdSize = 0, mtpSize = 0, outputHeadSize = 0, unknownBytes = 0;
      int unknownTensors = 0, unknownTypeTensors = 0;
      string mtpKind = "";
      int mtpTokens = 0;
      var layerSize = new long[Math.Max(0, blockCount)];

      // индексы слоёв по типам MTP — для «тип» и «сколько токенов предсказывает».
      var nextnIdx = new HashSet<int>();
      var mtpIdx = new HashSet<int>();
      var extraIdx = new HashSet<int>();
      long payload = 0;

      foreach (var t in tensors)
      {
        payload += t.Bytes;
        if (!GgmlTypes.TryGet(t.TypeId, out _))
        {
          // Тип вне таблицы S1: размер неизвестен, байты не учитываем (отдельный счётчик).
          unknownTypeTensors++;
          continue;
        }

        long size = t.Bytes;
        string name = t.Name;
        bool isNextn = name.IndexOf("nextn", StringComparison.OrdinalIgnoreCase) >= 0;
        bool explicitMtp = isNextn ||
                   name.IndexOf(".mtp.", StringComparison.OrdinalIgnoreCase) >= 0;

        if (explicitMtp)
        {
          mtpSize += size;
          var bm = Regex.Match(name, @"^blk\.(\d+)\.");
          if (bm.Success && int.TryParse(bm.Groups[1].Value, out int bi))
            (isNextn ? nextnIdx : mtpIdx).Add(bi);
        }
        else if (name.StartsWith("token_embd", StringComparison.OrdinalIgnoreCase))
          embdSize += size;
        else if (IsOutputHead(name))
          outputHeadSize += size; // D9: lm_head/output_norm — не «не учтённые байты»
        else
        {
          var m = Regex.Match(name, @"^blk\.(\d+)\.");
          if (m.Success && int.TryParse(m.Groups[1].Value, out int li))
          {
            if (li >= 0 && li < blockCount)
              layerSize[li] += size;
            else
            {
              mtpSize += size; // дополнительный blk.N за block_count
              extraIdx.Add(li);
            }
          }
          else
          {
            // Напр. per_layer_token_embd.* (qwen4exp), cls.* — не слой, не эмбеддинг,
            // не MTP, не output head: учитываем явно, не молча.
            unknownBytes += size;
            unknownTensors++;
          }
        }
      }

      // Тип MTP и число предсказываемых токенов: приоритет nextn > mtp > доп. блоки.
      // Один слой = один доп. токен за шаг; без индексов слой не распознать (токены = 0).
      if (nextnIdx.Count > 0) { mtpKind = "nextn"; mtpTokens = nextnIdx.Count; }
      else if (mtpIdx.Count > 0) { mtpKind = "mtp"; mtpTokens = mtpIdx.Count; }
      else if (extraIdx.Count > 0) { mtpKind = "extra"; mtpTokens = extraIdx.Count; }

      return new TensorAccounting
      {
        EmbdSize = embdSize,
        MtpSize = mtpSize,
        OutputHeadSize = outputHeadSize,
        UnknownBytes = unknownBytes,
        UnknownTensors = unknownTensors,
        UnknownTypeTensors = unknownTypeTensors,
        PayloadBytes = payload,
        MtpKind = mtpKind,
        MtpTokens = mtpTokens,
        LayerSize = layerSize,
      };
    }

    /// <summary>lm_head и выходная норма: <c>output.weight</c>, <c>output_norm.*</c>, <c>output.*_norm*</c>.</summary>
    private static bool IsOutputHead(string name)
    {
      if (name.Equals("output.weight", StringComparison.OrdinalIgnoreCase)) return true;
      if (name.StartsWith("output_norm", StringComparison.OrdinalIgnoreCase)) return true;
      return name.StartsWith("output.", StringComparison.OrdinalIgnoreCase)
             && name.IndexOf("_norm", StringComparison.OrdinalIgnoreCase) >= 0;
    }
  }
}
