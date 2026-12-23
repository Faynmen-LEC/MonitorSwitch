using System.IO;
using System.Reflection;
using Bitmap = System.Drawing.Bitmap;
using Color = System.Drawing.Color;
using Graphics = System.Drawing.Graphics;
using Icon = System.Drawing.Icon;
using Rectangle = System.Drawing.Rectangle;
using SystemIcons = System.Drawing.SystemIcons;
using InterpolationMode = System.Drawing.Drawing2D.InterpolationMode;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode;
using SmoothingMode = System.Drawing.Drawing2D.SmoothingMode;

namespace MonitorSwitch.Core;

/// <summary>
/// 把嵌入的 icon.png 缩放成图标，供系统托盘与设置窗口使用。
/// </summary>
internal static class IconFactory
{
    private const string IconResourceName = "MonitorSwitch.icon.png";

    /// <summary>创建托盘图标（调用方负责释放）。</summary>
    internal static Icon CreateTrayIcon(int size = 32)
    {
        try
        {
            using Bitmap bitmap = RenderIcon(size);
            return CreateIconFromBitmap(bitmap);
        }
        catch (Exception)
        {
            return (Icon)SystemIcons.Application.Clone();
        }
    }

    /// <summary>创建 WPF 窗口图标。</summary>
    internal static System.Windows.Media.ImageSource? CreateWindowIcon(int size = 64)
    {
        try
        {
            using Bitmap bitmap = RenderIcon(size);
            IntPtr handle = bitmap.GetHicon();

            try
            {
                return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    handle,
                    System.Windows.Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                NativeMethods.DestroyIcon(handle);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>等比缩放图片并居中到指定尺寸的透明画布。</summary>
    private static Bitmap RenderIcon(int size)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(IconResourceName)
            ?? throw new InvalidOperationException($"未找到嵌入资源 {IconResourceName}");

        using var source = new Bitmap(stream);
        var target = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        using (Graphics graphics = Graphics.FromImage(target))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            double scale = Math.Min((double)size / source.Width, (double)size / source.Height);
            int width = Math.Max(1, (int)Math.Round(source.Width * scale));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale));
            int x = (size - width) / 2;
            int y = (size - height) / 2;

            graphics.DrawImage(source, new Rectangle(x, y, width, height));
        }

        return target;
    }

    private static Icon CreateIconFromBitmap(Bitmap bitmap)
    {
        IntPtr handle = bitmap.GetHicon();

        try
        {
            using Icon temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
