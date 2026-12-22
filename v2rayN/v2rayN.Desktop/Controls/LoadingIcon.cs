using Avalonia.Media;

namespace v2rayN.Desktop.Controls;

/// <summary>
/// 加载中切换成转圈图标并旋转的图标控件；非加载状态显示原来的 Data。
/// 用 DispatcherTimer 直接驱动 RotateTransform，避免依赖样式动画
/// （Avalonia 12 的 RenderTransform 动画未注册动画器，会在运行时抛异常）。
/// </summary>
public class LoadingIcon : PathIcon
{
    // 派生类需要复用 PathIcon 的主题样式（否则没有模板，图标不显示）
    protected override Type StyleKeyOverride => typeof(PathIcon);

    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<LoadingIcon, bool>(nameof(IsLoading));

    /// <summary>加载中显示的转圈图标（四分之三圆环）</summary>
    private static readonly Geometry SpinnerGeometry =
        StreamGeometry.Parse("M 22,12 A 10,10 0 1 1 12,2 L 12,5 A 7,7 0 1 0 19,12 Z");

    private readonly RotateTransform _rotateTransform = new();
    private readonly DispatcherTimer _timer;
    private Geometry? _normalData;
    private bool _swappingData;
    private bool _attached;
    private double _angle;

    public LoadingIcon()
    {
        RenderTransformOrigin = RelativePoint.Center;
        RenderTransform = _rotateTransform;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _timer.Tick += (_, _) =>
        {
            _angle = (_angle + 12) % 360;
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
            UpdateData();
            UpdateTimer();
        }
        else if (change.Property == DataProperty && !_swappingData)
        {
            var data = change.NewValue as Geometry;
            if (IsLoading)
            {
                // 加载中外部改了 Data：记为正常图标，界面继续显示转圈
                _normalData = data;
                SetSpinnerData();
            }
            else
            {
                _normalData = data;
            }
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

    private void UpdateData()
    {
        if (IsLoading)
        {
            if (!ReferenceEquals(Data, SpinnerGeometry))
            {
                _normalData = Data;
            }
            SetSpinnerData();
        }
        else if (ReferenceEquals(Data, SpinnerGeometry))
        {
            _swappingData = true;
            SetCurrentValue(DataProperty, _normalData);
            _swappingData = false;
        }
    }

    private void SetSpinnerData()
    {
        _swappingData = true;
        SetCurrentValue(DataProperty, SpinnerGeometry);
        _swappingData = false;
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
