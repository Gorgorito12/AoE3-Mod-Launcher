using System;
using System.Collections.Generic;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Where a jump can leave from. Each has its own words on the button that goes back.</summary>
public enum ReturnPage { Rooms, Tournaments, Tournament, Ranking, Matches, Highlights, Stats, Civ, Library, Profile }

/// <summary>A page as it was when a link was followed out of it.</summary>
/// <param name="Name">Whose profile it was; the other pages have none.</param>
/// <param name="Open">Puts that page back: what was filtered, what was open and how far down.</param>
public sealed record ReturnStop(ReturnPage Page, Action Open, string? Name = null);

/// <summary>
/// The way back through the links (design 168 F). Every jump keeps where it left from, up to
/// <see cref="Longest"/>, and going back returns through them in order. A tab starts from nothing, and so does
/// signing out, going into a room and a match that starts: behind any of them there is nothing to return to.
/// </summary>
public sealed class ReturnTrail
{
    public const int Longest = 8;

    private readonly List<ReturnStop> _stops = new();
    private bool _returning;

    /// <summary>The stop the button would go back to changed.</summary>
    public event Action? Changed;

    public int Count => _stops.Count;

    public ReturnStop? Last => _stops.Count == 0 ? null : _stops[^1];

    /// <summary>What the button says, or nothing when there is nowhere to go back to.</summary>
    public string Label => Last is { } stop ? Says(stop) : "";

    public static string Says(ReturnStop stop)
        => stop.Page == ReturnPage.Profile ? stop.Name ?? Strings.Get("ReturnMyProfile") : Strings.Get("Return" + stop.Page);

    /// <summary>A link is about to be followed.</summary>
    public void Leave(ReturnStop from)
    {
        // Putting a page back goes through the same methods a link does.
        if (_returning) return;
        _stops.Add(from);
        if (_stops.Count > Longest) _stops.RemoveAt(0);
        Changed?.Invoke();
    }

    /// <summary>Back to the last page left. False when there is none.</summary>
    public bool Back()
    {
        if (Last is not { } stop) return false;
        _stops.RemoveAt(_stops.Count - 1);
        _returning = true;
        try { stop.Open(); }
        finally { _returning = false; }
        Changed?.Invoke();
        return true;
    }

    public void Forget()
    {
        if (_returning || _stops.Count == 0) return;
        _stops.Clear();
        Changed?.Invoke();
    }
}
