using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The date and the note of a tournament (design 155): how a day reads, what the calendar lets
/// through, what is sent, and the four places that show them.
/// </summary>
[Collection("wpf-and-language")]
public class TournamentWhenTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 10, 40, 0);
    private static readonly DateTime Due = new(2027, 1, 9, 20, 0, 0);

    private static void In(string language, Action body)
    {
        var previous = Strings.Language;
        Strings.SetLanguage(language);
        try { body(); }
        finally { Strings.SetLanguage(previous); }
    }

    private static void OnSta(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            DialogXamlTests.EnsureResources();
            In("es", body);
        });
        Assert.Null(error);
    }

    internal static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T hit) yield return hit;
            foreach (var below in Under<T>(child)) yield return below;
        }
    }

    internal static Button Named(DependencyObject root, string id) => Under<Button>(root).Single(b => AutomationProperties.GetAutomationId(b) == id);

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // ---------------------------------------------------------------- the words

    [Fact]
    public void ADayIsWrittenAsTheDesignSays()
    {
        In("es", () =>
        {
            Assert.Equal("sáb 9 ene, 20:00", TournamentWhen.DayHour(Due));
            Assert.Equal("sáb 9 ene 2027, 20:00", TournamentWhen.DayYearHour(Due));
            Assert.Equal("Sábado 9 de enero, 20:00 · en 16 días", TournamentWhen.FactLine(Due, Now));
            Assert.Equal("enero 2027", TournamentWhen.MonthYear(Due));
            Assert.Equal("Empieza el sábado 9 de enero a las 20:00, en tu hora. Lo empieza su organizador.", TournamentWhen.Tip(Due, Now));
        });
        In("en", () =>
        {
            Assert.Equal("Sat Jan 9, 20:00", TournamentWhen.DayHour(Due));
            Assert.Equal("Saturday, January 9, 20:00 · in 16 days", TournamentWhen.FactLine(Due, Now));
        });
    }

    [Theory]
    [InlineData("2026-12-24T10:39", "ya pasó")]
    [InlineData("2026-12-24T10:41", "hoy")]
    [InlineData("2026-12-25T00:10", "mañana")]
    [InlineData("2026-12-26T23:59", "en 2 días")]
    public void HowFarAwayItIsCountsDaysOfTheCalendar(string at, string said)
        => In("es", () => Assert.Equal(said, TournamentWhen.Relative(DateTime.Parse(at, CultureInfo.InvariantCulture), Now)));

    /// <summary>The server keeps an instant: what is sent comes back as the same hour on this clock.</summary>
    [Fact]
    public void WhatIsSentComesBackAsTheSameHour()
    {
        var wire = TournamentWhen.ToWire(Due);
        Assert.EndsWith("Z", wire);
        Assert.Equal(Due, TournamentWhen.Local(wire.Replace("T", " ").TrimEnd('Z')));
        Assert.Null(TournamentWhen.Local(null));
        Assert.Null(TournamentWhen.Local("soon"));
    }

    // ---------------------------------------------------------------- the calendar

    [Fact]
    public void AMonthIsWholeWeeksFromMonday()
    {
        var cells = TournamentWhen.Month(new DateTime(2027, 1, 1), Due, Now);
        Assert.Equal(35, cells.Count);
        Assert.Equal(DayOfWeek.Monday, cells[0].Day.DayOfWeek);
        Assert.Equal(new DateTime(2026, 12, 28), cells[0].Day);
        Assert.Equal(4, cells.Count(c => c.Outside));
        Assert.Equal(new DateTime(2027, 1, 9), Assert.Single(cells, c => c.Picked).Day);
        var december = TournamentWhen.Month(new DateTime(2026, 12, 1), null, Now);
        Assert.Equal(24, Assert.Single(december, c => c.Today).Day.Day);
        Assert.All(december, c => Assert.Equal(c.Day < Now.Date, c.Closed));
    }

    /// <summary>The server refuses a date more than 366 days ahead: the calendar cannot offer it.</summary>
    [Fact]
    public void NoDayTheServerWouldRefuseCanBeReached()
    {
        var last = Now.Date.AddDays(TournamentWhen.MaxDaysAhead - 1);
        Assert.False(TournamentWhen.IsClosed(last, Now));
        Assert.True(TournamentWhen.IsClosed(last.AddDays(1), Now));
        var late = last.AddHours(23.5);
        Assert.Equal(late, TournamentWhen.Step(late, TournamentWhen.StepMinutes, Now));
        Assert.True(late <= Now.AddDays(TournamentWhen.MaxDaysAhead));
    }

    [Fact]
    public void ADayKeepsTheHourAndTheHourMayCrossTheDay()
    {
        Assert.Equal(new DateTime(2027, 2, 3, 20, 0, 0), TournamentWhen.PickDay(new DateTime(2027, 2, 3), null));
        Assert.Equal(new DateTime(2027, 2, 3, 18, 30, 0), TournamentWhen.PickDay(new DateTime(2027, 2, 3), new DateTime(2027, 1, 1, 18, 30, 0)));
        Assert.Equal(new DateTime(2027, 1, 10, 0, 0, 0), TournamentWhen.Step(new DateTime(2027, 1, 9, 23, 30, 0), 30, Now));
        Assert.Equal(new DateTime(2026, 12, 24, 20, 30, 0), TournamentWhen.Step(null, 30, Now));
    }

    // ---------------------------------------------------------------- the fields

    private static string Texts(DependencyObject root) => string.Join("|", Under<TextBlock>(root).Select(t => t.Text));

    [Fact]
    public void TheDateFieldSaysTheDayAndHowFarItIs() => OnSta(() =>
    {
        var field = new TournamentDateField { Now = () => Now, Value = null };
        Assert.Equal("Sin fecha|Poner", Texts(field));
        field.Value = Due;
        Assert.Equal("sáb 9 ene 2027, 20:00|en 16 días", Texts(field));
        field.Value = Now.AddDays(-2);
        Assert.EndsWith("ya pasó", Texts(field));
    });

    /// <summary>Its calendar, pressed: a day keeps the hour, the arrows only turn the page, and
    /// "Remove date" leaves none.</summary>
    [Fact]
    public void TheCalendarPicksWhatIsPressed() => OnSta(() =>
    {
        var field = new TournamentDateField { Now = () => Now, Value = Due };
        int said = 0;
        field.Changed += () => said++;
        bool closed = false;
        var card = (FrameworkElement)typeof(TournamentDateField).GetMethod("BuildCard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(field, new object[] { (Action)(() => closed = true) })!;
        Click(Named(card, "TournamentWhenNextMonth"));
        Assert.Equal(0, said);
        Assert.Equal(Due, field.Value);
        Click(Named(card, "TournamentDay:2027-02-03"));
        Assert.Equal(new DateTime(2027, 2, 3, 20, 0, 0), field.Value);
        Click(Named(card, "TournamentWhenLater"));
        Assert.Equal(new DateTime(2027, 2, 3, 20, 30, 0), field.Value);
        Assert.Equal(2, said);
        Assert.False(closed);
        Click(Named(card, "TournamentWhenClear"));
        Assert.Null(field.Value);
        Assert.True(closed);
        Assert.Equal("Sin fecha|Poner", Texts(field));
    });

    [Fact]
    public void ADayGoneByCannotBePressed() => OnSta(() =>
    {
        var field = new TournamentDateField { Now = () => Now };
        var card = (FrameworkElement)typeof(TournamentDateField).GetMethod("BuildCard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(field, new object[] { (Action)(() => { }) })!;
        Assert.False(Named(card, "TournamentDay:2026-12-23").IsEnabled);
        Assert.True(Named(card, "TournamentDay:2026-12-24").IsEnabled);
    });

    [Fact]
    public void ANoteIsShownOnOneLineAndKeptInSeveral() => OnSta(() =>
    {
        var field = new TournamentNoteField();
        field.Set("Mapas ESOC.\n  La final,\tel domingo.");
        Assert.Equal("Mapas ESOC. La final, el domingo.", Texts(field));
        var box = new TournamentNoteBox("uno\r\ndos", 100);
        Assert.Equal("uno\ndos", box.Value);
        Assert.Equal("7 / 500", box.Count.Text);
        Assert.Equal(TournamentWhen.NoteMax, box.Box.MaxLength);
        box.Box.Text = "  \r\n ";
        Assert.Null(box.Value);
    });

    // ---------------------------------------------------------------- "Date and note"

    private static readonly Func<IReadOnlyDictionary<string, object?>, Task<string?>> Refuses = _ => Task.FromResult<string?>("no");

    [Fact]
    public void OnlyWhatChangedIsSent_AndANullTakesItAway() => OnSta(() =>
    {
        var dialog = new TournamentWhenDialog(Due, "Mapas ESOC", canDate: true, Refuses);
        Assert.Empty(dialog.Changes());
        dialog.Note.Box.Text = "Otra";
        Assert.Equal(new[] { "note" }, dialog.Changes().Keys);
        dialog.When!.Value = null;
        dialog.Note.Box.Text = "";
        var changes = dialog.Changes();
        Assert.Equal(2, changes.Count);
        Assert.All(changes.Values, Assert.Null);
        // The client leaves nulls out of what it sends, and here a null IS the change.
        var options = (JsonSerializerOptions)typeof(LobbyApiClient).GetField("_jsonOptions", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(new LobbyApiClient("https://example.invalid/"))!;
        Assert.Equal("{\"starts_at\":null,\"note\":null}", JsonSerializer.Serialize(changes, changes.GetType(), options));
        dialog.Close();
    });

    [Fact]
    public void OnceItHasStartedThereIsOnlyTheNote() => OnSta(() =>
    {
        var dialog = new TournamentWhenDialog(Due, null, canDate: false, Refuses);
        Assert.Null(dialog.When);
        dialog.Note.Box.Text = "Semifinales el domingo";
        Assert.Equal(new[] { "note" }, dialog.Changes().Keys);
        dialog.Close();
    });

    // ---------------------------------------------------------------- where they show

    [Theory]
    [InlineData("draft", true, true)]
    [InlineData("registration", true, true)]
    [InlineData("ready", true, true)]
    [InlineData("running", true, true)]
    [InlineData("finished", true, false)]
    [InlineData("cancelled", true, false)]
    [InlineData("abandoned", true, false)]
    [InlineData("registration", false, false)]
    public void OrganiseOffersThemUntilItIsOver_AndOnlyWithAServerThatKeepsThem(string status, bool supported, bool offered)
        => Assert.Equal(offered, MultiplayerTab.CanEditNote(new TournamentDetail { Status = status }, supported));

    [Fact]
    public void AnOlderServerIsNotOfferedAFieldItWouldDrop() => OnSta(() =>
    {
        var older = new CreateTournamentDialog();
        Assert.Equal(Visibility.Collapsed, older.WhenCard.Visibility);
        older.Close();
        var newer = new CreateTournamentDialog(scheduleSupported: true);
        Assert.Equal(Visibility.Visible, newer.WhenCard.Visibility);
        Assert.Null(newer.StartsAt);
        Assert.Null(newer.Note);
        newer.WhenField.Value = Due;
        newer.NoteField.Set("Hola");
        Assert.Equal((Due, "Hola"), (newer.StartsAt!.Value, newer.Note));
        newer.Close();
    });

    private static TournamentDetail Cup(string status) => new()
    {
        Id = "t", Name = "Copa", Format = "1v1", TeamSource = "solo", EntryMode = "open", Status = status, Capacity = 8, RosterSize = 1,
        StartsAt = DateTime.UtcNow.AddDays(16).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Note = " Mapas ESOC. ", Entrants = new(),
    };

    [Fact]
    public void EnteringShowsTheDayFirstAndTheNoteLast() => In("es", () =>
    {
        var facts = EnrollView.Facts(Cup("registration"), "me", EnrollMode.Solo);
        Assert.Equal(("EnFactWhen", "EnFactNote"), (facts[0].LabelKey, facts[^1].LabelKey));
        Assert.EndsWith("· en 16 días", facts[0].Text);
        Assert.Equal("Mapas ESOC.", facts[^1].Text);
        // A tournament under way has no day ahead of it.
        Assert.DoesNotContain(EnrollView.Facts(Cup("running"), "me", EnrollMode.Enrolled), f => f.LabelKey == "EnFactWhen");
        var bare = Cup("registration");
        bare.StartsAt = bare.Note = null;
        Assert.DoesNotContain(EnrollView.Facts(bare, "me", EnrollMode.Solo), f => f.LabelKey is "EnFactWhen" or "EnFactNote");
    });
}
