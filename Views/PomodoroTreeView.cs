namespace ProjectTimer.Views;

public sealed class PomodoroTreeView : GraphicsView, IDrawable
{
    public static readonly BindableProperty ProgressProperty = BindableProperty.Create(
        nameof(Progress), typeof(double), typeof(PomodoroTreeView), 0d,
        propertyChanged: (view, _, _) => ((PomodoroTreeView)view).Invalidate());

    private static readonly Color Bark = Color.FromArgb("#9A6B4E");
    private static readonly Color Ground = Color.FromArgb("#AC977D");
    private static readonly Color LeafGreen = Color.FromArgb("#37835F");
    private static readonly Color LeafLight = Color.FromArgb("#82AF62");
    private static readonly PathF Trunk = CreateTrunk();
    private static readonly PathF Branch = CreateBranch();
    private static readonly PathF Leaf = CreateLeaf();

    // Branches share a curved silhouette. Their origins follow the bend of the trunk.
    private readonly record struct Limb(float X, float Y, float Angle, float Scale, bool Left);
    private static readonly Limb[] Limbs =
    [
        new(98, 108, 15, 1.12f, true),  new(99, 102, 12, 1.13f, false),
        new(100, 87, 30, 1.02f, true),  new(101, 80, 26, 1.04f, false),
        new(103, 68, 44, .80f, true),   new(103, 61, 42, .77f, false),
        new(103, 54, 70, .60f, true)
    ];

    public PomodoroTreeView() => Drawable = this;

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var scale = Math.Min(dirtyRect.Width / 200, dirtyRect.Height / 160);
        if (scale <= 0)
            return;

        var thirds = (float)Progress * 3;
        var trunkGrowth = Math.Clamp(thirds, 0, 1);
        var branchGrowth = Math.Clamp(thirds - 1, 0, 1);
        var leafGrowth = Math.Clamp(thirds - 2, 0, 1);

        canvas.SaveState();
        canvas.Translate(dirtyRect.Center.X - 100 * scale, dirtyRect.Center.Y - 80 * scale);
        canvas.Scale(scale, scale);
        canvas.FillColor = Ground;
        canvas.FillEllipse(76, 146, 48, 4);
        canvas.FillColor = Bark;
        canvas.FillEllipse(96, 144, 6, 4);

        if (trunkGrowth > 0)
        {
            canvas.SaveState();
            canvas.Translate(99, 148);
            canvas.Scale(.4f + .6f * trunkGrowth, trunkGrowth);
            canvas.FillPath(Trunk);
            canvas.RestoreState();
        }

        if (branchGrowth > 0)
        {
            foreach (var limb in Limbs)
            {
                canvas.SaveState();
                canvas.Translate(limb.X, limb.Y);
                var size = limb.Scale * branchGrowth;
                canvas.Scale(limb.Left ? -size : size, size);
                canvas.Rotate(-limb.Angle);
                canvas.FillColor = Bark;
                canvas.FillPath(Branch);

                if (leafGrowth > 0)
                {
                    DrawLeaf(canvas, 14, 0, -72, leafGrowth, LeafLight);
                    DrawLeaf(canvas, 22, -1, 32, leafGrowth, LeafGreen);
                    DrawLeaf(canvas, 30, -3, -78, leafGrowth, LeafGreen);
                    DrawLeaf(canvas, 39, -7, 18, leafGrowth, LeafLight);
                    DrawLeaf(canvas, 46, -11, -66, leafGrowth, LeafLight);
                    DrawLeaf(canvas, 50, -13, -20, leafGrowth, LeafGreen);
                }
                canvas.RestoreState();
            }
        }
        canvas.RestoreState();
    }

    private static void DrawLeaf(ICanvas canvas, float x, float y, float angle, float growth, Color color)
    {
        canvas.SaveState();
        canvas.Translate(x, y);
        canvas.Rotate(angle);
        canvas.Scale(growth, growth);
        canvas.FillColor = color;
        canvas.FillPath(Leaf);
        canvas.RestoreState();
    }

    private static PathF CreateTrunk()
    {
        var path = new PathF();
        path.MoveTo(-10, 0);
        path.CurveTo(-1, -6, -6, -29, -4, -45);
        path.CurveTo(-3, -61, 3, -77, 4, -95);
        path.CurveTo(8, -82, 2, -60, 2, -44);
        path.CurveTo(2, -23, 3, -5, 10, 0);
        path.Close();
        return path;
    }

    private static PathF CreateBranch()
    {
        var path = new PathF();
        path.MoveTo(0, 2.5f);
        path.QuadTo(25, 6, 50, -13);
        path.QuadTo(25, 2, 0, -2.5f);
        path.Close();
        return path;
    }

    private static PathF CreateLeaf()
    {
        var path = new PathF();
        path.MoveTo(0, 0);
        path.CurveTo(3, -6, 11, -7, 17, -2);
        path.CurveTo(13, 4, 5, 6, 0, 0);
        path.Close();
        return path;
    }
}
