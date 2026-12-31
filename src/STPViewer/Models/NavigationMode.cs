namespace STPViewer.Models;

/// <summary>3D 視圖滑鼠導航操控模式（對齊主流 CAD 習慣）</summary>
public enum NavigationMode
{
    /// <summary>STPViewer / Helix 預設：右鍵旋轉、中鍵或 Shift+左鍵平移、滾輪或 Ctrl+右鍵縮放</summary>
    Default,
    /// <summary>SolidWorks：中鍵旋轉、Ctrl+中鍵平移、Shift+中鍵或滾輪縮放</summary>
    SolidWorks,
    /// <summary>Creo (Pro/E)：中鍵旋轉、Shift+中鍵平移、Ctrl+中鍵或滾輪縮放</summary>
    Creo,
    /// <summary>UG / NX：中鍵旋轉、Shift+中鍵平移、Ctrl+中鍵或滾輪縮放</summary>
    UG,
}
