using System.Windows;
using System.Windows.Media;

namespace Oirva;

sealed class SignalPlot : FrameworkElement
{
    static readonly Pen GridLine = new(Brushes.DimGray, 0.45);
    static readonly Pen Signal = new(Brushes.White, 2);
    readonly double[] values = new double[100];
    int cursor;

    public void Push(double db)
    {
        values[cursor] = Math.Clamp((db + 72) / 72, 0, 1);
        cursor = (cursor + 1) % values.Length;
        InvalidateVisual();
    }

    public void Clear()
    {
        Array.Clear(values);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double mid = ActualHeight / 2;
        for (int i = 0; i < 5; i++)
            drawing.DrawLine(GridLine, new Point(0, mid * i / 2), new Point(ActualWidth, mid * i / 2));
        for (int i = 0; i < values.Length; i++)
        {
            double x = (i + .5) * ActualWidth / values.Length;
            double dy = Math.Max(1, mid * values[(i + cursor) % values.Length]);
            drawing.DrawLine(Signal, new Point(x, mid - dy), new Point(x, mid + dy));
        }
    }
}
