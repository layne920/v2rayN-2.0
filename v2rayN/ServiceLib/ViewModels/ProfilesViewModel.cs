namespace ServiceLib.ViewModels;

public partial class ProfilesViewModel : MyReactiveObject
{
    public Interaction<string, bool> ShowYesNoInteraction { get; } = new();
    public Interaction<ProfileItem, bool> SaveFileDialogInteraction { get; } = new();
    public Interaction<string, RxVoid> SetClipboardDataInteraction { get; } = new();
    public Interaction<RxVoid, RxVoid> ProfilesFocusInteraction { get; } = new();
    public Interaction<string, RxVoid> ShareServerInteraction { get; } = new();
    public Interaction<RxVoid, RxVoid> DispatcherRefreshServersBizInteraction { get; } = new();
    public Interaction<RxVoid, RxVoid> AdjustMainLvColWidthInteraction { get; } = new();

    public EventChannel<RxVoid> ReloadRequested { get; } = new();
    public EventChannel<RxVoid> RefreshServersRequested { get; } = new();

    /// <summary>请求刷新指定订阅（编辑保存后触发，由 MainWindowViewModel 执行）</summary>
    public EventChannel<string> SubUpdateRequested { get; } = new();

    #region private prop

    private string _serverFilter = string.Empty;
    private readonly Dictionary<string, bool> _dicHeaderSort = new();
    private SpeedtestService? _speedtestService;
    private string? _pendingSelectIndexId;

    /// <summary>正在刷新的订阅 Id（跨列表重建保留，供左栏刷新按钮显示 loading）</summary>
    private readonly ConcurrentDictionary<string, byte> _refreshingSubIds = new();

    /// <summary>正在跑一键真链接延迟 / 一键多线程测速的分组 Id（空串代表「所有」分组），按钮 loading 跟随分组</summary>
    private readonly ConcurrentDictionary<string, byte> _fastRealPingLoadingSubIds = new();
    private readonly ConcurrentDictionary<string, byte> _mixedTestLoadingSubIds = new();

    #endregion private prop

    #region ObservableCollection

    public BulkObservableCollection<ProfileItemModel> ProfileItems { get; } = [];

    /// <summary>表格实际显示的列表：按分组插入可折叠标题行（标题行是哨兵项，不参与任何操作）</summary>
    public BulkObservableCollection<ProfileItemModel> DisplayItems { get; } = [];

    /// <summary>分组标题行的 IndexId 前缀</summary>
    public const string GroupHeaderPrefix = "grp:";

    /// <summary>是否是分组标题行</summary>
    public static bool IsGroupHeader(ProfileItemModel? item) =>
        item?.IndexId is { } id && id.StartsWith(GroupHeaderPrefix, StringComparison.Ordinal);

    /// <summary>被折叠的分组（subid）</summary>
    private readonly HashSet<string> _collapsedGroups = [];

    public BulkObservableCollection<SubItem> SubItems { get; } = [];

    [Reactive]
    public partial ProfileItemModel SelectedProfile { get; set; }

    public IList<ProfileItemModel> SelectedProfiles { get; set; }

    [Reactive]
    public partial SubItem SelectedSub { get; set; }

    [Reactive]
    public partial SubItem SelectedMoveToGroup { get; set; }

    [Reactive]
    public partial string ServerFilter { get; set; }

    /// <summary>「一键测试真链接延迟」按钮的 loading 状态</summary>
    [Reactive]
    public partial bool BlFastRealPingLoading { get; set; }

    /// <summary>「一键多线程测试延迟和速度」按钮的 loading 状态</summary>
    [Reactive]
    public partial bool BlMixedTestLoading { get; set; }

    #endregion ObservableCollection

    #region Menu

    //servers delete
    public ReactiveCommand<RxVoid, RxVoid> EditServerCmd { get; }

    public ReactiveCommand<RxVoid, RxVoid> RemoveServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> RemoveDuplicateServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> CopyServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> SetDefaultServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> ShareServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> GenGroupAllServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> GenGroupRegionServerCmd { get; }

    //servers move
    public ReactiveCommand<RxVoid, RxVoid> MoveTopCmd { get; }

    public ReactiveCommand<RxVoid, RxVoid> MoveUpCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> MoveDownCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> MoveBottomCmd { get; }
    public ReactiveCommand<SubItem, RxVoid> MoveToGroupCmd { get; }

    //servers ping
    public ReactiveCommand<RxVoid, RxVoid> MixedTestServerCmd { get; }

    public ReactiveCommand<RxVoid, RxVoid> TcpingServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> RealPingServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> UdpTestServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> SpeedServerCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> SortServerResultCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> RemoveInvalidServerResultCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> FastRealPingCmd { get; }

    //servers export
    public ReactiveCommand<RxVoid, RxVoid> Export2ClientConfigCmd { get; }

    public ReactiveCommand<RxVoid, RxVoid> Export2ClientConfigClipboardCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> Export2ShareUrlCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> Export2ShareUrlBase64Cmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> Export2InnerUriCmd { get; }

    public ReactiveCommand<RxVoid, RxVoid> AddSubCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> EditSubCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> DeleteSubCmd { get; }

    #endregion Menu

    #region Init

    public ProfilesViewModel()
    {
        _config = AppManager.Instance.Config;

        #region WhenAnyValue && ReactiveCommand

        var canEditRemove = this.WhenAnyValue(
           x => x.SelectedProfile,
           selectedSource => selectedSource != null && !selectedSource.IndexId.IsNullOrEmpty());

        this.WhenAnyValue(x => x.SelectedSub)
            .Where(y => y != null && !y.Remarks.IsNullOrEmpty() && _config.SubIndexId != y.Id)
            .SubscribeAsync(async _ => await SubSelectedChangedAsync());
        this.WhenAnyValue(x => x.SelectedMoveToGroup)
            .Where(y => y != null && !y.Remarks.IsNullOrEmpty())
            .SubscribeAsync(async _ => await MoveToGroup());

        this.WhenAnyValue(x => x.ServerFilter)
            .Where(y => y != null && _serverFilter != y)
            .SubscribeAsync(async _ => await ServerFilterChanged());

        //servers delete
        EditServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await EditServerAsync();
        }, canEditRemove);
        RemoveServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await RemoveServerAsync();
        }, canEditRemove);
        RemoveDuplicateServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await RemoveDuplicateServer();
        });
        CopyServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await CopyServer();
        }, canEditRemove);
        SetDefaultServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await SetDefaultServer();
        }, canEditRemove);
        ShareServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ShareServerAsync();
        }, canEditRemove);
        GenGroupAllServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await GenGroupAllServer();
        }, canEditRemove);
        GenGroupRegionServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await GenGroupRegionServer();
        }, canEditRemove);

        //servers move
        MoveTopCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await MoveServer(EMove.Top);
        }, canEditRemove);
        MoveUpCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await MoveServer(EMove.Up);
        }, canEditRemove);
        MoveDownCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await MoveServer(EMove.Down);
        }, canEditRemove);
        MoveBottomCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await MoveServer(EMove.Bottom);
        }, canEditRemove);
        MoveToGroupCmd = ReactiveCommand.CreateFromTask<SubItem>(async sub =>
        {
            SelectedMoveToGroup = sub;
        });

        //servers ping
        FastRealPingCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.FastRealping);
        });
        MixedTestServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.Mixedtest);
        });
        TcpingServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.Tcping);
        }, canEditRemove);
        RealPingServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.Realping);
        }, canEditRemove);
        UdpTestServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.UdpTest);
        }, canEditRemove);
        SpeedServerCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await ServerSpeedtest(ESpeedActionType.Speedtest);
        }, canEditRemove);
        SortServerResultCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await SortServer(nameof(EServerColName.DelayVal));
        });
        RemoveInvalidServerResultCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await RemoveInvalidServerResult();
        });
        //servers export
        Export2ClientConfigCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await Export2ClientConfigAsync(false);
        }, canEditRemove);
        Export2ClientConfigClipboardCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await Export2ClientConfigAsync(true);
        }, canEditRemove);
        Export2ShareUrlCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await Export2ShareUrlAsync(false);
        }, canEditRemove);
        Export2ShareUrlBase64Cmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await Export2ShareUrlAsync(true);
        }, canEditRemove);
        Export2InnerUriCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await Export2InnerUrlAsync();
        }, canEditRemove);

        //Subscription
        AddSubCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await EditSubAsync(true);
        });
        EditSubCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await EditSubAsync(false);
        });
        DeleteSubCmd = ReactiveCommand.CreateFromTask(async () =>
        {
            await DeleteSubAsync();
        });

        #endregion WhenAnyValue && ReactiveCommand

        #region AppEvents

        AppEvents.DispatcherStatisticsRequested
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .SubscribeAsync(async result => await UpdateStatistics(result));

        SubscriptionHandler.UpdateStateChanged += OnSubscriptionUpdateStateChanged;

        #endregion AppEvents

        _ = Init();
    }

    private async Task Init()
    {
        SelectedProfile = new();
        SelectedSub = new();
        SelectedMoveToGroup = new();

        await RefreshSubscriptions();
        //await RefreshServers();
    }

    #endregion Init

    #region Actions

    private void Reload()
    {
        ReloadRequested.Publish();
    }

    public async Task SetSpeedTestResult(SpeedTestResult result)
    {
        if (result.IndexId.IsNullOrEmpty())
        {
            NoticeManager.Instance.SendMessageEx(result.Delay);
            NoticeManager.Instance.Enqueue(result.Delay);
            // 一轮测完（「测试完成」）时刷新汇总，别再让工具栏的「已测 / 平均延迟」停在旧数字上
            UpdateGroupSummary();
            return;
        }
        var item = ProfileItems.FirstOrDefault(it => it.IndexId == result.IndexId);
        if (item == null)
        {
            return;
        }

        if (result.Delay.IsNotEmpty())
        {
            item.Delay = result.Delay.ToInt();
            item.DelayVal = result.Delay ?? string.Empty;
        }
        if (result.Speed.IsNotEmpty())
        {
            item.SpeedVal = result.Speed ?? string.Empty;
            // 速度条绑定的是十进制 Speed，以前只改 SpeedVal，测完要等整表刷新进度条才动
            if (decimal.TryParse(result.Speed, out var speed))
            {
                item.Speed = speed;
            }
        }
        if (result.IpInfo.IsNotEmpty())
        {
            item.IpInfo = result.IpInfo ?? string.Empty;
        }
        RefreshGroupSummaryThrottled();
        await Task.CompletedTask;
    }

    private DateTime _lastSummaryRefresh = DateTime.MinValue;

    /// <summary>
    /// 测速过程中每个节点都会回调一次，2000+ 个节点逐个重算汇总太浪费，
    /// 这里按 400ms 节流；一轮结束时 SetSpeedTestResult 会再强制刷一次。
    /// </summary>
    private void RefreshGroupSummaryThrottled()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastSummaryRefresh).TotalMilliseconds < 400)
        {
            return;
        }
        _lastSummaryRefresh = now;
        UpdateGroupSummary();
    }

    public async Task UpdateStatistics(ServerSpeedItem update)
    {
        if (!_config.GuiItem.EnableStatistics
            || (update.ProxyUp + update.ProxyDown) <= 0
            || DateTime.Now.Second % 3 != 0)
        {
            return;
        }

        try
        {
            var item = ProfileItems.FirstOrDefault(it => it.IndexId == update.IndexId);
            if (item != null)
            {
                item.TodayDown = Utils.HumanFy(update.TodayDown);
                item.TodayUp = Utils.HumanFy(update.TodayUp);
                item.TotalDown = Utils.HumanFy(update.TotalDown);
                item.TotalUp = Utils.HumanFy(update.TotalUp);
            }
        }
        catch
        {
        }
        await Task.CompletedTask;
    }

    #endregion Actions

    #region Servers && Groups

    private async Task SubSelectedChangedAsync()
    {
        _config.SubIndexId = SelectedSub?.Id;
        SyncSpeedTestLoading();

        await RefreshServers();

        await ProfilesFocusInteraction.HandleSafe(RxVoid.Default);
    }

    /// <summary>按当前选中的分组同步两个一键测速按钮的 loading 状态</summary>
    private void SyncSpeedTestLoading()
    {
        var subId = _config.SubIndexId ?? string.Empty;
        BlFastRealPingLoading = _fastRealPingLoadingSubIds.ContainsKey(subId);
        BlMixedTestLoading = _mixedTestLoadingSubIds.ContainsKey(subId);
    }

    private async Task ServerFilterChanged()
    {
        _serverFilter = ServerFilter;
        if (_serverFilter.IsNullOrEmpty())
        {
            await RefreshServers();
        }
    }

    public async Task RefreshServers()
    {
        RefreshServersRequested.Publish();

        // await Task.Delay(200);

        await Task.CompletedTask;
    }

    public async Task RefreshServersBiz()
    {
        var lstModel = await GetProfileItemsEx(_config.SubIndexId, _serverFilter);

        ProfileItems.ReplaceRange(lstModel ?? []);
        if (lstModel?.Count > 0)
        {
            ProfileItemModel? selected = null;
            if (!_pendingSelectIndexId.IsNullOrEmpty())
            {
                selected = lstModel.FirstOrDefault(t => t.IndexId == _pendingSelectIndexId);
                _pendingSelectIndexId = null;
            }
            selected ??= lstModel.FirstOrDefault(t => t.IndexId == _config.IndexId);
            SelectedProfile = selected ?? lstModel.First();
        }

        BuildDisplayItems();
        UpdateGroupSummary();

        await DispatcherRefreshServersBizInteraction.HandleSafe(RxVoid.Default);
    }

    /// <summary>
    /// 重建表格显示列表：未选中具体分组（「所有」）时按订阅分组插入可折叠标题行，
    /// 选中某个分组时就是平铺列表。
    /// </summary>
    private void BuildDisplayItems()
    {
        try
        {
            if (_config.SubIndexId.IsNotEmpty() || ProfileItems.Count == 0)
            {
                DisplayItems.ReplaceRange(ProfileItems.ToList());
                return;
            }

            var rows = new List<ProfileItemModel>(ProfileItems.Count + 16);
            foreach (var group in ProfileItems.GroupBy(t => t.Subid ?? string.Empty))
            {
                var subid = group.Key;
                var items = group.ToList();
                var name = items[0].SubRemarks;
                if (name.IsNullOrEmpty())
                {
                    name = ResUI.AllGroupServers;
                }


                var collapsed = _collapsedGroups.Contains(subid);

                rows.Add(new ProfileItemModel
                {
                    IndexId = GroupHeaderPrefix + subid,
                    Subid = subid,
                    Remarks = $"{(collapsed ? "▸" : "▾")} {name} · {items.Count}",
                    Address = string.Empty,
                    Port = 0,
                    SubRemarks = string.Empty
                });

                if (!collapsed)
                {
                    rows.AddRange(items);
                }
            }

            DisplayItems.ReplaceRange(rows);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("BuildDisplayItems", ex);
        }
    }

    /// <summary>
    /// 当前视图的汇总：节点数 / 已测数 / 平均延迟。
    /// 注意 delay 是「最后一次测速」的结果（可能是 tcping 也可能是真连接），
    /// 所以把已测样本数一起显示，避免把平均值当成统一口径。
    /// </summary>
    private void UpdateGroupSummary()
    {
        try
        {
            var total = ProfileItems.Count;
            var tested = ProfileItems.Where(t => t.Delay > 0).Select(t => (double)t.Delay).ToList();
            var text = string.Format(ResUI.SummaryServers, total);
            if (tested.Count > 0)
            {
                text += $" · {string.Format(ResUI.SummaryTested, tested.Count)} · {string.Format(ResUI.SummaryAvgDelay, tested.Average().ToString("F0"))}";
            }
            GroupSummaryText = text;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("UpdateGroupSummary", ex);
        }
    }

    /// <summary>折叠 / 展开某个分组</summary>
    public void ToggleGroup(string subid)
    {
        if (!_collapsedGroups.Remove(subid))
        {
            _collapsedGroups.Add(subid);
        }
        BuildDisplayItems();
    }

    /// <summary>
    /// 保存订阅分组的排序（左侧导航拖拽换位后调用）
    /// </summary>
    public async Task SaveSubOrderAsync()
    {
        var list = SubItems.Where(t => t.Id.IsNotEmpty()).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            list[i].Sort = i + 1;
        }

        if (list.Count > 0)
        {
            await SQLiteHelper.Instance.UpdateAllAsync(list);
        }
    }
    /// <summary>工具栏右侧的当前视图汇总：节点数 · 已测数 · 平均延迟</summary>
    [Reactive]
    public partial string GroupSummaryText { get; set; }

    public async Task RefreshSubscriptions()
    {
        var subItems = await AppManager.Instance.SubItems();


        subItems.Insert(0, new SubItem { Remarks = ResUI.AllGroupServers });
        // 列表重建后恢复「刷新中」标记，避免刷新途中列表被重建导致 loading 丢失
        foreach (var item in subItems)
        {
            item.IsRefreshing = item.Id.IsNotEmpty() && _refreshingSubIds.ContainsKey(item.Id);
        }

        SubItems.ReplaceRange(subItems);

        SelectedSub = (_config.SubIndexId.IsNotEmpty()
                        ? subItems.FirstOrDefault(t => t.Id == _config.SubIndexId)
                        : null) ?? subItems.FirstOrDefault();
    }

    /// <summary>订阅开始 / 结束刷新（来自 SubscriptionHandler，手动与自动刷新都会触发）</summary>
    private void OnSubscriptionUpdateStateChanged(string subId, bool isUpdating)
    {
        if (subId.IsNullOrEmpty())
        {
            return;
        }
        RxSchedulers.MainThreadScheduler.Schedule(() => SetSubRefreshing(subId, isUpdating));
    }

    /// <summary>设置订阅的「刷新中」状态（左栏刷新按钮的 loading / 禁用）</summary>
    public void SetSubRefreshing(string subId, bool isRefreshing)
    {
        if (subId.IsNullOrEmpty())
        {
            return;
        }
        if (isRefreshing)
        {
            _refreshingSubIds[subId] = 1;
        }
        else
        {
            _refreshingSubIds.TryRemove(subId, out _);
        }
        var item = SubItems.FirstOrDefault(t => t.Id == subId);
        if (item != null)
        {
            item.IsRefreshing = isRefreshing;
        }
    }

    public async Task AdjustMainLvColWidth()
    {
        await AdjustMainLvColWidthInteraction.HandleSafe(RxVoid.Default);
    }

    private async Task<List<ProfileItemModel>?> GetProfileItemsEx(string subid, string filter)
    {
        var lstModel = await AppManager.Instance.ProfileModels(_config.SubIndexId, filter);

        await ConfigHandler.SetDefaultServer(_config, lstModel);

        var lstServerStat = (_config.GuiItem.EnableStatistics ? StatisticsManager.Instance.ServerStat : null) ?? [];
        var lstProfileExs = await ProfileExManager.Instance.GetProfileExs();
        lstModel = (from t in lstModel
                    join t2 in lstServerStat on t.IndexId equals t2.IndexId into t2b
                    from t22 in t2b.DefaultIfEmpty()
                    join t3 in lstProfileExs on t.IndexId equals t3.IndexId into t3b
                    from t33 in t3b.DefaultIfEmpty()
                    select new ProfileItemModel
                    {
                        IndexId = t.IndexId,
                        ConfigType = t.ConfigType,
                        Remarks = t.Remarks,
                        Address = t.Address,
                        Port = t.Port,
                        //Security = t.Security,
                        Network = t.Network,
                        StreamSecurity = t.StreamSecurity,
                        Subid = t.Subid,
                        SubRemarks = t.SubRemarks,
                        IsActive = t.IndexId == _config.IndexId,
                        Sort = t33?.Sort ?? 0,
                        Delay = t33?.Delay ?? 0,
                        Speed = t33?.Speed ?? 0,
                        DelayVal = t33?.Delay != 0 ? $"{t33?.Delay}" : string.Empty,
                        SpeedVal = t33?.Speed > 0 ? $"{t33?.Speed}" : t33?.Message ?? string.Empty,
                        IpInfo = t33?.IpInfo ?? string.Empty,
                        TodayDown = t22 == null ? "" : Utils.HumanFy(t22.TodayDown),
                        TodayUp = t22 == null ? "" : Utils.HumanFy(t22.TodayUp),
                        TotalDown = t22 == null ? "" : Utils.HumanFy(t22.TotalDown),
                        TotalUp = t22 == null ? "" : Utils.HumanFy(t22.TotalUp)
                    }).OrderBy(t => t.Sort).ToList();

        return lstModel;
    }

    #endregion Servers && Groups

    #region Add Servers

    private async Task<List<ProfileItem>?> GetProfileItems(bool latest)
    {
        var lstSelected = new List<ProfileItem>();
        if (SelectedProfiles == null || SelectedProfiles.Count <= 0)
        {
            return null;
        }

        var orderProfiles = SelectedProfiles?.OrderBy(t => t.Sort).ToList();
        if (latest)
        {
            lstSelected.AddRange(await AppManager.Instance.GetProfileItemsOrderedByIndexIds(orderProfiles.Select(sp => sp?.IndexId)));
        }
        else
        {
            lstSelected = JsonUtils.Deserialize<List<ProfileItem>>(JsonUtils.Serialize(orderProfiles));
        }

        return lstSelected;
    }

    public async Task EditServerAsync()
    {
        if (string.IsNullOrEmpty(SelectedProfile?.IndexId))
        {
            return;
        }
        var item = await AppManager.Instance.GetProfileItem(SelectedProfile.IndexId);
        if (item is null)
        {
            NoticeManager.Instance.Enqueue(ResUI.PleaseSelectServer);
            return;
        }
        var eConfigType = item.ConfigType;

        bool? ret = false;
        if (eConfigType is EConfigType.Custom or EConfigType.Outbound)
        {
            var addServer2ViewModel = new AddServer2ViewModel(item);
            ret = await AppManager.Instance.WindowDialog.ShowDialogAsync(addServer2ViewModel);
        }
        else if (eConfigType.IsGroupType())
        {
            var addGroupServerViewModel = new AddGroupServerViewModel(item);
            ret = await AppManager.Instance.WindowDialog.ShowDialogAsync(addGroupServerViewModel);
        }
        else
        {
            var addServerViewModel = new AddServerViewModel(item);
            ret = await AppManager.Instance.WindowDialog.ShowDialogAsync(addServerViewModel);
        }
        if (ret == true)
        {
            await RefreshServers();
            if (item.IndexId == _config.IndexId)
            {
                Reload();
            }
        }
    }

    public async Task RemoveServerAsync()
    {
        var lstSelected = await GetProfileItems(true);
        if (lstSelected == null)
        {
            return;
        }
        if (await ShowYesNoInteraction.HandleSafe(ResUI.RemoveServer) == false)
        {
            return;
        }
        var exists = lstSelected.Exists(t => t.IndexId == _config.IndexId);

        await ConfigHandler.RemoveServers(_config, lstSelected);
        NoticeManager.Instance.Enqueue(ResUI.OperationSuccess);
        if (lstSelected.Count == ProfileItems.Count)
        {
            ProfileItems.Clear();
        }
        await RefreshServers();
        if (exists)
        {
            Reload();
        }
    }

    private async Task RemoveDuplicateServer()
    {
        if (await ShowYesNoInteraction.HandleSafe(ResUI.RemoveServer) == false)
        {
            return;
        }

        var tuple = await ConfigHandler.DedupServerList(_config, _config.SubIndexId);
        if (tuple.Item1 > 0 || tuple.Item2 > 0)
        {
            await RefreshServers();
            Reload();
        }
        NoticeManager.Instance.Enqueue(string.Format(ResUI.RemoveDuplicateServerResult, tuple.Item1, tuple.Item2));
    }

    private async Task CopyServer()
    {
        var lstSelected = await GetProfileItems(false);
        if (lstSelected == null)
        {
            return;
        }
        if (await ConfigHandler.CopyServer(_config, lstSelected) == 0)
        {
            await RefreshServers();
            NoticeManager.Instance.Enqueue(ResUI.OperationSuccess);
        }
    }

    public async Task SetDefaultServer()
    {
        if (string.IsNullOrEmpty(SelectedProfile?.IndexId))
        {
            return;
        }
        await SetDefaultServer(SelectedProfile.IndexId);
    }

    public async Task SetDefaultServer(string? indexId)
    {
        if (indexId.IsNullOrEmpty())
        {
            return;
        }
        if (indexId == _config.IndexId)
        {
            return;
        }
        var item = await AppManager.Instance.GetProfileItem(indexId);
        if (item is null)
        {
            NoticeManager.Instance.Enqueue(ResUI.PleaseSelectServer);
            return;
        }

        if (await ConfigHandler.SetDefaultServerIndex(_config, indexId) == 0)
        {
            await RefreshServers();
            Reload();
        }
    }

    public async Task ShareServerAsync()
    {
        var item = await AppManager.Instance.GetProfileItem(SelectedProfile.IndexId);
        if (item is null)
        {
            NoticeManager.Instance.Enqueue(ResUI.PleaseSelectServer);
            return;
        }
        var url = FmtHandler.GetShareUri(item);
        if (url.IsNullOrEmpty())
        {
            return;
        }

        await ShareServerInteraction.HandleSafe(url);
    }

    private async Task GenGroupAllServer()
    {
        var ret = await ConfigHandler.AddGroupAllServer(_config, SelectedSub);
        if (ret.Success != true)
        {
            NoticeManager.Instance.Enqueue(ResUI.OperationFailed);
            return;
        }
        _pendingSelectIndexId = ret.Data?.ToString();
        await RefreshServers();
    }

    private async Task GenGroupRegionServer()
    {
        var ret = await ConfigHandler.AddGroupRegionServer(_config, SelectedSub);
        if (ret.Success != true)
        {
            NoticeManager.Instance.Enqueue(ResUI.OperationFailed);
            return;
        }
        var indexIdList = ret.Data as List<string>;
        _pendingSelectIndexId = indexIdList?.FirstOrDefault();
        await RefreshServers();
    }

    public async Task SortServer(string colName)
    {
        if (colName.IsNullOrEmpty())
        {
            return;
        }

        _dicHeaderSort.TryAdd(colName, true);
        _dicHeaderSort.TryGetValue(colName, out var asc);
        if (await ConfigHandler.SortServers(_config, _config.SubIndexId, colName, asc) != 0)
        {
            return;
        }
        _dicHeaderSort[colName] = !asc;
        await RefreshServers();
    }

    public async Task RemoveInvalidServerResult()
    {
        // 没有可清理的节点时底层返回 -1，提示里不能显示成「-1 个」
        var count = Math.Max(0, await ConfigHandler.RemoveInvalidServerResult(_config, _config.SubIndexId));
        await RefreshServers();
        NoticeManager.Instance.Enqueue(string.Format(ResUI.RemoveInvalidServerResultTip, count));
    }

    //move server
    private async Task MoveToGroup()
    {
        var lstSelected = await GetProfileItems(true);
        if (lstSelected == null)
        {
            return;
        }

        await ConfigHandler.MoveToGroup(_config, lstSelected, SelectedMoveToGroup.Id);
        NoticeManager.Instance.Enqueue(ResUI.OperationSuccess);

        await RefreshServers();
        SelectedMoveToGroup = null;
        SelectedMoveToGroup = new();
    }

    public async Task MoveServer(EMove eMove)
    {
        var lstProfile = ProfileItems?.Select(t => t.IndexId).ToList() ?? [];
        var index = lstProfile.IndexOf(SelectedProfile.IndexId);
        if (index < 0)
        {
            NoticeManager.Instance.Enqueue(ResUI.PleaseSelectServer);
            return;
        }

        if (await ConfigHandler.MoveServer(_config, lstProfile, index, eMove) == 0)
        {
            await RefreshServers();
        }
    }

    public async Task MoveServerTo(int startIndex, ProfileItemModel targetItem)
    {
        var targetIndex = ProfileItems.IndexOf(targetItem);
        if (startIndex >= 0 && targetIndex >= 0 && startIndex != targetIndex)
        {
            var lstProfile = ProfileItems?.Select(t => t.IndexId).ToList() ?? [];
            if (await ConfigHandler.MoveServer(_config, lstProfile, startIndex, EMove.Position, targetIndex) == 0)
            {
                await RefreshServers();
            }
        }
    }

    public async Task MoveServersTo(
        IReadOnlyList<int> sourceIndices,
        int insertIndex)
    {
        if (sourceIndices.Count == 0 ||
            insertIndex < 0 ||
            insertIndex > ProfileItems.Count)
        {
            return;
        }

        var orderedProfileIds = ProfileItems
            .Select(item => item.IndexId)
            .ToList();

        var result = await ConfigHandler.MoveServersTo(
            _config,
            orderedProfileIds,
            sourceIndices,
            insertIndex);

        if (result == 0)
        {
            await RefreshServers();
        }
    }

    public async Task ServerSpeedtest(ESpeedActionType actionType)
    {
        var testSubId = _config.SubIndexId ?? string.Empty;
        var isFastRealPing = actionType == ESpeedActionType.FastRealping;
        var isMixedTest = actionType == ESpeedActionType.Mixedtest;
        List<ProfileItem>? lstSelected;
        if (actionType is ESpeedActionType.Mixedtest or ESpeedActionType.FastRealping)
        {
            if (isFastRealPing)
            {
                actionType = ESpeedActionType.Realping;
            }

            lstSelected = JsonUtils.Deserialize<List<ProfileItem>>(JsonUtils.Serialize(ProfileItems?.OrderBy(t => t.Sort).ToList()));
        }
        else
        {
            lstSelected = await GetProfileItems(false);
        }

        if (lstSelected is null || lstSelected.Count <= 0)
        {
            return;
        }

        _speedtestService ??= new SpeedtestService(_config, async (SpeedTestResult result) =>
        {
            RxSchedulers.MainThreadScheduler.Schedule(() =>
            {
                _ = SetSpeedTestResult(result);
            });
            await Task.CompletedTask;
        });
        // 按钮进入 loading（按分组记录，切走分组时当前按钮不显示 loading，切回来继续显示），
        // 直到本次 RunLoop 任务真正结束（含失败重测、收尾保存）才复位。
        // 不能用 IndexId 为空的结果判断结束：失败重测提示、内核错误提示也都是空 IndexId。
        if (isFastRealPing)
        {
            _fastRealPingLoadingSubIds[testSubId] = 1;
            SyncSpeedTestLoading();
        }
        else if (isMixedTest)
        {
            _mixedTestLoadingSubIds[testSubId] = 1;
            SyncSpeedTestLoading();
        }
        var runTask = _speedtestService?.RunLoop(actionType, lstSelected);
        if (!isFastRealPing && !isMixedTest)
        {
            return;
        }
        // 不能 await 在这里：同一条 ReactiveCommand 执行期间不允许再次触发，
        // 会导致一个分组测速时切到别的分组后点同一个按钮没反应。后台衔接收尾即可。
        if (runTask is null)
        {
            ClearSpeedTestLoading(testSubId, isFastRealPing);
        }
        else
        {
            _ = FinishSpeedTestAsync(runTask, testSubId, isFastRealPing);
        }
    }

    private async Task FinishSpeedTestAsync(Task runTask, string testSubId, bool isFastRealPing)
    {
        try
        {
            await runTask.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logging.SaveLog(nameof(ServerSpeedtest), ex);
        }
        finally
        {
            RxSchedulers.MainThreadScheduler.Schedule(() => ClearSpeedTestLoading(testSubId, isFastRealPing));
        }
    }

    private void ClearSpeedTestLoading(string testSubId, bool isFastRealPing)
    {
        if (isFastRealPing)
        {
            _fastRealPingLoadingSubIds.TryRemove(testSubId, out _);
        }
        else
        {
            _mixedTestLoadingSubIds.TryRemove(testSubId, out _);
        }
        SyncSpeedTestLoading();
    }

    public void ServerSpeedtestStop()
    {
        _speedtestService?.ExitLoop();
    }

    private async Task Export2ClientConfigAsync(bool blClipboard)
    {
        var item = await AppManager.Instance.GetProfileItem(SelectedProfile.IndexId);
        if (item is null)
        {
            NoticeManager.Instance.Enqueue(ResUI.PleaseSelectServer);
            return;
        }

        var (context, validatorResult) = await CoreConfigContextBuilder.Build(_config, item);
        if (NoticeManager.Instance.NotifyValidatorResult(validatorResult) && !validatorResult.Success)
        {
            return;
        }

        if (blClipboard)
        {
            var result = await CoreConfigHandler.GenerateClientConfig(context, null);
            if (result.Success != true)
            {
                NoticeManager.Instance.Enqueue(result.Msg);
            }
            else
            {
                await SetClipboardDataInteraction.HandleSafe((string)result.Data);
                NoticeManager.Instance.SendMessage(ResUI.OperationSuccess);
            }
        }
        else
        {
            await SaveFileDialogInteraction.HandleSafe(item);
        }
    }

    public async Task Export2ClientConfigResult(string fileName, ProfileItem item)
    {
        if (fileName.IsNullOrEmpty())
        {
            return;
        }
        var (context, validatorResult) = await CoreConfigContextBuilder.Build(_config, item);
        if (NoticeManager.Instance.NotifyValidatorResult(validatorResult) && !validatorResult.Success)
        {
            return;
        }
        var result = await CoreConfigHandler.GenerateClientConfig(context, fileName);
        if (result.Success != true)
        {
            NoticeManager.Instance.Enqueue(result.Msg);
        }
        else
        {
            NoticeManager.Instance.SendMessageAndEnqueue(string.Format(ResUI.SaveClientConfigurationIn, fileName));
        }
    }

    public async Task Export2ShareUrlAsync(bool blEncode)
    {
        var lstSelected = await GetProfileItems(true);
        if (lstSelected == null)
        {
            return;
        }

        StringBuilder sb = new();
        foreach (var it in lstSelected)
        {
            var url = FmtHandler.GetShareUri(it);
            if (url.IsNullOrEmpty())
            {
                continue;
            }
            sb.Append(url);
            sb.AppendLine();
        }
        if (sb.Length > 0)
        {
            if (blEncode)
            {
                await SetClipboardDataInteraction.HandleSafe(Utils.Base64Encode(sb.ToString()));
            }
            else
            {
                await SetClipboardDataInteraction.HandleSafe(sb.ToString());
            }
            NoticeManager.Instance.SendMessage(ResUI.BatchExportURLSuccessfully);
        }
    }

    public async Task Export2InnerUrlAsync()
    {
        var lstSelected = await GetProfileItems(true);
        if (lstSelected == null)
        {
            return;
        }

        var result = string.Empty;

        await Task.Run(() =>
        {
            result = InnerFmt.ToUri(lstSelected);
        });

        if (!result.IsNullOrEmpty())
        {
            await SetClipboardDataInteraction.HandleSafe(result);
            NoticeManager.Instance.SendMessage(ResUI.BatchExportURLSuccessfully);
        }
        else
        {
            NoticeManager.Instance.Enqueue(ResUI.OperationFailed);
        }
    }

    #endregion Add Servers

    #region Subscription

    private async Task EditSubAsync(bool blNew)
    {
        SubItem item;
        if (blNew)
        {
            item = new();
        }
        else
        {
            item = await AppManager.Instance.GetSubItem(_config.SubIndexId);
            if (item is null)
            {
                return;
            }
        }
        var oldUrl = item.Url;
        var oldMoreUrl = item.MoreUrl;
        var subEditViewModel = new SubEditViewModel(item);
        if (await AppManager.Instance.WindowDialog.ShowDialogAsync(subEditViewModel) == true)
        {
            await RefreshSubscriptions();
            await SubSelectedChangedAsync();
            if (!blNew && item.Id.IsNotEmpty()
                && IsSubUrlChanged(oldUrl, oldMoreUrl, subEditViewModel.SelectedSource.Url, subEditViewModel.SelectedSource.MoreUrl))
            {
                // 订阅地址有变化才立刻刷新一次这个订阅（不通过代理）；只改备注等设置不触发更新
                SubUpdateRequested.Publish(item.Id);
            }
        }
    }

    /// <summary>按 id 编辑订阅（左栏右键菜单用，不依赖当前选中项）</summary>
    public async Task EditSubById(string subId)
    {
        var item = await AppManager.Instance.GetSubItem(subId);
        if (item is null)
        {
            return;
        }

        var oldUrl = item.Url;
        var oldMoreUrl = item.MoreUrl;
        var subEditViewModel = new SubEditViewModel(item);
        if (await AppManager.Instance.WindowDialog.ShowDialogAsync(subEditViewModel) == true)
        {
            await RefreshSubscriptions();
            await SubSelectedChangedAsync();
            if (IsSubUrlChanged(oldUrl, oldMoreUrl, subEditViewModel.SelectedSource.Url, subEditViewModel.SelectedSource.MoreUrl))
            {
                // 订阅地址有变化才立刻刷新一次这个订阅（不通过代理）；只改备注等设置不触发更新
                SubUpdateRequested.Publish(subId);
            }
        }
    }

    /// <summary>订阅的可选地址（主地址 / 更多地址列表）是否有变化</summary>
    private static bool IsSubUrlChanged(string? oldUrl, string? oldMoreUrl, string? newUrl, string? newMoreUrl)
    {
        static string Normalize(string? url) => url?.Trim() ?? string.Empty;
        return !string.Equals(Normalize(oldUrl), Normalize(newUrl), StringComparison.Ordinal)
            || !string.Equals(Normalize(oldMoreUrl), Normalize(newMoreUrl), StringComparison.Ordinal);
    }

    /// <summary>按 id 删除订阅（左栏右键菜单用，不依赖当前选中项）</summary>
    public async Task DeleteSubById(string subId)
    {
        var item = await AppManager.Instance.GetSubItem(subId);
        if (item is null)
        {
            return;
        }

        if (await ShowYesNoInteraction.HandleSafe(ResUI.RemoveServer) == false)
        {
            return;
        }

        await ConfigHandler.DeleteSubItem(_config, item.Id);

        await RefreshSubscriptions();
        await SubSelectedChangedAsync();
    }

    private async Task DeleteSubAsync()
    {
        var item = await AppManager.Instance.GetSubItem(_config.SubIndexId);
        if (item is null)
        {
            return;
        }

        if (await ShowYesNoInteraction.HandleSafe(ResUI.RemoveServer) == false)
        {
            return;
        }
        await ConfigHandler.DeleteSubItem(_config, item.Id);

        await RefreshSubscriptions();
        await SubSelectedChangedAsync();
    }

    #endregion Subscription
}
