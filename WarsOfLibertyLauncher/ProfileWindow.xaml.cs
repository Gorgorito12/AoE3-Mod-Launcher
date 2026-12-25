using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// A player's profile as a window (design 140).
///
/// <para>Shape and ownership are LobbyWindow's, deliberately: opened with <see cref="Window.Show()"/> from
/// <see cref="Controls.MultiplayerTab"/>, which owns it in a single-instance field, draws the header, the
/// tabs and the section through its own <c>RenderProfileTab</c>, and clears the field on
/// <see cref="Window.Closed"/>. The page is built entirely in that class's code-behind, because it is bound to
/// the session, the standing, the history and the decks.</para>
///
/// <para>This class therefore owns its own title and its size, and nothing else.</para>
/// </summary>
public partial class ProfileWindow : Window
{
    public ProfileWindow()
    {
        InitializeComponent();
        MinWidth = ProfileLayout.MinWidth;
        MinHeight = ProfileLayout.MinHeight;
        var room = Services.ScreenRoom.WorkArea();
        (Width, Height) = ProfileLayout.Opening(room.Width, room.Height);
        ApplyStrings();
        SizeChanged += (_, _) => Resized?.Invoke();
        // The bar stands in the page's own margin: the page is as wide with it as without it, so its
        // coming and going moves nothing (and cannot make itself come and go).
        ProfileScroll.ScrollChanged += (_, _) =>
        {
            double bar = Math.Max(0, ProfileScroll.ActualWidth - ProfileScroll.ViewportWidth);
            if (Math.Abs(ProfileBody.Margin.Right + bar) > .5) ProfileBody.Margin = new Thickness(0, 0, -bar, 0);
        };
    }

    /// <summary>The page owner hears about a resize here: the shape of a section can change.</summary>
    internal event Action? Resized;

    /// <summary>
    /// The window's own static text. Called from the constructor and again from
    /// MultiplayerTab's <c>ApplyStrings</c> while the window is open, which is the
    /// same arrangement <c>ApplyLobbyStaticLabels</c> uses — the window does not
    /// subscribe to <see cref="Strings.LanguageChanged"/> itself, so there is no
    /// handler to leak when it closes.
    ///
    /// <para>The body is not touched here: every string in it is read fresh by
    /// <c>RenderProfileTab</c>, which MultiplayerTab re-runs on a language change.</para>
    /// </summary>
    internal void ApplyStrings()
    {
        // MpSubtabProfile, freed by the subtab this window replaced. "Profile · name" while the
        // window shows another player.
        var title = _subjectName == null
            ? Strings.Get("MpSubtabProfile")
            : Strings.Format("MpProfileOfTitle", _subjectName);
        Title = title;
        TitleBarControl.Title = title;
    }

    private string? _subjectName;

    /// <summary>Whose profile the window shows: null for the viewer's own.</summary>
    internal void SetSubject(string? name)
    {
        _subjectName = string.IsNullOrWhiteSpace(name) ? null : name;
        ApplyStrings();
    }
}
