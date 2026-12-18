using System.ComponentModel;
using ProjectTimer.ViewModels;

namespace ProjectTimer.Views;

public sealed class PomodoroForestGroupView : GraphicsView, IDrawable
{
    public static readonly BindableProperty GroupProperty = BindableProperty.Create(
        nameof(Group), typeof(PomodoroForestGroup), typeof(PomodoroForestGroupView), null,
        propertyChanged: (view, oldValue, newValue) =>
            ((PomodoroForestGroupView)view).OnGroupChanged((PomodoroForestGroup?)oldValue, (PomodoroForestGroup?)newValue));

    public PomodoroForestGroupView() => Drawable = this;

    public PomodoroForestGroup? Group
    {
        get => (PomodoroForestGroup?)GetValue(GroupProperty);
        set => SetValue(GroupProperty, value);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Group is null)
        {
            return;
        }

        for (var index = 0; index < Group.Trees.Count; index++)
        {
            var tree = Group.Trees[index];
            PomodoroTreeView.DrawTree(canvas, new RectF((index % 4) * 30, (index / 4) * 38, 100, 96), tree.Progress, tree.Species);
        }
    }

    private void OnGroupChanged(PomodoroForestGroup? oldGroup, PomodoroForestGroup? newGroup)
    {
        if (oldGroup is not null)
        {
            foreach (var tree in oldGroup.Trees)
                tree.PropertyChanged -= OnTreeChanged;
        }
        if (newGroup is not null)
        {
            foreach (var tree in newGroup.Trees)
                tree.PropertyChanged += OnTreeChanged;
        }
        Invalidate();
    }

    private void OnTreeChanged(object? sender, PropertyChangedEventArgs args) => Invalidate();
}
