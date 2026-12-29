using System;
using System.Windows;
using System.Windows.Controls;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Children in lines that wrap, and a child marked <see cref="SpringProperty"/> takes what is left
/// on its line: CSS <c>display:flex; flex-wrap:wrap</c> with a <c>flex:1</c> spacer, which
/// <see cref="WrapPanel"/> cannot do and a design uses for its toolbars.
/// </summary>
public sealed class FlexLine : Panel
{
    public static readonly DependencyProperty SpringProperty =
        DependencyProperty.RegisterAttached("Spring", typeof(bool), typeof(FlexLine),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public static bool GetSpring(DependencyObject element) => (bool)element.GetValue(SpringProperty);

    public static void SetSpring(DependencyObject element, bool value) => element.SetValue(SpringProperty, value);

    public double Gap { get; set; } = 12;

    public double LineGap { get; set; } = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        double lineWidth = 0, lineHeight = 0, width = 0, height = 0;
        bool first = true;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (GetSpring(child)) continue;
            var size = child.DesiredSize;
            if (!first && lineWidth + Gap + size.Width > availableSize.Width + .5)
            {
                width = Math.Max(width, lineWidth);
                height += lineHeight + LineGap;
                lineWidth = 0;
                lineHeight = 0;
                first = true;
            }
            lineWidth += (first ? 0 : Gap) + size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
            first = false;
        }
        return new Size(Math.Max(width, lineWidth), height + lineHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        int start = 0;
        var children = InternalChildren;
        while (start < children.Count)
        {
            // One line: as many as fit, then share what is left among its springs.
            double used = 0, lineHeight = 0;
            int springs = 0, visible = 0, end = start;
            for (; end < children.Count; end++)
            {
                var child = children[end];
                if (child.Visibility == Visibility.Collapsed) continue;
                if (GetSpring(child)) { springs++; continue; }
                var w = child.DesiredSize.Width;
                if (visible > 0 && used + Gap + w > finalSize.Width + .5) break;
                used += (visible > 0 ? Gap : 0) + w;
                lineHeight = Math.Max(lineHeight, child.DesiredSize.Height);
                visible++;
            }
            double spare = springs > 0 ? Math.Max(0, finalSize.Width - used) / springs : 0;
            double x = 0;
            bool placed = false;
            for (int i = start; i < end; i++)
            {
                var child = children[i];
                if (child.Visibility == Visibility.Collapsed) continue;
                if (GetSpring(child))
                {
                    child.Arrange(new Rect(x, y, spare, lineHeight));
                    x += spare;
                    continue;
                }
                if (placed) x += Gap;
                var size = child.DesiredSize;
                child.Arrange(new Rect(x, y + (lineHeight - size.Height) / 2, size.Width, size.Height));
                x += size.Width;
                placed = true;
            }
            y += lineHeight + LineGap;
            start = end > start ? end : end + 1;
        }
        return finalSize;
    }
}

/// <summary>
/// One line that never wraps: when it does not fit, the children marked <see cref="ShrinksProperty"/>
/// give way, the widest first, so a long name is cut before a short one beside it.
/// </summary>
public sealed class ShrinkRow : Panel
{
    public static readonly DependencyProperty ShrinksProperty =
        DependencyProperty.RegisterAttached("Shrinks", typeof(bool), typeof(ShrinkRow),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetShrinks(DependencyObject element) => (bool)element.GetValue(ShrinksProperty);

    public static void SetShrinks(DependencyObject element, bool value) => element.SetValue(ShrinksProperty, value);

    public double Gap { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        double fixedWidth = 0, shrinking = 0, height = 0;
        int shown = 0;
        var soft = new System.Collections.Generic.List<UIElement>();
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            shown++;
            if (GetShrinks(child)) { soft.Add(child); shrinking += child.DesiredSize.Width; }
            else fixedWidth += child.DesiredSize.Width;
        }
        fixedWidth += Gap * Math.Max(0, shown - 1);
        if (fixedWidth + shrinking > availableSize.Width + .5)
        {
            // The same ceiling for all of them, and what a narrow one leaves goes to the others.
            double left = Math.Max(0, availableSize.Width - fixedWidth);
            soft.Sort((a, b) => a.DesiredSize.Width.CompareTo(b.DesiredSize.Width));
            for (int i = 0; i < soft.Count; i++)
            {
                double share = Math.Min(soft[i].DesiredSize.Width, left / (soft.Count - i));
                soft[i].Measure(new Size(share, availableSize.Height));
                left -= share;
            }
        }
        double width = Gap * Math.Max(0, shown - 1);
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            width += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
            x += child.DesiredSize.Width + Gap;
        }
        return finalSize;
    }
}

/// <summary>
/// Equal columns, and only the rows that fit WHOLE in the height given, never fewer than one: a list
/// that can be shorter gives way to what is under it instead of pushing it off the card.
/// </summary>
public sealed class WholeRowsPanel : Panel
{
    private int _columns = 3;

    public WholeRowsPanel() => ClipToBounds = true;

    public int Columns
    {
        get => _columns;
        set
        {
            if (_columns == value) return;
            _columns = Math.Max(1, value);
            InvalidateMeasure();
        }
    }

    /// <summary>How many rows are on screen, of the ones there are.</summary>
    internal int RowsShown { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        bool open = double.IsInfinity(availableSize.Width);
        double cell = open ? double.PositiveInfinity : availableSize.Width / _columns;
        double tallest = 0, widest = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(cell, double.PositiveInfinity));
            tallest = Math.Max(tallest, child.DesiredSize.Height);
            widest = Math.Max(widest, child.DesiredSize.Width);
        }
        int rows = (InternalChildren.Count + _columns - 1) / _columns;
        if (rows > 0 && tallest > 0 && !double.IsInfinity(availableSize.Height))
            rows = Math.Clamp((int)Math.Floor((availableSize.Height + .5) / tallest), 1, rows);
        RowsShown = rows;
        return new Size(open ? widest * _columns : availableSize.Width, tallest * rows);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double cell = finalSize.Width / _columns, row = RowsShown > 0 ? finalSize.Height / RowsShown : 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            // The rows that do not fit lie under the edge, where the panel clips.
            FitStackPanel.Reach(InternalChildren[i], i / _columns < RowsShown);
            InternalChildren[i].Arrange(new Rect(i % _columns * cell, i / _columns * row, cell, row));
        }
        return finalSize;
    }
}

/// <summary>
/// CSS <c>grid-template-columns: repeat(auto-fill, minmax(MIN, 1fr))</c>: as many equal columns as
/// fit at <see cref="MinColumn"/>, each row as tall as its tallest cell.
/// </summary>
public sealed class AutoFillPanel : Panel
{
    public double MinColumn { get; set; } = 220;

    public double Gap { get; set; } = 8;

    private int ColumnsFor(double width)
        => double.IsInfinity(width) ? 1 : Math.Max(1, (int)Math.Floor((width + Gap) / (MinColumn + Gap)));

    protected override Size MeasureOverride(Size availableSize)
    {
        int columns = ColumnsFor(availableSize.Width);
        double cell = double.IsInfinity(availableSize.Width) ? MinColumn : (availableSize.Width - Gap * (columns - 1)) / columns;
        double height = 0, row = 0;
        int index = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(cell, double.PositiveInfinity));
            row = Math.Max(row, child.DesiredSize.Height);
            if (++index % columns == 0)
            {
                height += row + Gap;
                row = 0;
            }
        }
        if (index % columns != 0) height += row + Gap;
        return new Size(double.IsInfinity(availableSize.Width) ? cell : availableSize.Width, Math.Max(0, height - Gap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = ColumnsFor(finalSize.Width);
        double cell = (finalSize.Width - Gap * (columns - 1)) / columns;
        double y = 0;
        var children = InternalChildren;
        for (int start = 0; start < children.Count; start += columns)
        {
            double row = 0;
            for (int i = start; i < Math.Min(start + columns, children.Count); i++)
                row = Math.Max(row, children[i].DesiredSize.Height);
            for (int i = start; i < Math.Min(start + columns, children.Count); i++)
                children[i].Arrange(new Rect((i - start) * (cell + Gap), y, cell, row));
            y += row + Gap;
        }
        return finalSize;
    }
}
