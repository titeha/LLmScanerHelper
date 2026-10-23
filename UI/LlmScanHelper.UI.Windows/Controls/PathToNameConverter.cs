using System;
using System.Globalization;
using System.Windows.Data;
using LlmScanHelper.Mtp;

namespace LlmScanHelper.Controls;

/// <summary>
/// Combobox внешней головы: показывает только имя файла без расширения, хотя связывание
/// SelectedItem идёт по полному пути — сам путь в ToParams и сохранениях не меняется.
/// </summary>
public sealed class PathToNameConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    => MtpHeadPath.DisplayName(value as string);

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    => throw new NotSupportedException();
}
