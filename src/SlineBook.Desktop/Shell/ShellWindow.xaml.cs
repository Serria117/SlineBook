using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Desktop.Views;
using SlineBook.Domain.Datasets;
using SlineBook.UI.Shell;

namespace SlineBook.Desktop.Shell;

/// <summary>
/// Main window (mockup 02): custom title bar with menu, Ctrl+K search, dataset and fiscal-year switches; module
/// sidebar; MDI tab strip over one BlazorWebView per tab; status bar.
/// </summary>
public partial class ShellWindow : Window
{
    private readonly ShellViewModel _viewModel;
    private readonly ShellService _shell;
    private readonly IQueryHandler<OpenDatasetQuery, Result<DatasetSession>> _openDataset;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.5) };
    private bool _closeConfirmed;

    public ShellWindow(
        ShellViewModel viewModel,
        ShellService shell,
        IQueryHandler<OpenDatasetQuery, Result<DatasetSession>> openDataset)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _shell = shell;
        _openDataset = openDataset;
        DataContext = viewModel;

        _shell.CommandPaletteRequested += OnPaletteRequested;
        _shell.DatasetRefreshHandler = RefreshDatasetAsync;
        _shell.ToastRequested += OnToastRequested;
        _shell.Tabs.Changed += OnTabsChanged;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.IsOpen = false;
        };
        UpdateMaximizedMargin();
        StateChanged += (_, _) => UpdateMaximizedMargin();
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _shell.CommandPaletteRequested -= OnPaletteRequested;
            _shell.ToastRequested -= OnToastRequested;
            _shell.Tabs.Changed -= OnTabsChanged;
            _shell.DatasetRefreshHandler = null;
        };
    }

    private void UpdateMaximizedMargin() =>
        RootBorder.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);

    /// <summary>Shows the shell for an opened dataset and opens the dashboard tab.</summary>
    public void Open(DatasetSession session)
    {
        _shell.Attach(this, TabHost, session);
        _viewModel.Initialize(session);
        Title = $"{UiText.AppName} – {session.Alias}";
        BuildMenu();
        _shell.OpenModule("dashboard");
        _shell.SetTabPinned("dashboard", true);
    }

    private void QuickCreateButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = QuickCreateButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var subStyle = (Style)FindResource("SubMenuItem");
        foreach (var entry in _viewModel.QuickCreateItems)
        {
            var item = new MenuItem { Header = $"{entry.Title}  ({entry.Code})", Style = subStyle, Foreground = (Brush)FindResource("SbText") };
            item.Click += (_, _) => _viewModel.QuickCreateCommand.Execute(entry);
            menu.Items.Add(item);
        }

        menu.IsOpen = menu.Items.Count > 0;
    }

    private void BuildMenu()
    {
        MainMenu.Items.Clear();
        var text = (Brush)FindResource("SbText");
        var topStyle = (Style)FindResource("TopMenuItem");
        var subStyle = (Style)FindResource("SubMenuItem");

        MenuItem Top(string header) => new() { Header = header, Style = topStyle };
        MenuItem Sub(string header, Action action, string? gesture = null)
        {
            var item = new MenuItem { Header = header, Style = subStyle, Foreground = text, InputGestureText = gesture ?? string.Empty };
            item.Click += (_, _) => action();
            return item;
        }

        var file = Top(UiText.MenuFile);
        file.Items.Add(Sub(UiText.SwitchDataset, SwitchDataset));
        file.Items.Add(Sub(UiText.ChangeFiscalYear, ChangeFiscalYear));
        file.Items.Add(new Separator());
        file.Items.Add(Sub(UiText.CloseAllTabs, () => _ = _shell.CloseAllTabsAsync()));
        file.Items.Add(new Separator());
        file.Items.Add(Sub(UiText.Exit, Close, "Alt+F4"));
        MainMenu.Items.Add(file);

        var allItems = _viewModel.MenuGroups.SelectMany(g => g.Items).ToList();

        // Hierarchical menu: a workspace is a submenu of its sub-tabs; the extension modules share one submenu.
        MenuItem Entry(NavItem item)
        {
            var children = allItems.Where(i => i.Module.ParentId == item.Module.Id).ToList();
            if (children.Count == 0)
            {
                var moduleId = item.Module.Id;
                return Sub(item.Title, () => _shell.OpenModule(moduleId));
            }

            var parent = new MenuItem { Header = item.Title, Style = subStyle, Foreground = text };
            foreach (var child in children)
            {
                var childId = child.Module.Id;
                parent.Items.Add(Sub(child.Title, () => _shell.OpenModule(childId)));
            }

            return parent;
        }

        foreach (var title in new[] { UiText.MenuBusiness, UiText.MenuReports, UiText.MenuUtilities })
        {
            var top = Top(title);
            var extensions = new MenuItem { Header = SlineBook.UI.UiText.GroupExtensions, Style = subStyle, Foreground = text };
            foreach (var item in allItems.Where(i => i.Module.MenuGroup == title && i.Module.ParentId is null))
            {
                if (item.Module.Group == SlineBook.UI.UiText.GroupExtensions)
                {
                    extensions.Items.Add(Entry(item));
                }
                else
                {
                    top.Items.Add(Entry(item));
                }
            }

            if (extensions.Items.Count > 0)
            {
                top.Items.Add(extensions);
            }

            if (top.Items.Count > 0)
            {
                MainMenu.Items.Add(top);
            }
        }

        var help = Top(UiText.MenuHelp);
        help.Items.Add(Sub(UiText.About, () => MessageBox.Show(this, UiText.AboutText, UiText.AppName, MessageBoxButton.OK, MessageBoxImage.Information)));
        MainMenu.Items.Add(help);
    }

    private void OnSearchClick(object sender, RoutedEventArgs e) => _viewModel.ShowPaletteCommand.Execute(null);

    private void OnSwitchDataset(object sender, RoutedEventArgs e) => SwitchDataset();

    /// <summary>Changing the company or the dataset closes every tab, so it waits for long work to finish.</summary>
    private bool RefuseWhileBusy()
    {
        if (!_shell.IsBusy)
        {
            return false;
        }

        MessageBox.Show(this, UiText.BusyCannotSwitchDataset, UiText.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    private void OnChangeFiscalYear(object sender, RoutedEventArgs e) => ChangeFiscalYear();

    /// <summary>Closes all tabs and returns to the login window, still signed in, at the company/dataset step.</summary>
    private async void SwitchDataset()
    {
        if (RefuseWhileBusy())
        {
            return;
        }

        var current = _shell.Session;
        var hasUnsaved = _shell.Tabs.Tabs.Any(t => t.IsDirty);
        var message = hasUnsaved ? UiText.ConfirmSwitchDatasetUnsaved : UiText.ConfirmSwitchDataset;
        if (!await _shell.ConfirmAsync(message, UiText.SwitchDataset.TrimEnd('…')))
        {
            return;
        }

        if (!await _shell.CloseAllTabsAsync(includePinned: true))
        {
            return;
        }

        _shell.Detach();
        var login = App.Services.GetRequiredService<LoginWindow>();
        App.ShutdownWhenLastWindowCloses(login);
        System.Windows.Application.Current.MainWindow = login;
        login.ResumeSignedIn(current?.CompanyId, current?.DatasetId);
        login.Show();
        _closeConfirmed = true;
        Close();
    }

    private async void ChangeFiscalYear()
    {
        if (RefuseWhileBusy())
        {
            return;
        }

        if (_shell.Session is not { } session)
        {
            return;
        }

        var year = FiscalYearDialog.Ask(this, session);
        if (year is null || year == session.FiscalYear.Year)
        {
            return;
        }

        var hasUnsaved = _shell.Tabs.Tabs.Any(t => t.IsDirty);
        var message = string.Format(System.Globalization.CultureInfo.CurrentCulture, hasUnsaved ? UiText.ConfirmChangeFiscalYearUnsaved : UiText.ConfirmChangeFiscalYear, year);
        if (!await _shell.ConfirmAsync(message, UiText.ChangeFiscalYear.TrimEnd('…')))
        {
            return;
        }

        var opened = await _openDataset.HandleAsync(new OpenDatasetQuery(session.DatasetId, year));
        if (opened.IsFailure)
        {
            MessageBox.Show(this, opened.Error!.Message, UiText.ErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!await _shell.CloseAllTabsAsync(includePinned: true))
        {
            return;
        }

        _shell.ReplaceSession(opened.Value);
        _viewModel.Initialize(opened.Value);
        _shell.OpenModule("dashboard");
        _shell.SetTabPinned("dashboard", true);
    }

    /// <summary>Reloads the session of the open dataset and fiscal year, then rebuilds sidebar and menu (tabs stay open).</summary>
    private async Task RefreshDatasetAsync()
    {
        if (_shell.Session is not { } session)
        {
            return;
        }

        var opened = await _openDataset.HandleAsync(new OpenDatasetQuery(session.DatasetId, session.FiscalYear.Year));
        if (opened.IsFailure)
        {
            return;
        }

        _shell.UpdateSession(opened.Value);
        _viewModel.Initialize(opened.Value);
        BuildMenu();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_shell.IsBusy)
        {
            e.Cancel = true;
            MessageBox.Show(this, UiText.BusyCannotCloseApp, UiText.BusyTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_closeConfirmed || !_shell.Tabs.Tabs.Any(t => t.IsDirty))
        {
            return;
        }

        e.Cancel = true;
        if (await _shell.CloseAllTabsAsync(includePinned: true))
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindow(object sender, RoutedEventArgs e) => Close();

    private void OnTabClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TabHeader tab })
        {
            _viewModel.ActivateTabCommand.Execute(tab);
        }
    }

    private void OnTabMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is FrameworkElement { Tag: TabHeader tab })
        {
            _viewModel.CloseTabCommand.Execute(tab);
            e.Handled = true;
        }
    }

    private void OnTabRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TabHeader tab } element)
        {
            return;
        }

        var text = (Brush)FindResource("SbText");
        var subStyle = (Style)FindResource("SubMenuItem");

        MenuItem Item(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, Style = subStyle, Foreground = text, IsEnabled = enabled };
            item.Click += (_, _) => action();
            return item;
        }

        var menu = new ContextMenu { PlacementTarget = element };
        menu.Items.Add(Item(tab.IsPinned ? UiText.UnpinTab : UiText.PinTab, () => _viewModel.TogglePinTabCommand.Execute(tab)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(UiText.CloseTab, () => _viewModel.CloseTabCommand.Execute(tab), enabled: !tab.IsPinned));
        menu.Items.Add(Item(UiText.CloseOtherTabs, () => _viewModel.CloseOtherTabsCommand.Execute(tab)));
        menu.Items.Add(Item(UiText.CloseTabsToRight, () => _viewModel.CloseTabsToRightCommand.Execute(tab)));
        menu.Items.Add(Item(UiText.CloseAllTabs, () => _viewModel.CloseAllUnpinnedTabsCommand.Execute(null)));
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OnTabStripMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TabScrollViewer.ScrollableWidth <= 0)
        {
            return;
        }

        var target = Math.Clamp(TabScrollViewer.HorizontalOffset - (e.Delta / 2.0), 0, TabScrollViewer.ScrollableWidth);
        TabScrollViewer.ScrollToHorizontalOffset(target);
        e.Handled = true;
    }

    private void OnScrollTabsLeft(object sender, RoutedEventArgs e) =>
        TabScrollViewer.ScrollToHorizontalOffset(Math.Max(0, TabScrollViewer.HorizontalOffset - 180));

    private void OnScrollTabsRight(object sender, RoutedEventArgs e) =>
        TabScrollViewer.ScrollToHorizontalOffset(Math.Min(TabScrollViewer.ScrollableWidth, TabScrollViewer.HorizontalOffset + 180));

    private void OnTabScrollChanged(object sender, EventArgs e) => UpdateTabOverflowVisuals();

    private void OnToggleTabList(object sender, RoutedEventArgs e) => TabListPopup.IsOpen = !TabListPopup.IsOpen;

    private void OnTabListItemClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TabHeader tab })
        {
            _viewModel.ActivateTabCommand.Execute(tab);
            TabListPopup.IsOpen = false;
        }
    }

    private void OnPopupCloseOtherTabs(object sender, RoutedEventArgs e)
    {
        TabListPopup.IsOpen = false;
        _viewModel.CloseOtherTabsCommand.Execute(null);
    }

    private void OnPopupCloseAllTabs(object sender, RoutedEventArgs e)
    {
        TabListPopup.IsOpen = false;
        _viewModel.CloseAllUnpinnedTabsCommand.Execute(null);
    }

    private void OnTabsChanged(object? sender, EventArgs e) =>
        _ = Dispatcher.InvokeAsync(ScrollActiveTabIntoView, DispatcherPriority.Loaded);

    private void ScrollActiveTabIntoView()
    {
        TabItemsControl.UpdateLayout();
        var active = _viewModel.Tabs.FirstOrDefault(t => t.IsActive);
        if (active is not null && TabItemsControl.ItemContainerGenerator.ContainerFromItem(active) is FrameworkElement container)
        {
            var left = container.TranslatePoint(new Point(0, 0), TabItemsControl).X;
            var right = left + container.ActualWidth;
            var viewLeft = TabScrollViewer.HorizontalOffset;
            var viewRight = viewLeft + TabScrollViewer.ViewportWidth;

            if (left < viewLeft)
            {
                TabScrollViewer.ScrollToHorizontalOffset(Math.Max(0, left - 8));
            }
            else if (right > viewRight)
            {
                TabScrollViewer.ScrollToHorizontalOffset(Math.Min(TabScrollViewer.ScrollableWidth, right - TabScrollViewer.ViewportWidth + 16));
            }
        }

        UpdateTabOverflowVisuals();
    }

    private void UpdateTabOverflowVisuals()
    {
        var hasOverflow = TabScrollViewer.ScrollableWidth > 1;
        var vis = hasOverflow ? Visibility.Visible : Visibility.Collapsed;
        TabScrollLeftBtn.Visibility = vis;
        TabScrollRightBtn.Visibility = vis;
        TabOverflowSep.Visibility = vis;

        var canLeft = hasOverflow && TabScrollViewer.HorizontalOffset > 1;
        var canRight = hasOverflow && TabScrollViewer.HorizontalOffset < TabScrollViewer.ScrollableWidth - 1;
        TabScrollLeftBtn.IsEnabled = canLeft;
        TabScrollRightBtn.IsEnabled = canRight;
        TabFadeLeft.Visibility = canLeft ? Visibility.Visible : Visibility.Collapsed;
        TabFadeRight.Visibility = canRight ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPaletteRequested(object? sender, EventArgs e)
    {
        Activate();
        _viewModel.ShowPaletteCommand.Execute(null);
    }

    private void OnPaletteOpened(object? sender, EventArgs e)
    {
        Palette.HorizontalOffset = Math.Max(0, (TabHost.ActualWidth - 580) / 2);
        Palette.VerticalOffset = 24;
        PaletteBox.Focus();
        Keyboard.Focus(PaletteBox);
    }

    private void OnPaletteKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _viewModel.MovePaletteSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MovePaletteSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                _viewModel.RunPaletteSelectionCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                _viewModel.IsPaletteOpen = false;
                e.Handled = true;
                break;
        }

        if (PaletteList.SelectedItem is { } selected)
        {
            PaletteList.ScrollIntoView(selected);
        }
    }

    private void OnPaletteListClick(object sender, MouseButtonEventArgs e) => _viewModel.RunPaletteSelectionCommand.Execute(null);

    private void OnToastRequested(object? sender, (string Message, ToastKind Kind) toast)
    {
        ToastText.Text = toast.Message;
        ToastBorder.Background = toast.Kind switch
        {
            ToastKind.Success => (Brush)FindResource("SbSuccess"),
            ToastKind.Warning => (Brush)FindResource("SbWarning"),
            ToastKind.Error => (Brush)FindResource("SbDanger"),
            _ => (Brush)FindResource("SbTitleBar"),
        };
        ToastBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Toast.HorizontalOffset = Math.Max(0, StatusBar.ActualWidth - ToastBorder.DesiredSize.Width - 16);
        Toast.IsOpen = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}

/// <summary>Small dialog listing the fiscal years from the accounting start date to next year.</summary>
internal static class FiscalYearDialog
{
    public static int? Ask(Window owner, DatasetSession session)
    {
        var startMonth = session.FiscalYear.StartMonth;
        var first = FiscalYear.Containing(session.AccountingStartDate, startMonth).Year;
        var last = Math.Max(FiscalYear.Containing(DateOnly.FromDateTime(DateTime.Today), startMonth).Year, session.FiscalYear.Year) + 1;
        var years = Enumerable.Range(first, Math.Max(1, last - first + 1)).Reverse().ToList();

        var combo = new ComboBox { ItemsSource = years, SelectedItem = session.FiscalYear.Year, Margin = new Thickness(0, 0, 0, 8) };
        var ok = new Button { Content = UiText.Ok, IsDefault = true, Style = (Style)owner.FindResource("SbPrimaryButton"), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = UiText.Cancel, IsCancel = true, Style = (Style)owner.FindResource("SbButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(combo);
        panel.Children.Add(new TextBlock { Text = UiText.FiscalYearHint, Style = (Style)owner.FindResource("SbHint") });
        panel.Children.Add(buttons);

        var dialog = new Window
        {
            Title = UiText.FiscalYearTitle,
            Owner = owner,
            Width = 340,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Style = (Style)owner.FindResource("SbWindow"),
            Content = panel,
        };
        ok.Click += (_, _) => dialog.DialogResult = true;

        return dialog.ShowDialog() == true && combo.SelectedItem is int year
            ? year
            : null;
    }
}
