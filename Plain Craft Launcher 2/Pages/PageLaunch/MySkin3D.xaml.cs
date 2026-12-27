using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace PCL;

/// <summary>
/// 3D 皮肤预览窗口：使用 WPF Viewport3D 与贴图立方体拼出 Minecraft 皮肤模型，支持拖动旋转与滚轮缩放。
/// </summary>
public partial class MySkin3D : Window
{
    private readonly AxisAngleRotation3D _yawRotation = new(new Vector3D(0, 1, 0), -22);
    private readonly AxisAngleRotation3D _pitchRotation = new(new Vector3D(1, 0, 0), -8);
    private readonly PerspectiveCamera _camera3D = new(new Point3D(0, 17, 56), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 36);
    private readonly DispatcherTimer _rotateTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private bool _isDragging;
    private Point _dragPoint;
    private BitmapSource? _skinBitmap;
    private string _skinAddress = "";

    public MySkin3D()
    {
        InitializeComponent();
        Viewport.Camera = _camera3D;
        _rotateTimer.Tick += RotateTimer_Tick;
        Viewport.MouseLeftButtonDown += Viewport_MouseLeftButtonDown;
        Viewport.MouseLeftButtonUp += Viewport_MouseLeftButtonUp;
        Viewport.MouseMove += Viewport_MouseMove;
        Viewport.MouseWheel += Viewport_MouseWheel;
        Closed += MySkin3D_Closed;
    }

    public MySkin3D(string skinPath) : this()
    {
        try
        {
            LoadSkin(skinPath);
        }
        catch (Exception ex)
        {
            ModBase.Log(ex, $"3D 皮肤预览加载失败：{skinPath}");
            HintService.Hint($"3D 皮肤预览加载失败：{ex.Message}", HintType.Error);
        }
    }

    /// <summary>
    /// 供其他页面直接调用，打开指定皮肤的 3D 预览窗口。
    /// </summary>
    public static void ShowPreview(string skinPath)
    {
        if (string.IsNullOrWhiteSpace(skinPath))
        {
            HintService.Hint("皮肤尚未加载完成，请稍后再试！", HintType.Error);
            return;
        }
        var window = new MySkin3D(skinPath);
        window.Show();
    }

    public void LoadSkin(string skinPath)
    {
        _skinAddress = skinPath;
        if (string.IsNullOrWhiteSpace(skinPath)) throw new Exception("尚未加载皮肤");
        BitmapImage bitmap;
        try
        {
            bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(skinPath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.EndInit();
            bitmap.Freeze();
        }
        catch (Exception ex)
        {
            throw new Exception($"读取皮肤图片失败（{ex.Message}）", ex);
        }
        if (bitmap.PixelWidth < 32 || bitmap.PixelHeight < 32) throw new Exception("皮肤图片尺寸过小");
        _skinBitmap = bitmap;
        BuildModel();
        ResetView();
        _rotateTimer.Start();
    }

    #region 构建 3D 模型

    private void BuildModel()
    {
        if (_skinBitmap == null) return;
        var model = new Model3DGroup();
        int skinW = _skinBitmap.PixelWidth;
        int skinH = _skinBitmap.PixelHeight;
        double scale = skinW / 64.0;
        bool is64x64 = skinH >= 64;

        // 检测是否为纤细手臂（Slim）皮肤：经典 4px 手臂在该区域有像素，纤细皮肤为透明
        bool isSlim = false;
        if (is64x64)
        {
            try
            {
                var converted = new FormatConvertedBitmap(_skinBitmap, PixelFormats.Bgra32, null, 0);
                int stride = converted.PixelWidth * 4;
                var data = new byte[stride * converted.PixelHeight];
                converted.CopyPixels(data, stride, 0);
                isSlim = IsRegionClear(data, scale, 50, 20, 54, 32);
            }
            catch
            {
                isSlim = false;
            }
        }

        // 头部（8×8×8）
        AddFace(model, 0, 28, 0, 8, 8, 8, 0, 8, 8, 8, 8, scale);
        AddFace(model, 0, 28, 0, 8, 8, 8, 1, 24, 8, 8, 8, scale);
        AddFace(model, 0, 28, 0, 8, 8, 8, 2, 0, 8, 8, 8, scale);
        AddFace(model, 0, 28, 0, 8, 8, 8, 3, 16, 8, 8, 8, scale);
        AddFace(model, 0, 28, 0, 8, 8, 8, 4, 8, 0, 8, 8, scale);
        AddFace(model, 0, 28, 0, 8, 8, 8, 5, 16, 0, 8, 8, scale);

        // 身体（8×12×4）
        AddFace(model, 0, 18, 0, 8, 12, 4, 0, 20, 20, 8, 12, scale);
        AddFace(model, 0, 18, 0, 8, 12, 4, 1, 32, 20, 8, 12, scale);
        AddFace(model, 0, 18, 0, 8, 12, 4, 2, 16, 20, 4, 12, scale);
        AddFace(model, 0, 18, 0, 8, 12, 4, 3, 28, 20, 4, 12, scale);
        AddFace(model, 0, 18, 0, 8, 12, 4, 4, 20, 16, 8, 4, scale);
        AddFace(model, 0, 18, 0, 8, 12, 4, 5, 28, 16, 8, 4, scale);

        // 右臂（经典 4px / 纤细 3px）
        double armW = isSlim ? 3 : 4;
        double rightArmX = -(4 + armW / 2);
        double leftArmX = 4 + armW / 2;
        if (isSlim)
        {
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 0, 44, 20, 3, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 1, 50, 20, 3, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 2, 40, 20, 4, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 3, 47, 20, 3, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 4, 44, 16, 3, 4, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 5, 47, 16, 3, 4, scale);
        }
        else
        {
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 0, 44, 20, 4, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 1, 52, 20, 4, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 2, 40, 20, 4, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 3, 48, 20, 4, 12, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 4, 44, 16, 4, 4, scale);
            AddFace(model, rightArmX, 18, 0, armW, 12, 4, 5, 48, 16, 4, 4, scale);
        }

        // 左臂（64×32 旧格式皮肤没有左臂区域，复用右臂纹理并镜像位置）
        if (is64x64)
        {
            if (isSlim)
            {
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 0, 36, 52, 3, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 1, 42, 52, 3, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 2, 32, 52, 4, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 3, 39, 52, 3, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 4, 36, 48, 3, 4, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 5, 39, 48, 3, 4, scale);
            }
            else
            {
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 0, 36, 52, 4, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 1, 44, 52, 4, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 2, 32, 52, 4, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 3, 40, 52, 4, 12, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 4, 36, 48, 4, 4, scale);
                AddFace(model, leftArmX, 18, 0, armW, 12, 4, 5, 40, 48, 4, 4, scale);
            }
        }
        else
        {
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 0, 44, 20, 4, 12, scale);
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 1, 52, 20, 4, 12, scale);
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 2, 40, 20, 4, 12, scale);
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 3, 48, 20, 4, 12, scale);
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 4, 44, 16, 4, 4, scale);
            AddFace(model, leftArmX, 18, 0, 4, 12, 4, 5, 48, 16, 4, 4, scale);
        }

        // 右腿（4×12×4）
        AddFace(model, -2, 6, 0, 4, 12, 4, 0, 4, 20, 4, 12, scale);
        AddFace(model, -2, 6, 0, 4, 12, 4, 1, 12, 20, 4, 12, scale);
        AddFace(model, -2, 6, 0, 4, 12, 4, 2, 0, 20, 4, 12, scale);
        AddFace(model, -2, 6, 0, 4, 12, 4, 3, 8, 20, 4, 12, scale);
        AddFace(model, -2, 6, 0, 4, 12, 4, 4, 4, 16, 4, 4, scale);
        AddFace(model, -2, 6, 0, 4, 12, 4, 5, 8, 16, 4, 4, scale);

        // 左腿
        if (is64x64)
        {
            AddFace(model, 2, 6, 0, 4, 12, 4, 0, 20, 52, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 1, 28, 52, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 2, 16, 52, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 3, 24, 52, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 4, 20, 48, 4, 4, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 5, 24, 48, 4, 4, scale);
        }
        else
        {
            AddFace(model, 2, 6, 0, 4, 12, 4, 0, 4, 20, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 1, 12, 20, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 2, 0, 20, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 3, 8, 20, 4, 12, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 4, 4, 16, 4, 4, scale);
            AddFace(model, 2, 6, 0, 4, 12, 4, 5, 8, 16, 4, 4, scale);
        }

        // 整体变换与灯光
        var transform = new Transform3DGroup();
        transform.Children.Add(new RotateTransform3D(_pitchRotation));
        transform.Children.Add(new RotateTransform3D(_yawRotation));
        model.Transform = transform;

        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Color.FromRgb(110, 110, 110)));
        lights.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.35, -0.4, -1)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(180, 200, 230), new Vector3D(0.8, 0.15, -0.6)));

        Viewport.Children.Clear();
        Viewport.Children.Add(new ModelVisual3D { Content = lights });
        Viewport.Children.Add(new ModelVisual3D { Content = model });
    }

    private static bool IsRegionClear(byte[] data, double scale, int x0, int y0, int x1, int y1)
    {
        int pixelW = (int)Math.Round(64 * scale);
        int sx0 = (int)Math.Floor(x0 * scale);
        int sx1 = (int)Math.Ceiling(x1 * scale);
        int sy0 = (int)Math.Floor(y0 * scale);
        int sy1 = (int)Math.Ceiling(y1 * scale);
        for (int y = sy0; y < sy1; y++)
        {
            for (int x = sx0; x < sx1; x++)
            {
                if (x < 0 || y < 0 || x >= pixelW) continue;
                int idx = (y * pixelW + x) * 4 + 3;
                if (idx < data.Length && data[idx] > 8) return false;
            }
        }
        return true;
    }

    // face：0=正面(+Z) 1=背面(-Z) 2=右侧(+X) 3=左侧(-X) 4=顶面(+Y) 5=底面(-Y)
    private void AddFace(Model3DGroup group, double cx, double cy, double cz, double w, double h, double d,
        int faceIndex, int u, int v, int tw, int th, double scale)
    {
        if (_skinBitmap == null) return;
        int sx = (int)Math.Round(u * scale);
        int sy = (int)Math.Round(v * scale);
        int sw = (int)Math.Round(tw * scale);
        int sh = (int)Math.Round(th * scale);
        if (sx < 0 || sy < 0 || sx >= _skinBitmap.PixelWidth || sy >= _skinBitmap.PixelHeight) return;
        sw = Math.Min(sw, _skinBitmap.PixelWidth - sx);
        sh = Math.Min(sh, _skinBitmap.PixelHeight - sy);
        if (sw <= 0 || sh <= 0) return;

        var crop = new CroppedBitmap(_skinBitmap, new Int32Rect(sx, sy, sw, sh));
        crop.Freeze();

        Point3D[] pts;
        switch (faceIndex)
        {
            case 0: // 正面 +Z
                pts =
                [
                    new Point3D(cx - w / 2, cy + h / 2, cz + d / 2), new Point3D(cx + w / 2, cy + h / 2, cz + d / 2),
                    new Point3D(cx + w / 2, cy - h / 2, cz + d / 2), new Point3D(cx - w / 2, cy - h / 2, cz + d / 2)
                ];
                break;
            case 1: // 背面 -Z
                pts =
                [
                    new Point3D(cx + w / 2, cy + h / 2, cz - d / 2), new Point3D(cx - w / 2, cy + h / 2, cz - d / 2),
                    new Point3D(cx - w / 2, cy - h / 2, cz - d / 2), new Point3D(cx + w / 2, cy - h / 2, cz - d / 2)
                ];
                break;
            case 2: // 右侧 +X
                pts =
                [
                    new Point3D(cx + w / 2, cy + h / 2, cz + d / 2), new Point3D(cx + w / 2, cy + h / 2, cz - d / 2),
                    new Point3D(cx + w / 2, cy - h / 2, cz - d / 2), new Point3D(cx + w / 2, cy - h / 2, cz + d / 2)
                ];
                break;
            case 3: // 左侧 -X
                pts =
                [
                    new Point3D(cx - w / 2, cy + h / 2, cz - d / 2), new Point3D(cx - w / 2, cy + h / 2, cz + d / 2),
                    new Point3D(cx - w / 2, cy - h / 2, cz + d / 2), new Point3D(cx - w / 2, cy - h / 2, cz - d / 2)
                ];
                break;
            case 4: // 顶面 +Y
                pts =
                [
                    new Point3D(cx - w / 2, cy + h / 2, cz - d / 2), new Point3D(cx + w / 2, cy + h / 2, cz - d / 2),
                    new Point3D(cx + w / 2, cy + h / 2, cz + d / 2), new Point3D(cx - w / 2, cy + h / 2, cz + d / 2)
                ];
                break;
            default: // 底面 -Y
                pts =
                [
                    new Point3D(cx - w / 2, cy - h / 2, cz + d / 2), new Point3D(cx + w / 2, cy - h / 2, cz + d / 2),
                    new Point3D(cx + w / 2, cy - h / 2, cz - d / 2), new Point3D(cx - w / 2, cy - h / 2, cz - d / 2)
                ];
                break;
        }

        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection(pts),
            TriangleIndices = new Int32Collection([0, 1, 2, 0, 2, 3]),
            TextureCoordinates = new PointCollection([new Point(0, 0), new Point(1, 0), new Point(1, 1), new Point(0, 1)])
        };

        var brush = new ImageBrush(crop) { Stretch = Stretch.Fill };
        var material = new DiffuseMaterial(brush) { AmbientColor = Color.FromRgb(95, 95, 95) };
        var part = new GeometryModel3D(mesh, material) { BackMaterial = material };
        group.Children.Add(part);
    }

    #endregion

    #region 视角交互

    public void ResetView()
    {
        _yawRotation.Angle = -22;
        _pitchRotation.Angle = -8;
        _camera3D.Position = new Point3D(0, 17, 56);
    }

    private void RotateTimer_Tick(object? sender, EventArgs e)
    {
        if (_isDragging) return;
        _yawRotation.Angle += 0.35;
        if (_yawRotation.Angle > 360) _yawRotation.Angle -= 360;
    }

    private void Viewport_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _dragPoint = e.GetPosition(Viewport);
        Viewport.CaptureMouse();
    }

    private void Viewport_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isDragging = false;
        Viewport.ReleaseMouseCapture();
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        Point p = e.GetPosition(Viewport);
        _yawRotation.Angle += (p.X - _dragPoint.X) * 0.65;
        _pitchRotation.Angle = Math.Max(-50, Math.Min(50, _pitchRotation.Angle + (p.Y - _dragPoint.Y) * 0.45));
        _dragPoint = p;
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double z = _camera3D.Position.Z - e.Delta * 0.03;
        z = Math.Max(32, Math.Min(120, z));
        _camera3D.Position = new Point3D(0, 17, z);
    }

    private void BtnReset3D_Click(object sender, MouseButtonEventArgs e)
    {
        ResetView();
    }

    private void MySkin3D_Closed(object? sender, EventArgs e)
    {
        _rotateTimer.Stop();
    }

    #endregion
}