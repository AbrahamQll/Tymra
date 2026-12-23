using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tymra.Core;
using Windows.Storage.Pickers;
using WinRT.Interop;
using XamlPath = Microsoft.UI.Xaml.Shapes.Path;

namespace Tymra.UI
{
    public record ConnectedTargetDisplayItem(
        Guid TargetId,
        string TargetTitle,
        string ConnectionTag
    );

    public class PipelineNodeViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _title = "Step";
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        private string _formattedRemainingTime = "00:05:00";
        public string FormattedRemainingTime
        {
            get => _formattedRemainingTime;
            set { _formattedRemainingTime = value; OnPropertyChanged(nameof(FormattedRemainingTime)); }
        }

        public int Days { get; set; } = 0;
        public int Hours { get; set; } = 0;
        public int Minutes { get; set; } = 5;
        public int Seconds { get; set; } = 0;

        public string DaysDisplay => $"{Days}";
        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string SecondsDisplay => $"{Seconds:D2}";

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(DaysDisplay));
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(SecondsDisplay));
        }

        private double _progressPercentage = 0.0;
        public double ProgressPercentage
        {
            get => _progressPercentage;
            set { _progressPercentage = value; OnPropertyChanged(nameof(ProgressPercentage)); }
        }

        private string _statusText = "Ready";
        public string StatusText
        {
            get => _statusText;
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        private PipelineNodeStatus _status = PipelineNodeStatus.Idle;
        public PipelineNodeStatus Status
        {
            get => _status;
            set
            {
                _status = value;
                OnPropertyChanged(nameof(Status));
                UpdateVisibilities();
            }
        }

        private string _playPauseGlyph = "\uE768";
        public string PlayPauseGlyph
        {
            get => _playPauseGlyph;
            set { _playPauseGlyph = value; OnPropertyChanged(nameof(PlayPauseGlyph)); }
        }

        private double _positionX = 100;
        public double PositionX
        {
            get => _positionX;
            set { _positionX = value; OnPropertyChanged(nameof(PositionX)); }
        }

        private double _positionY = 100;
        public double PositionY
        {
            get => _positionY;
            set { _positionY = value; OnPropertyChanged(nameof(PositionY)); }
        }

        private string _executablePath = "";
        public string ExecutablePath
        {
            get => _executablePath;
            set
            {
                _executablePath = value;
                OnPropertyChanged(nameof(ExecutablePath));
                OnPropertyChanged(nameof(AutomationIndicatorVisibility));
            }
        }

        private string _executableArgs = "";
        public string ExecutableArgs
        {
            get => _executableArgs;
            set { _executableArgs = value; OnPropertyChanged(nameof(ExecutableArgs)); }
        }

        private string _selectedSound = "Alert_01";
        public string SelectedSound
        {
            get => _selectedSound;
            set { _selectedSound = value; OnPropertyChanged(nameof(SelectedSound)); }
        }

        public IReadOnlyList<string> AvailableSounds { get; set; } = new List<string>();

        public Visibility AutomationIndicatorVisibility => string.IsNullOrWhiteSpace(ExecutablePath) ? Visibility.Collapsed : Visibility.Visible;
        public DateTime StatusHintUntilUtc { get; set; } = DateTime.MinValue;
        public Visibility RingingDisplayVisibility => Status == PipelineNodeStatus.Completed ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RunningDisplayVisibility => (Status == PipelineNodeStatus.Running || Status == PipelineNodeStatus.Paused) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility StepperVisibility => (Status == PipelineNodeStatus.Idle) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DismissButtonVisibility => Status == PipelineNodeStatus.Completed ? Visibility.Visible : Visibility.Collapsed;

        private void UpdateVisibilities()
        {
            OnPropertyChanged(nameof(RingingDisplayVisibility));
            OnPropertyChanged(nameof(RunningDisplayVisibility));
            OnPropertyChanged(nameof(StepperVisibility));
            OnPropertyChanged(nameof(DismissButtonVisibility));
            OnPropertyChanged(nameof(AutomationIndicatorVisibility));
        }

        private SolidColorBrush _statusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public SolidColorBrush StatusBrush
        {
            get => _statusBrush;
            set { _statusBrush = value; OnPropertyChanged(nameof(StatusBrush)); }
        }

        private SolidColorBrush _statusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
        public SolidColorBrush StatusBackgroundBrush
        {
            get => _statusBackgroundBrush;
            set { _statusBackgroundBrush = value; OnPropertyChanged(nameof(StatusBackgroundBrush)); }
        }

        private SolidColorBrush _cardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 60, 60, 60));
        public SolidColorBrush CardBorderBrush
        {
            get => _cardBorderBrush;
            set { _cardBorderBrush = value; OnPropertyChanged(nameof(CardBorderBrush)); }
        }

        public ObservableCollection<PipelineNodeViewModel> AvailableTargetNodes { get; } = new();
        public ObservableCollection<ConnectedTargetDisplayItem> ConnectedTargetItems { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class PipelinesPage : Page
    {
        private readonly DispatcherTimer _renderTimer;
        private readonly ObservableCollection<PipelineNodeViewModel> _nodeViewModels = new();
        private bool _isSyncing;

        // Cached brushes to avoid per-tick allocations
        private static readonly SolidColorBrush RunningNodeBrush = new(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        private static readonly SolidColorBrush CompletedNodeBrush = new(Windows.UI.Color.FromArgb(255, 209, 52, 56));
        private static readonly SolidColorBrush PausedNodeBrush = new(Windows.UI.Color.FromArgb(255, 216, 180, 0));
        private static readonly SolidColorBrush ReadyStatusBrush = new(Windows.UI.Color.FromArgb(255, 128, 128, 128));
        private static readonly SolidColorBrush ReadyBgBrush = new(Windows.UI.Color.FromArgb(255, 100, 100, 100));
        private static readonly SolidColorBrush ReadyBorderBrush = new(Windows.UI.Color.FromArgb(255, 60, 60, 60));
        private static readonly SolidColorBrush CompletedCableBrush = new(Windows.UI.Color.FromArgb(255, 16, 124, 65));
        private static readonly SolidColorBrush IdleCableBrush = new(Windows.UI.Color.FromArgb(160, 128, 128, 128));

        // Drag State
        private PipelineNodeViewModel? _draggingVm;
        private FrameworkElement? _draggingCaptureElement;
        private long _lastCableDrawTicks;
        private Windows.Foundation.Point _dragStartPointer;
        private (double X, double Y) _nodeStartPos;

        public PipelinesPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;

            NodesItemsControl.ItemsSource = _nodeViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _renderTimer.Tick += RenderTimer_Tick;
        }

        private void HandleItemDismissed(string type, Guid id)
        {
            if (type != "pipeline") return;
            DispatcherQueue.TryEnqueue(() =>
            {
                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(id);
                DrawCables();
            });
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            StickyAlarmService.OnItemDismissed += HandleItemDismissed;
            RestoreAndSyncGraphFromDb();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            StickyAlarmService.OnItemDismissed -= HandleItemDismissed;
            _renderTimer.Stop();
        }

        private void RestoreAndSyncGraphFromDb()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            var (persistedNodes, connections, maxLastUpdated) = repo.LoadGraph();

            if (persistedNodes.Count > 0 && engine.GetAllNodes().Count == 0)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                long backgroundDelta = maxLastUpdated > 0 ? Math.Max(0, nowUnix - maxLastUpdated) : 0;

                engine.RestoreGraph(persistedNodes, connections, backgroundDelta);
            }

            SyncNodesFromEngine();
        }

        private void SyncNodesFromEngine()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            var nodes = engine.GetAllNodes();
            var settings = MainWindow.Current?.SettingsRepository;
            string isInitialized = settings?.GetSetting("Pipelines_Initialized", "false") ?? "false";

            if (nodes.Count == 0 && isInitialized == "false")
            {
                Guid p1 = engine.CreateNode("Step 1: Build", TimeSpan.FromMinutes(5), 100, 120, "Alert_01");
                Guid p2 = engine.CreateNode("Step 2: Deploy", TimeSpan.FromMinutes(10), 520, 120, "Alert_01");
                engine.ConnectNodes(p1, p2);

                repo.SaveNode(engine.GetNode(p1)!, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                repo.SaveNode(engine.GetNode(p2)!, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                repo.SaveConnection(p1, p2);
                settings?.SetSetting("Pipelines_Initialized", "true");

                nodes = engine.GetAllNodes();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

            _isSyncing = true;
            try
            {
                _nodeViewModels.Clear();
                foreach (var n in nodes)
                {
                    var vm = new PipelineNodeViewModel
                    {
                        Id = n.Id,
                        Title = n.Title,
                        Days = n.TargetDuration.Days,
                        Hours = n.TargetDuration.Hours,
                        Minutes = n.TargetDuration.Minutes,
                        Seconds = n.TargetDuration.Seconds,
                        PositionX = n.PositionX,
                        PositionY = n.PositionY,
                        ExecutablePath = n.ExecutablePath,
                        ExecutableArgs = n.ExecutableArgs,
                        SelectedSound = n.SoundName,
                        Status = n.Status,
                        ProgressPercentage = n.ProgressPercentage,
                        PlayPauseGlyph = n.Status == PipelineNodeStatus.Running ? "\uE769" : "\uE768",
                        AvailableSounds = availableSounds
                    };

                    vm.NotifyDigitChanges();
                    UpdateVmStatus(vm, n);
                    _nodeViewModels.Add(vm);
                }
            }
            finally
            {
                _isSyncing = false;
            }

            RefreshDropdownsAndConnections();
            DrawCables();
        }

        private void CardRootGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is PipelineNodeViewModel vm)
            {
                UpdateContainerCanvasPosition(vm);
            }
        }

        private void UpdateContainerCanvasPosition(PipelineNodeViewModel vm)
        {
            var container = NodesItemsControl.ContainerFromItem(vm) as FrameworkElement;
            if (container != null)
            {
                Canvas.SetLeft(container, vm.PositionX);
                Canvas.SetTop(container, vm.PositionY);
            }
        }

        private void RefreshDropdownsAndConnections()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            foreach (var vm in _nodeViewModels)
            {
                vm.AvailableTargetNodes.Clear();
                vm.ConnectedTargetItems.Clear();

                var item = engine.GetNode(vm.Id);
                var connectedTargets = item?.TargetNodeIds ?? new List<Guid>();

                foreach (var other in _nodeViewModels)
                {
                    if (other.Id != vm.Id)
                    {
                        if (!connectedTargets.Contains(other.Id))
                        {
                            vm.AvailableTargetNodes.Add(other);
                        }
                    }

                    if (connectedTargets.Contains(other.Id))
                    {
                        vm.ConnectedTargetItems.Add(new ConnectedTargetDisplayItem(
                            TargetId: other.Id,
                            TargetTitle: other.Title,
                            ConnectionTag: $"{vm.Id}|{other.Id}"
                        ));
                    }
                }
            }
        }

        private void RenderTimer_Tick(object? sender, object e)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            bool requiresCableRedraw = false;

            foreach (var vm in _nodeViewModels)
            {
                var item = engine.GetNode(vm.Id);
                if (item != null)
                {
                    var prevStatus = vm.Status;
                    if (DateTime.UtcNow < vm.StatusHintUntilUtc && item.Status == PipelineNodeStatus.Idle) continue;
                    vm.ProgressPercentage = item.ProgressPercentage;
                    vm.Status = item.Status;
                    vm.PlayPauseGlyph = item.Status == PipelineNodeStatus.Running ? "\uE769" : "\uE768";
                    UpdateVmStatus(vm, item);

                    if (prevStatus != item.Status)
                    {
                        requiresCableRedraw = true;
                    }

                    // Process Node Completion Trigger using shared tracking set in MainWindow
                    var notifiedSet = MainWindow.Current?.NotifiedCompletedPipelineNodes;
                    if (item.Status == PipelineNodeStatus.Completed && notifiedSet != null && notifiedSet.Add(item.Id))
                    {
                        StickyAlarmService.ShowPipelineNotification(item.Id, $"Workflow: {item.Title}", item.SoundName);
                        PersistNodeToDb(item.Id);

                        if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
                        {
                            string execPath = item.ExecutablePath;
                            string execArgs = item.ExecutableArgs;
                            Task.Run(() => ExecuteAutomationScript(execPath, execArgs));
                        }
                    }
                    else if (item.Status != PipelineNodeStatus.Completed)
                    {
                        notifiedSet?.Remove(item.Id);
                    }
                }
            }

            if (requiresCableRedraw)
            {
                DrawCables();
            }
        }

        private static void UpdateVmStatus(PipelineNodeViewModel vm, PipelineNodeItem item)
        {
            TimeSpan rem = item.RemainingDuration;
            vm.FormattedRemainingTime = rem.Days > 0
                ? $"{rem.Days}d {rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}"
                : $"{rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";

            switch (item.Status)
            {
                case PipelineNodeStatus.Running:
                    vm.StatusText = "RUNNING";
                    vm.StatusBrush = RunningNodeBrush;
                    vm.StatusBackgroundBrush = RunningNodeBrush;
                    vm.CardBorderBrush = RunningNodeBrush;
                    break;
                case PipelineNodeStatus.Completed:
                    vm.StatusText = "COMPLETED";
                    vm.StatusBrush = CompletedNodeBrush;
                    vm.StatusBackgroundBrush = CompletedNodeBrush;
                    vm.CardBorderBrush = CompletedNodeBrush;
                    break;
                case PipelineNodeStatus.Paused:
                    vm.StatusText = "PAUSED";
                    vm.StatusBrush = PausedNodeBrush;
                    vm.StatusBackgroundBrush = PausedNodeBrush;
                    vm.CardBorderBrush = PausedNodeBrush;
                    break;
                case PipelineNodeStatus.Failed:
                    vm.StatusText = "FAILED";
                    vm.StatusBrush = CompletedNodeBrush;
                    vm.StatusBackgroundBrush = CompletedNodeBrush;
                    vm.CardBorderBrush = CompletedNodeBrush;
                    break;
                default:
                    vm.StatusText = "READY";
                    vm.StatusBrush = ReadyStatusBrush;
                    vm.StatusBackgroundBrush = ReadyBgBrush;
                    vm.CardBorderBrush = ReadyBorderBrush;
                    break;
            }
        }

        // Real-Time Dynamic Bezier Cable Renderer
        private void DrawCables()
        {
            CablesCanvas.Children.Clear();
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            var connections = engine.GetAllConnections();

            foreach (var conn in connections)
            {
                var srcVm = FindVm(conn.SourceNodeId);
                var tgtVm = FindVm(conn.TargetNodeId);
                if (srcVm == null || tgtVm == null) continue;

                // Source port: Right Center of source card (Width = 330, Height = 440 -> CenterY = 220)
                double startX = srcVm.PositionX + 330;
                double startY = srcVm.PositionY + 220;

                // Target port: Left Center of target card
                double endX = tgtVm.PositionX;
                double endY = tgtVm.PositionY + 220;

                double dx = Math.Abs(endX - startX) * 0.55;
                if (dx < 70) dx = 70;

                var pathFigure = new PathFigure
                {
                    StartPoint = new Windows.Foundation.Point(startX, startY),
                    IsClosed = false
                };

                var bezierSegment = new BezierSegment
                {
                    Point1 = new Windows.Foundation.Point(startX + dx, startY),
                    Point2 = new Windows.Foundation.Point(endX - dx, endY),
                    Point3 = new Windows.Foundation.Point(endX, endY)
                };

                pathFigure.Segments.Add(bezierSegment);

                var pathGeometry = new PathGeometry();
                pathGeometry.Figures.Add(pathFigure);

                var path = new XamlPath
                {
                    Data = pathGeometry,
                    StrokeThickness = srcVm.Status == PipelineNodeStatus.Running ? 3.5 : 2.5
                };

                if (srcVm.Status == PipelineNodeStatus.Running)
                {
                    path.Stroke = RunningNodeBrush;
                }
                else if (srcVm.Status == PipelineNodeStatus.Completed)
                {
                    path.Stroke = CompletedCableBrush;
                }
                else
                {
                    path.Stroke = IdleCableBrush;
                    path.StrokeDashArray = new DoubleCollection { 4, 2 };
                }

                CablesCanvas.Children.Add(path);
            }
        }

        // Dedicated Header Grip Drag Handlers
        private void HeaderGrip_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is PipelineNodeViewModel vm)
            {
                _draggingVm = vm;
                _draggingCaptureElement = fe;
                _dragStartPointer = e.GetCurrentPoint(GraphCanvas).Position;
                _nodeStartPos = (vm.PositionX, vm.PositionY);
                fe.CapturePointer(e.Pointer);
                e.Handled = true;
            }
        }

        private void HeaderGrip_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                var curPos = e.GetCurrentPoint(GraphCanvas).Position;
                double newX = Math.Max(20, _nodeStartPos.X + (curPos.X - _dragStartPointer.X));
                double newY = Math.Max(20, _nodeStartPos.Y + (curPos.Y - _dragStartPointer.Y));

                _draggingVm.PositionX = newX;
                _draggingVm.PositionY = newY;

                var engine = MainWindow.Current?.PipelineEngine;
                engine?.SetPosition(_draggingVm.Id, newX, newY);

                UpdateContainerCanvasPosition(_draggingVm);
                long nowTicks = MonotonicClock.GetTimestampTicks();
                if (MonotonicClock.GetElapsedSeconds(_lastCableDrawTicks, nowTicks) >= 0.016)
                {
                    _lastCableDrawTicks = nowTicks;
                    DrawCables();
                }
                e.Handled = true;
            }
        }

        private void HeaderGrip_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                var repo = MainWindow.Current?.PipelineRepository;
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                repo?.UpdateNodePosition(_draggingVm.Id, _draggingVm.PositionX, _draggingVm.PositionY, nowUnix);

                UpdateContainerCanvasPosition(_draggingVm);
                DrawCables();
                _draggingVm = null;
                _draggingCaptureElement?.ReleasePointerCapture(e.Pointer);
                _draggingCaptureElement = null;
                e.Handled = true;
            }
        }

        private void GraphCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                HeaderGrip_PointerMoved(sender, e);
            }
        }

        private void GraphCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                HeaderGrip_PointerReleased(sender, e);
            }
        }

        // Time Stepper Adjusters
        private void IncDays_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 1, 0, 0, 0);
        private void DecDays_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, -1, 0, 0, 0);
        private void IncHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 1, 0, 0);
        private void DecHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, -1, 0, 0);
        private void IncMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 1, 0);
        private void DecMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, -1, 0);
        private void IncSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 0, 1);
        private void DecSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 0, -1);

        private void AdjustTime(object sender, int dD, int dH, int dM, int dS)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status == PipelineNodeStatus.Running) return;

                TimeSpan current = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);
                TimeSpan delta = TimeSpan.FromDays(dD) + TimeSpan.FromHours(dH) + TimeSpan.FromMinutes(dM) + TimeSpan.FromSeconds(dS);
                TimeSpan newTotal = current + delta;

                if (newTotal < TimeSpan.Zero) newTotal = TimeSpan.Zero;
                if (newTotal > TimeSpan.FromDays(999)) newTotal = TimeSpan.FromDays(999);

                vm.Days = (int)newTotal.TotalDays;
                vm.Hours = newTotal.Hours;
                vm.Minutes = newTotal.Minutes;
                vm.Seconds = newTotal.Seconds;

                CommitDuration(vm);
            }
        }

        private void DaysPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 1, 0, 0, 0);
        private void HoursPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 1, 0, 0);
        private void MinutesPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 1, 0);
        private void SecondsPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 0, 1);

        private void ApplyWheelDelta(object sender, PointerRoutedEventArgs e, int dD, int dH, int dM, int dS)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id)
            {
                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;
                AdjustTime(sender, dD * step, dH * step, dM * step, dS * step);
                e.Handled = true;
            }
        }

        private void Pod_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
            {
                FlyoutBase.ShowAttachedFlyout(fe);
            }
        }

        private void DirectSetDays_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Days = Math.Clamp(vm.Days, 0, 999);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is PipelineNodeViewModel vm)
            {
                if (int.TryParse(tb.Text?.Trim(), out int parsed))
                {
                    switch (tb.Tag?.ToString())
                    {
                        case "Days": vm.Days = Math.Clamp(parsed, 0, 999); break;
                        case "Hours": vm.Hours = Math.Clamp(parsed, 0, 23); break;
                        case "Minutes": vm.Minutes = Math.Clamp(parsed, 0, 59); break;
                        case "Seconds": vm.Seconds = Math.Clamp(parsed, 0, 59); break;
                    }
                }
                CommitDuration(vm);
                CloseParentFlyout(tb);
            }
        }

        private void QuickAdd1m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 1, 0);
        private void QuickAdd5m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 5, 0);
        private void QuickAdd15m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 15, 0);
        private void QuickAdd1h_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 1, 0, 0);
        private void QuickClear_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status == PipelineNodeStatus.Running) return;
                vm.Days = 0; vm.Hours = 0; vm.Minutes = 0; vm.Seconds = 0;
                CommitDuration(vm);
            }
        }

        private void QuickAdd(object sender, int d, int h, int m, int s) => AdjustTime(sender, d, h, m, s);

        private void CommitDuration(PipelineNodeViewModel vm)
        {
            vm.NotifyDigitChanges();
            TimeSpan duration = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);

            var engine = MainWindow.Current?.PipelineEngine;
            engine?.SetDuration(vm.Id, duration);

            PersistNodeToDb(vm.Id);
        }

        private void PersistNodeToDb(Guid id)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            var node = engine.GetNode(id);
            if (node != null)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                repo.SaveNode(node, nowUnix);
            }
        }

        // Connection Management
        private async void ConnectNodeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid sourceId && cb.SelectedValue is Guid targetId)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var repo = MainWindow.Current?.PipelineRepository;
                if (engine == null || repo == null) return;

                if (engine.ConnectNodes(sourceId, targetId))
                {
                    repo.SaveConnection(sourceId, targetId);
                    RefreshDropdownsAndConnections();
                    DrawCables();
                }
                else
                {
                    cb.SelectedIndex = -1;
                    var dialog = new ContentDialog
                    {
                        Title = "Cannot Create Connection",
                        Content = "Connecting these steps would create a circular loop in the pipeline.",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
        }

        private void DisconnectCable_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tag)
            {
                string[] parts = tag.Split('|');
                if (parts.Length == 2 && Guid.TryParse(parts[0], out Guid srcId) && Guid.TryParse(parts[1], out Guid tgtId))
                {
                    var engine = MainWindow.Current?.PipelineEngine;
                    var repo = MainWindow.Current?.PipelineRepository;
                    engine?.DisconnectNodes(srcId, tgtId);
                    repo?.DeleteConnection(srcId, tgtId);

                    RefreshDropdownsAndConnections();
                    DrawCables();
                }
            }
        }

        // Automation Script Picker & Executor with Intelligent PATH & System32 Resolution
        private async void BrowseExecutable_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (MainWindow.Current == null) return;

                var picker = new FileOpenPicker();
                IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
                InitializeWithWindow.Initialize(picker, hwnd);

                picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                picker.FileTypeFilter.Add(".exe");
                picker.FileTypeFilter.Add(".bat");
                picker.FileTypeFilter.Add(".cmd");
                picker.FileTypeFilter.Add(".py");
                picker.FileTypeFilter.Add(".ps1");
                picker.FileTypeFilter.Add("*");

                var file = await picker.PickSingleFileAsync();
                if (file != null)
                {
                    vm.ExecutablePath = file.Path;
                }
            }
        }

        private void SaveAutomation_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.SetAutomation(id, vm.ExecutablePath, vm.ExecutableArgs);
                PersistNodeToDb(id);

                CloseParentFlyout(btn);
            }
        }

        private static void CloseParentFlyout(FrameworkElement element)
        {
            DependencyObject current = element;
            while (current != null && !(current is FlyoutPresenter))
            {
                current = VisualTreeHelper.GetParent(current);
            }
            if (current is FlyoutPresenter presenter && presenter.Parent is Popup popup)
            {
                popup.IsOpen = false;
            }
        }

        public static void ExecuteAutomationScript(string path, string args)
        {
            try
            {
                string trimmed = path.Trim();
                if (string.IsNullOrWhiteSpace(trimmed)) return;

                string resolvedPath = ResolveExecutablePath(trimmed);
                string? dir = Path.GetDirectoryName(resolvedPath);
                string workingDir = !string.IsNullOrWhiteSpace(dir) ? dir : Environment.SystemDirectory;

                ProcessStartInfo startInfo;
                if (resolvedPath.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    startInfo = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{resolvedPath}\" {args ?? ""}",
                        UseShellExecute = true,
                        WorkingDirectory = workingDir,
                        CreateNoWindow = false
                    };
                }
                else if (resolvedPath.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
                {
                    startInfo = new ProcessStartInfo
                    {
                        FileName = ResolveExecutablePath("python"),
                        Arguments = $"\"{resolvedPath}\" {args ?? ""}",
                        UseShellExecute = true,
                        WorkingDirectory = workingDir,
                        CreateNoWindow = false
                    };
                }
                else
                {
                    startInfo = new ProcessStartInfo
                    {
                        FileName = resolvedPath,
                        Arguments = args ?? "",
                        UseShellExecute = true,
                        WorkingDirectory = workingDir,
                        CreateNoWindow = false
                    };
                }

                Process.Start(startInfo);
                AppLogger.LogInfo("PIPELINE_EXEC", $"Launched automation: '{resolvedPath}' args='{args ?? ""}'");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PIPELINE_EXEC", $"Automation script failed for '{path}': {ex.Message}");
                NotificationService.SendTimerToast("⚠️ Automation Failed", $"Could not launch '{Path.GetFileName(path)}': {ex.Message}");
            }
        }

        // Resolves bare tool names against System32, Windows, and User PATH
        private static string ResolveExecutablePath(string input)
        {
            if (File.Exists(input)) return input;

            string fileName = input;
            if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".py", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
            {
                fileName += ".exe";
            }

            // 1. Check System32 first
            string system32Path = Path.Combine(Environment.SystemDirectory, fileName);
            if (File.Exists(system32Path)) return system32Path;

            // 2. Check Windows root
            string winRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string winPath = Path.Combine(winRoot, fileName);
            if (File.Exists(winPath)) return winPath;

            // 3. Search PATH environment variable
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (string dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    try
                    {
                        string candidate = Path.Combine(dir.Trim(), fileName);
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch { }
                }
            }

            return input;
        }

        // Node Actions
        private void StartPauseNode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var node = engine?.GetNode(id);
                if (engine == null || node == null) return;

                if (node.Status != PipelineNodeStatus.Running)
                {
                    if (node.RemainingDuration <= TimeSpan.Zero && node.Status != PipelineNodeStatus.Completed)
                    {
                        var zeroVm = FindVm(id);
                        if (zeroVm != null)
                        {
                            zeroVm.StatusText = "SET > 0s";
                            zeroVm.StatusHintUntilUtc = DateTime.UtcNow.AddSeconds(2);
                        }
                        return;
                    }
                    engine.StartNode(id);
                }
                else
                {
                    engine.PauseNode(id);
                }

                PersistNodeToDb(id);
                DrawCables();
            }
        }

        private void ResetNode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.ResetNode(id);
                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(id);
                StickyAlarmService.ClearRingingItem(id);
                PersistNodeToDb(id);
                DrawCables();
            }
        }

        private void MarkStepComplete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.CompleteStepEarly(id);
                PersistNodeToDb(id);
                DrawCables();
            }
        }

        private void DismissRinging_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.ResetNode(id);
                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(id);
                StickyAlarmService.ClearRingingItem(id);
                PersistNodeToDb(id);
                DrawCables();
            }
        }

        private void SoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is ComboBox cb && cb.Tag is Guid id && cb.SelectedItem is string soundName)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var current = engine?.GetNode(id);
                if (current != null && string.Equals(current.SoundName, soundName, StringComparison.Ordinal)) return;
                engine?.SetTimerSound(id, soundName);
                PersistNodeToDb(id);
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var vm = FindVm(id);
                if (string.IsNullOrWhiteSpace(tb.Text))
                {
                    var current = engine?.GetNode(id);
                    if (vm != null && current != null)
                    {
                        vm.Title = current.Title;
                        tb.Text = current.Title;
                    }
                    return;
                }
                engine?.SetTitle(id, tb.Text);
                PersistNodeToDb(id);
                RefreshDropdownsAndConnections();
            }
        }

        private void AddNodeButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            int count = engine.GetAllNodes().Count + 1;
            double posX = 100 + ((count - 1) % 3) * 420;
            double posY = 120 + ((count - 1) / 3) * 480;

            Guid id = engine.CreateNode($"Step {count}", TimeSpan.FromMinutes(5), posX, posY, "Alert_01");
            var item = engine.GetNode(id);

            if (item != null)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                repo.SaveNode(item, nowUnix);

                var availableSounds = SoundManager.GetAvailableSounds();
                var vm = new PipelineNodeViewModel
                {
                    Id = id,
                    Title = item.Title,
                    Minutes = 5,
                    PositionX = posX,
                    PositionY = posY,
                    SelectedSound = "Alert_01",
                    AvailableSounds = availableSounds
                };
                vm.NotifyDigitChanges();
                UpdateVmStatus(vm, item);
                _nodeViewModels.Add(vm);

                RefreshDropdownsAndConnections();
                DrawCables();
            }
        }

        private void DeleteNode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var repo = MainWindow.Current?.PipelineRepository;
                engine?.DeleteNode(id);
                repo?.DeleteNode(id);

                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(id);
                StickyAlarmService.ClearRingingItem(id);

                var vm = FindVm(id);
                if (vm != null) _nodeViewModels.Remove(vm);

                RefreshDropdownsAndConnections();
                DrawCables();
            }
        }

        private PipelineNodeViewModel? FindVm(Guid id)
        {
            foreach (var vm in _nodeViewModels)
            {
                if (vm.Id == id) return vm;
            }
            return null;
        }
    }
}