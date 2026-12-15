using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Xaml.Behaviors;

namespace Mapper_v1.Helpers;

public class AutoCollapseComboBoxBehavior : Behavior<ComboBox>
{
    private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    private FrameworkElement _popupChild;
    private DateTime? _mouseLeftAt;

    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(1);

    protected override void OnAttached()
    {
        base.OnAttached();
        _timer.Tick += OnTimerTick;
        AssociatedObject.DropDownOpened += OnDropDownOpened;
        AssociatedObject.DropDownClosed += OnDropDownClosed;
    }

    protected override void OnDetaching()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;

        if (AssociatedObject != null)
        {
            AssociatedObject.DropDownOpened -= OnDropDownOpened;
            AssociatedObject.DropDownClosed -= OnDropDownClosed;
        }

        base.OnDetaching();
    }

    private void OnDropDownOpened(object sender, EventArgs e)
    {
        if (_popupChild == null &&
            AssociatedObject.Template?.FindName("PART_Popup", AssociatedObject) is Popup popup)
        {
            _popupChild = popup.Child as FrameworkElement;
        }

        _mouseLeftAt = null;
        _timer.Start();
    }

    private void OnDropDownClosed(object sender, EventArgs e)
    {
        _timer.Stop();
        _mouseLeftAt = null;
    }

    private void OnTimerTick(object sender, EventArgs e)
    {
        if (!AssociatedObject.IsDropDownOpen)
        {
            _timer.Stop();
            return;
        }

        bool isOver = IsMouseInside(AssociatedObject) || IsMouseInside(_popupChild);

        if (isOver)
        {
            _mouseLeftAt = null;
        }
        else if (_mouseLeftAt == null)
        {
            _mouseLeftAt = DateTime.UtcNow;
        }
        else if (DateTime.UtcNow - _mouseLeftAt.Value >= Delay)
        {
            _timer.Stop();
            AssociatedObject.IsDropDownOpen = false;
        }
    }

    private static bool IsMouseInside(FrameworkElement element)
    {
        if (element == null || !element.IsVisible)
        {
            return false;
        }

        var pos = Mouse.GetPosition(element);
        return new Rect(element.RenderSize).Contains(pos);
    }
}