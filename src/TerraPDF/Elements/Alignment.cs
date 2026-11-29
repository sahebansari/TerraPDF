using TerraPDF.Helpers;

namespace TerraPDF.Elements;

internal enum HorizontalAlignment { Left, Center, Right }
internal enum VerticalAlignment   { Top,  Middle, Bottom }

/// <summary>Positions its child within the available bounds according to the specified alignment.</summary>
internal sealed class Alignment : Element
{
    /// <summary>Explicit horizontal alignment, or <see langword="null"/> when this decorator only sets the vertical axis.</summary>
    internal HorizontalAlignment? Horizontal { get; set; }

    /// <summary>Explicit vertical alignment, or <see langword="null"/> when this decorator only sets the horizontal axis.</summary>
    internal VerticalAlignment? Vertical { get; set; }

    /// <summary>The inner container slot - attach child content here.</summary>
    internal Container Inner { get; } = new();

    /// <summary>
    /// Folds directly nested <see cref="Alignment"/> decorators (e.g. <c>AlignRight().AlignMiddle()</c>)
    /// into one effective alignment. The outermost decorator wins on a conflicting axis;
    /// the returned container holds the real content.
    /// </summary>
    private (HorizontalAlignment H, VerticalAlignment V, Container Content) Resolve()
    {
        var h = Horizontal;
        var v = Vertical;
        var content = Inner;
        while (content.Child is Alignment nested)
        {
            h ??= nested.Horizontal;
            v ??= nested.Vertical;
            content = nested.Inner;
        }
        return (h ?? HorizontalAlignment.Left, v ?? VerticalAlignment.Top, content);
    }

    // -- Measure ---------------------------------------------------

    internal override ElementSize Measure(double w, double h, TextStyle? defaultStyle = null,
        int totalPagesHint = DefaultTotalPagesHint)
    {
        // Report the child's natural content width so that Row auto-sized slots
        // receive the correct intrinsic size.  Parents that need the full available
        // width (Column, Row relative items) always supply their own width at draw
        // time via ctx.Width, so alignment offsets remain correct.
        var childSize = Resolve().Content.Measure(w, h, defaultStyle, totalPagesHint);
        return new ElementSize(childSize.Width, childSize.Height);
    }

    // -- Draw ------------------------------------------------------

    internal override void Draw(DrawingContext ctx)
    {
        var (horizontal, vertical, content) = Resolve();
        var childSize = content.Measure(ctx.Width, ctx.Height, ctx.DefaultTextStyle, ctx.TotalPages);

        double x = horizontal switch
        {
            HorizontalAlignment.Center => ctx.X + (ctx.Width  - childSize.Width)  / 2,
            HorizontalAlignment.Right  => ctx.X +  ctx.Width  - childSize.Width,
            _                          => ctx.X,
        };

        double y = vertical switch
        {
            VerticalAlignment.Middle => ctx.Y + (ctx.Height - childSize.Height) / 2,
            VerticalAlignment.Bottom => ctx.Y +  ctx.Height - childSize.Height,
            _                        => ctx.Y,
        };

        // Shift the draw origin to the aligned position and give the child exactly
        // its measured width, so text-level alignment inside the child has the right boundary.
        content.Draw(ctx.At(x, y, childSize.Width, childSize.Height));
    }

    internal override Element? PassthroughChild => Inner;
}
