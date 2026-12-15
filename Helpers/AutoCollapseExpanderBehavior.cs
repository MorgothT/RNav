using System;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Xaml.Behaviors;

namespace Mapper_v1.Helpers;

public class AutoCollapseExpanderBehavior : Behavior<Expander>
{
    private readonly DispatcherTimer _timer = new DispatcherTimer();

    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(1);

    protected override void OnAttached()
    {
        base.OnAttached();
        _timer.Interval = Delay;
        _timer.Tick += OnTimerTick;

        AssociatedObject.MouseLeave += OnMouseLeave;
        AssociatedObject.MouseEnter += OnMouseEnter;
    }

    protected override void OnDetaching()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;

        if (AssociatedObject != null)
        {
            AssociatedObject.MouseLeave -= OnMouseLeave;
            AssociatedObject.MouseEnter -= OnMouseEnter;
        }

        base.OnDetaching();
    }

    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (AssociatedObject.IsExpanded)
        {
            _timer.Interval = Delay;
            _timer.Start();
        }
    }

    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        _timer.Stop();
    }

    private void OnTimerTick(object sender, EventArgs e)
    {
        _timer.Stop();
        AssociatedObject.IsExpanded = false;
    }
}
