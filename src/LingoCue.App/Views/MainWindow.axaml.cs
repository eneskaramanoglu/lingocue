using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using LingoCue.App.ViewModels;

namespace LingoCue.App.Views;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;

    // Used by the XAML previewer.
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // Tunnel so playback shortcuts work regardless of which control has focus
        // (text inputs keep their own arrow/space handling).
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);

        CueGrid.SelectionChanged += (_, _) =>
        {
            if (CueGrid.SelectedItem is { } item && CueGrid.IsLoaded)
            {
                CueGrid.ScrollIntoView(item);
            }
        };
    }

    public MainWindow(MainViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        viewModel.ShowShortcuts = () => OnShowShortcuts(this, new RoutedEventArgs());
        viewModel.ShowAbout = () => OnShowAbout(this, new RoutedEventArgs());
        viewModel.CloseWindow = () =>
        {
            _closeConfirmed = true;
            Close();
        };
        SetUpTitleBar(viewModel);
        if (viewModel.Editor is { } editor)
        {
            SyncGridSelection(editor);

            // Ctrl+B splits at the caret when the text box has focus.
            editor.TextCaret = () => CueTextBox.IsFocused ? CueTextBox.CaretIndex : null;

            // Opening the find bar puts the caret in the search box with its text selected.
            editor.FindOpened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                FindBox.Focus();
                FindBox.SelectAll();
            });
        }
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    // ---------------------------------------------------------------- title bar

    /// <summary>Three 45 px window buttons with 2 px between them (Avalonia's Fluent theme draws them).</summary>
    private const double WindowButtonsWidth = 139;

    /// <summary>The three lights of a Mac window and the space around them.</summary>
    private const double TrafficLightsWidth = 76;

    /// <summary>A Mac bar is lower: the system places its lights near the top edge, not in the middle of ours.</summary>
    private const double MacBarHeight = 40;

    private bool _isMac;
    private bool _menuRefreshQueued;

    private void SetUpTitleBar(MainViewModel viewModel)
    {
        _isMac = viewModel.IsMac;
        if (_isMac)
        {
            AppBar.Height = MacBarHeight;
            ExtendClientAreaTitleBarHeightHint = MacBarHeight;
            NativeMenu.SetMenu(this, AppMenu.ToNativeMenu(MacEntries(viewModel)));
            if (Application.Current is { } app && NativeMenu.GetMenu(app) is { } applicationMenu)
            {
                AppMenu.ConnectApplicationMenu(applicationMenu, viewModel);
            }
        }
        else
        {
            MenuButton.Flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            RefreshMenu();
        }

        // The recent files are the only part of the menu that changes. The list is refilled entry by entry: refresh once.
        viewModel.RecentFiles.CollectionChanged += (_, _) =>
        {
            if (!_menuRefreshQueued)
            {
                _menuRefreshQueued = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(RefreshMenu);
            }
        };
        UpdateTitleBar();
    }

    /// <summary>
    /// The system menu gets ⌘Z before the window does, so it has to do what the window would: undo the typing in a
    /// text box first, and the project otherwise.
    /// </summary>
    private IReadOnlyList<MenuEntry> MacEntries(MainViewModel viewModel)
        => AppMenu.Entries(viewModel, mac: true,
            undo: new RelayCommand(() =>
            {
                if (FocusManager?.GetFocusedElement() is TextBox { CanUndo: true } box)
                {
                    box.Undo();
                }
                else if (viewModel.UndoCommand.CanExecute(null))
                {
                    viewModel.UndoCommand.Execute(null);
                }
            }),
            redo: new RelayCommand(() =>
            {
                if (FocusManager?.GetFocusedElement() is TextBox { CanRedo: true } box)
                {
                    box.Redo();
                }
                else if (viewModel.RedoCommand.CanExecute(null))
                {
                    viewModel.RedoCommand.Execute(null);
                }
            }));

    private void RefreshMenu()
    {
        _menuRefreshQueued = false;
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        if (_isMac)
        {
            if (NativeMenu.GetMenu(this) is { } menu)
            {
                AppMenu.Fill(menu, MacEntries(viewModel));
            }

            return;
        }

        var entries = AppMenu.Entries(viewModel, mac: false);
        MenuBar.ItemsSource = AppMenu.ToMenuItems(entries);
        ((MenuFlyout)MenuButton.Flyout!).ItemsSource = AppMenu.ToMenuItems(entries);
    }

    /// <summary>Room for the system's buttons, and what the bar shows at this width.</summary>
    private void UpdateTitleBar()
    {
        // Full screen has no window buttons, and without our own title bar the system draws its bar above ours.
        var underSystemButtons = IsExtendedIntoWindowDecorations && WindowState != WindowState.FullScreen;
        AppBarLayout.Inset = _isMac
            ? new Thickness(underSystemButtons ? TrafficLightsWidth : 14, 0, 12, 0)
            : new Thickness(14, 0, underSystemButtons ? WindowButtonsWidth + 8 : 12, 0);
        var density = AppBarDensity.For(Bounds.Width, menuInWindow: !_isMac);
        SearchWords.IsVisible = density.SearchWords;
        AppName.IsVisible = density.AppName;
        MenuBar.IsVisible = density.FullMenu;
        MenuButton.IsVisible = !_isMac && !density.FullMenu;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (AppBarLayout is not null &&
            (change.Property == BoundsProperty || change.Property == WindowStateProperty || change.Property == IsExtendedIntoWindowDecorationsProperty))
        {
            UpdateTitleBar();
        }
    }

    /// <summary>
    /// Keeps the grid's selection and <see cref="SubtitleEditorViewModel.SelectedCue"/> in step. Not a
    /// two-way binding: when another tab is shown the grid is unloaded and clears its selection, which
    /// must not clear the line selected in the editor (the timeline and the Kontrol tab use it).
    /// </summary>
    private void SyncGridSelection(SubtitleEditorViewModel editor)
    {
        var syncing = false;
        void Push()
        {
            if (!ReferenceEquals(CueGrid.SelectedItem, editor.SelectedCue))
            {
                syncing = true;
                try
                {
                    CueGrid.SelectedItem = editor.SelectedCue;
                }
                finally
                {
                    syncing = false;
                }
            }
        }

        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SubtitleEditorViewModel.SelectedCue) or nameof(SubtitleEditorViewModel.VisibleCues))
            {
                Push();
            }
        };
        CueGrid.SelectionChanged += (_, _) =>
        {
            // Only a row the user picked counts; "nothing selected" comes from unloading or a list reset.
            if (!syncing && CueGrid.SelectedItem is CueViewModel row && !ReferenceEquals(row, editor.SelectedCue))
            {
                editor.SelectedCue = row;
            }
        };
        CueGrid.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(Push);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || ViewModel is not { } vm || (!vm.IsDirty && !vm.CanCancel && vm.RenderQueue is not { IsBusy: true }))
        {
            return;
        }

        // Ask asynchronously, then close again if the user did not cancel.
        e.Cancel = true;
        if (await vm.ConfirmCloseAsync())
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private static void OnDragOver(object? sender, DragEventArgs e)
        => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var path = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
        if (path is not null && ViewModel is { } vm)
        {
            e.Handled = true;
            await vm.OpenFileAsync(path);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // The command box is open: it has the keyboard to itself.
        if (ViewModel?.CommandBox.IsOpen == true)
        {
            return;
        }

        // The find box: Enter = next match, Shift+Enter = previous, Esc = close.
        if (ReferenceEquals(e.Source, FindBox) && ViewModel?.Editor is { } editor)
        {
            if (e.Key == Key.Enter)
            {
                (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? editor.FindPreviousCommand : editor.FindNextCommand).Execute(null);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape)
            {
                editor.CloseFindCommand.Execute(null);
                CueGrid.Focus();
                e.Handled = true;
                return;
            }
        }

        // Line shortcuts with Ctrl/⌘ work everywhere, also while typing (Ctrl+B splits at the caret).
        var command = ViewModel?.Editor is { } lines && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            && !e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            ? e.Key switch
            {
                Key.Enter => lines.AddCueCommand,
                Key.B => lines.SplitCueCommand,
                Key.M => lines.MergeWithNextCommand,
                _ => null,
            }
            : null;
        if (Run(command, e))
        {
            return;
        }

        // The style sliders and the subtitle on the picture use the arrows (and Enter, Esc) themselves.
        if (UsesOwnKeys(e))
        {
            return;
        }

        // Enter in a single-line box (start/end time) commits it by moving focus to the list.
        if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false })
        {
            CueGrid.Focus();
            e.Handled = true;
            return;
        }

        // Everything below is inactive while typing in a text box.
        if (e.Source is TextBox)
        {
            return;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (ViewModel?.Editor is { } editor2)
        {
            // [ and ] by the typed symbol: on a Turkish keyboard they are AltGr+8 / AltGr+9.
            command = e.KeySymbol switch
            {
                "[" => editor2.SetStartToPlayheadCommand,
                "]" => editor2.SetEndToPlayheadCommand,
                _ => e.KeyModifiers.HasFlag(KeyModifiers.Alt) && !e.KeyModifiers.HasFlag(KeyModifiers.Control) ? e.Key switch
                {
                    Key.Left when shift => editor2.NudgeStartBackCommand,
                    Key.Right when shift => editor2.NudgeStartForwardCommand,
                    Key.Left => editor2.NudgeBackCommand,
                    Key.Right => editor2.NudgeForwardCommand,
                    _ => null,
                } : null,
            };
            if (Run(command, e))
            {
                return;
            }
        }

        if (ViewModel?.Player is not { IsLoaded: true } player || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return;
        }

        command = e.Key switch
        {
            Key.Space => player.TogglePlayPauseCommand,
            Key.Left when shift => player.FrameBackCommand,
            Key.Right when shift => player.FrameForwardCommand,
            Key.Left => player.JumpBackCommand,
            Key.Right => player.JumpForwardCommand,
            _ => null,
        };

        Run(command, e);
    }

    private static bool UsesOwnKeys(KeyEventArgs e)
        => e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Enter or Key.Escape
           && (e.Source is SubtitleHandleOverlay || (e.Source as Visual)?.FindAncestorOfType<NumberSlider>() is not null);

    /// <summary>Runs the command for a shortcut; the key counts as handled whenever a command matched.</summary>
    private static bool Run(System.Windows.Input.ICommand? command, KeyEventArgs e)
    {
        if (command is null)
        {
            return false;
        }

        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        e.Handled = true;
        return true;
    }

    private async void OnShowShortcuts(object? sender, RoutedEventArgs e) => await new ShortcutsDialog().ShowDialog(this);

    private async void OnShowAbout(object? sender, RoutedEventArgs e) => await new AboutDialog().ShowDialog(this);
}
