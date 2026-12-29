using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using static WarsOfLibertyLauncher.Controls.AppToast;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One floating notice on screen (design 142b, docs/design/design_avisos_launcher; the reply is 141k's).
/// 344 wide, radius 11, solid <c>#12213A</c> with the tone's glow from the top-left corner and a 1-px
/// white rim. One row (<see cref="ToastRow"/>): a 38-px tile, a title of one line and a body of two,
/// the button and the ✕; a 2-px time bar along the bottom.
///
/// <para>The tile says who or what before a word is read: the person's photo with their badge, else
/// the mod's icon with the pictogram on it, the team's shield, the medal, or the pictogram alone.</para>
///
/// <para><b>Nothing over the text carries an Effect.</b> The shadow and the important notice's halo
/// are siblings UNDER the card, clipped to everything but its rounded rectangle: an Effect on an
/// ancestor of the text would cost every glyph ClearType.</para>
/// </summary>
internal sealed class ToastCard
{
    private const double TileGap = 12;

    /// <summary>The badge on the edge of a photo. Not the share it has in the lists
    /// (<see cref="RankBadgeArt.WidthOn"/>): that took the text's room, and the button fell to a line of its own.</summary>
    private const double PersonBadgeWidth = 19;

    /// <summary>How long the card stays, at least, after it changed to say something.</summary>
    private static readonly TimeSpan ReadAgain = TimeSpan.FromSeconds(4);

    private readonly Action _close;
    private readonly StackPanel _stack;
    private readonly ToastRow _row;
    private readonly ToastTitle _title;
    private readonly TextBlock _body;
    private readonly StackPanel _actions;
    private ToastOptions _opts;

    private FrameworkElement? _field;
    private TextBox? _entry;
    private Button? _send;
    private TextBlock? _refused;
    private bool _sending;

    internal ToastCard(ToastOptions opts, Action close, bool desktop)
    {
        _opts = opts;
        _close = close;
        var toneKey = ToneKey(opts.Tone);
        var tone = ((SolidColorBrush)Res(toneKey)).Color;
        var toneText = Res(toneKey + "Text");

        Shell = new Grid
        {
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Width = CardWidth,
            Tag = this,
        };
        Shell.Children.Add(Under(tone, opts.Important));

        var card = new Border
        {
            CornerRadius = new CornerRadius(CardRadius),
            BorderThickness = new Thickness(1),
            BorderBrush = opts.Important ? Alpha(tone, .6) : opts.Medal != null ? Alpha(tone, .45) : Res("ToastRim"),
            Background = opts.Medal != null ? MedalBackground() : Res("ToastBg"),
            ClipToBounds = true,
        };
        Shell.Children.Add(card);
        if (opts.OnOpen != null)
        {
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) =>
            {
                // A click beside the field, while writing, is not a wish to leave it.
                if (_field != null || _sending || _opts.OnOpen is not { } open) return;
                _close();
                Run(open);
            };
        }

        const double inner = CardRadius - 1;
        var layers = new Grid();
        // Clipped to the inner rounded rectangle: the time bar runs along the bottom edge and must
        // follow the corners, which ClipToBounds (a plain rectangle) does not.
        layers.SizeChanged += (_, e) => layers.Clip = new RectangleGeometry(
            new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), inner, inner);
        card.Child = layers;
        if (opts.Medal == null)
            layers.Children.Add(new Border { CornerRadius = new CornerRadius(inner), Background = Glow(tone), IsHitTestVisible = false });

        // 11 / 7 / 12 / 12 from the card's outer edge, whose rim takes one of each.
        _stack = new StackPanel { Margin = new Thickness(11, 10, 6, 11) };
        layers.Children.Add(_stack);
        // On the desktop a notice with neither a face nor a mod's icon says whose it is.
        if (desktop && opts.Person == null && ModIcon(opts) == null) _stack.Children.Add(OwnerLine());

        FrameworkElement? kicker = null;
        if (opts.Medal != null && !string.IsNullOrWhiteSpace(opts.Subtitle))
        {
            var label = new TextBlock
            {
                Text = opts.Subtitle.ToUpper(Strings.Culture),
                FontWeight = FontWeights.Bold,
                Foreground = toneText,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 1),
            };
            label.SetResourceReference(TextBlock.FontSizeProperty, "ToastKickerSize");
            kicker = label;
        }
        _title = new ToastTitle(opts.Title, opts.Person?.Name ?? opts.Crest?.Team ?? opts.Named, opts.Person?.Friend == true ? MultiplayerTab.BuildFriendMark() : null);
        _body = Body();
        SetBody(opts.Body, opts.BodyLead);
        _actions = new StackPanel { Orientation = Orientation.Horizontal };
        _row = new ToastRow(RankedFace.GapAfter(opts.Person?.Badge, PersonBadgeWidth, TileGap), Tile(opts, tone, toneText), kicker, _title, _body, _actions, CloseButton());
        _stack.Children.Add(_row);
        ShowActions();

        // The time bar: only on a card that closes by itself; it starts full and empties to the left.
        if (opts.AutoDismissMs > 0)
        {
            Bar = new Border
            {
                Height = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(tone),
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = new ScaleTransform(1, 1),
                IsHitTestVisible = false,
                Tag = ToastBarTag,
            };
            layers.Children.Add(Bar);
        }
    }

    internal Grid Shell { get; }

    internal Border? Bar { get; }

    internal string? Key => _opts.Key;

    internal bool Closing { get; set; }

    internal ToastCountdown? Countdown { get; set; }

    /// <summary>A reply is being written, or something is being sent.</summary>
    internal bool Busy => _field != null || _sending;

    internal ToastRow Row => _row;

    /// <summary>The same notice has something newer to say (<see cref="ToastOptions.Key"/>). What is
    /// being written stays as it is.</summary>
    internal void Update(ToastOptions opts)
    {
        _opts = opts;
        _title.Set(opts.Title);
        SetBody(opts.Body, opts.BodyLead);
        if (!Busy) ShowActions();
        Countdown?.Restart();
    }

    // ------------------------------------------------------------------- the texts

    private static TextBlock Body()
    {
        // 12.5 / 17, two lines at most. The cap leaves half a line of slack: a fixed line height only
        // fits whole lines, and a cap of exactly two lost the second to rounding at 125 %.
        var size = (double)Application.Current.FindResource("ToastBodySize");
        var line = Math.Round(size * 1.36, 1);
        return new TextBlock
        {
            Foreground = Res("ToastBody"),
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = line,
            MaxHeight = line * (ToastRow.BodyLines + .5),
            FontSize = size,
        };
    }

    private void SetBody(string? text, string? lead = null)
    {
        _body.Text = text ?? "";
        if (!string.IsNullOrEmpty(lead) && text?.StartsWith(lead, StringComparison.Ordinal) == true)
        {
            _body.Inlines.Clear();
            _body.Inlines.Add(new Run(lead) { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            _body.Inlines.Add(new Run(text[lead.Length..]));
        }
        _body.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        _row?.InvalidateMeasure();
    }

    // ------------------------------------------------------------------- the buttons

    private void ShowActions()
    {
        _actions.Children.Clear();
        _actions.IsEnabled = true;
        if (_opts.Reply != null)
        {
            var reply = MakeButton(Strings.Get("ToastDoReply"), ToastButton.Solid);
            if (_opts.Person is { } person) AutomationProperties.SetName(reply, Strings.Format("ToastReplyTo", person.Name));
            reply.Click += (_, _) => OpenField();
            _actions.Children.Add(reply);
        }
        foreach (var (action, kind) in ButtonOrder(_opts.Actions))
        {
            var button = MakeButton(action.Label, kind);
            button.Click += (_, _) =>
            {
                if (action.Settle is { } settle) { _ = SettleAsync(settle); return; }
                if (!action.KeepOpen) _close();
                Run(action.OnClick);
                if (action.KeepOpen && !string.IsNullOrEmpty(action.DoneLabel)) button.Content = action.DoneLabel;
            };
            _actions.Children.Add(button);
        }
        for (var i = 1; i < _actions.Children.Count; i++)
            ((FrameworkElement)_actions.Children[i]).Margin = new Thickness(7, 0, 0, 0);
        _actions.Visibility = _actions.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _row.InvalidateMeasure();
    }

    private static Button MakeButton(string label, ToastButton kind)
    {
        var button = new Button { Content = label, Style = StyleOf("ToastButton" + kind), Tag = kind };
        AutomationProperties.SetAutomationId(button, "ToastAction:" + label);
        return button;
    }

    private static void Run(Action act)
    {
        try { act(); }
        catch (Exception ex) { DiagnosticLog.Write($"AppToast action failed: {ex.Message}"); }
    }

    /// <summary>The press is answered on the card (<see cref="ToastAction.Settle"/>).</summary>
    private async Task SettleAsync(Func<Task<ToastAnswer>> settle)
    {
        if (_sending) return;
        _sending = true;
        _actions.IsEnabled = false;
        Countdown?.Hold(ToastHold.Sending);
        ToastAnswer answer;
        try { answer = await settle(); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"AppToast: the answer failed: {ex.Message}");
            answer = new ToastAnswer(false, Body: Strings.Get("DmActionFailed"));
        }
        _sending = false;
        _actions.IsEnabled = true;
        if (answer.Done)
        {
            _actions.Children.Clear();
            _actions.Visibility = Visibility.Collapsed;
            if (answer.Title != null) _title.Set(answer.Title);
        }
        SetBody(answer.Body);
        Countdown?.AtLeast(ReadAgain);
        Countdown?.Release(ToastHold.Sending);
    }

    // ------------------------------------------------------------------- the reply (141k)

    /// <summary>Opens the field under the row. The desktop card is brought to the front only here, by
    /// the player's own click: a notice never takes the keyboard by itself.</summary>
    private void OpenField()
    {
        if (_field != null || _opts.Reply == null) return;
        Countdown?.Hold(ToastHold.Writing);
        _actions.Visibility = Visibility.Collapsed;
        _field = BuildField();
        _stack.Children.Add(_field);
        _row.InvalidateMeasure();
        var entry = _entry!;
        Window.GetWindow(Shell)?.Activate();
        Shell.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(entry));
    }

    private void CloseField()
    {
        if (_field != null) _stack.Children.Remove(_field);
        (_field, _entry, _send, _refused) = (null, null, null, null);
        Countdown?.Release(ToastHold.Writing);
    }

    private FrameworkElement BuildField()
    {
        var name = _opts.Person?.Name ?? "";
        _entry = new TextBox { Style = StyleOf("DialogBareText"), MaxLength = MessagesView.MaxBody, Foreground = Res("ToastFieldInk") };
        _entry.SetResourceReference(Control.FontSizeProperty, "ToastFieldSize");
        AutomationProperties.SetName(_entry, Strings.Format("ToastMessageTo", name));
        AutomationProperties.SetAutomationId(_entry, "ToastReplyText");
        var hint = new TextBlock
        {
            Text = Strings.Format("ToastWriteTo", name),
            Foreground = Res("ToastToneNeutral"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        hint.SetResourceReference(TextBlock.FontSizeProperty, "ToastFieldSize");
        _send = new Button
        {
            Style = StyleOf("ToastSendButton"),
            ToolTip = TooltipHelper.Wrap(Strings.Get("DmSend")),
            Margin = new Thickness(8, 0, 0, 0),
            IsEnabled = false,
        };
        AutomationProperties.SetName(_send, Strings.Get("DmSend"));
        AutomationProperties.SetAutomationId(_send, "ToastReplySend");
        _send.Click += (_, _) => _ = SendAsync();
        _entry.TextChanged += (_, _) =>
        {
            if (_entry == null) return;
            hint.Visibility = _entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_refused != null) _refused.Visibility = Visibility.Collapsed;
            RefreshSend();
        };
        _entry.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; _ = SendAsync(); }
            else if (e.Key == System.Windows.Input.Key.Escape && !_sending)
            {
                e.Handled = true;
                CloseField();
                ShowActions();
            }
        };

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(_entry);
        line.Children.Add(hint);
        Grid.SetColumn(_send, 1);
        line.Children.Add(_send);
        var box = new Border
        {
            Height = 34,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Res("ToastFieldRim"),
            Background = Res("ToastFieldBg"),
            Padding = new Thickness(10, 0, 3, 0),
            Child = line,
            Cursor = Cursors.IBeam,
        };
        box.IsKeyboardFocusWithinChanged += (_, _) =>
            box.BorderBrush = Res(box.IsKeyboardFocusWithin ? "MpAction" : "ToastFieldRim");
        _refused = new TextBlock
        {
            Foreground = Res("ToastToneWarnText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        _refused.SetResourceReference(TextBlock.FontSizeProperty, "ToastContextSize");
        var block = new StackPanel { Margin = new Thickness(0, 10, 5, 0) };
        block.Children.Add(box);
        block.Children.Add(_refused);
        return block;
    }

    private void RefreshSend()
    {
        if (_send != null) _send.IsEnabled = !_sending && !string.IsNullOrWhiteSpace(_entry?.Text);
    }

    /// <summary>Sends what is written. It went: the card says "You: ..." and that it was sent. It did
    /// not: the reason stands under the field, and the words stay in it.</summary>
    internal async Task SendAsync()
    {
        if (_sending || _entry is not { } entry || _opts.Reply is not { } reply) return;
        var text = entry.Text.Trim();
        if (text.Length == 0) return;
        _sending = true;
        entry.IsReadOnly = true;
        RefreshSend();
        Countdown?.Hold(ToastHold.Sending);
        string? refused;
        try { refused = await reply.Send(text); }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"AppToast: the reply failed: {ex.Message}");
            refused = Strings.Get("DmErrFailed");
        }
        _sending = false;
        entry.IsReadOnly = false;
        if (refused != null)
        {
            RefreshSend();
            if (_refused != null)
            {
                _refused.Text = refused;
                _refused.Visibility = Visibility.Visible;
            }
            Countdown?.Release(ToastHold.Sending);
            Keyboard.Focus(entry);
            return;
        }
        CloseField();
        SetBody(Strings.Format("DmYouSaid", text));
        _actions.Children.Clear();
        _actions.Children.Add(Sent());
        _actions.Visibility = Visibility.Visible;
        Countdown?.AtLeast(ReadAgain);
        Countdown?.Release(ToastHold.Sending);
    }

    private static FrameworkElement Sent()
    {
        var ink = Res("ToastToneOkText");
        var said = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Tag = "ToastSent" };
        said.Children.Add(Pictogram(ToastIcon.Check, 13, 2.2, ink));
        var text = new TextBlock
        {
            Text = Strings.Get("ToastSent"),
            FontWeight = FontWeights.SemiBold,
            Foreground = ink,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        text.SetResourceReference(TextBlock.FontSizeProperty, "ToastButtonSize");
        said.Children.Add(text);
        return said;
    }

    // ------------------------------------------------------------------- the drawing

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);

    private static SolidColorBrush Alpha(Color c, double a)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(a * 255), c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    /// <summary>The shadow, and an important notice's halo, everywhere but behind the card.</summary>
    private Grid Under(Color tone, bool important)
    {
        // CSS "0 12px 26px -16px" and "0 0 24px -5px": the shape pulled in by the last number, then blurred.
        static Border Cast(double pulledIn, Color color, double depth, double blur, double opacity) => new()
        {
            Margin = new Thickness(pulledIn),
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(CardRadius),
            CacheMode = new BitmapCache(),
            Effect = new DropShadowEffect { Color = color, ShadowDepth = depth, Direction = 270, BlurRadius = blur, Opacity = opacity },
        };
        var under = new Grid { IsHitTestVisible = false };
        under.Children.Add(Cast(16, Colors.Black, 12, 26, .8));
        if (important) under.Children.Add(Cast(5, tone, 0, 24, .65));
        Shell.SizeChanged += (_, e) =>
        {
            var outside = new RectangleGeometry(new Rect(-80, -80, e.NewSize.Width + 160, e.NewSize.Height + 160));
            var inside = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), CardRadius, CardRadius);
            under.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outside, inside);
        };
        return under;
    }

    /// <summary>CSS "radial-gradient(230px 110px at 0 0, tone .17, transparent 72%)".</summary>
    private static Brush Glow(Color tone)
    {
        var glow = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(0, 0),
            GradientOrigin = new Point(0, 0),
            RadiusX = 230,
            RadiusY = 110,
        };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(.17 * 255), tone.R, tone.G, tone.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, tone.R, tone.G, tone.B), .72));
        glow.Freeze();
        return glow;
    }

    /// <summary>An achievement: warm gold fading into the card's navy, "100deg, ... 62%".</summary>
    private static Brush MedalBackground()
    {
        var gold = new LinearGradientBrush { StartPoint = new Point(0, .12), EndPoint = new Point(1, .88) };
        gold.GradientStops.Add(new GradientStop(Color.FromRgb(0x40, 0x31, 0x13), 0));
        gold.GradientStops.Add(new GradientStop(((SolidColorBrush)Res("ToastBg")).Color, .62));
        gold.Freeze();
        return gold;
    }

    /// <summary>"AoE3 Mod Launcher" with its icon.</summary>
    private static FrameworkElement OwnerLine()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
        var icon = new Image
        {
            Source = new System.Windows.Media.Imaging.BitmapImage(
                new Uri("pack://application:,,,/Aoe3ModLauncher;component/AppIcon.png")),
            Width = 13,
            Height = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        line.Children.Add(icon);
        var name = new TextBlock { Text = "AoE3 Mod Launcher", Foreground = Res("ToastContext"), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(TextBlock.FontSizeProperty, "ToastOwnerSize");
        line.Children.Add(name);
        return line;
    }

    private Button CloseButton()
    {
        var button = new Button
        {
            Style = StyleOf("ToastCloseButton"),
            Tag = ToastCloseTag,
            ToolTip = TooltipHelper.Wrap(Strings.Get("DlgClose")),
        };
        AutomationProperties.SetName(button, Strings.Get("DlgClose"));
        AutomationProperties.SetAutomationId(button, "ToastClose");
        button.Click += (_, _) => _close();
        return button;
    }

    private static Brush? ModIcon(ToastOptions opts)
        => string.IsNullOrWhiteSpace(opts.ModId) ? null : ModIconConverter.Resolve(opts.ModId);

    private static FrameworkElement Tile(ToastOptions opts, Color tone, Brush toneText)
    {
        if (opts.Medal is { } medal)
        {
            // The slot is a little taller than the medal, so the card breathes over and under it.
            var coin = Medal.Build(medal, MedalTileSize);
            coin.HorizontalAlignment = HorizontalAlignment.Center;
            coin.VerticalAlignment = VerticalAlignment.Center;
            var slot = new Grid { Width = TileSize, Height = Medal.BoxOf(MedalTileSize).Height + 4, Tag = "ToastTile" };
            slot.Children.Add(coin);
            return slot;
        }

        var tile = new Grid { Width = TileSize, Height = TileSize, Tag = "ToastTile" };
        if (opts.Person is { } person)
        {
            var face = RankedFace.Build(MultiplayerTab.BuildAvatarDisc(person.Name, person.AvatarUrl, TileSize, letterSize: 16), TileSize,
                person.Badge is { } worn ? RankBadge.BuildFor(worn, PersonBadgeWidth, "toast-" + (person.Id ?? person.Name), animated: false, halo: true) : null,
                PersonBadgeWidth);
            face.Tag = "ToastTile";
            return face;
        }
        if (opts.Crest is { } crest)
        {
            tile.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(TileRadius),
                Background = crest.Fill ?? Res("ToastCrestBg"),
                Child = new TextBlock
                {
                    Text = crest.Initials,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
            return tile;
        }
        if (ModIcon(opts) is { } icon)
        {
            tile.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(TileRadius),
                Background = icon,
                BorderBrush = Res("ToastModTileRim"),
                BorderThickness = new Thickness(1),
                Tag = "ToastModIcon",
            });
            tile.Children.Add(new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(tone),
                BorderBrush = Res("ToastBadgeRing"),
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -4, -4),
                Child = Pictogram(opts.Icon, 11, 2.8, Res("ToastBadgeInk")),
                Tag = "ToastBadge",
            });
            return tile;
        }
        var neutral = opts.Tone == ToastTone.Neutral;
        tile.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(TileRadius),
            Background = neutral ? Res("ToastNeutralTileBg") : Alpha(tone, .16),
            BorderBrush = neutral ? Res("ToastNeutralTileRim") : Alpha(tone, .45),
            BorderThickness = new Thickness(1),
            Child = Pictogram(opts.Icon, 20, 1.7, toneText),
        });
        return tile;
    }
}
