using System.Collections.Generic;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using STPViewer.Models;
using static STPViewer.Services.LocalizationService;

namespace STPViewer.ViewModels;

// ─── 視圖導航模式（適配主流 CAD 滑鼠操作習慣：Default / SolidWorks / Creo / UG）──
public partial class MainViewModel
{
    [ObservableProperty]
    private NavigationMode navigationMode = NavigationMode.Default;

    /// <summary>視圖導航模式選項（選單勾選與快速列下拉共用）</summary>
    public IReadOnlyList<OptionItemViewModel<NavigationMode>> NavigationOptions { get; } =
    [
        new(NavigationMode.Default,    "Ui.Main.NavDefault",    "Ui.Main.NavDefaultTooltip"),
        new(NavigationMode.SolidWorks, "Ui.Main.NavSolidWorks", "Ui.Main.NavSolidWorksTooltip"),
        new(NavigationMode.Creo,       "Ui.Main.NavCreo",       "Ui.Main.NavCreoTooltip"),
        new(NavigationMode.UG,         "Ui.Main.NavUG",         "Ui.Main.NavUGTooltip"),
    ];

    /// <summary>目前模式是否使用 Shift+左鍵平移（Default 模式避免與量測/拖曳衝突）</summary>
    public bool UsesShiftLeftPan => NavigationMode == NavigationMode.Default;

    partial void OnNavigationModeChanged(NavigationMode value)
    {
        SyncNavigationOptionSelection();
        ApplyNavigationMode();
        SetStatus(() => Format("Runtime.NavModeChanged", Get(NavModeNameKey(value)), Get(NavHintKey(value))));
    }

    [RelayCommand]
    private void SetNavigationMode(NavigationMode mode)
    {
        NavigationMode = mode;
        SyncNavigationOptionSelection();
    }

    private void SyncNavigationOptionSelection()
    {
        foreach (OptionItemViewModel<NavigationMode> opt in NavigationOptions)
            opt.SetSelected(opt.Value == NavigationMode);
    }

    private void RefreshNavigationOptionText()
    {
        foreach (OptionItemViewModel<NavigationMode> opt in NavigationOptions)
            opt.RefreshText();
    }

    /// <summary>依目前 NavigationMode 設定 HelixViewport3D 滑鼠手勢（滾輪縮放一律保留）</summary>
    private void ApplyNavigationMode()
    {
        if (_viewport is null) return;
        switch (NavigationMode)
        {
            case NavigationMode.SolidWorks:
                // SolidWorks：中鍵旋轉、Ctrl+中鍵平移、Shift+中鍵/滾輪縮放
                _viewport.RotateGesture = new MouseGesture(MouseAction.MiddleClick);
                _viewport.RotateGesture2 = null!;
                _viewport.PanGesture = new MouseGesture(MouseAction.MiddleClick, ModifierKeys.Control);
                _viewport.PanGesture2 = null!;
                _viewport.ZoomGesture = new MouseGesture(MouseAction.MiddleClick, ModifierKeys.Shift);
                _viewport.ZoomGesture2 = null!;
                break;

            case NavigationMode.Creo:
            case NavigationMode.UG:
                // Creo (Pro/E) / UG (NX)：中鍵旋轉、Shift+中鍵平移、Ctrl+中鍵/滾輪縮放
                _viewport.RotateGesture = new MouseGesture(MouseAction.MiddleClick);
                _viewport.RotateGesture2 = null!;
                _viewport.PanGesture = new MouseGesture(MouseAction.MiddleClick, ModifierKeys.Shift);
                _viewport.PanGesture2 = null!;
                _viewport.ZoomGesture = new MouseGesture(MouseAction.MiddleClick, ModifierKeys.Control);
                _viewport.ZoomGesture2 = null!;
                break;

            default:
                // STPViewer / Helix 預設：右鍵旋轉、中鍵或 Shift+左鍵平移、Ctrl+右鍵/滾輪縮放
                _viewport.RotateGesture = new MouseGesture(MouseAction.RightClick);
                _viewport.RotateGesture2 = null!;
                _viewport.PanGesture = new MouseGesture(MouseAction.MiddleClick);
                _viewport.PanGesture2 = new MouseGesture(MouseAction.LeftClick, ModifierKeys.Shift);
                _viewport.ZoomGesture = new MouseGesture(MouseAction.RightClick, ModifierKeys.Control);
                _viewport.ZoomGesture2 = null!;
                break;
        }
    }

    private static string NavModeNameKey(NavigationMode mode) => mode switch
    {
        NavigationMode.SolidWorks => "Ui.Main.NavSolidWorks",
        NavigationMode.Creo       => "Ui.Main.NavCreo",
        NavigationMode.UG         => "Ui.Main.NavUG",
        _                         => "Ui.Main.NavDefault",
    };

    private static string NavHintKey(NavigationMode mode) => mode switch
    {
        NavigationMode.SolidWorks => "Runtime.NavHintSolidWorks",
        NavigationMode.Creo       => "Runtime.NavHintCreo",
        NavigationMode.UG         => "Runtime.NavHintUG",
        _                         => "Runtime.NavHintDefault",
    };
}
