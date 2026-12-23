using Avalonia.Controls.Notifications;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using DialogHostAvalonia;
using v2rayN.Desktop.Base;
using v2rayN.Desktop.Common;
using v2rayN.Desktop.Manager;

namespace v2rayN.Desktop.Views;

public partial class MainWindow
{    private void BtnHeaderSetting_Click(object? sender, RoutedEventArgs e)
    {
        _sideMenuAnchor = sender as Control;
        ShowMenuAt(menuSetting, PlacementMode.BottomEdgeAlignedRight);
    }

    /// <summary>顶栏纸飞机按钮：弹出原「帮助」菜单</summary>
    private void BtnHeaderHelp_Click(object? sender, RoutedEventArgs e)
    {
        _sideMenuAnchor = sender as Control;
        ShowMenuAt(menuHelp, PlacementMode.BottomEdgeAlignedRight);
    }

    /// <summary>左栏「订阅分组」小标题右侧的 ⋯：弹出订阅分组菜单</summary>
    /// <summary>左侧栏「配置项」按钮：展开原配置项菜单</summary>
    public void OpenConfigMenu(Control? anchor = null)
    {
        _sideMenuAnchor = anchor;
        ShowMenuAt(menuServers);
    }

    /// <summary>左侧栏「设置」按钮：展开原设置菜单</summary>
    public void OpenSettingMenu(Control? anchor = null)
    {
        _sideMenuAnchor = anchor;
        ShowMenuAt(menuSetting);
    }

    /// <summary>左栏「配置项」按钮：弹出原配置项菜单（向右展开）</summary>
    private void BtnRailConfig_Click(object? sender, RoutedEventArgs e)
    {
        _sideMenuAnchor = sender as Control;
        ShowMenuAt(menuServers, PlacementMode.RightEdgeAlignedTop);
    }
    /// <summary>
    /// 把某个菜单的子项临时搬进 MenuFlyout，在锚点旁边弹出；关闭后再搬回去
    /// </summary>
    private void ShowMenuAt(MenuItem source, PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        try
        {
            var anchor = _sideMenuAnchor;
            if (anchor is null)
            {
                source.Open();
                return;
            }

            var flyout = new MenuFlyout { Placement = placement };
            var moved = new List<object>();

            while (source.Items.Count > 0)
            {
                var child = source.Items[0];
                source.Items.RemoveAt(0);
                flyout.Items.Add(child);
                moved.Add(child);
            }

            flyout.Closed += (_, _) =>
            {
                foreach (var item in moved)
                {
                    flyout.Items.Remove(item);
                    source.Items.Add(item);
                }
            };

            flyout.ShowAt(anchor);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("ShowMenuAt", ex);
            source.Open();
        }
    }
    private Control? _sideMenuAnchor;

    private bool _logCollapsed = true;

    private void MenuSettingsSetUWP_Click(object? sender, RoutedEventArgs e)
    {
        ProcUtils.ProcessStart(Utils.GetBinPath("EnableLoopback.exe"));
    }

    public async Task AddServerViaClipboardAsync()
    {
        var clipboardData = await AvaUtils.GetClipboardData(this);
        if (clipboardData.IsNotEmpty() && ViewModel != null)
        {
            await ViewModel.AddServerViaClipboardAsync(clipboardData);
        }
    }

    public async Task ScanScreenTaskAsync()
    {
        ShowHideWindow(false);

        await Task.Delay(200);

        var bytes = QRCodeAvaloniaUtils.CaptureScreen();
        if (bytes != null && ViewModel != null)
        {
            await ViewModel.ScanScreenResult(bytes);
        }

        ShowHideWindow(true);
    }

    private void MenuCheckUpdate_Click(object? sender, RoutedEventArgs e)
    {
        _checkUpdateView ??= new CheckUpdateView();
        _checkUpdateView.ViewModel = ViewModel?.CheckUpdateViewModel;
        DialogHost.Show(_checkUpdateView);

        AppEvents.HasUpdateNotified.Publish(false);
    }

    private void MenuBackupAndRestore_Click(object? sender, RoutedEventArgs e)
    {
        _backupAndRestoreView ??= new BackupAndRestoreView();
        _backupAndRestoreView.ViewModel = ViewModel?.BackupAndRestoreViewModel;
        DialogHost.Show(_backupAndRestoreView);
    }

    private async void MenuClose_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (await UI.ShowYesNo(ResUI.menuExitTips) != ButtonResult.Yes)
            {
                return;
            }

            _blCloseByUser = true;
            StorageUI();

            await AppManager.Instance.AppExitAsync(true);
        }
        catch
        {
            // Ignore
        }
    }

    private void Shutdown(bool obj)
    {
        if (obj is bool b && _blCloseByUser == false)
        {
            _blCloseByUser = b;
        }
        StorageUI();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            HotkeyManager.Instance.Dispose();
            desktop.Shutdown();
        }
    }

    private ServiceLib.Models.Entities.SubItem? _railDragSub;
    private ServiceLib.Models.Entities.SubItem? _railSelectedBefore;
    private Point _railDragStart;
    private bool _railDragMoved;
    private bool _railOrderChanged;

    private void RailGroup_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _railDragSub = null;
        _railDragMoved = false;
        _railOrderChanged = false;

        if (!e.GetCurrentPoint(lstGroupRail).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 点在操作按钮上时不参与拖拽排序，否则会抢走指针捕获导致按钮点不动
        var source = e.Source as Visual;
        if (source is Button || source?.FindAncestorOfType<Button>() is not null)
        {
            return;
        }

        var container = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>();
        // 「所有」分组（Id 为空）不参与拖动排序
        if (container?.DataContext is not ServiceLib.Models.Entities.SubItem sub || sub.Id.IsNullOrEmpty())
        {
            return;
        }

        _railDragSub = sub;
        _railSelectedBefore = ViewModel?.ProfilesViewModel?.SelectedSub;
        _railDragStart = e.GetPosition(lstGroupRail);
    }

    private void RailGroup_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_railDragSub is null || !e.GetCurrentPoint(lstGroupRail).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var pos = e.GetPosition(lstGroupRail);
        if (!_railDragMoved)
        {
            if (Math.Abs(pos.Y - _railDragStart.Y) < 5)
            {
                return;
            }
            _railDragMoved = true;
            e.Pointer.Capture(lstGroupRail);
        }

        // 拖动过程中实时换位，给出直观反馈
        if (MoveRailItemTo(pos, _railDragSub))
        {
            _railOrderChanged = true;
        }
    }

    private bool MoveRailItemTo(Point pos, ServiceLib.Models.Entities.SubItem? dragItem)
    {
        var items = ViewModel?.ProfilesViewModel?.SubItems;
        if (items is null || dragItem is null)
        {
            return false;
        }

        var from = items.IndexOf(dragItem);
        var hit = lstGroupRail.InputHitTest(pos) as Visual;
        var container = hit?.FindAncestorOfType<ListBoxItem>();
        var target = container is null ? -1 : lstGroupRail.IndexFromContainer(container);

        // 下标 0 是「所有」分组，任何分组都不能和它换位
        if (from < 1 || target < 1 || target >= items.Count || target == from)
        {
            return false;
        }

        items.Move(from, target);
        return true;
    }

    private async void RailGroup_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var moved = _railDragMoved;
        var item = _railDragSub;
        var orderChanged = _railOrderChanged;
        _railDragSub = null;
        _railDragMoved = false;
        _railOrderChanged = false;

        // 没有发生拖拽就立刻返回，不碰指针捕获，避免干扰按钮的 Click
        if (!moved)
        {
            _railSelectedBefore = null;
            return;
        }

        e.Pointer.Capture(null);

        var vm = ViewModel?.ProfilesViewModel;
        if (item is null || vm is null)
        {
            _railSelectedBefore = null;
            return;
        }

        // 指针停住时可能没有新的移动事件，松开时按最终位置再判断一次
        if (MoveRailItemTo(e.GetPosition(lstGroupRail), item))
        {
            orderChanged = true;
        }

        if (orderChanged)
        {
            await vm.SaveSubOrderAsync();
        }

        if (_railSelectedBefore is not null && !ReferenceEquals(vm.SelectedSub, _railSelectedBefore))
        {
            vm.SelectedSub = _railSelectedBefore;
        }

        _railSelectedBefore = null;
    }
    /// <summary>左栏右键：编辑这个订阅</summary>
    private async void RailSubMenuEdit_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (ResolveRailSub(sender) is not { } sub || sub.Id.IsNullOrEmpty())
            {
                return;
            }

            await ViewModel.ProfilesViewModel.EditSubById(sub.Id);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("RailSubMenu", ex);
        }
    }

    /// <summary>左栏右键：更新这个订阅</summary>
    private async void RailSubMenuUpdate_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (ResolveRailSub(sender) is not { } sub)
            {
                return;
            }

            // 按菜单项显式选择：Tag=proxy 走代理，否则直连；Id 为空表示「所有」
            var blProxy = (sender as MenuItem)?.Tag as string == "proxy";
            var subId = sub.Id ?? string.Empty;
            Logging.SaveLog($"rail update: sub='{subId}' proxy={blProxy}");
            await ViewModel.UpdateSubscriptionProcess(subId, blProxy);
            await ViewModel.ProfilesViewModel.RefreshSubscriptions();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("RailSubMenu", ex);
        }
    }

    /// <summary>左栏悬浮按钮：更新这个订阅（不通过代理），刷新期间按钮显示 loading 且不可点</summary>
    private async void RailSubRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SubItem sub } || sub.Id.IsNullOrEmpty())
        {
            return;
        }

        try
        {
            // 点下立刻进入 loading，不等后台线程的首个事件
            ViewModel.ProfilesViewModel.SetSubRefreshing(sub.Id, true);
            await ViewModel.UpdateSubscriptionProcess(sub.Id, false);
            await ViewModel.ProfilesViewModel.RefreshSubscriptions();
        }
        catch (Exception ex)
        {
            Logging.SaveLog("RailSubRefresh", ex);
        }
        finally
        {
            ViewModel.ProfilesViewModel.SetSubRefreshing(sub.Id, false);
        }
    }

    /// <summary>左栏右键：删除这个订阅</summary>
    private async void RailSubMenuDelete_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (ResolveRailSub(sender) is not { } sub || sub.Id.IsNullOrEmpty())
            {
                return;
            }

            await ViewModel.ProfilesViewModel.DeleteSubById(sub.Id);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("RailSubMenu", ex);
        }
    }

    /// <summary>从触发事件的控件（右键菜单项 / 悬停按钮）拿到它对应的订阅；拿不到才退回当前选中项</summary>
    private SubItem? ResolveRailSub(object? sender)
    {
        if (sender is Control { DataContext: SubItem sub })
        {
            return sub;
        }

        return lstGroupRail.SelectedItem as SubItem;
    }
}