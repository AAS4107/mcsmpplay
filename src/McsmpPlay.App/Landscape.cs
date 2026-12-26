using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace McsmpPlay.App;

/// <summary>Original block-art night scene, drawn in code so it stays sharp at any size.</summary>
public sealed class Landscape : Control
{
    const double Cell = 16;

    static SolidColorBrush B(string color) => new(Color.Parse(color));
    static readonly IBrush Star = B("#B9D8FF"), Moon = B("#FFF1C2"), MoonShade = B("#E8D29A"),
        Far = B("#1B3157"), Mid = B("#17405A"), Ground = B("#2FB578"), Soil = B("#144A3C"), Deep = B("#0F332C"),
        Trunk = B("#3B2A24"), Leaf = B("#1F8A62"), LeafDark = B("#176B4E"), Portal = B("#B78BFF"),
        PortalFrame = B("#2A1F45");
    static readonly IBrush Sky = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#0B1026"), 0),
            new GradientStop(Color.Parse("#1D2552"), 0.55),
            new GradientStop(Color.Parse("#3A3672"), 1),
        },
    };

    public override void Render(DrawingContext g)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < Cell || h < Cell) return;
        using var clip = g.PushClip(new RoundedRect(new Rect(Bounds.Size), 20));
        g.FillRectangle(Sky, new Rect(Bounds.Size));

        var random = new Random(7);
        for (var i = 0; i < 70; i++)
        {
            var size = random.Next(4) == 0 ? 4 : 2;
            g.FillRectangle(Star, new Rect(random.NextDouble() * w, random.NextDouble() * h * 0.55, size, size));
        }

        var mx = w - 150;
        g.FillRectangle(Moon, new Rect(mx, 46, 64, 64));
        g.FillRectangle(MoonShade, new Rect(mx + 40, 62, 16, 16));
        g.FillRectangle(MoonShade, new Rect(mx + 12, 86, 12, 12));

        var columns = (int)Math.Ceiling(w / Cell);
        for (var x = 0; x < columns; x++)
        {
            Column(g, x, h, h * 0.52 + 46 * Math.Sin(x * 0.17), Far);
            Column(g, x, h, h * 0.66 + 34 * Math.Sin(x * 0.11 + 2.4), Mid);
        }

        for (var x = 0; x < columns; x++)
        {
            var top = Top(x, h);
            g.FillRectangle(Deep, new Rect(x * Cell, top, Cell + 0.5, h - top));
            g.FillRectangle(Soil, new Rect(x * Cell, top, Cell + 0.5, Cell * 2));
            g.FillRectangle(Ground, new Rect(x * Cell, top, Cell + 0.5, Cell / 2));
        }

        for (var x = 3; x < columns - 2; x += 9) Tree(g, x * Cell, Top(x, h));
        PortalAt(g, Math.Floor(columns * 0.72) * Cell, Top((int)(columns * 0.72), h));
    }

    static double Top(int x, double h) => Math.Floor((h * 0.8 + 18 * Math.Sin(x * 0.23 + 1)) / Cell) * Cell;

    static void Column(DrawingContext g, int x, double h, double top, IBrush brush)
    {
        var y = Math.Floor(top / Cell) * Cell;
        g.FillRectangle(brush, new Rect(x * Cell, y, Cell + 0.5, h - y));
    }

    static void Tree(DrawingContext g, double x, double ground)
    {
        g.FillRectangle(Trunk, new Rect(x, ground - Cell * 2, Cell, Cell * 2));
        g.FillRectangle(LeafDark, new Rect(x - Cell, ground - Cell * 4, Cell * 3, Cell * 2));
        g.FillRectangle(Leaf, new Rect(x - Cell / 2, ground - Cell * 5, Cell * 2, Cell * 2));
    }

    static void PortalAt(DrawingContext g, double x, double ground)
    {
        g.FillRectangle(PortalFrame, new Rect(x, ground - Cell * 5, Cell * 4, Cell * 5));
        g.FillRectangle(Portal, new Rect(x + Cell, ground - Cell * 4, Cell * 2, Cell * 4));
    }
}
