using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace STPViewer.Services;

/// <summary>圓柱包圍框幾何結果（軸向為世界 X / Y / Z 主軸之一）</summary>
public readonly record struct CylinderBoundingBox(
    Vector3D Axis,
    string AxisName,
    Point3D Center,
    double Radius,
    double Height)
{
    public double Diameter => Radius * 2.0;
    public double Volume => Math.PI * Radius * Radius * Height;
    public Point3D BottomCenter => Center - Axis * (Height * 0.5);
    public Point3D TopCenter => Center + Axis * (Height * 0.5);
}

/// <summary>
/// 體積包圍框幾何計算（純數學，不依賴 UI 執行緒）：
/// 支援立方體（AABB）與主軸最小體積外接圓柱（2D 最小包圍圓，非遞迴增量演算法）。
/// </summary>
public static class BoundingBoxService
{
    private readonly record struct Pt2(double X, double Y);
    private readonly record struct Circle2D(double X, double Y, double R);

    /// <summary>合併多個邊界框為單一 AABB</summary>
    public static Rect3D ComputeBox(IEnumerable<Rect3D> bounds)
    {
        Rect3D union = Rect3D.Empty;
        foreach (Rect3D b in bounds)
            if (!b.IsEmpty)
                union.Union(b);
        return union;
    }

    /// <summary>
    /// 計算點集的最小體積主軸外接圓柱（分別評估 X / Y / Z 三軸，取體積最小者；平手優先 Z → Y → X）。
    /// 每個軸向投影到垂直平面後計算精確 2D 最小包圍圓。
    /// </summary>
    public static CylinderBoundingBox? ComputeCylinder(IReadOnlyList<Point3D> points)
    {
        if (points.Count == 0) return null;

        // 依 Z → Y → X 順序評估（Z 向上為機構慣例，體積相同時優先選 Z）
        CylinderBoundingBox cylZ = ComputeForAxis(points, AxisKind.Z);
        CylinderBoundingBox cylY = ComputeForAxis(points, AxisKind.Y);
        CylinderBoundingBox cylX = ComputeForAxis(points, AxisKind.X);

        CylinderBoundingBox best = cylZ;
        if (IsStrictlyBetter(cylY, best)) best = cylY;
        if (IsStrictlyBetter(cylX, best)) best = cylX;
        return best;
    }

    /// <summary>由 AABB 八個角點估算外接圓柱（無網格頂點時的退路）</summary>
    public static CylinderBoundingBox? ComputeCylinderFromBounds(Rect3D bounds)
    {
        if (bounds.IsEmpty) return null;
        double x0 = bounds.X, x1 = bounds.X + bounds.SizeX;
        double y0 = bounds.Y, y1 = bounds.Y + bounds.SizeY;
        double z0 = bounds.Z, z1 = bounds.Z + bounds.SizeZ;
        var corners = new[]
        {
            new Point3D(x0, y0, z0), new Point3D(x1, y0, z0),
            new Point3D(x0, y1, z0), new Point3D(x1, y1, z0),
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
            new Point3D(x0, y1, z1), new Point3D(x1, y1, z1),
        };
        return ComputeCylinder(corners);
    }

    /// <summary>產生立方體 AABB 的 12 條邊線端點（共 24 點，成對供 LinesVisual3D 使用）</summary>
    public static Point3DCollection BuildBoxEdges(Rect3D b)
    {
        double x0 = b.X, x1 = b.X + b.SizeX;
        double y0 = b.Y, y1 = b.Y + b.SizeY;
        double z0 = b.Z, z1 = b.Z + b.SizeZ;

        var p000 = new Point3D(x0, y0, z0);
        var p100 = new Point3D(x1, y0, z0);
        var p110 = new Point3D(x1, y1, z0);
        var p010 = new Point3D(x0, y1, z0);
        var p001 = new Point3D(x0, y0, z1);
        var p101 = new Point3D(x1, y0, z1);
        var p111 = new Point3D(x1, y1, z1);
        var p011 = new Point3D(x0, y1, z1);

        var pts = new Point3DCollection(24)
        {
            // 底面 4 邊
            p000, p100,  p100, p110,  p110, p010,  p010, p000,
            // 頂面 4 邊
            p001, p101,  p101, p111,  p111, p011,  p011, p001,
            // 垂直 4 邊
            p000, p001,  p100, p101,  p110, p111,  p010, p011,
        };
        pts.Freeze();
        return pts;
    }

    /// <summary>
    /// 產生圓柱線框端點：
    /// Outline = 上下圓周 + 4 條母線；Guides = 中心軸線 + 頂面直徑參考線。
    /// </summary>
    public static (Point3DCollection Outline, Point3DCollection Guides, Vector3D RadialU, Vector3D RadialV)
        BuildCylinderEdges(CylinderBoundingBox cyl, int segments = 72)
    {
        if (segments < 12) segments = 12;
        (Vector3D u, Vector3D v) = BasisForAxis(cyl.Axis);
        Point3D bottom = cyl.BottomCenter;
        Point3D top = cyl.TopCenter;
        double r = cyl.Radius;

        var outline = new Point3DCollection(segments * 4 + 8);
        if (r > 0)
        {
            for (int i = 0; i < segments; i++)
            {
                double a0 = 2.0 * Math.PI * i / segments;
                double a1 = 2.0 * Math.PI * (i + 1) / segments;
                Vector3D d0 = u * (Math.Cos(a0) * r) + v * (Math.Sin(a0) * r);
                Vector3D d1 = u * (Math.Cos(a1) * r) + v * (Math.Sin(a1) * r);

                outline.Add(bottom + d0);
                outline.Add(bottom + d1);
                outline.Add(top + d0);
                outline.Add(top + d1);
            }

            // 4 條等分母線（0°, 90°, 180°, 270°）
            for (int k = 0; k < 4; k++)
            {
                double a = Math.PI * 0.5 * k;
                Vector3D d = u * (Math.Cos(a) * r) + v * (Math.Sin(a) * r);
                outline.Add(bottom + d);
                outline.Add(top + d);
            }
        }
        outline.Freeze();

        var guides = new Point3DCollection(4);
        // 中心軸線
        if (cyl.Height > 0)
        {
            guides.Add(bottom);
            guides.Add(top);
        }
        // 頂面直徑參考線（沿 u 方向）
        if (r > 0)
        {
            guides.Add(top - u * r);
            guides.Add(top + u * r);
        }
        guides.Freeze();

        return (outline, guides, u, v);
    }

    private enum AxisKind { X, Y, Z }

    private static bool IsStrictlyBetter(CylinderBoundingBox candidate, CylinderBoundingBox current)
    {
        double tol = Math.Max(1e-6, current.Volume * 1e-6);
        return candidate.Volume < current.Volume - tol;
    }

    private static (Vector3D U, Vector3D V) BasisForAxis(Vector3D axis)
    {
        if (Math.Abs(axis.X) > 0.9) return (new Vector3D(0, 1, 0), new Vector3D(0, 0, 1));
        if (Math.Abs(axis.Y) > 0.9) return (new Vector3D(1, 0, 0), new Vector3D(0, 0, 1));
        return (new Vector3D(1, 0, 0), new Vector3D(0, 1, 0));
    }

    private static CylinderBoundingBox ComputeForAxis(IReadOnlyList<Point3D> points, AxisKind axisKind)
    {
        var projected = new Pt2[points.Count];
        double hMin = double.PositiveInfinity;
        double hMax = double.NegativeInfinity;

        switch (axisKind)
        {
            case AxisKind.X:
                for (int i = 0; i < points.Count; i++)
                {
                    Point3D p = points[i];
                    projected[i] = new Pt2(p.Y, p.Z);
                    if (p.X < hMin) hMin = p.X;
                    if (p.X > hMax) hMax = p.X;
                }
                break;
            case AxisKind.Y:
                for (int i = 0; i < points.Count; i++)
                {
                    Point3D p = points[i];
                    projected[i] = new Pt2(p.X, p.Z);
                    if (p.Y < hMin) hMin = p.Y;
                    if (p.Y > hMax) hMax = p.Y;
                }
                break;
            default:
                for (int i = 0; i < points.Count; i++)
                {
                    Point3D p = points[i];
                    projected[i] = new Pt2(p.X, p.Y);
                    if (p.Z < hMin) hMin = p.Z;
                    if (p.Z > hMax) hMax = p.Z;
                }
                break;
        }

        // 先求凸包大幅縮小點數，再跑精確最小包圍圓（完全非遞迴，避免大點雲堆疊溢位）
        List<Pt2> hull = ConvexHull(projected);
        Circle2D circle = MinimumEnclosingCircle(hull);
        double hCenter = 0.5 * (hMin + hMax);
        double height = hMax - hMin;

        return axisKind switch
        {
            AxisKind.X => new CylinderBoundingBox(new Vector3D(1, 0, 0), "X", new Point3D(hCenter, circle.X, circle.Y), circle.R, height),
            AxisKind.Y => new CylinderBoundingBox(new Vector3D(0, 1, 0), "Y", new Point3D(circle.X, hCenter, circle.Y), circle.R, height),
            _          => new CylinderBoundingBox(new Vector3D(0, 0, 1), "Z", new Point3D(circle.X, circle.Y, hCenter), circle.R, height),
        };
    }

    /// <summary>Andrew 單調鏈 2D 凸包（迭代、無遞迴、自動去重）</summary>
    private static List<Pt2> ConvexHull(Pt2[] pts)
    {
        if (pts.Length <= 2) return new List<Pt2>(pts);

        Array.Sort(pts, static (a, b) =>
        {
            int cx = a.X.CompareTo(b.X);
            return cx != 0 ? cx : a.Y.CompareTo(b.Y);
        });

        var hull = new List<Pt2>(pts.Length > 64 ? 64 : pts.Length);
        static double Cross(Pt2 o, Pt2 a, Pt2 b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        // 下凸包
        for (int i = 0; i < pts.Length; i++)
        {
            Pt2 p = pts[i];
            if (i > 0 && p.X == pts[i - 1].X && p.Y == pts[i - 1].Y) continue;
            while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        // 上凸包
        int lowerCount = hull.Count;
        for (int i = pts.Length - 2; i >= 0; i--)
        {
            Pt2 p = pts[i];
            if (p.X == pts[i + 1].X && p.Y == pts[i + 1].Y) continue;
            while (hull.Count > lowerCount && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }

        if (hull.Count > 1) hull.RemoveAt(hull.Count - 1); // 移除重複起點
        return hull;
    }

    /// <summary>非遞迴增量法 2D 最小包圍圓（期望 O(n)，對銳角/鈍角/共線皆精確）</summary>
    private static Circle2D MinimumEnclosingCircle(List<Pt2> pts)
    {
        if (pts.Count == 0) return new Circle2D(0, 0, 0);
        if (pts.Count == 1) return new Circle2D(pts[0].X, pts[0].Y, 0);

        // 固定種子 Fisher-Yates 洗牌，兼顧期望線性時間與結果可重現性
        var rng = new Random(42);
        for (int i = pts.Count - 1; i > 0; i--)
        {
            int k = rng.Next(i + 1);
            (pts[i], pts[k]) = (pts[k], pts[i]);
        }

        Circle2D c = CircleFrom2(pts[0], pts[1]);
        for (int i = 2; i < pts.Count; i++)
        {
            if (Encloses(c, pts[i])) continue;
            c = new Circle2D(pts[i].X, pts[i].Y, 0);
            for (int j = 0; j < i; j++)
            {
                if (Encloses(c, pts[j])) continue;
                c = CircleFrom2(pts[i], pts[j]);
                for (int k = 0; k < j; k++)
                {
                    if (Encloses(c, pts[k])) continue;
                    c = CircleFrom3(pts[i], pts[j], pts[k]);
                }
            }
        }
        return c;
    }

    private static bool Encloses(Circle2D c, Pt2 p)
    {
        double dx = p.X - c.X;
        double dy = p.Y - c.Y;
        double tol = Math.Max(1e-9, c.R * 1e-9);
        double limit = c.R + tol;
        return dx * dx + dy * dy <= limit * limit;
    }

    private static Circle2D CircleFrom2(Pt2 a, Pt2 b)
    {
        double cx = 0.5 * (a.X + b.X);
        double cy = 0.5 * (a.Y + b.Y);
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        return new Circle2D(cx, cy, 0.5 * Math.Sqrt(dx * dx + dy * dy));
    }

    private static Circle2D CircleFrom3(Pt2 a, Pt2 b, Pt2 c)
    {
        // 鈍角/直角/共線時，最小包圍圓可能由任兩點直徑決定
        Circle2D c1 = CircleFrom2(a, b);
        if (Encloses(c1, c)) return c1;
        Circle2D c2 = CircleFrom2(b, c);
        if (Encloses(c2, a)) return c2;
        Circle2D c3 = CircleFrom2(a, c);
        if (Encloses(c3, b)) return c3;

        // 銳角三角形：以 a 為原點平移後求外接圓，提高遠離原點模型之數值穩定度
        double bx = b.X - a.X, by = b.Y - a.Y;
        double cx = c.X - a.X, cy = c.Y - a.Y;
        double d = 2.0 * (bx * cy - by * cx);
        if (Math.Abs(d) < 1e-12)
        {
            Circle2D best = c1.R >= c2.R ? c1 : c2;
            return best.R >= c3.R ? best : c3;
        }
        double b2 = bx * bx + by * by;
        double c2Len = cx * cx + cy * cy;
        double ux = (cy * b2 - by * c2Len) / d;
        double uy = (bx * c2Len - cx * b2) / d;
        return new Circle2D(a.X + ux, a.Y + uy, Math.Sqrt(ux * ux + uy * uy));
    }
}
