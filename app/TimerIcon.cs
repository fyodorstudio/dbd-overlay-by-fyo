using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OverlayConfig;

public sealed class TimerIcon : FrameworkElement
{
    public const double IconWidth = 88;
    public const double IconHeight = 94;

    private static readonly Point Center = new(IconWidth / 2, 35);
    private static readonly Brush Yellow = MakeBrush("#FFE16A");
    private static readonly Brush Red = MakeBrush("#B8F4314D");
    private static readonly Brush DiamondFill = MakeBrush("#4E296E");
    private static readonly Brush DiamondRim = MakeBrush("#BE89DE");
    private static readonly SolidColorBrush Shadow = MakeBrush("#E914101D");
    private static readonly Pen Ring = MakePen(Yellow, 5, rounded: true);
    private static readonly Pen RingTrack = MakePen(Shadow, 8);
    private static readonly Pen Rim = MakePen(DiamondRim, 2);
    private static readonly Pen Edge = MakePen(Shadow, 6);
    private static readonly Pen TextEdge = MakePen(Brushes.Black, 2.8);
    private static readonly Geometry Diamond = BuildDiamond();
    private static readonly BitmapImage EnduranceArt = LoadArt("Endurance");
    private static readonly BitmapImage StrikeArt = LoadArt("DecisiveStrike");

    private TimerFrame frame = new(0, 0);
    private bool showAtZero;
    private Brush numberBrush = Brushes.White;
    private Geometry? numberGeometry;
    private int lastNumber = -1;
    private double lastPixelsPerDip;

    public bool IsStrike { get; set; }

    public TimerIcon()
    {
        Width = IconWidth;
        Height = IconHeight;
        IsHitTestVisible = false;
    }

    internal void SetNumberColor(Brush brush)
    {
        numberBrush = brush;
        InvalidateVisual();
    }

    internal void SetFrame(TimerFrame newFrame, bool keepVisible = false)
    {
        if (frame == newFrame && showAtZero == keepVisible)
            return;

        frame = newFrame;
        showAtZero = keepVisible;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (!frame.IsActive && !showAtZero)
            return;

        if (IsStrike)
            DrawStrike(drawing);
        else
            DrawEndurance(drawing);

        Geometry number = GetNumberGeometry();
        drawing.DrawGeometry(null, TextEdge, number);
        drawing.DrawGeometry(numberBrush, null, number);
    }

    private void DrawEndurance(DrawingContext drawing)
    {
        const double radius = 28;
        drawing.DrawEllipse(Shadow, RingTrack, Center, radius, radius);
        DrawArt(drawing, EnduranceArt, 37);
        if (frame.ElapsedFraction <= 0)
            drawing.DrawEllipse(null, Ring, Center, radius, radius);
        else if (frame.ElapsedFraction < 1)
            drawing.DrawGeometry(null, Ring, BuildSweep(radius, frame.ElapsedFraction, sector: false));
    }

    private void DrawStrike(DrawingContext drawing)
    {
        drawing.DrawGeometry(DiamondFill, Edge, Diamond);
        drawing.PushClip(Diamond);
        DrawArt(drawing, StrikeArt, 36);
        if (frame.ElapsedFraction <= 0)
            drawing.DrawGeometry(Red, null, Diamond);
        else if (frame.ElapsedFraction < 1)
            drawing.DrawGeometry(Red, null, BuildSweep(42, frame.ElapsedFraction, sector: true));
        drawing.Pop();
        drawing.DrawGeometry(null, Rim, Diamond);
    }

    private Geometry GetNumberGeometry()
    {
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (numberGeometry is not null && lastNumber == frame.SecondsLeft && lastPixelsPerDip == pixelsPerDip)
            return numberGeometry;

        var text = new FormattedText(frame.SecondsLeft.ToString(CultureInfo.CurrentCulture),
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            22, Brushes.White, pixelsPerDip);
        numberGeometry = text.BuildGeometry(new Point((IconWidth - text.Width) / 2, 65));
        lastNumber = frame.SecondsLeft;
        lastPixelsPerDip = pixelsPerDip;
        return numberGeometry;
    }

    private static Geometry BuildSweep(double radius, double elapsedFraction, bool sector)
    {
        double angle = 2 * Math.PI * elapsedFraction;
        var start = new Point(Center.X + radius * Math.Sin(angle), Center.Y - radius * Math.Cos(angle));
        var end = new Point(Center.X, Center.Y - radius);
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(sector ? Center : start, isFilled: sector, isClosed: sector);
            if (sector)
                path.LineTo(start, true, false);
            path.ArcTo(end, new Size(radius, radius), 0, elapsedFraction < .5,
                SweepDirection.Clockwise, true, false);
        }
        return geometry;
    }

    private static Geometry BuildDiamond()
    {
        const double half = 31;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(new Point(Center.X, Center.Y - half), true, true);
            path.LineTo(new Point(Center.X + half, Center.Y), true, false);
            path.LineTo(new Point(Center.X, Center.Y + half), true, false);
            path.LineTo(new Point(Center.X - half, Center.Y), true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static void DrawArt(DrawingContext drawing, BitmapImage image, double size)
    {
        double scale = size / Math.Max(image.PixelWidth, image.PixelHeight);
        double width = image.PixelWidth * scale;
        double height = image.PixelHeight * scale;
        drawing.DrawImage(image, new Rect(Center.X - width / 2, Center.Y - height / 2, width, height));
    }

    private static BitmapImage LoadArt(string name)
    {
        var uri = new Uri($"pack://application:,,,/OverlayConfig;component/Artwork/{name}.png", UriKind.Absolute);
        var image = new BitmapImage(uri);
        image.Freeze();
        return image;
    }

    private static SolidColorBrush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(Brush brush, double thickness, bool rounded = false)
    {
        var pen = new Pen(brush, thickness);
        if (rounded)
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
        pen.Freeze();
        return pen;
    }
}
