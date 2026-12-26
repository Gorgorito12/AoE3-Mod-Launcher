using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// AoE3-style taunts for the LOBBY chat: a message whose body is just a number
/// (1..33) plays that taunt for everyone in the room.
///
/// <para><b>Nothing is sent over the wire.</b> The "11" already travels as an
/// ordinary chat message, so every client detects it and plays the taunt from
/// its OWN embedded set. That is what makes "each player hears it in their own
/// launcher language" possible at all — shipping the audio instead would force
/// one language on everybody. It also means zero backend changes.</para>
///
/// <para><b>Why MediaPlayer</b> when <see cref="SoundService"/> deliberately uses
/// SoundPlayer: taunts are MP3 and SoundPlayer only decodes WAV. Converting them
/// would cost ~9-20 MB instead of ~2 MB. SoundService's objection to MediaPlayer
/// (needs a UI-thread Dispatcher, first-play latency) doesn't apply here — taunts
/// are raised from the chat frame handler, which is already on the UI thread, and
/// a few ms of first-play latency is irrelevant for a taunt. SoundService is left
/// untouched.</para>
///
/// <para><b>Both sets are embedded</b> because the WoL payload ships the SPANISH
/// taunts only (verified: 33/33 hash match against a canonical install); the
/// English set exists nowhere on disk.</para>
/// </summary>
public static class TauntService
{
    /// <summary>Highest taunt number shipped. 1..33, no gaps, in both languages.</summary>
    public const int MaxTaunt = 33;

    /// <summary>Per-SENDER cooldown. See <see cref="Play"/> for why not global.</summary>
    private const long PerSenderThrottleMs = 1000;

    private static readonly ConcurrentDictionary<string, long> s_lastBySender = new();

    /// <summary>
    /// Live players. MediaPlayer is NOT rooted by anything once the local goes out
    /// of scope, so without this the GC can collect it mid-playback and the taunt
    /// audibly cuts off. Entries are dropped on MediaEnded/MediaFailed.
    /// </summary>
    private static readonly List<MediaPlayer> s_playing = new();

    /// <summary>
    /// True when <paramref name="body"/> is a bare taunt number.
    ///
    /// The rule is deliberately strict — the request was "just the number, not
    /// something that ends up appending the number and plays". So "11" is a taunt
    /// but "gg 11" and "11 gg" are ordinary chat and must stay silent. Pure and
    /// testable; no I/O.
    /// </summary>
    public static bool TryParseTaunt(string? body, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(body)) return false;

        var t = body.Trim();
        if (t.Length is 0 or > 3) return false;
        foreach (var c in t)
            if (c is < '0' or > '9') return false;   // digits ONLY — no sign, no spaces

        if (!int.TryParse(t, out var n)) return false;
        if (n < 1 || n > MaxTaunt) return false;

        number = n;
        return true;
    }

    /// <summary>
    /// 1 once this PC has shown it cannot play taunts at all, for the rest of the session.
    ///
    /// <para><b>Why a latch.</b> MediaPlayer needs Windows Media Player 10 or later, which Windows
    /// "N" editions without the Media Feature Pack, and machines with WMP Legacy removed, do not
    /// have. A player's bundle showed "Taunt 11: playback failed — Se requiere Windows Media
    /// Player versión 10 o posterior" four times: every taunt built a MediaPlayer that failed
    /// asynchronously, each failure logged a line, and since the chat had already returned before
    /// the blip, the taunt made no sound at all. One failure of THAT kind is enough to know.</para>
    /// </summary>
    private static int s_playerUnavailable;

    /// <summary>
    /// Whether <paramref name="ex"/> says the PC has no usable Windows Media Player — by TYPE,
    /// walking the inner exceptions, and never by text: the message is localized (it arrived in
    /// Spanish), and a missing file or a corrupt one must not switch taunts off for the session.
    /// </summary>
    internal static bool IsPlayerUnavailable(Exception? ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is InvalidWmpVersionException) return true;
        return false;
    }

    /// <summary>Latches taunts off for the session, writing ONE line the first time.</summary>
    private static void MarkUnavailable(Exception ex)
    {
        if (System.Threading.Interlocked.Exchange(ref s_playerUnavailable, 1) != 0) return;
        DiagnosticLog.Write(
            $"Taunts: this PC cannot play them ({ex.GetBaseException().Message}); " +
            "the chat sound stands in for the rest of the session.");
    }

    /// <summary>
    /// Play taunt <paramref name="number"/> in the launcher's current language.
    /// Best-effort: audio must never break the chat.
    ///
    /// <para>Returns whether the taunt was HANDLED — played, or deliberately silent (sounds off,
    /// out of range, the sender throttled). False means only "this PC cannot play taunts", and
    /// the caller then plays the ordinary chat blip under its own rules, so the line is not
    /// silent. The first taunt on such a PC is still silent: its failure arrives asynchronously,
    /// after this has returned.</para>
    ///
    /// <paramref name="senderUserId"/> drives a PER-SENDER cooldown. A single
    /// global throttle (SoundService's per-category style) would break the point
    /// of the feature: if two players taunt within the window, every client would
    /// play the first and silently drop the second — two people said different
    /// things and you heard one. Per-sender stops a spammer without eating the
    /// back-and-forth.
    /// </summary>
    public static bool Play(int number, string? senderUserId = null)
    {
        // Shares the user's "play sounds" switch — no separate toggle.
        if (!SoundService.Enabled) return true;
        if (number < 1 || number > MaxTaunt) return true;

        var key = string.IsNullOrEmpty(senderUserId) ? "?" : senderUserId!;
        long now = Environment.TickCount64;
        var last = s_lastBySender.GetOrAdd(key, 0L);
        if (last != 0 && now - last < PerSenderThrottleMs) return true;
        s_lastBySender[key] = now;

        // BEFORE EnsureOnDisk: a PC that cannot play them pays no file I/O and builds no player.
        if (System.Threading.Volatile.Read(ref s_playerUnavailable) != 0) return false;

        try
        {
            var path = EnsureOnDisk(number, CurrentLang());
            if (path == null) return true;

            var player = new MediaPlayer();
            lock (s_playing) s_playing.Add(player);

            void Drop(object? s, EventArgs e)
            {
                lock (s_playing) s_playing.Remove(player);
                try { player.Close(); } catch { /* best-effort */ }
            }
            player.MediaEnded += Drop;
            player.MediaFailed += (s, e) =>
            {
                if (IsPlayerUnavailable(e.ErrorException)) MarkUnavailable(e.ErrorException!);
                else DiagnosticLog.Write($"Taunt {number}: playback failed — {e.ErrorException?.Message}");
                Drop(s, e);
            };

            player.Open(new Uri(path, UriKind.Absolute));
            player.Play();
        }
        catch (Exception ex)
        {
            if (IsPlayerUnavailable(ex))
            {
                MarkUnavailable(ex);
                return false;
            }
            DiagnosticLog.Write($"Taunt {number} failed (non-fatal): {ex.Message}");
        }
        return true;
    }

    /// <summary>"es" while the UI is Spanish, else English (the default set).</summary>
    private static string CurrentLang() =>
        string.Equals(Strings.Language, Strings.LangEs, StringComparison.OrdinalIgnoreCase)
            ? "es" : "en";

    /// <summary>
    /// Absolute path to the taunt, extracting it from the embedded resources on
    /// first use.
    ///
    /// The extraction is not a convenience: MediaPlayer cannot open a
    /// <c>pack://</c> URI (unlike Image/BitmapImage), it needs a real file or http
    /// URI — so an embedded resource has to be materialised. Written once per
    /// (language, number) and reused while it is the one this launcher carries.
    /// </summary>
    private static string? EnsureOnDisk(int number, string lang)
    {
        var dir = Path.Combine(AppPaths.DataDir, "taunts", lang);
        var file = Path.Combine(dir, $"{number:D3}.mp3");

        try
        {
            var uri = new Uri($"pack://application:,,,/Assets/Taunts/{lang}/{number:D3}.mp3",
                UriKind.Absolute);
            var info = Application.GetResourceStream(uri);
            if (info == null)
            {
                DiagnosticLog.Write($"Taunt {number} ({lang}): embedded resource not found.");
                return null;
            }

            Directory.CreateDirectory(dir);
            using var src = info.Stream;
            using var carried = new MemoryStream();
            src.CopyTo(carried);
            KeepUpToDate(file, carried.ToArray());
            return file;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Taunt {number} ({lang}): extract failed — {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Writes the file only when it is not the same already. It used to be enough that it was there, so
    /// whoever had heard a taunt kept that recording for ever: when they were all brought to one loudness
    /// (same length, to the byte), nobody would have noticed. The same one is never rewritten, because it
    /// may be playing.
    /// </summary>
    internal static void KeepUpToDate(string file, byte[] carried)
    {
        if (File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(carried)) return;
        File.WriteAllBytes(file, carried);
    }
}
