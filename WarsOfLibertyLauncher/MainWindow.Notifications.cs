using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher;

/// <summary>The bell's panel (designs 70a and 120): open it, place it under the bell, filter it,
/// and act on one row.</summary>
public partial class MainWindow
{
    private int _newRoomCount;

    /// <summary>Sample notices from <c>--preview-dialog=bell:…</c>; null in ordinary use.</summary>
    private List<NotificationItem>? _bellPreview;

    private IEnumerable<NotificationItem> BellPanelItems => _bellPreview ?? (IEnumerable<NotificationItem>)_notifications.Items;

    private void InitializeNotificationPanel()
    {
        NotificationPanelView.IconFor = item =>
        {
            // The launcher's own notices wear the launcher's icon, as a mod's wear the mod's.
            if (NotificationView.WearsTheLaunchersIcon(item))
                return TryLoadTileImage("pack://application:,,,/AppIcon.png");
            if (!NotificationView.IsAboutAMod(item.Kind)) return null;
            var profile = ModRegistry.Find(item.ModId);
            return profile == null ? null : TryLoadTileImage(profile.ResolveIconSource());
        };
        NotificationPanelView.Opened += (_, item) =>
        {
            if (_bellPreview != null) SetNotificationPanelOpen(false);
            else OpenNotification(item);
        };
        NotificationPanelView.ActionPressed += (_, item) =>
        {
            if (_bellPreview != null) SetNotificationPanelOpen(false);
            else RunNotificationAction(item);
        };
        NotificationPanelView.Dismissed += (_, item) =>
        {
            if (_bellPreview != null)
            {
                _bellPreview.Remove(item);
                NotificationPanelView.Show(_bellPreview);
            }
            else _notifications.Remove(item);
        };
        NotificationPanelView.MarkAllReadRequested += (_, _) =>
        {
            if (_bellPreview != null)
            {
                foreach (var item in _bellPreview) item.Read = true;
                NotificationPanelView.Show(_bellPreview);
            }
            else _notifications.MarkAllRead();
        };
        NotificationPanelView.ClearReadRequested += (_, _) =>
        {
            if (_bellPreview != null)
            {
                _bellPreview.RemoveAll(i => i.Read);
                NotificationPanelView.Show(_bellPreview);
            }
            else _notifications.ClearRead();
        };
        NotificationPanelView.ChooseRequested += (_, _) =>
        {
            SetNotificationPanelOpen(false);
            LauncherSettingsButton_Click(this, new RoutedEventArgs());
        };
        Deactivated += (_, _) => SetNotificationPanelOpen(false);
    }

    private void SetNotificationPanelOpen(bool open)
    {
        bool was = NotificationHost.Visibility == Visibility.Visible;
        if (!open) _bellPreview = null;
        NotificationHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        RefreshNotificationBadge();

        // Only while it is open: the bell moves when the update pill appears or the window is
        // resized, and the panel has to follow it.
        if (open && !was) NotificationHost.LayoutUpdated += NotificationHost_LayoutUpdated;
        else if (!open && was) NotificationHost.LayoutUpdated -= NotificationHost_LayoutUpdated;
        if (open) PlaceNotificationPanel();
    }

    private void NotificationHost_LayoutUpdated(object? sender, EventArgs e) => PlaceNotificationPanel();

    /// <summary>
    /// The panel hangs from the bell (design 120): its right edge is the bell's, measured in the
    /// window, and it may grow to twelve from the bottom. Writes only when a value changed — this
    /// runs on every layout pass while the panel is open, and none of what it writes can move the
    /// bell, so it settles in one pass.
    /// </summary>
    private void PlaceNotificationPanel()
    {
        if (NotificationHost.Visibility != Visibility.Visible) return;
        double width = NotificationHost.ActualWidth, height = NotificationHost.ActualHeight;
        if (width <= 0 || height <= 0 || !NotificationBellButton.IsVisible) return;

        double bellLeft, bellRight;
        try
        {
            var toHost = NotificationBellButton.TransformToVisual(NotificationHost);
            bellLeft = toHost.Transform(new Point(0, 0)).X;
            bellRight = toHost.Transform(new Point(NotificationBellButton.ActualWidth, 0)).X;
        }
        catch (InvalidOperationException)
        {
            return; // Not in one tree yet: the next layout pass asks again.
        }

        double right = NotificationPlacement.RightMargin(width, bellRight);
        var margin = new Thickness(0, NotificationPlacement.Drop, right, 0);
        if (NotificationPanelView.Margin != margin) NotificationPanelView.Margin = margin;

        double most = NotificationPlacement.MaxHeight(height);
        if (Math.Abs(NotificationPanelView.MaxHeight - most) > .5) NotificationPanelView.MaxHeight = most;

        double caretRight = NotificationPlacement.CaretRightMargin(width, bellLeft, bellRight);
        var caretMargin = new Thickness(0, NotificationPlacement.Drop - NotificationPlacement.CaretHeight, caretRight, 0);
        if (NotificationCaret.Margin != caretMargin) NotificationCaret.Margin = caretMargin;
        var caret = NotificationPlacement.CaretFits(right, caretRight) ? Visibility.Visible : Visibility.Hidden;
        if (NotificationCaret.Visibility != caret) NotificationCaret.Visibility = caret;
    }

    private void NotificationVeil_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => SetNotificationPanelOpen(false);

    private void OpenNotification(NotificationItem item)
    {
        SetNotificationPanelOpen(false);
        _notifications.MarkRead(item);
        NavigateToNotification(item);
    }

    /// <summary>The row's button does what the launcher itself would: Update and Play press the
    /// mod's primary button once that mod is the displayed one.</summary>
    private void RunNotificationAction(NotificationItem item)
    {
        OpenNotification(item);
        var profile = ModRegistry.Find(item.ModId);
        if (profile == null) return;
        switch (NotificationView.ActionOf(item.Kind))
        {
            case NotificationAction.Update:
            case NotificationAction.Play:
                WithLibraryMod(profile, () => PlayButton_Click(this, new RoutedEventArgs()));
                break;
        }
    }

    /// <summary>
    /// <c>--preview-dialog=bell:b|c|d</c>: the sheet's three panels (two launcher notices, eight
    /// mixed, none) with nothing written to the notification history. Its buttons only act on the
    /// samples.
    /// </summary>
    private void PreviewBell(string variant)
    {
        bool en = Strings.Language == Strings.LangEn;
        var now = DateTime.UtcNow;
        var yesterday = DateTime.Now.Date.AddDays(-1).AddHours(21).AddMinutes(36).ToUniversalTime();
        NotificationItem Sample(NotificationKind kind, string mod, NoticeText title, NoticeText body, DateTime at, bool read = false, string? target = null)
        {
            var item = new NotificationItem { Kind = kind, ModId = mod, CreatedAtUtc = at, Read = read, TargetId = target, IsPreview = true };
            item.Write(title, body);
            return item;
        }

        var news = Sample(NotificationKind.Announcement, "",
            en ? "v1.1.0: a new Library, quick match and a redrawn multiplayer" : "v1.1.0: Biblioteca nueva, partida rápida y multijugador redibujado",
            en ? "The Library and the Workshop are now one tab, built around each mod's cover. Quick match finds you a 1v1 rival from the Rooms page."
               : "La Biblioteca y el Workshop son ahora una sola pestaña, armada alrededor de la portada de cada mod. La partida rápida te busca rival 1v1 desde Salas.",
            yesterday);
        var launcher = Sample(NotificationKind.LauncherUpdate, "",
            NoticeText.Of("NotifLauncherUpdateTitle"), NoticeText.Of("NotifLauncherUpdateBody", "v1.1.0"), yesterday);

        // Longer than a notice shows at first.
        var longNews = Sample(NotificationKind.Announcement, "", "v1.2.0",
            en ? "Achievements add up across your mods · Which medals need a recording · A page of its own for every medal, with its painting · The bell says what has just arrived · Rooms tell players from observers · Test versions of the mods, for whoever wants them · Friends always have something to do"
               : "Los logros suman entre tus mods · Qué medallas necesitan grabación · Una página propia para cada medalla, con su pintura · La campana dice qué acaba de llegar · Las salas distinguen a jugadores de observadores · Versiones de prueba de los mods, para quien las quiera · Con los amigos siempre hay algo que hacer",
            now.AddHours(-3));

        var items = new List<NotificationItem>();
        switch (variant.ToLowerInvariant())
        {
            case "d":
                break;
            case "c":
                items.Add(Sample(NotificationKind.UpdateAvailable, "wol",
                    NoticeText.Of("NotifUpdateAvailableTitle"), NoticeText.Of("NotifUpdateAvailableBody", "Wars of Liberty", "1.2.0f"),
                    now.AddMinutes(-12)));
                items.Add(Sample(NotificationKind.Connectivity, "",
                    NoticeText.Of("NotifOfflineTitle"), NoticeText.Of("NotifOfflineBody"), now.AddHours(-1), read: true, target: "offline"));
                items.Add(Sample(NotificationKind.ModPatchPublished, "knights-and-barbarians-remastered",
                    NoticeText.Of("NotifModPatchTitle"), NoticeText.Of("NotifModPatchBody", "Knights and Barbarians-Remastered", "1.3.6c.2+"),
                    now.AddHours(-2)));
                items.Add(longNews);
                items.Add(news);
                items.Add(launcher);
                items.Add(Sample(NotificationKind.NewTranslation, "wol",
                    NoticeText.Of("NotifNewTranslationTitle"), NoticeText.Of("NotifNewTranslationBody", "Wars of Liberty", "Español"),
                    yesterday.AddHours(-3), read: true));
                items.Add(Sample(NotificationKind.NewMod, "hundred-days",
                    NoticeText.Of("NotifNewModTitle"), NoticeText.Of("NotifNewModBody", "Hundred Days"),
                    now.AddDays(-3), read: true));
                items.Add(Sample(NotificationKind.UpdateFinished, "wol",
                    NoticeText.Of("NotifUpdateFinishedTitle"), NoticeText.Of("NotifUpdateFinishedBody", "Wars of Liberty", "1.2.0e"),
                    now.AddDays(-4), read: true));
                items.Add(Sample(NotificationKind.Installed, "improvement-mod",
                    NoticeText.Of("NotifInstalledTitle"), NoticeText.Of("NotifInstalledBody", "Improvement Mod", "1.4"),
                    now.AddDays(-5), read: true));
                break;
            default:
                items.Add(news);
                items.Add(launcher);
                break;
        }
        _bellPreview = items;
        // Straight to the host: SetNotificationPanelOpen(false) is what forgets the samples.
        if (NotificationHost.Visibility == Visibility.Visible) NotificationPanelView.Show(items);
        else SetNotificationPanelOpen(true);
    }
}
