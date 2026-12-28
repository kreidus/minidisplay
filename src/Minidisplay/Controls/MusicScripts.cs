using System.Globalization;

namespace Minidisplay.Controls;

/// <summary>
/// Scripts exécutés dans la page du service de musique. Les services sont pilotés par les interfaces web standard
/// (mediaSession, éléments audio/vidéo) ; YouTube Music a en plus ses propres commandes, utilisées quand elles existent.
/// </summary>
internal static class MusicScripts
{
    // Injecté avant la page : retient les commandes déclarées par le site (mediaSession), la position annoncée et les
    // lecteurs audio créés hors de la page, inaccessibles autrement.
    public const string Hook = @"(() => {
        if (window.__md) return;
        const md = window.__md = { media: new Set(), handlers: {}, pos: null };
        const play = HTMLMediaElement.prototype.play;
        HTMLMediaElement.prototype.play = function (...a) { md.media.add(this); return play.apply(this, a); };
        const ms = navigator.mediaSession;
        if (ms) {
            const set = ms.setActionHandler.bind(ms);
            ms.setActionHandler = (name, handler) => { md.handlers[name] = handler; set(name, handler); };
            if (ms.setPositionState) {
                const sp = ms.setPositionState.bind(ms);
                ms.setPositionState = s => {
                    md.pos = s ? { dur: s.duration, pos: s.position || 0, rate: s.playbackRate || 1, at: Date.now() } : null;
                    sp(s);
                };
            }
        }
        md.all = () => [...new Set([...md.media, ...document.querySelectorAll('video, audio')])];
        md.current = () => { const all = md.all(); return all.find(e => !e.paused) || all[all.length - 1] || null; };
    })()";

    // Début commun : lecteur en cours, état de lecture, fonction d'appel d'une commande du site
    private const string Prelude = @"
        const md = window.__md;
        const p = document.getElementById('movie_player');
        const v = document.querySelector('#movie_player video') || (md && md.current()) || document.querySelector('video, audio');
        const ms = navigator.mediaSession;
        // YouTube Music : l'élément vidéo fait foi. Ailleurs, l'état annoncé par le site s'il y en a un.
        const playing = p && v ? !v.paused
                      : ms && ms.playbackState === 'playing' ? true
                      : ms && ms.playbackState === 'paused' ? false
                      : v ? !v.paused : false;
        const act = (name, extra) => {
            const h = md && md.handlers[name];
            if (h) h(Object.assign({ action: name }, extra || {}));
            return !!h;
        };";

    public const string Read = @"(() => {" + Prelude + @"
        const m = ms && ms.metadata;
        const art = m && m.artwork && m.artwork.length ? m.artwork[m.artwork.length - 1].src : '';
        const vol = p && p.getVolume ? p.getVolume() : (v ? v.volume * 100 : -1);
        const muted = p && p.isMuted ? p.isMuted() : (v ? v.muted : false);
        // Position et durée : d'abord celles de la barre de YouTube Music, propres au titre en cours. Son élément <video>
        // enchaîne les titres sans coupure : sa durée et sa position s'additionnent d'un titre à l'autre.
        const secs = t => (t || '').trim().split(':').reduce((a, x) => a * 60 + (/^\d+$/.test(x) ? +x : NaN), 0);
        const bar = document.querySelector('ytmusic-player-bar');
        const info = bar && bar.querySelector('.time-info');
        const parts = info ? info.textContent.split('/') : [];
        let pos = parts.length === 2 ? secs(parts[0]) : NaN;
        let dur = parts.length === 2 ? secs(parts[1]) : NaN;
        if (!(dur > 0)) {
            const s = bar && bar.querySelector('#progress-bar');
            pos = s ? parseFloat(s.getAttribute('aria-valuenow')) : NaN;
            dur = s ? parseFloat(s.getAttribute('aria-valuemax')) : NaN;
        }
        if (!(dur > 0 && pos >= 0) && md && md.pos && md.pos.dur > 0 && isFinite(md.pos.dur)) {   // annoncée par le site
            dur = md.pos.dur;
            pos = Math.min(dur, md.pos.pos + (playing ? (Date.now() - md.pos.at) / 1000 * md.pos.rate : 0));
        }
        if (!(dur > 0 && pos >= 0)) {                    // repli sur le lecteur audio / vidéo
            pos = v && isFinite(v.currentTime) ? v.currentTime : 0;
            dur = v && isFinite(v.duration) ? v.duration : 0;
        }
        return {
            vol: vol, muted: muted,
            has: !!(m && m.title),
            title: m ? (m.title || '') : '', artist: m ? (m.artist || '') : '', album: m ? (m.album || '') : '',
            art: art,
            playing: playing,
            pos: pos,
            dur: dur
        };
    })()";

    public const string Play = @"(() => {" + Prelude + @"
        const b = document.querySelector('ytmusic-player-bar #play-pause-button');
        if (b) b.click();
        else if (!act(playing ? 'pause' : 'play') && v) { v.paused ? v.play() : v.pause(); }
    })()";

    public const string Next = @"(() => {" + Prelude + @"
        const b = document.querySelector('ytmusic-player-bar .next-button');
        if (b) b.click(); else act('nexttrack');
    })()";

    public const string Previous = @"(() => {" + Prelude + @"
        const b = document.querySelector('ytmusic-player-bar .previous-button');
        if (b) b.click(); else act('previoustrack');
    })()";

    // Volume : par le lecteur de YouTube Music (movie_player) pour rester synchronisé avec son curseur, sinon sur l'audio.
    public const string Mute = @"(() => {" + Prelude + @"
        if (p && p.isMuted) { p.isMuted() ? p.unMute() : p.mute(); }
        else if (v) { const on = !v.muted; (md ? md.all() : [v]).forEach(e => e.muted = on); }
    })()";

    public static string Volume(int percent) => @"(() => {" + Prelude + @"
        const n = " + percent + @";
        if (p && p.setVolume) { p.setVolume(n); if (n > 0 && p.isMuted()) p.unMute(); }
        else (md ? md.all() : v ? [v] : []).forEach(e => { e.volume = n / 100; e.muted = false; });
    })()";

    /// <summary>
    /// Déplacement dans le titre, demandé au lecteur du site (écrire dans l'élément audio le contourne et peut mettre la
    /// lecture en pause). <paramref name="delta"/> est relatif, <paramref name="target"/> est la position visée dans le titre.
    /// </summary>
    public static string Seek(double delta, double target) => @"(() => {" + Prelude + @"
        const d = " + delta.ToString("0.###", CultureInfo.InvariantCulture) + @";
        const t = " + target.ToString("0.###", CultureInfo.InvariantCulture) + @";
        if (p && p.seekTo && p.getCurrentTime) p.seekTo(Math.max(0, p.getCurrentTime() + d), true);
        else if (!act('seekto', { seekTime: t }) && v) v.currentTime += d;
        if (playing) setTimeout(() => {
            if (v && v.paused) { p && p.playVideo ? p.playVideo() : act('play') || v.play(); }
        }, 500);
    })()";
}
