using System;
using System.Windows.Input;

using MvvmUtilites;

namespace LlmScanHelper.ViewModels
{
  /// <summary>
  /// Элемент каталога GPU для привязки (DataGrid/ItemsControl в обеих оболочках, S9 §4.6.19).
  /// Проекция записи каталога (<c>DeviceSettings</c>) на момент последнего опроса:
  /// Id/Name/TotalMiB/FreeMiB, роль и резерв (редактируемые), признак «обнаружена сейчас».
  /// Редктирование роли/резерва вызывает <see cref="OnChanged"/> — VM пересчитывает fit-target
  /// и сохраняет каталог (S9 §4.6.22).
  /// </summary>
  public sealed class DeviceItemViewModel : ObservableObject
  {
    private string _id = "";
    public string Id
    {
      get => _id;
      set
      {
        if (Set(ref _id, value))
          OnPropertyChanged(nameof(Key));
      }
    }

    /// <summary>Уникальный ключ элемента для привязки (Id, если задан, иначе Name).</summary>
    public string Key => string.IsNullOrWhiteSpace(_id) ? Name : _id;

    private string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }

    public int TotalMiB { get; set; }
    public int FreeMiB { get; set; }

    private string _role = "";
    /// <summary>Роль («compute»/«desktop»/пусто). Редктирование — пересчитывает fit-target.</summary>
    public string Role
    {
      get => _role;
      set
      {
        if (Set(ref _role, value))
          OnChanged?.Invoke();
      }
    }

    private double _reserveGiB;
    /// <summary>Резерв VRAM на устройстве в GiB. Редктирование — пересчитывает fit-target.</summary>
    public double ReserveGiB
    {
      get => _reserveGiB;
      set
      {
        if (Set(ref _reserveGiB, value))
          OnChanged?.Invoke();
      }
    }

    /// <summary>Обнаружена ли карта в последнем опросе (S9 §4.6.20 — не обнаруженные не удаляются).</summary>
    public bool Detected { get; set; }

    /// <summary>Хук: вызывается при редктировании роли или резерва — VM пересчитывает и сохраняет.</summary>
    public Action? OnChanged { get; set; }
  }
}
