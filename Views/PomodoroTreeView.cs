using ProjectTimer.Models;

namespace ProjectTimer.Views;

public sealed class PomodoroTreeView : GraphicsView, IDrawable
{
    public static readonly BindableProperty ProgressProperty = BindableProperty.Create(
        nameof(Progress), typeof(double), typeof(PomodoroTreeView), 0d,
        propertyChanged: (view, _, _) => ((PomodoroTreeView)view).Invalidate());

    public static readonly BindableProperty SpeciesProperty = BindableProperty.Create(
        nameof(Species), typeof(PomodoroTreeSpecies), typeof(PomodoroTreeView), PomodoroTreeSpecies.Deciduous,
        propertyChanged: (view, _, _) => ((PomodoroTreeView)view).Invalidate());

    private static readonly Color Bark = Color.FromArgb("#9A6B4E");
    private static readonly Color Ground = Color.FromArgb("#AC977D");
    private static readonly Color LeafGreen = Color.FromArgb("#37835F");
    private static readonly Color LeafLight = Color.FromArgb("#82AF62");
    private static readonly Color FirGreen = Color.FromArgb("#286B55");
    private static readonly Color FirLight = Color.FromArgb("#438B68");
    private static readonly Color BlossomPink = Color.FromArgb("#D9829B");
    private static readonly Color BlossomLight = Color.FromArgb("#F4BEC9");
    private static readonly Color ChristmasLight = Color.FromArgb("#72A966");
    private static readonly Color ChristmasDark = Color.FromArgb("#245F47");
    private static readonly Color ChristmasSnow = Color.FromArgb("#43816F");
    private static readonly Color Snow = Color.FromArgb("#EDF6F4");
    private static readonly Color Gold = Color.FromArgb("#F2BE4A");
    private static readonly Color Red = Color.FromArgb("#C7464C");
    private static readonly Color Blue = Color.FromArgb("#6DAAC0");
    private static readonly PathF Trunk = CreateTrunk();
    private static readonly PathF Branch = CreateBranch();
    private static readonly PathF Leaf = CreateLeaf();
    private static readonly PathF FirFoliage = CreateFirFoliage();
    private static readonly PathF ChristmasCrown = CreateChristmasCrown();
    private static readonly PathF ChristmasSnowCap = CreateChristmasSnow();
    private static readonly PathF ChristmasStar = CreateChristmasStar();

    private readonly record struct Ornament(float X, float Y, Color Color);
    private static readonly Ornament[] Ornaments =
    [
        new(99, 55, Gold), new(91, 67, Red), new(108, 72, Gold),
        new(96, 82, Blue), new(115, 91, Red), new(83, 91, Gold),
        new(104, 100, Red), new(75, 110, Blue), new(123, 108, Gold),
        new(91, 117, Red), new(112, 121, Blue), new(100, 129, Gold)
    ];

    // Branches share a curved silhouette. Their origins follow the bend of the trunk.
    private readonly record struct Limb(float X, float Y, float Angle, float Scale, bool Left);
    private static readonly Limb[] Limbs =
    [
        new(98, 108, 15, 1.12f, true),  new(99, 102, 12, 1.13f, false),
        new(100, 87, 30, 1.02f, true),  new(101, 80, 26, 1.04f, false),
        new(103, 68, 44, .80f, true),   new(103, 61, 42, .77f, false),
        new(103, 54, 70, .60f, true)
    ];
    private static readonly Limb[] FirLimbs =
    [
        new(98, 115, 3, 1.05f, true),  new(99, 115, 3, 1.05f, false),
        new(99, 99, 5, .90f, true),    new(100, 99, 5, .90f, false),
        new(100, 83, 8, .72f, true),   new(101, 83, 8, .72f, false),
        new(102, 67, 12, .51f, true),  new(102, 67, 12, .51f, false),
        new(103, 55, 25, .31f, true),  new(103, 55, 25, .31f, false)
    ];
    private static readonly Limb[] BlossomLimbs =
    [
        new(98, 108, 8, 1.15f, true),  new(99, 103, 9, 1.15f, false),
        new(100, 88, 25, 1.05f, true), new(101, 82, 21, 1.06f, false),
        new(103, 70, 38, .82f, true),  new(103, 64, 34, .82f, false),
        new(103, 54, 68, .68f, true)
    ];

    public PomodoroTreeView() => Drawable = this;

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public PomodoroTreeSpecies Species
    {
        get => (PomodoroTreeSpecies)GetValue(SpeciesProperty);
        set => SetValue(SpeciesProperty, value);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect) => DrawTree(canvas, dirtyRect, Progress, Species);

    public static void DrawTree(ICanvas canvas, RectF dirtyRect, double progress, PomodoroTreeSpecies species)
    {
        var scale = Math.Min(dirtyRect.Width / 200, dirtyRect.Height / 160);
        if (scale <= 0)
            return;

        var thirds = (float)progress * 3;
        var trunkGrowth = Math.Clamp(thirds, 0, 1);
        var branchGrowth = Math.Clamp(thirds - 1, 0, 1);
        var leafGrowth = Math.Clamp(thirds - 2, 0, 1);

        canvas.SaveState();
        canvas.Translate(dirtyRect.Center.X - 100 * scale, dirtyRect.Center.Y - 80 * scale);
        canvas.Scale(scale, scale);

        if (species is PomodoroTreeSpecies.ChristmasLight or PomodoroTreeSpecies.ChristmasDark or PomodoroTreeSpecies.ChristmasSnow)
        {
            DrawChristmasTree(canvas, progress, species);
            canvas.RestoreState();
            return;
        }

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
            var limbs = species switch
            {
                PomodoroTreeSpecies.Fir => FirLimbs,
                PomodoroTreeSpecies.Blossom => BlossomLimbs,
                _ => Limbs
            };
            foreach (var limb in limbs)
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
                    if (species == PomodoroTreeSpecies.Fir)
                    {
                        canvas.SaveState();
                        canvas.Scale(leafGrowth, leafGrowth);
                        canvas.FillColor = limb.Left ? FirGreen : FirLight;
                        canvas.FillPath(FirFoliage);
                        canvas.RestoreState();
                    }
                    else if (species == PomodoroTreeSpecies.Blossom)
                    {
                        DrawBlossom(canvas, 25, -5, leafGrowth, BlossomPink);
                        DrawBlossom(canvas, 38, -9, leafGrowth, BlossomLight);
                        DrawBlossom(canvas, 49, -13, leafGrowth, BlossomPink);
                        DrawBlossom(canvas, 44, -19, leafGrowth, BlossomLight);
                    }
                    else
                    {
                        DrawLeaf(canvas, 14, 0, -72, leafGrowth, LeafLight);
                        DrawLeaf(canvas, 22, -1, 32, leafGrowth, LeafGreen);
                        DrawLeaf(canvas, 30, -3, -78, leafGrowth, LeafGreen);
                        DrawLeaf(canvas, 39, -7, 18, leafGrowth, LeafLight);
                        DrawLeaf(canvas, 46, -11, -66, leafGrowth, LeafLight);
                        DrawLeaf(canvas, 50, -13, -20, leafGrowth, LeafGreen);
                    }
                }
                canvas.RestoreState();
            }
        }
        canvas.RestoreState();
    }

    private static void DrawChristmasTree(ICanvas canvas, double progress, PomodoroTreeSpecies species)
    {
        canvas.FillColor = Ground;
        canvas.FillEllipse(66, 146, 68, 4);
        canvas.FillColor = Bark;
        canvas.FillRoundedRectangle(94, 123, 12, 25, 2);
        canvas.FillColor = species switch
        {
            PomodoroTreeSpecies.ChristmasLight => ChristmasLight,
            PomodoroTreeSpecies.ChristmasDark => ChristmasDark,
            _ => ChristmasSnow
        };
        canvas.FillPath(ChristmasCrown);

        if (species == PomodoroTreeSpecies.ChristmasSnow)
        {
            canvas.FillColor = Snow;
            canvas.FillPath(ChristmasSnowCap);
        }

        var decorationProgress = Math.Clamp((float)progress / .75f, 0, 1);
        for (var index = 0; index < Ornaments.Length; index++)
        {
            var ornament = Ornaments[index];
            var growth = Math.Clamp(decorationProgress * Ornaments.Length - index, 0, 1);
            var radius = 3.5f * growth;
            canvas.FillColor = ornament.Color;
            canvas.FillEllipse(ornament.X - radius, ornament.Y - radius, radius * 2, radius * 2);
        }

        var starGrowth = Math.Clamp((decorationProgress - .85f) / .15f, 0, 1);
        if (starGrowth > 0)
        {
            canvas.SaveState();
            canvas.Translate(100, 37);
            canvas.Scale(starGrowth, starGrowth);
            canvas.FillColor = Gold;
            canvas.FillPath(ChristmasStar);
            canvas.RestoreState();
        }

        var giftProgress = Math.Clamp(((float)progress - .75f) / .25f, 0, 1);
        DrawGift(canvas, 75, 147, 19, 14, Math.Clamp(giftProgress * 2, 0, 1), Red);
        DrawGift(canvas, 105, 149, 21, 17, Math.Clamp(giftProgress * 2 - 1, 0, 1), Blue);
    }

    private static void DrawGift(ICanvas canvas, float x, float bottom, float width, float height, float growth, Color color)
    {
        if (growth <= 0)
            return;

        canvas.SaveState();
        canvas.Translate(x + width / 2, bottom);
        canvas.Scale(growth, growth);
        canvas.FillColor = color;
        canvas.FillRoundedRectangle(-width / 2, -height, width, height, 2);
        canvas.FillColor = Gold;
        canvas.FillRectangle(-1.5f, -height, 3, height);
        canvas.FillRectangle(-width / 2, -height * .65f, width, 2);
        canvas.FillEllipse(-5, -height - 4, 5, 4);
        canvas.FillEllipse(0, -height - 4, 5, 4);
        canvas.RestoreState();
    }

    private static void DrawBlossom(ICanvas canvas, float x, float y, float growth, Color color)
    {
        canvas.FillColor = color;
        var radius = 7 * growth;
        canvas.FillEllipse(x - radius, y - radius, radius * 2, radius * 2);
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

    private static PathF CreateFirFoliage()
    {
        var path = new PathF();
        path.MoveTo(0, 0);
        path.LineTo(14, -8);
        path.LineTo(11, -2);
        path.LineTo(29, -13);
        path.LineTo(25, -6);
        path.LineTo(50, -15);
        path.LineTo(37, -2);
        path.LineTo(40, -2);
        path.LineTo(26, 6);
        path.LineTo(29, 6);
        path.LineTo(12, 10);
        path.LineTo(15, 11);
        path.Close();
        return path;
    }

    private static PathF CreateChristmasCrown()
    {
        var path = new PathF();
        path.MoveTo(100, 40);
        path.LineTo(78, 76);
        path.LineTo(85, 75);
        path.LineTo(68, 102);
        path.LineTo(78, 100);
        path.LineTo(57, 134);
        path.QuadTo(78, 139, 100, 134);
        path.QuadTo(122, 139, 143, 134);
        path.LineTo(122, 100);
        path.LineTo(132, 102);
        path.LineTo(115, 75);
        path.LineTo(122, 76);
        path.Close();
        return path;
    }

    private static PathF CreateChristmasSnow()
    {
        var path = new PathF();
        path.MoveTo(100, 40);
        path.LineTo(91, 55);
        path.QuadTo(96, 53, 100, 56);
        path.QuadTo(104, 53, 109, 55);
        path.Close();
        path.MoveTo(83, 69);
        path.QuadTo(91, 65, 98, 68);
        path.QuadTo(106, 65, 117, 69);
        path.LineTo(122, 76);
        path.QuadTo(112, 78, 103, 74);
        path.QuadTo(93, 79, 78, 76);
        path.Close();
        path.MoveTo(72, 95);
        path.QuadTo(84, 91, 96, 95);
        path.QuadTo(110, 91, 128, 95);
        path.LineTo(132, 102);
        path.QuadTo(119, 105, 107, 101);
        path.QuadTo(91, 106, 68, 102);
        path.Close();
        path.MoveTo(61, 128);
        path.QuadTo(77, 124, 94, 128);
        path.QuadTo(114, 124, 139, 128);
        path.LineTo(143, 134);
        path.QuadTo(122, 139, 102, 134);
        path.QuadTo(81, 140, 57, 134);
        path.Close();
        return path;
    }

    private static PathF CreateChristmasStar()
    {
        var path = new PathF();
        path.MoveTo(0, -8);
        path.LineTo(2, -3);
        path.LineTo(8, -3);
        path.LineTo(4, 1);
        path.LineTo(5, 7);
        path.LineTo(0, 4);
        path.LineTo(-5, 7);
        path.LineTo(-4, 1);
        path.LineTo(-8, -3);
        path.LineTo(-2, -3);
        path.Close();
        return path;
    }
}
