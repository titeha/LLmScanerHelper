using System.IO;
using System.Text;

namespace LlmScanHelper.Models.Gguf
{
  /// <summary>
  /// Сырой результат низкоуровневого чтения заголовка GGUF: без интерпретации смысла ключей,
  /// без классификации тензоров и без анализа способностей. Только байты и проверки формата.
  /// </summary>
  internal sealed class GgufFile
  {
    public uint Version { get; init; }
    public long FileSize { get; init; }
    public Dictionary<string, object> Kv { get; init; } = new();
    public List<GgufTensorInfo> Tensors { get; init; } = new();
    public long HeaderEnd { get; init; }
    public long DataStart { get; init; }
    public long DataSize { get; init; }
    public long TotalNbytes { get; init; }
    public uint Alignment { get; init; }
    public string IntegrityNote { get; init; } = "";
  }

  /// <summary>
  /// Низкоуровневый читатель заголовка GGUF. Отвечает строго за байты: magic/version/счётчики,
  /// RStr/RVal, выравнивание и все проверки границ и длин. Не знает про UI, ViewModel и не
  /// интерпретирует смысл метаданных (arch/heads/шаблоны) — это делает <see cref="GgufMetadata"/>
  /// и фасад <c>GgufInfo</c>. Tensor payload (data section) не читается.
  /// </summary>
  internal static class GgufBinaryReader
  {
    /// <summary>Читает заголовок GGUF-файла; payload не трогает.</summary>
    public static GgufFile Read(string path)
    {
      long fileSize = new FileInfo(path).Length;

      using var fs = File.OpenRead(path);
      using var r = new BinaryReader(fs);

      if (r.ReadUInt32() != 0x46554747) throw new Exception("это не GGUF");

      uint version = r.ReadUInt32();
      if (version == 1) throw new Exception("GGUFv1 не поддерживается llama.cpp");
      if (version == 2) throw new Exception("GGUF v2 не поддерживается");
      if (version == 0 || version > 3)
        throw new Exception($"неподдерживаемая версия GGUF: {version} (максимальная поддерживаемая: 3)");

      ulong tensorCount = r.ReadUInt64();
      ulong kvCount = r.ReadUInt64();

      if (tensorCount > AppDefaults.MaxTensorCount)
        throw new Exception($"Слишком много тензоров: {tensorCount}");
      if (kvCount > AppDefaults.MaxKvCount)
        throw new Exception($"Слишком много KV-пар: {kvCount}");

      var meta = new Dictionary<string, object>();
      for (ulong i = 0; i < kvCount; i++)
        meta[RStr(r)] = RVal(r, r.ReadUInt32());

      // general.alignment: строго uint32, не 0 и степень двойки (gguf.cpp:621-635).
      uint alignment = 32;
      if (meta.TryGetValue("general.alignment", out var alv))
      {
        if (alv is not uint alu)
          throw new Exception("general.alignment должен быть uint32");
        if (alu == 0 || (alu & (alu - 1)) != 0)
          throw new Exception($"general.alignment = {alu} не является степенью двойки");
        alignment = alu;
      }

      // Tensor-info: name / n_dims / ne[n_dims] / type / offset.
      var tensors = new List<GgufTensorInfo>((int)Math.Min(tensorCount, 1UL << 20));
      var tensorNames = new HashSet<string>(StringComparer.Ordinal);
      long totalNbytes = 0;

      for (ulong i = 0; i < tensorCount; i++)
      {
        string name = RStr(r);
        if (!tensorNames.Add(name))
          throw new Exception($"дубликат имени тензора: {name}");

        uint nd = r.ReadUInt32();
        if (nd > 4)
          throw new Exception($"тензор {name}: n_dims = {nd} > GGML_MAX_DIMS (4)");

        // dims дополняются единицами (llama.cpp: ne[1..3] = 1, если измерений меньше).
        var dims = new long[4] { 1, 1, 1, 1 };
        for (uint d = 0; d < nd; d++)
        {
          ulong v = r.ReadUInt64();
          if (v > long.MaxValue)
            throw new Exception($"тензор {name}: размерность {v} не помещается в long");
          dims[d] = (long)v;
        }
        CheckElementProduct(name, dims);

        uint typeId = r.ReadUInt32();
        ulong offsetRaw = r.ReadUInt64();
        if (offsetRaw > long.MaxValue)
          throw new Exception($"Смещение тензора слишком велико для long: {offsetRaw}");
        long offset = (long)offsetRaw;

        long bytes = 0;
        if (GgmlTypes.TryGet(typeId, out var typeInfo))
        {
          if (typeInfo.BlckSize == 0 || dims[0] % typeInfo.BlckSize != 0)
            throw new Exception(
              $"тензор {name}: ne[0] = {dims[0]} не делится на blck_size ({typeInfo.BlckSize}) типа {typeInfo.Name}");
          bytes = GgmlTypes.Bytes(dims, typeId);
        }

        tensors.Add(new GgufTensorInfo(name, dims, typeId, offset, bytes));
        totalNbytes += bytes;
      }

      long headerEnd = fs.Position;
      // data section выравнивается только при n_tensors > 0 (gguf.cpp:773).
      long dataStart = tensorCount > 0 ? Align(headerEnd, alignment) : headerEnd;

      long dataSize = fileSize - dataStart;
      if (dataSize < 0)
        throw new Exception($"файл оборван: конец заголовка {headerEnd} больше размера файла {fileSize}");

      // offset + nbytes должны лежать в data section.
      foreach (var t in tensors)
        if (t.Offset > dataSize || t.Bytes > dataSize - t.Offset)
          throw new Exception(
            $"тензор {t.Name}: offset {t.Offset} + {t.Bytes} выходит за данные файла ({dataSize})");

      // Строгий инвариант padding'а: Σ nbytes ≤ dataSize ≤ Σ nbytes + n·(align−1).
      string integrityNote = "";
      long paddingUpper = (long)tensorCount * (alignment - 1);
      if (dataSize < totalNbytes || dataSize > totalNbytes + paddingUpper)
        integrityNote =
          $"данные {dataSize} Б вне границы [{totalNbytes}, {totalNbytes + paddingUpper}] (Σ nbytes, padding ≤ {paddingUpper})";

      return new GgufFile
      {
        Version = version,
        FileSize = fileSize,
        Kv = meta,
        Tensors = tensors,
        HeaderEnd = headerEnd,
        DataStart = dataStart,
        DataSize = dataSize,
        TotalNbytes = totalNbytes,
        Alignment = alignment,
        IntegrityNote = integrityNote,
      };
    }

    private static long Align(long x, long a)
    {
      long rem = x % a;
      return rem == 0 ? x : x + (a - rem);
    }

    /// <summary>Произведение размерностей не должно переполнять long (gguf.cpp:700-710).</summary>
    private static void CheckElementProduct(string name, long[] dims)
    {
      if (dims[0] == 0 || dims[1] == 0 || dims[2] == 0 || dims[3] == 0) return;
      try
      {
        long p = checked(dims[0] * dims[1]);
        p = checked(p * dims[2]);
        p = checked(p * dims[3]);
      }
      catch (OverflowException)
      {
        throw new Exception($"тензор {name}: произведение размерностей переполняет long");
      }
    }

    private static string RStr(BinaryReader r)
    {
      ulong len = r.ReadUInt64();
      if (len > AppDefaults.MaxStringLen)
        throw new Exception($"Строка слишком длинная: {len} байт (макс. {AppDefaults.MaxStringLen})");
      if (len > int.MaxValue)
        throw new Exception($"Длина строки превышает int.MaxValue: {len}");
      return Encoding.UTF8.GetString(r.ReadBytes((int)len));
    }

    private static object RVal(BinaryReader r, uint t)
    {
      switch (t)
      {
        case 0: return r.ReadByte();
        case 1: return r.ReadSByte();
        case 2: return r.ReadUInt16();
        case 3: return r.ReadInt16();
        case 4: return r.ReadUInt32();
        case 5: return r.ReadInt32();
        case 6: return r.ReadSingle();
        case 7: return r.ReadByte() != 0;
        case 8: return RStr(r);
        case 9:
          uint et = r.ReadUInt32();
          ulong n = r.ReadUInt64();
          if (n > AppDefaults.MaxArrayLen)
            throw new Exception($"Массив слишком большой: {n}");
          var arr = new object[(int)n];
          for (ulong i = 0; i < n; i++) arr[(int)i] = RVal(r, et);
          return arr;
        case 10: return r.ReadUInt64();
        case 11: return r.ReadInt64();
        case 12: return r.ReadDouble();
        default: throw new Exception($"неизвестный тип значения GGUF: {t}");
      }
    }
  }
}
