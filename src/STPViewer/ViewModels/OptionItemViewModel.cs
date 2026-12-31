using CommunityToolkit.Mvvm.ComponentModel;
using STPViewer.Services;

namespace STPViewer.ViewModels;

/// <summary>選單 / 快速列下拉共用的多語系選項項目（切語言時呼叫 RefreshText 更新）</summary>
public partial class OptionItemViewModel<T> : ObservableObject where T : struct, Enum
{
    public T Value { get; }
    private readonly string _labelKey;
    private readonly string? _toolTipKey;

    public string Label => LocalizationService.Get(_labelKey);
    public string? ToolTip => _toolTipKey is null ? null : LocalizationService.Get(_toolTipKey);

    public bool IsSelected { get; private set; }

    public OptionItemViewModel(T value, string labelKey, string? toolTipKey = null)
    {
        Value = value;
        _labelKey = labelKey;
        _toolTipKey = toolTipKey;
    }

    public void SetSelected(bool selected)
    {
        IsSelected = selected;
        OnPropertyChanged(nameof(IsSelected));
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(ToolTip));
    }
}
