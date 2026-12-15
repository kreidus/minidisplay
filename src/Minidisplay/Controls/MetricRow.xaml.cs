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
        set { Line.Stroke = value; Area.Fill = value; ValueText.Foreground = value; SecondText.Foreground = value; }
    }

    public string Title { set => TitleText.Text = value; }

    /// <summary>
    /// Valeur principale et seconde valeur (même style, même ligne). Une seconde valeur absente (<c>null</c>) s'affiche
    /// « –°C » estompée, avec l'explication en infobulle.
    /// </summary>
    public void Update(string value, string? second, string? unavailableTip, IReadOnlyList<double> history, double max = 100)
    {
        ValueText.Text = value;
        SecondText.Text = second ?? "–°C";
        SecondText.Opacity = second == null ? 0.35 : 1;
        SecondText.ToolTip = second == null ? unavailableTip : null;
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
