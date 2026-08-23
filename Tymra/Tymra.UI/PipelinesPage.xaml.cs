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
        public Visibility RingingDisplayVisibility => Status == PipelineNodeStatus.Completed ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RunningDisplayVisibility => (Status == PipelineNodeStatus.Running) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility StepperVisibility => (Status == PipelineNodeStatus.Idle || Status == PipelineNodeStatus.Paused) ? Visibility.Visible : Visibility.Collapsed;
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
        private readonly HashSet<Guid> _notifiedCompletedNodes = new();

        // Drag State
        private PipelineNodeViewModel? _draggingVm;
        private Windows.Foundation.Point _dragStartPointer;
        private (double X, double Y) _nodeStartPos;

        public PipelinesPage()
        {
            this.InitializeComponent();

            NodesItemsControl.ItemsSource = _nodeViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _renderTimer.Tick += RenderTimer_Tick;

            StickyAlarmService.OnAlarmDismissed += () =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    _notifiedCompletedNodes.Clear();
                });
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncGraphFromDb();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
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
            if (nodes.Count == 0)
            {
                Guid p1 = engine.CreateNode("Step 1: Build", TimeSpan.FromMinutes(5), 100, 120, "Alert_01");
                Guid p2 = engine.CreateNode("Step 2: Deploy", TimeSpan.FromMinutes(10), 520, 120, "Alert_01");
                engine.ConnectNodes(p1, p2);

                repo.SaveNode(engine.GetNode(p1)!, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                repo.SaveNode(engine.GetNode(p2)!, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                repo.SaveConnection(p1, p2);

                nodes = engine.GetAllNodes();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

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
                    vm.ProgressPercentage = item.ProgressPercentage;
                    vm.Status = item.Status;
                    vm.PlayPauseGlyph = item.Status == PipelineNodeStatus.Running ? "\uE769" : "\uE768";
                    UpdateVmStatus(vm, item);

                    if (prevStatus != item.Status)
                    {
                        requiresCableRedraw = true;
                    }

                    // Process Node Completion Trigger
                    if (item.Status == PipelineNodeStatus.Completed && !_notifiedCompletedNodes.Contains(item.Id))
                    {
                        _notifiedCompletedNodes.Add(item.Id);
                        StickyAlarmService.ShowStickyAlarmToast($"Workflow: {item.Title}", "Workflow step completed successfully!", item.SoundName);
                        PersistNodeToDb(item.Id);

                        // Trigger External Automation Script in Background Thread with Full PATH Resolution
                        if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
                        {
                            Task.Run(() => ExecuteAutomationScript(item.ExecutablePath, item.ExecutableArgs));
                        }
                    }
                    else if (item.Status != PipelineNodeStatus.Completed)
                    {
                        _notifiedCompletedNodes.Remove(item.Id);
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
                    vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                    vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                    break;
                case PipelineNodeStatus.Completed:
                    vm.StatusText = "COMPLETED";
                    vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    break;
                case PipelineNodeStatus.Paused:
                    vm.StatusText = "PAUSED";
                    vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 216, 180, 0));
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 216, 180, 0));
                    vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 216, 180, 0));
                    break;
                case PipelineNodeStatus.Failed:
                    vm.StatusText = "FAILED";
                    vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    break;
                default:
                    vm.StatusText = "READY";
                    vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 100, 100, 100));
                    vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 60, 60, 60));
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

                // Source port: Right Center of source card (Width = 330, CenterY ~ 190)
                double startX = srcVm.PositionX + 330;
                double startY = srcVm.PositionY + 190;

                // Target port: Left Center of target card
                double endX = tgtVm.PositionX;
                double endY = tgtVm.PositionY + 190;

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
                    path.Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                }
                else if (srcVm.Status == PipelineNodeStatus.Completed)
                {
                    path.Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65));
                }
                else
                {
                    path.Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(160, 128, 128, 128));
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
                DrawCables();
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
                _draggingVm = null;
                if (sender is FrameworkElement fe)
                {
                    fe.ReleasePointerCapture(e.Pointer);
                }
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

                vm.Days = Math.Clamp(vm.Days + dD, 0, 999);
                vm.Hours = (vm.Hours + dH + 24) % 24;
                vm.Minutes = (vm.Minutes + dM + 60) % 60;
                vm.Seconds = (vm.Seconds + dS + 60) % 60;

                CommitDuration(vm);
            }
        }

        private void DaysPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 1, 0, 0, 0);
        private void HoursPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 1, 0, 0);
        private void MinutesPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 1, 0);
        private void SecondsPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 0, 1);

        private void ApplyWheelDelta(object sender, PointerRoutedEventArgs e, int dD, int dH, int dM, int dS)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status == PipelineNodeStatus.Running) return;

                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;

                vm.Days = Math.Clamp(vm.Days + (dD * step), 0, 999);
                vm.Hours = (vm.Hours + (dH * step) + 24) % 24;
                vm.Minutes = (vm.Minutes + (dM * step) + 60) % 60;
                vm.Seconds = (vm.Seconds + (dS * step) + 60) % 60;

                CommitDuration(vm);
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
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitDuration(vm);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitDuration(vm);
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitDuration(vm);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is PipelineNodeViewModel vm)
            {
                CommitDuration(vm);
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

        private void QuickAdd(object sender, int d, int h, int m, int s)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status == PipelineNodeStatus.Running) return;
                vm.Days = Math.Clamp(vm.Days + d, 0, 999);
                vm.Hours = (vm.Hours + h + 24) % 24;
                vm.Minutes = (vm.Minutes + m + 60) % 60;
                vm.Seconds = (vm.Seconds + s + 60) % 60;
                CommitDuration(vm);
            }
        }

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
        private void ConnectNodeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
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

        private static void ExecuteAutomationScript(string path, string args)
        {
            try
            {
                string resolvedPath = ResolveExecutablePath(path.Trim());
                string workingDir = Path.GetDirectoryName(resolvedPath) ?? Environment.SystemDirectory;

                var startInfo = new ProcessStartInfo
                {
                    FileName = resolvedPath,
                    Arguments = args ?? "",
                    UseShellExecute = true,
                    WorkingDirectory = workingDir,
                    CreateNoWindow = false
                };

                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Automation Script Error] {ex.Message}");
            }
        }

        // Resolves bare tool names against System32, Windows, and User PATH
        private static string ResolveExecutablePath(string input)
        {
            if (File.Exists(input)) return input;

            string fileName = input;
            if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) &&
                !fileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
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
                _notifiedCompletedNodes.Remove(id);
                StickyAlarmService.StopAudio();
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
                _notifiedCompletedNodes.Remove(id);
                StickyAlarmService.StopAudio();
                PersistNodeToDb(id);
                DrawCables();
            }
        }

        private void SoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid id && cb.SelectedItem is string soundName)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.SetTimerSound(id, soundName);
                PersistNodeToDb(id);
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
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

                _notifiedCompletedNodes.Remove(id);
                StickyAlarmService.StopAudio();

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