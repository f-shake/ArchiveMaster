using System.Collections;
using System.Diagnostics;
using System.Globalization;
using ArchiveMaster.Configs;
using ArchiveMaster.Converters;
using ArchiveMaster.Helpers;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Media;
using Avalonia.VisualTree;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using FzLib.Avalonia.Converters;
using FzLib.Avalonia.Dialogs;
using FzLib.IO;
using Serilog;
using SimpleFileInfo = ArchiveMaster.ViewModels.FileSystem.SimpleFileInfo;

namespace ArchiveMaster.Views;

public class SimpleFileDataGrid : DataGrid
{
    #region 基本

    public static readonly StyledProperty<bool> DoubleTappedToOpenFileProperty =
        AvaloniaProperty.Register<TreeFileDataGrid, bool>(
            nameof(DoubleTappedToOpenFile), true);

    public static readonly StyledProperty<object> FooterProperty =
        AvaloniaProperty.Register<SimpleFileDataGrid, object>(
            nameof(Footer));

    public static readonly StyledProperty<IDataTemplate> RowDetailsPopupTemplateProperty =
        AvaloniaProperty.Register<SimpleFileDataGrid, IDataTemplate>(
            nameof(RowDetailsPopupTemplate));

    public static readonly StyledProperty<bool> IsRowDetailsPopupVisibleProperty =
        AvaloniaProperty.Register<SimpleFileDataGrid, bool>(
            nameof(IsRowDetailsPopupVisible), true);


    public static readonly StyledProperty<bool> ShowCountProperty = AvaloniaProperty.Register<SimpleFileDataGrid, bool>(
        nameof(ShowCount), true);

    protected static readonly FuncValueConverter<bool, double> BoolToOpacityConverter =
        new FuncValueConverter<bool, double>(b => b ? 1.0 : 0.5);

    // FzLib.Avalonia也有同名转换器；此列保留项目原有的显示和ConvertBack语义
    protected static readonly ArchiveMaster.Converters.DateTimeConverter DateTimeConverter =
        new ArchiveMaster.Converters.DateTimeConverter();

    protected static readonly FileDirLength2StringConverter FileDirLength2StringConverter =
        new FileDirLength2StringConverter();

    protected static readonly InverseBoolConverter InverseBoolConverter = new InverseBoolConverter();

    protected static readonly ProcessStatusColorConverter ProcessStatusColorConverter =
        new ProcessStatusColorConverter();

    private Popup detailPopup;

    public SimpleFileDataGrid()
    {
        AreRowDetailsFrozen = true;
        CanUserReorderColumns = true;
        CanUserResizeColumns = true;
        this[!IsReadOnlyProperty] = new Binding("IsWorking");
        DoubleTapped += SimpleFileDataGrid_DoubleTapped;
        SetAutoScrollToSelectedItem();
    }


    public bool DoubleTappedToOpenFile
    {
        get => GetValue(DoubleTappedToOpenFileProperty);
        set => SetValue(DoubleTappedToOpenFileProperty, value);
    }

    public object Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public IDataTemplate RowDetailsPopupTemplate
    {
        get => GetValue(RowDetailsPopupTemplateProperty);
        set => SetValue(RowDetailsPopupTemplateProperty, value);
    }

    public bool IsRowDetailsPopupVisible
    {
        get => GetValue(IsRowDetailsPopupVisibleProperty);
        set => SetValue(IsRowDetailsPopupVisibleProperty, value);
    }

    public bool ShowCount
    {
        get => GetValue(ShowCountProperty);
        set => SetValue(ShowCountProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(SimpleFileDataGrid);


    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        detailPopup = e.NameScope.Find<Popup>("PART_Popup");
        if (detailPopup == null)
        {
            throw new Exception("FileDataGrid中找不到PART_Popup");
        }

        detailPopup.Loaded += (s2, e2) =>
        {
            var closeButton = detailPopup.Child.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(p => p.Name == "PART_ClosePopupButton");
            if (closeButton != null)
            {
                closeButton.Click += (s3, e3) => { detailPopup.Close(); };
            }
        };

        if (ColumnIsCheckedIndex >= 0)
        {
            var btnSelectAll = e.NameScope.Find<Button>("PART_SelectAllButton");
            var btnSwitchSelection = e.NameScope.Find<Button>("PART_SwitchSelectionButton");
            var btnSelectNone = e.NameScope.Find<Button>("PART_SelectNoneButton");
            var btnProcessCheckedOnly = e.NameScope.Find<ToggleButton>("PART_ProcessCheckedOnlyButton");
            var btnSearch = e.NameScope.Find<Button>("PART_SearchButton");
            var btnFilter = e.NameScope.Find<Button>("PART_FilterButton");

            foreach (var btn in new Button[]
                         {
                             btnSelectAll, btnSwitchSelection, btnSelectNone, btnProcessCheckedOnly, btnSearch,
                             btnFilter
                         }
                         .Where(p => p != null))
            {
                btn[!IsEnabledProperty] =
                    new Binding("IsWorking")
                    {
                        Converter = InverseBoolConverter
                    };
            }

            IEnumerable<SimpleFileInfo> GetItems()
            {
                return (btnProcessCheckedOnly.IsChecked == true ? SelectedItems : ItemsSource)?
                    .OfType<SimpleFileInfo>() ?? [];
            }

            //全选
            if (btnSelectAll != null)
            {
                btnSelectAll.Click += (_, _) =>
                {
                    foreach (var file in GetItems().Where(p => p.CanCheck))
                    {
                        file.SetChecked(true);
                    }
                };
            }

            //全不选
            if (btnSelectNone != null)
            {
                btnSelectNone.Click += (_, _) =>
                {
                    foreach (var file in GetItems().Where(p => p.CanCheck))
                    {
                        file.SetChecked(false);
                    }
                };
            }

            //反选
            if (btnSwitchSelection != null)
            {
                btnSwitchSelection.Click += (_, _) =>
                {
                    foreach (var file in GetItems().Where(p => p.CanCheck))
                    {
                        file.SetChecked(!file.GetChecked());
                    }
                };
            }

            //搜索
            if (btnSearch != null)
            {
                var searchGrid = (btnSearch.Flyout as Flyout)?.Content as Grid;
                Debug.Assert(searchGrid != null);
                var searchTextBox = searchGrid.Children[0] as TextBox;
                Debug.Assert(searchTextBox != null);
                var searchButton = searchGrid.Children[1] as Button;
                Debug.Assert(searchButton != null);
                searchButton.Click += (_, _) => Search();
                searchTextBox.KeyDown += (_, e2) =>
                {
                    if (e2.Key is Key.Enter or Key.Return)
                    {
                        Search();
                    }
                };

                async void Search()
                {
                    var text = searchTextBox.Text;
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return;
                    }

                    var helper = new FileFilterHelper(new FileFilterRule
                    {
                        IncludeFiles = $"*{text}*"
                    });
                    SelectedItems.Clear();
                    foreach (var file in ItemsSource.OfType<SimpleFileInfo>().Where(p => helper.IsMatched(p)))
                    {
                        SelectedItems.Add(file);
                    }

                    if (SelectedItems.Count > 0)
                    {
                        ScrollIntoView(SelectedItems[0], Columns[0]);
                        await HostServices.GetRequiredService<IDialogService>()
                            .ShowOkDialogAsync("搜索", $"搜索到{SelectedItems.Count}条记录，已全部选中");
                    }
                    else
                    {
                        await HostServices.GetRequiredService<IDialogService>()
                            .ShowWarningDialogAsync("搜索", $"没有搜索到任何记录");
                    }
                }
            }

            //筛选
            if (btnFilter != null)
            {
                var filterGrid = (btnFilter.Flyout as Flyout)?.Content as Grid;
                Debug.Assert(filterGrid != null);
                var filterPanel = filterGrid.Children[0] as FileFilterPanel;
                Debug.Assert(filterPanel != null);
                filterPanel.Filter = new FileFilterRule();
                var filterButton = filterGrid.Children[1] as Button;
                Debug.Assert(filterButton != null);
                filterButton.Click += (_, _) => Filter();

                async void Filter()
                {
                    var helper = new FileFilterHelper(filterPanel.Filter);
                    int count = 0;
                    foreach (var file in ItemsSource.OfType<SimpleFileInfo>())
                    {
                        if (helper.IsMatched(file))
                        {
                            file.SetChecked(true);
                            count++;
                        }
                        else
                        {
                            file.SetChecked(false);
                        }
                    }

                    if (count > 0)
                    {
                        await HostServices.GetRequiredService<IDialogService>()
                            .ShowOkDialogAsync("筛选", $"筛选到{count}条记录，已全部勾选");
                    }
                    else
                    {
                        await HostServices.GetRequiredService<IDialogService>()
                            .ShowWarningDialogAsync("筛选", $"没有筛选到任何记录");
                    }
                }
            }
        }
        else
        {
            //删除占位
            var stk = e.NameScope.Find<StackPanel>("PART_DataGridButtons");
            if (stk != null)
            {
                ((Grid)stk.Parent)?.Children.Remove(stk);
            }
        }
    }

    #endregion

    #region 自动生成DataGridColumn

    public virtual string ColumnIsCheckedHeader { get; init; } = "";

    public virtual double ColumnIsCheckedIndex { get; init; } = 0.1;

    public virtual string ColumnLengthHeader { get; init; } = "文件大小";

    public virtual double ColumnLengthIndex { get; init; } = 0.5;

    public virtual double ColumnLengthMaxWidth { get; init; } = 120;

    public virtual string ColumnMessageHeader { get; init; } = "信息";

    public virtual double ColumnMessageIndex { get; init; } = 999;

    public virtual DataGridLength ColumnMessageWidth { get; init; } = new DataGridLength(400);

    public virtual string ColumnNameHeader { get; init; } = "文件名";

    public virtual double ColumnNameIndex { get; init; } = 0.3;

    public virtual DataGridLength ColumnNameWidth { get; init; } = new DataGridLength(400);

    public virtual string ColumnPathHeader { get; init; } = "路径";

    public virtual double ColumnPathIndex { get; init; } = 0.4;

    public virtual DataGridLength ColumnPathWidth { get; init; } = new DataGridLength(400);

    public virtual string ColumnStatusHeader { get; init; } = "状态";

    public virtual double ColumnStatusIndex { get; init; } = 0.2;

    public virtual string ColumnTimeHeader { get; init; } = "修改时间";

    public virtual double ColumnTimeIndex { get; init; } = 0.6;


    protected virtual (double Index, Func<DataGridColumn> Func)[] PresetColumns =>
    [
        (ColumnIsCheckedIndex, GetIsCheckedColumn),
        (ColumnStatusIndex, GetProcessStatusColumn),
        (ColumnNameIndex, GetNameColumn),
        (ColumnPathIndex, GetPathColumn),
        (ColumnLengthIndex, GetLengthColumn),
        (ColumnTimeIndex, GetTimeColumn),
        (ColumnMessageIndex, GetMessageColumn),
    ];

    protected virtual DataGridColumn GetIsCheckedColumn()
    {
        var column = new DataGridTemplateColumn
        {
            CanUserResize = false,
            CanUserReorder = false,
            CanUserSort = false,
            Header = ColumnIsCheckedHeader,
            SortMemberPath = nameof(SimpleFileInfo.IsChecked)
        };
        var cellTemplate = new FuncDataTemplate<SimpleFileInfo>((value, namescope) =>
        {
            var rootPanel = this.GetLogicalAncestors().OfType<VerticalTwoStepPanelBase>().FirstOrDefault();
            return new ContentControl
            {
                Content = new CheckBox()
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    [!ToggleButton.IsCheckedProperty] = new Binding(nameof(SimpleFileInfo.IsChecked)),
                    [!IsEnabledProperty] = new Binding("DataContext.IsWorking") //执行命令时，这CheckBox不可以Enable
                        { Source = rootPanel, Converter = InverseBoolConverter },
                },
                [!IsEnabledProperty] = new Binding(nameof(SimpleFileInfo.CanCheck)), //套两层控件，实现任一禁止选择则不允许选择
                [!OpacityProperty] = new Binding(nameof(SimpleFileInfo.CanCheck)) { Converter = BoolToOpacityConverter }
            };
        });

        column.CellTemplate = cellTemplate;
        return column;
    }

    protected virtual DataGridColumn GetLengthColumn()
    {
        return new DataGridTextColumn()
        {
            Header = ColumnLengthHeader,
            Binding = new Binding(".")
                { Converter = FileDirLength2StringConverter, Mode = BindingMode.OneWay },
            SortMemberPath = nameof(SimpleFileInfo.Length),
            IsReadOnly = true,
            MaxWidth = ColumnLengthMaxWidth,
            CellStyleClasses = { "Right" }
        };
    }

    protected virtual DataGridColumn GetMessageColumn()
    {
        return new DataGridTextColumn()
        {
            Header = ColumnMessageHeader,
            Binding = new Binding(nameof(SimpleFileInfo.Message)),
            IsReadOnly = true,
            Width = ColumnMessageWidth
        };
    }

    protected virtual DataGridColumn GetNameColumn()
    {
        return new DataGridTextColumn()
        {
            Header = ColumnNameHeader,
            Binding = new Binding(nameof(SimpleFileInfo.Name)),
            IsReadOnly = true,
            Width = ColumnNameWidth,
        };
    }

    protected virtual DataGridColumn GetPathColumn()
    {
        return new DataGridTextColumn()
        {
            Header = ColumnPathHeader,
            Binding = new Binding(nameof(SimpleFileInfo.RelativePath)),
            IsReadOnly = true,
            Width = ColumnPathWidth
        };
    }

    protected virtual DataGridColumn GetProcessStatusColumn()
    {
        var column = new DataGridLightColumn()
        {
            Header = ColumnStatusHeader,
            MaxWidth = 200,
            FillBinding = new Binding(nameof(SimpleFileInfo.Status)) { Converter = ProcessStatusColorConverter },
            SortMemberPath = nameof(SimpleFileInfo.Status)
        };

        return column;
    }

    protected virtual DataGridColumn GetTimeColumn()
    {
        return new DataGridTextColumn()
        {
            Header = ColumnTimeHeader,
            Binding = new Binding(nameof(SimpleFileInfo.Time))
            {
                Converter = DateTimeConverter,
                Mode = BindingMode.OneWay
            },
            IsReadOnly = true,
            CanUserResize = false
        };
    }

    private void GenerateColumns()
    {
        int columnCount = Columns.Count;
        //插入的，从后往前插，这样不会打乱顺序
        var ordered1 = PresetColumns
            .Where(p => p.Index >= 0)
            .Where(p => p.Index < columnCount)
            .OrderByDescending(p => p.Index);

        //追加的，按序号从小到大调用Add方法
        var ordered2 = PresetColumns
            .Where(p => p.Index >= 0)
            .Where(p => p.Index >= columnCount)
            .OrderBy(p => p.Index);

        foreach (var column in ordered1)
        {
            Columns.Insert((int)column.Index, column.Func());
        }

        foreach (var column in ordered2)
        {
            Columns.Add(column.Func());
        }
    }

    #endregion

    #region 详情面板

    private int popupVersion;

    private void TryClosePopupWhenLostFocus()
    {
        if (TopLevel.GetTopLevel(this)?.IsFocused == true || IsFocused || detailPopup.IsFocused)
        {
            Debug.WriteLine("不关闭Popup（窗口、DataGrid或Popup被Focused）");
            return;
        }

        var f = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (f is Control c && c.GetVisualAncestors().Any(p => p.Name == "PART_PopupBorder"))
        {
            Debug.WriteLine("不关闭Popup（内部控件被Focused）");
            return;
        }

        // if (detailPopup.IsPointerOverPopup || detailPopup.IsPointerOver)
        // {
        //     Debug.WriteLine("不关闭Popup（鼠标在Popup上）");
        //     return;
        // }

        // if (f != null)
        // {
        //     Debug.WriteLine($"不关闭Popup（当前Focus：{f}）");
        //     return;
        // }

        Debug.WriteLine("关闭Popup");
        // if (TopLevel.GetTopLevel(this)?.IsFocused == false)
        // {
        //     //如果窗口失去焦点，直接关闭
        //     Debug.WriteLine("窗口失去焦点，直接关闭Popup");
        //     detailPopup.Close();
        // }
        // else
        // {
        // Debug.WriteLine("窗口未失去焦点，延迟关闭Popup");
        var currentVersion = popupVersion;
        Task.Delay(100).ContinueWith(_ =>
        {
            //切换选择的文件时，焦点会短暂离开Popup。此时若直接关闭，会导致闪烁。
            if (currentVersion == popupVersion) //期间没有新的Popup打开
            {
                detailPopup.Close();
            }
        }, TaskScheduler.FromCurrentSynchronizationContext());
        // }
    }

    private void TryOpenPopupWhenSelectionChanged()
    {
        if (IsRowDetailsPopupVisible && SelectedItems.Count == 1)
        {
            // var row = this.GetVisualDescendants()
            //     .OfType<DataGridRow>()
            //     .FirstOrDefault(r => r.IsSelected);
            // Debug.Assert(row != null);
            // if (row != null)
            // {
            // detailPopup.PlacementTarget = row;
            Interlocked.Increment(ref popupVersion);
            Debug.WriteLine("打开Popup");
            detailPopup.Open();
            Focus(); //将焦点重新回到DataGrid
            // }
        }
        else
        {
            detailPopup.Close();
        }
    }

    private void UpdatePopupMaxWidth(double width)
    {
        detailPopup?.MaxWidth = width;
    }

    #endregion

    #region 事件

    protected override void OnInitialized()
    {
        base.OnInitialized();
        GenerateColumns();
    }


    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        TryClosePopupWhenLostFocus();
    }

    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        base.OnSelectionChanged(e);
        TryOpenPopupWhenSelectionChanged();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdatePopupMaxWidth(e.NewSize.Width);
    }

    private void SetAutoScrollToSelectedItem()
    {
        this.GetObservable(SelectedItemProperty).Subscribe(item =>
        {
            if (item != null)
            {
                ScrollIntoView(item, null);
            }
        });
    }

    private void SimpleFileDataGrid_DoubleTapped(object sender, TappedEventArgs e)
    {
        if (e.Source is Visual { DataContext: SimpleFileInfo file })
        {
            // OnFileDoubleTapped(file);
        }
    }

    #endregion
}