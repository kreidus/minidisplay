using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Minidisplay.Controls;

/// <summary>
/// Texte sur une ligne. S'il est trop long pour la zone, il défile : pause, glissement jusqu'à la fin,
/// pause, retour. Chaque instance a sa propre animation (titre et artiste défilent indépendamment).
/// </summary>
public partial class MarqueeText : UserControl
{
    private const double PixelsPerSecond = 35;
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    private string _text = "";
    private double _overflow = -1;

    public MarqueeText()
    {
        InitializeComponent();
        Host.SizeChanged += (_, _) => Restart();
    }

    public string Text
    {
        get => _text;
        set
        {
            value ??= "";
            if (_text == value) return;
            _text = value;
            Label.Text = value;
            Restart();
        }
    }

    private void Label_SizeChanged(object sender, SizeChangedEventArgs e) => Restart();

    private void Restart()
    {
        double overflow = Label.ActualWidth - Host.ActualWidth;
        bool scrolls = Host.ActualWidth > 0 && overflow > 1;

        // Rien à refaire si l'état n'a pas changé (évite de relancer l'animation à chaque mise à jour)
        if (scrolls && Math.Abs(overflow - _overflow) < 0.5) return;
        if (!scrolls && _overflow < 0) return;

        Shift.BeginAnimation(TranslateTransform.XProperty, null);
        Shift.X = 0;

        if (!scrolls) { _overflow = -1; return; }
        _overflow = overflow;

        double end = -(overflow + 8);                                    // 8 px de marge à la fin
        var slide = TimeSpan.FromSeconds(Math.Abs(end) / PixelsPerSecond);

        var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Pause)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(end, KeyTime.FromTimeSpan(Pause + slide)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(end, KeyTime.FromTimeSpan(Pause + slide + Pause)));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(Pause + slide + Pause + slide)));
        Timeline.SetDesiredFrameRate(anim, 30);                           // 30 images/s suffisent : moins de CPU
        Shift.BeginAnimation(TranslateTransform.XProperty, anim);
    }
}
