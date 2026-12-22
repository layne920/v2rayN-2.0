using Avalonia.Media;

namespace v2rayN.Desktop.Controls;

/// <summary>
/// 加载中会旋转的图标。用 DispatcherTimer 直接驱动 RotateTransform，
/// 避免依赖样式动画（Avalonia 12 的 RenderTransform 动画未注册动画器，会在运行时抛异常）。
/// </summary>
public class LoadingIcon : PathIcon
{
    // 派生类需要复用 PathIcon 的主题样式（否则没有模板，图标不显示）
    protected override Type StyleKeyOverride => typeof(PathIcon);

    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<LoadingIcon, bool>(nameof(IsLoading));

    private readonly RotateTransform _rotateTransform = new();
    private readonly DispatcherTimer _timer;
    private bool _attached;
    private double _angle;

    public LoadingIcon()
    {
        RenderTransformOrigin = RelativePoint.Center;
        RenderTransform = _rotateTransform;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) =>
        {
            _angle = (_angle + 24) % 360;
            _rotateTransform.Angle = _angle;
        };
    }

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsLoadingProperty)
        {
            UpdateTimer();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateTimer()
    {
        if (IsLoading && _attached)
        {
            _timer.Start();
            return;
        }

        _timer.Stop();
        _angle = 0;
        _rotateTransform.Angle = 0;
    }
}
