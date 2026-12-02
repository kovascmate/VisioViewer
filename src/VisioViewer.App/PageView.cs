using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace VisioViewer.App;

internal enum ZoomMode
{
    Custom,
    FitPage,
    FitWidth,
}

/// <summary>UI + state of one Visio page shown in its own tab.</summary>
internal sealed class PageView
{
    public PageView(int index, string name, Size pageSize)
    {
        Index = index;
        Name = name;
        PageSize = pageSize;

        Image = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(Image, BitmapScalingMode.HighQuality);

        Paper = new Border
        {
            Background = Brushes.White,
            Margin = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35 },
            Child = Image,
            Cursor = System.Windows.Input.Cursors.Hand,
        };

        Scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD4)),
            Content = Paper,
            Focusable = true,
        };

        Tab = new TabItem
        {
            Header = new TextBlock { Text = name, Margin = new Thickness(4, 0, 4, 0) },
            ToolTip = $"{index + 1}. oldal: {name}",
            Content = Scroller,
            Tag = this,
        };
    }

    public int Index { get; }
    public string Name { get; }

    /// <summary>Page size in DIPs (1/96 inch) at 100 % zoom.</summary>
    public Size PageSize { get; }

    public TabItem Tab { get; }
    public ScrollViewer Scroller { get; }
    public Border Paper { get; }
    public Image Image { get; }

    public double Zoom { get; set; } = 1.0;
    public ZoomMode Mode { get; set; } = ZoomMode.FitPage;

    /// <summary>Pixels per DIP of the bitmap currently shown (0 = nothing rendered yet).</summary>
    public double RenderedScale { get; set; }

    /// <summary>Scale currently being rendered (0 = no render in progress).</summary>
    public double PendingScale { get; set; }

    // Mouse panning state
    public Point PanStart { get; set; }
    public Point PanStartOffset { get; set; }
    public bool IsPanning { get; set; }

    public override string ToString() => $"{Index + 1}. {Name}";
}
