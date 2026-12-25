using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// "Date and note" (design 155l), from the Organise tab. Once the tournament has started there is only
/// the note: the server refuses a date then, and the window says why.
///
/// <para>It sends what changed and nothing else, and it stays open when that does not go through: the
/// note can be five hundred characters somebody just wrote.</para>
/// </summary>
internal sealed class TournamentWhenDialog : BaseDialog
{
    private readonly DateTime? _startsAt;
    private readonly string? _note;
    private readonly Func<IReadOnlyDictionary<string, object?>, Task<string?>> _save;
    private readonly TextBlock _error = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private bool _busy;

    internal readonly TournamentDateField? When;
    internal readonly TournamentNoteBox Note;

    /// <summary>Something was saved.</summary>
    internal bool Saved { get; private set; }

    /// <param name="save">Sends the changes. Null when they went through, otherwise why not.</param>
    internal TournamentWhenDialog(DateTime? startsAt, string? note, bool canDate, Func<IReadOnlyDictionary<string, object?>, Task<string?>> save)
    {
        _startsAt = startsAt;
        _note = string.IsNullOrWhiteSpace(note) ? null : note.Replace("\r\n", "\n").Trim();
        _save = save;

        var title = Strings.Get(canDate ? "TpWhenTitle" : "TpWhenTitleNote");
        SetBarTitle(title);
        SetHeadline(title);
        SetLead(Strings.Get(canDate ? "TpWhenBody" : "TpWhenBodyStarted"));

        var stack = new StackPanel();
        if (canDate)
        {
            stack.Children.Add(Label("TpWhenLabel"));
            When = new TournamentDateField { Margin = new Thickness(0, 7, 0, 14), Value = startsAt };
            stack.Children.Add(When);
        }
        Note = new TournamentNoteBox(_note, 112) { Margin = new Thickness(0, 7, 0, 0) };
        var head = new DockPanel { LastChildFill = false };
        head.Children.Add(Label("TpNoteLabel"));
        DockPanel.SetDock(Note.Count, Dock.Right);
        head.Children.Add(Note.Count);
        stack.Children.Add(head);
        stack.Children.Add(Note);
        _error.SetResourceReference(TextBlock.FontSizeProperty, "SetRowDescSize");
        _error.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0xBD, 0x76));
        stack.Children.Add(_error);
        Body = stack;

        CancelAction.Content = Strings.Get("BtnCancel");
        PrimaryAction.Content = Strings.Get("TpWhenSave");
        // Enter writes a new line in the note; it must not save from anywhere else either.
        PrimaryAction.IsDefault = false;
    }

    private static TextBlock Label(string key)
    {
        var label = new TextBlock { Text = Strings.Get(key), VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(StyleProperty, "WindowCardLabel");
        return label;
    }

    /// <summary>Only what moved. A null is sent on purpose: it takes the date or the note away.</summary>
    internal IReadOnlyDictionary<string, object?> Changes()
    {
        var changes = new Dictionary<string, object?>();
        if (When != null && When.Value != _startsAt)
            changes["starts_at"] = When.Value is { } at ? TournamentWhen.ToWire(at) : null;
        if (Note.Value != _note) changes["note"] = Note.Value;
        return changes;
    }

    protected override async void OnPrimary()
    {
        if (_busy) return;
        var changes = Changes();
        if (changes.Count == 0)
        {
            Answer(true);
            return;
        }
        _busy = true;
        PrimaryAction.IsEnabled = false;
        _error.Visibility = Visibility.Collapsed;
        try
        {
            if (await _save(changes) is { } refused)
            {
                _error.Text = refused;
                _error.Visibility = Visibility.Visible;
                return;
            }
            Saved = true;
            Answer(true);
        }
        finally
        {
            _busy = false;
            PrimaryAction.IsEnabled = true;
        }
    }
}
