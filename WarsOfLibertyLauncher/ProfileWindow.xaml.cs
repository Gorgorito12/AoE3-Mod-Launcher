using System.Windows;
using WarsOfLibertyLauncher.Controls;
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
        ProfileScroll.ScrollChanged += (_, _) => ProfileTopButton.Visibility =
            PageScroll.ShowsTop(ProfileScroll.VerticalOffset, ProfileScroll.ViewportHeight) ? Visibility.Visible : Visibility.Collapsed;
        ProfileTopButton.Click += (_, _) => ProfileScroll.ScrollToTop();
        Controls.ReturnKeys.Attach(this, () => { BackAsked?.Invoke(); return true; });
    }

    /// <summary>Alt + ←, or the mouse's back button: the profile this one was opened from.</summary>
    internal event Action? BackAsked;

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
        ProfileTopButton.ToolTip = TooltipHelper.Wrap(Strings.Get("MpMatchesBackToTop"));
        System.Windows.Automation.AutomationProperties.SetName(ProfileTopButton, Strings.Get("MpMatchesBackToTop"));
    }

    private string? _subjectName;

    /// <summary>Whose profile the window shows: null for the viewer's own.</summary>
    internal void SetSubject(string? name)
    {
        _subjectName = string.IsNullOrWhiteSpace(name) ? null : name;
        ApplyStrings();
    }
}
