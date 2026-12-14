using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Minidisplay.Controls;

/// <summary>Une ligne du module Système : libellé, valeur, détail, température et courbe d'historique.</summary>
public partial class MetricRow : UserControl
{
    private const int Samples = 60;

    private IReadOnlyList<double> _history = Array.Empty<double>();
    private double _max = 100;

    public MetricRow() => InitializeComponent();

    /// <summary>Couleur de la valeur et de la courbe.</summary>
    public Brush Accent
    {
        get => Line.Stroke ?? Brushes.Transparent;
        set { Line.Stroke = value; Area.Fill = value; ValueText.Foreground = value; }
    }

    public string Title { set => TitleText.Text = value; }

    /// <summary>Pour les lignes sans température (mémoire).</summary>
    public void HideTemp() => TempText.Visibility = Visibility.Collapsed;

    public void Update(string value, string detail, string? temp, IReadOnlyList<double> history, double max = 100)
    {
        ValueText.Text = value;
        DetailText.Text = detail;
        TempText.Text = temp ?? "–°C";
        TempText.Opacity = temp == null ? 0.45 : 1;
        _history = history;
        _max = max <= 0 ? 100 : max;
        Redraw();
    }

    private void Chart_SizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        double w = Chart.ActualWidth, h = Chart.ActualHeight;
        if (w <= 0 || h <= 4 || _history.Count == 0) return;

        double step = w / (Samples - 1);
        int offset = Samples - _history.Count;          // la courbe défile de droite à gauche
        var points = new PointCollection(_history.Count + 2);
        for (int i = 0; i < _history.Count; i++)
        {
            double v = Math.Clamp(_history[i] / _max, 0, 1);
            points.Add(new Point((offset + i) * step, h - 1 - v * (h - 3)));
        }
        Line.Points = points;

        var area = new PointCollection(points) { new Point(w, h), new Point(points[0].X, h) };
        Area.Points = area;
    }
}
