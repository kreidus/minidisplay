namespace Minidisplay.Services;

/// <summary>
/// Changement de titre : la page de YouTube Music met à jour le titre avant le lecteur vidéo, qui renvoie encore quelques
/// instants la position et la durée du titre précédent. Tant que c'est le cas (<see cref="Update"/> renvoie true),
/// l'affichage doit rester à 0:00 au lieu de montrer l'ancienne progression.
/// </summary>
public sealed class TrackProgress
{
    public static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(3);

    private string _key = "";
    private bool _settling;
    private DateTime _changedAt;
    private double _lastPos, _lastDur;        // dernières valeurs brutes du lecteur
    private double _oldPos, _oldDur;          // celles du titre précédent, au moment du changement

    /// <summary>Oublie le titre courant (plus de lecture) : le prochain titre repart de zéro.</summary>
    public void Reset()
    {
        _key = "";
        _settling = false;
        _lastPos = _lastDur = 0;
    }

    /// <summary>
    /// Enregistre une mesure du lecteur. Renvoie true tant que les valeurs sont encore celles du titre précédent.
    /// Elles sont considérées comme celles du nouveau titre dès que la durée change, que la position revient en arrière,
    /// ou que le délai est écoulé.
    /// </summary>
    public bool Update(string key, double pos, double dur, DateTime nowUtc)
    {
        if (key != _key)
        {
            _key = key;
            _settling = true;
            _changedAt = nowUtc;
            _oldPos = _lastPos;
            _oldDur = _lastDur;
        }
        _lastPos = pos;
        _lastDur = dur;

        // Le délai suffit à lui seul : une durée toujours inconnue (flux en direct) ne doit pas bloquer l'affichage à 0:00
        if (_settling && (nowUtc - _changedAt > SettleTimeout ||
                          (dur > 0 && (Math.Abs(dur - _oldDur) > 0.5 || pos < _oldPos - 1.0))))
            _settling = false;

        return _settling;
    }
}
