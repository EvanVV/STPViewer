using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using STPViewer.Services;

namespace SmokeTest;

/// <summary>驗證 BoundingBoxService 立方體與最小外接圓柱幾何計算</summary>
internal static class BoundingBoxTest
{
    public static int Run()
    {
        int failures = 0;

        // 1. ComputeBox 合併並略過空邊界
        Rect3D merged = BoundingBoxService.ComputeBox(new[]
        {
            Rect3D.Empty,
            new Rect3D(0, 0, 0, 10, 20, 30),
            new Rect3D(-5, 5, 10, 10, 25, 40),
        });
        failures += Check("box union",
            Near(merged.X, -5) && Near(merged.Y, 0) && Near(merged.Z, 0) &&
            Near(merged.SizeX, 15) && Near(merged.SizeY, 30) && Near(merged.SizeZ, 50));

        // 2. Z 軸圓柱（R=10, H=30，含偏移）
        var zPts = SampleCylinder(new Vector3D(0, 0, 1), new Point3D(1000, -500, 250), 10, 30);
        CylinderBoundingBox? cylZ = BoundingBoxService.ComputeCylinder(zPts);
        failures += Check("Z cylinder axis/radius/height",
            cylZ is not null && cylZ.Value.AxisName == "Z" &&
            Near(cylZ.Value.Radius, 10, 1e-2) && Near(cylZ.Value.Height, 30, 1e-2) &&
            Near(cylZ.Value.Center.X, 1000, 1e-2) && Near(cylZ.Value.Center.Y, -500, 1e-2) &&
            Near(cylZ.Value.Center.Z, 250, 1e-2));

        // 3. X 軸細長圓桿（R=5, H=100）
        var xPts = SampleCylinder(new Vector3D(1, 0, 0), new Point3D(0, 0, 0), 5, 100);
        CylinderBoundingBox? cylX = BoundingBoxService.ComputeCylinder(xPts);
        failures += Check("X rod selects X axis",
            cylX is not null && cylX.Value.AxisName == "X" &&
            Near(cylX.Value.Radius, 5, 1e-2) && Near(cylX.Value.Height, 100, 1e-2));

        // 4. Y 軸圓柱（R=8, H=50）
        var yPts = SampleCylinder(new Vector3D(0, 1, 0), new Point3D(10, 20, 30), 8, 50);
        CylinderBoundingBox? cylY = BoundingBoxService.ComputeCylinder(yPts);
        failures += Check("Y cylinder selects Y axis",
            cylY is not null && cylY.Value.AxisName == "Y" &&
            Near(cylY.Value.Radius, 8, 1e-2) && Near(cylY.Value.Height, 50, 1e-2));

        // 5. 退化點集（單點 / 空集合 / 共線鈍角三點）
        failures += Check("empty returns null", BoundingBoxService.ComputeCylinder(Array.Empty<Point3D>()) is null);
        CylinderBoundingBox? single = BoundingBoxService.ComputeCylinder(new[] { new Point3D(3, 4, 5) });
        failures += Check("single point radius/height 0",
            single is not null && Near(single.Value.Radius, 0) && Near(single.Value.Height, 0));

        // 鈍角三角形投影測試：最小包圍圓直徑應等於最長邊 (0,0)-(10,0) → R=5
        var obtuse = new[]
        {
            new Point3D(0, 0, 0),
            new Point3D(10, 0, 0),
            new Point3D(5, 1, 0),
        };
        CylinderBoundingBox? cylObtuse = BoundingBoxService.ComputeCylinder(obtuse);
        failures += Check("obtuse triangle MEC radius",
            cylObtuse is not null && Near(cylObtuse.Value.Radius, 5.0, 1e-4));

        // 6. 線框端點產生與凍結狀態
        Point3DCollection boxEdges = BoundingBoxService.BuildBoxEdges(merged);
        failures += Check("box edges 24 frozen points", boxEdges.Count == 24 && boxEdges.IsFrozen);

        var (outline, guides, _, _) = BoundingBoxService.BuildCylinderEdges(cylZ!.Value, 36);
        failures += Check("cylinder edges frozen", outline.Count == 36 * 4 + 8 && guides.Count == 4 &&
            outline.IsFrozen && guides.IsFrozen);

        Console.WriteLine(failures == 0 ? "BoundingBoxTest: all passed" : $"BoundingBoxTest: {failures} failed");
        return failures;
    }

    private static List<Point3D> SampleCylinder(Vector3D axis, Point3D center, double r, double h, int segs = 36)
    {
        Vector3D u = Math.Abs(axis.X) > 0.9 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
        Vector3D v = Vector3D.CrossProduct(axis, u);
        v.Normalize();
        u = Vector3D.CrossProduct(v, axis);
        u.Normalize();

        var pts = new List<Point3D>(segs * 2);
        for (int i = 0; i < segs; i++)
        {
            double a = 2.0 * Math.PI * i / segs;
            Vector3D radial = u * (Math.Cos(a) * r) + v * (Math.Sin(a) * r);
            pts.Add(center - axis * (h * 0.5) + radial);
            pts.Add(center + axis * (h * 0.5) + radial);
        }
        return pts;
    }

    private static bool Near(double a, double b, double tol = 1e-6) => Math.Abs(a - b) <= tol;

    private static int Check(string name, bool ok)
    {
        Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}: {name}");
        return ok ? 0 : 1;
    }
}
