using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HelixToolkit.Wpf;
using STPViewer.Models;
using STPViewer.Services;
using static STPViewer.Services.LocalizationService;

namespace STPViewer.ViewModels;

// ─── 體積包圍框線框顯示（立方體 AABB / 圓柱 + 尺寸標註）──────────
public partial class MainViewModel
{
    private readonly List<Visual3D> _bboxVisuals = new();
    private readonly List<(BillboardTextVisual3D Label, Func<UnitSystem, string> TextFor)> _bboxLabels = new();
    private int _bboxVersion;
    private bool _bboxRefreshPending;

    [ObservableProperty]
    private BoundingBoxMode boundingBoxMode = BoundingBoxMode.None;

    /// <summary>包圍框模式選項（選單勾選與快速列下拉共用）</summary>
    public IReadOnlyList<OptionItemViewModel<BoundingBoxMode>> BoundingBoxOptions { get; } =
    [
        new(BoundingBoxMode.None,     "Ui.Main.BBoxOff",      "Ui.Main.BBoxOffTooltip"),
        new(BoundingBoxMode.Box,      "Ui.Main.BBoxBox",      "Ui.Main.BBoxBoxTooltip"),
        new(BoundingBoxMode.Cylinder, "Ui.Main.BBoxCylinder", "Ui.Main.BBoxCylinderTooltip"),
    ];

    partial void OnBoundingBoxModeChanged(BoundingBoxMode value)
    {
        SyncBoundingBoxOptionSelection();
        RefreshBoundingBox(updateStatus: true);
    }

    [RelayCommand]
    private void SetBoundingBoxMode(BoundingBoxMode mode)
    {
        BoundingBoxMode = mode;
        SyncBoundingBoxOptionSelection();
    }

    private void SyncBoundingBoxOptionSelection()
    {
        foreach (OptionItemViewModel<BoundingBoxMode> opt in BoundingBoxOptions)
            opt.SetSelected(opt.Value == BoundingBoxMode);
    }

    private void RefreshBoundingBoxOptionText()
    {
        foreach (OptionItemViewModel<BoundingBoxMode> opt in BoundingBoxOptions)
            opt.RefreshText();
        RefreshBoundingBoxLabels();
    }

    /// <summary>單位切換或語系切換時，直接刷新既有標註文字（不必重算圓柱包圍框）</summary>
    private void RefreshBoundingBoxLabels()
    {
        UnitSystem u = CurrentUnit;
        foreach ((BillboardTextVisual3D label, Func<UnitSystem, string> textFor) in _bboxLabels)
            label.Text = textFor(u);
    }

    /// <summary>
    /// 合併短時間內多次可見性切換（如 root 勾選 cascade），避免連續重算包圍框。
    /// </summary>
    private void ScheduleBoundingBoxRefresh()
    {
        if (BoundingBoxMode == BoundingBoxMode.None || _bboxRefreshPending || _viewport is null) return;
        _bboxRefreshPending = true;
        _viewport.Dispatcher.BeginInvoke(new Action(() =>
        {
            _bboxRefreshPending = false;
            RefreshBoundingBox(updateStatus: false);
        }), DispatcherPriority.Background);
    }

    private void ClearBoundingBoxVisuals()
    {
        if (_viewport is not null)
            foreach (Visual3D v in _bboxVisuals)
                _viewport.Children.Remove(v);
        _bboxVisuals.Clear();
        _bboxLabels.Clear();
    }

    private async void RefreshBoundingBox(bool updateStatus)
    {
        int version = ++_bboxVersion;
        ClearBoundingBoxVisuals();

        if (_viewport is null) return;
        if (BoundingBoxMode == BoundingBoxMode.None)
        {
            if (updateStatus) SetStatus(() => Get("Runtime.BBoxClosed"));
            return;
        }

        // 只統計目前可見的 leaf（支援隔離顯示、隱藏子件即時反映外包尺寸）
        var visibleLeaves = Roots
            .Where(r => r.IsVisible)
            .SelectMany(r => r.Leaves())
            .Where(l => l.IsVisible)
            .ToList();

        if (visibleLeaves.Count == 0)
        {
            if (updateStatus) SetStatus(() => Get("Runtime.BBoxNoVisible"));
            return;
        }

        Rect3D boxBounds = BoundingBoxService.ComputeBox(visibleLeaves.Select(l => l.Bounds));
        if (boxBounds.IsEmpty)
        {
            if (updateStatus) SetStatus(() => Get("Runtime.BBoxNoVisible"));
            return;
        }

        if (BoundingBoxMode == BoundingBoxMode.Box)
        {
            BuildBoxVisuals(boxBounds);
            if (updateStatus)
                SetStatus(() => Format("Runtime.BBoxBoxStatus",
                    Units.L(boxBounds.SizeX, CurrentUnit),
                    Units.L(boxBounds.SizeY, CurrentUnit),
                    Units.L(boxBounds.SizeZ, CurrentUnit)));
            return;
        }

        // 圓柱包圍框：在 UI 執行緒快照 frozen 網格與線框端點，背景執行緒計算最小外接圓柱
        var meshes = new List<MeshGeometry3D>();
        var extraPoints = new List<Point3D>();
        foreach (ModelNodeViewModel leaf in visibleLeaves)
        {
            if (leaf.FacesContent is not null)
            {
                foreach (Model3D mm in leaf.FacesContent.Children)
                    if (mm is GeometryModel3D gm && _faceMap.TryGetValue(gm, out FaceInfo? fi))
                        meshes.Add(fi.Mesh);
            }
            else if (leaf.OriginalEdgePoints is { Count: > 0 } edgePts)
            {
                foreach (Point3D p in edgePts) extraPoints.Add(p);
            }
        }

        CylinderBoundingBox? cyl = await Task.Run(() =>
        {
            int total = extraPoints.Count;
            foreach (MeshGeometry3D m in meshes) total += m.Positions.Count;
            if (total == 0) return BoundingBoxService.ComputeCylinderFromBounds(boxBounds);

            var allPoints = new List<Point3D>(total);
            foreach (MeshGeometry3D m in meshes)
                foreach (Point3D p in m.Positions)
                    allPoints.Add(p);
            if (extraPoints.Count > 0) allPoints.AddRange(extraPoints);
            return BoundingBoxService.ComputeCylinder(allPoints);
        });

        // 計算期間若模式/可見性/場景已變更，丟棄過期結果
        if (version != _bboxVersion || BoundingBoxMode != BoundingBoxMode.Cylinder || _viewport is null)
            return;

        if (cyl is null)
        {
            if (updateStatus) SetStatus(() => Get("Runtime.BBoxNoVisible"));
            return;
        }

        BuildCylinderVisuals(cyl.Value);
        if (updateStatus)
        {
            CylinderBoundingBox c = cyl.Value;
            SetStatus(() => Format("Runtime.BBoxCylinderStatus",
                c.AxisName,
                Units.L(c.Diameter, CurrentUnit),
                Units.L(c.Height, CurrentUnit)));
        }
    }

    private void BuildBoxVisuals(Rect3D b)
    {
        var boxColor = Color.FromRgb(0x1E, 0x88, 0xE5);
        var wire = new LinesVisual3D
        {
            Color = boxColor,
            Thickness = 1.4,
            Points = BoundingBoxService.BuildBoxEdges(b),
        };
        AddBBoxVisual(wire);

        double diag = new Vector3D(b.SizeX, b.SizeY, b.SizeZ).Length;
        double pad = Math.Max(diag * 0.045, 0.5);
        double x0 = b.X, x1 = b.X + b.SizeX;
        double y0 = b.Y, y1 = b.Y + b.SizeY;
        double z0 = b.Z, z1 = b.Z + b.SizeZ;

        AddBBoxLabel(
            new Point3D((x0 + x1) * 0.5, y0 - pad, z0 - pad * 0.5),
            u => $"X: {Units.L(b.SizeX, u)}",
            Color.FromRgb(0xB7, 0x1C, 0x1C));
        AddBBoxLabel(
            new Point3D(x1 + pad, (y0 + y1) * 0.5, z0 - pad * 0.5),
            u => $"Y: {Units.L(b.SizeY, u)}",
            Color.FromRgb(0x1B, 0x5E, 0x20));
        AddBBoxLabel(
            new Point3D(x1 + pad, y0 - pad * 0.5, (z0 + z1) * 0.5),
            u => $"Z: {Units.L(b.SizeZ, u)}",
            Color.FromRgb(0x0D, 0x47, 0xA1));
    }

    private void BuildCylinderVisuals(CylinderBoundingBox cyl)
    {
        var cylColor = Color.FromRgb(0x00, 0x89, 0x7B);
        (Point3DCollection outline, Point3DCollection guides, Vector3D u, _) =
            BoundingBoxService.BuildCylinderEdges(cyl);

        if (outline.Count > 0)
            AddBBoxVisual(new LinesVisual3D { Color = cylColor, Thickness = 1.4, Points = outline });
        if (guides.Count > 0)
            AddBBoxVisual(new LinesVisual3D { Color = Color.FromArgb(0xB0, 0x00, 0x69, 0x5C), Thickness = 0.9, Points = guides });

        double diag = Math.Sqrt(cyl.Diameter * cyl.Diameter + cyl.Height * cyl.Height);
        double pad = Math.Max(diag * 0.045, 0.5);

        // 頂面直徑標註（Ø）
        AddBBoxLabel(
            cyl.TopCenter + cyl.Axis * pad,
            unit => $"Ø {Units.L(cyl.Diameter, unit)}",
            Color.FromRgb(0x00, 0x4D, 0x40));

        // 高度/長度標註（沿母線外側偏移）
        AddBBoxLabel(
            cyl.Center + u * (cyl.Radius + pad),
            unit => $"{cyl.AxisName}: {Units.L(cyl.Height, unit)}",
            Color.FromRgb(0x00, 0x4D, 0x40));
    }

    private void AddBBoxVisual(Visual3D visual)
    {
        _bboxVisuals.Add(visual);
        _viewport!.Children.Add(visual);
    }

    private void AddBBoxLabel(Point3D position, Func<UnitSystem, string> textFor, Color textColor)
    {
        var fg = new SolidColorBrush(textColor);
        fg.Freeze();
        var bg = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
        bg.Freeze();
        var label = new BillboardTextVisual3D
        {
            Position = position,
            Text = textFor(CurrentUnit),
            Foreground = fg,
            Background = bg,
            Padding = new Thickness(5, 2, 5, 2),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
        };
        _bboxLabels.Add((label, textFor));
        AddBBoxVisual(label);
    }
}
