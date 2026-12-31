namespace STPViewer.Models;

/// <summary>體積包圍框線框顯示模式</summary>
public enum BoundingBoxMode
{
    /// <summary>關閉</summary>
    None,
    /// <summary>立方體（AABB）包圍框線框</summary>
    Box,
    /// <summary>圓柱包圍框線框（主軸方向最小體積外接圓柱）</summary>
    Cylinder,
}
