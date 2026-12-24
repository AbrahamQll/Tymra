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

        private int _days = 0;
        public int Days
        {
            get => _days;
            set
            {
                _days = Math.Clamp(value, 0, 999);
                OnPropertyChanged(nameof(Days));
                OnPropertyChanged(nameof(DaysDisplay));
            }
        }

        private int _hours = 0;
        public int Hours
        {
            get => _hours;
            set
            {
                _hours = Math.Clamp(value, 0, 23);
                OnPropertyChanged(nameof(Hours));
                OnPropertyChanged(nameof(HoursDisplay));
            }
        }

        private int _minutes = 5;
        public int Minutes
        {
            get => _minutes;
            set
            {
                _minutes = Math.Clamp(value, 0, 59);
                OnPropertyChanged(nameof(Minutes));
                OnPropertyChanged(nameof(MinutesDisplay));
            }
        }

        private int _seconds = 0;
        public int Seconds
        {
            get => _seconds;
            set
            {
                _seconds = Math.Clamp(value, 0, 59);
                OnPropertyChanged(nameof(Seconds));
                OnPropertyChanged(nameof(SecondsDisplay));
            }
        }

        public string DaysDisplay => $"{Days}";
        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string SecondsDisplay => $"{Seconds:D2}";

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(Days));
            OnPropertyChanged(nameof(Hours));
            OnPropertyChanged(nameof(Minutes));
            OnPropertyChanged(nameof(Seconds));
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

        private PipelineTriggerMode _triggerMode = PipelineTriggerMode.WaitForAll;
        public PipelineTriggerMode TriggerMode
        {
            get => _triggerMode;
            set
            {
                _triggerMode = value;
                OnPropertyChanged(nameof(TriggerMode));
                OnPropertyChanged(nameof(TriggerModeIndex));
                OnPropertyChanged(nameof(TriggerModeBadgeText));
                OnPropertyChanged(nameof(TriggerModeTooltip));
            }
        }

        public int TriggerModeIndex
        {
            get => (int)_triggerMode;
            set
            {
                if (Enum.IsDefined(typeof(PipelineTriggerMode), value))
                {
                    TriggerMode = (PipelineTriggerMode)value;
                }
            }
        }

        private int _parentCount;
        public int ParentCount
        {
            get => _parentCount;
            set
            {
                _parentCount = value;
                OnPropertyChanged(nameof(ParentCount));
                OnPropertyChanged(nameof(MultiInputVisibility));
            }
        }

        public Visibility MultiInputVisibility => ParentCount >= 2 ? Visibility.Visible : Visibility.Collapsed;

        public string TriggerModeBadgeText => TriggerMode switch
        {
            PipelineTriggerMode.FirstInputContinue => "OR · CONTINUE",
            PipelineTriggerMode.FirstInputRestart => "OR · RESTART",
            _ => "AND · WAIT ALL"
        };

        public string TriggerModeTooltip => TriggerMode switch
        {
            PipelineTriggerMode.FirstInputContinue => "Starts when the first input finishes; ignores subsequent inputs while running.",
            PipelineTriggerMode.FirstInputRestart => "Starts when the first input finishes; restarts from full duration whenever another input finishes.",
            _ => "Waits until every connected input step finishes before starting."
        };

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
        private bool _isDialogOpen;

        private const double CanvasWidth = 4000;
        private const double CanvasHeight = 3000;
        private const double MinNodeMargin = 20;
        private const double MaxNodeX = CanvasWidth - 350;
        private const double MaxNodeY = CanvasHeight - 460;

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
            SoundManager.StopSound();
            EndDrag();
        }

        private void RestoreAndSyncGraphFromDb()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            var (persistedNodes, connections, nodeTimestamps, _) = repo.LoadGraphWithTimestamps();

            if (persistedNodes.Count > 0 && engine.GetAllNodes().Count == 0)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                engine.RestoreGraphWithTimestamps(persistedNodes, connections, nodeTimestamps, nowUnix);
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

            if (nodes.Count > 0 && isInitialized == "false")
            {
                settings?.SetSetting("Pipelines_Initialized", "true");
            }
            else if (nodes.Count == 0 && isInitialized == "false")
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
                        TriggerMode = n.TriggerMode,
                        ParentCount = n.ParentNodeIds.Count,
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

            bool prevSyncing = _isSyncing;
            _isSyncing = true;
            try
            {
                foreach (var vm in _nodeViewModels)
                {
                    vm.AvailableTargetNodes.Clear();
                    vm.ConnectedTargetItems.Clear();

                    var item = engine.GetNode(vm.Id);
                    var connectedTargets = item?.TargetNodeIds ?? new List<Guid>();
                    vm.ParentCount = item?.ParentNodeIds.Count ?? 0;
                    if (item != null) vm.TriggerMode = item.TriggerMode;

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
            finally
            {
                _isSyncing = prevSyncing;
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
                    if (DateTime.UtcNow < vm.StatusHintUntilUtc && item.Status is PipelineNodeStatus.Idle or PipelineNodeStatus.Paused) continue;
                    vm.ProgressPercentage = item.ProgressPercentage;
                    vm.Status = item.Status;
                    vm.PlayPauseGlyph = item.Status == PipelineNodeStatus.Running ? "\uE769" : "\uE768";
                    UpdateVmStatus(vm, item);

                    if (prevStatus != item.Status)
                    {
                        requiresCableRedraw = true;
                        if (item.Status == PipelineNodeStatus.Running)
                        {
                            if (prevStatus == PipelineNodeStatus.Completed)
                            {
                                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(item.Id);
                                StickyAlarmService.ClearRingingItem(item.Id);
                            }
                            PersistNodeToDb(item.Id);
                        }
                    }

                    // Process Node Completion Trigger using shared tracking set in MainWindow
                    var notifiedSet = MainWindow.Current?.NotifiedCompletedPipelineNodes;
                    if (item.Status == PipelineNodeStatus.Completed && notifiedSet != null && notifiedSet.Add(item.Id))
                    {
                        StickyAlarmService.ShowPipelineNotification(item.Id, $"Workflow: {item.Title}", item.SoundName);
                        PersistNodeAndDownstream(item.Id);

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
                double newX = Math.Clamp(_nodeStartPos.X + (curPos.X - _dragStartPointer.X), MinNodeMargin, MaxNodeX);
                double newY = Math.Clamp(_nodeStartPos.Y + (curPos.Y - _dragStartPointer.Y), MinNodeMargin, MaxNodeY);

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
                EndDrag(e.Pointer);
                e.Handled = true;
            }
        }

        private void HeaderGrip_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                EndDrag(e.Pointer);
            }
        }

        private void HeaderGrip_PointerCanceled(object sender, PointerRoutedEventArgs e)
        {
            if (_draggingVm != null)
            {
                EndDrag(e.Pointer);
            }
        }

        private void EndDrag(Pointer? pointer = null)
        {
            if (_draggingVm == null) return;

            var repo = MainWindow.Current?.PipelineRepository;
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            repo?.UpdateNodePosition(_draggingVm.Id, _draggingVm.PositionX, _draggingVm.PositionY, nowUnix);

            UpdateContainerCanvasPosition(_draggingVm);
            DrawCables();
            _draggingVm = null;
            if (pointer != null)
            {
                try { _draggingCaptureElement?.ReleasePointerCapture(pointer); } catch { }
            }
            else
            {
                try { _draggingCaptureElement?.ReleasePointerCaptures(); } catch { }
            }
            _draggingCaptureElement = null;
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
                if (vm.Status != PipelineNodeStatus.Idle) return;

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
                if (vm.Status != PipelineNodeStatus.Idle) { CloseParentFlyout(btn); return; }
                vm.Days = Math.Clamp(vm.Days, 0, 999);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status != PipelineNodeStatus.Idle) { CloseParentFlyout(btn); return; }
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status != PipelineNodeStatus.Idle) { CloseParentFlyout(btn); return; }
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                if (vm.Status != PipelineNodeStatus.Idle) { CloseParentFlyout(btn); return; }
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is PipelineNodeViewModel vm)
            {
                if (vm.Status != PipelineNodeStatus.Idle)
                {
                    CloseParentFlyout(tb);
                    return;
                }

                string? field = tb.Tag?.ToString();
                if (int.TryParse(tb.Text?.Trim(), out int parsed))
                {
                    switch (field)
                    {
                        case "Days": vm.Days = Math.Clamp(parsed, 0, 999); break;
                        case "Hours": vm.Hours = Math.Clamp(parsed, 0, 23); break;
                        case "Minutes": vm.Minutes = Math.Clamp(parsed, 0, 59); break;
                        case "Seconds": vm.Seconds = Math.Clamp(parsed, 0, 59); break;
                    }
                }

                // Write clamped value back BEFORE closing flyout so LostFocus never pushes unclamped text back.
                tb.Text = field switch
                {
                    "Days" => vm.Days.ToString(),
                    "Hours" => vm.Hours.ToString(),
                    "Minutes" => vm.Minutes.ToString(),
                    "Seconds" => vm.Seconds.ToString(),
                    _ => tb.Text
                };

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
                if (vm.Status != PipelineNodeStatus.Idle) return;
                vm.Days = 0; vm.Hours = 0; vm.Minutes = 0; vm.Seconds = 0;
                CommitDuration(vm);
            }
        }

        private void QuickAdd(object sender, int d, int h, int m, int s) => AdjustTime(sender, d, h, m, s);

        private void CommitDuration(PipelineNodeViewModel vm)
        {
            vm.NotifyDigitChanges();
            TimeSpan duration = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);
            if (duration > TimeSpan.FromDays(999)) duration = TimeSpan.FromDays(999);

            if (vm.Status == PipelineNodeStatus.Completed)
            {
                StickyAlarmService.ClearRingingItem(vm.Id);
                MainWindow.Current?.NotifiedCompletedPipelineNodes.Remove(vm.Id);
            }

            var engine = MainWindow.Current?.PipelineEngine;
            engine?.SetDuration(vm.Id, duration);

            var updated = engine?.GetNode(vm.Id);
            if (updated != null)
            {
                vm.Status = updated.Status;
                vm.ProgressPercentage = updated.ProgressPercentage;
                UpdateVmStatus(vm, updated);
            }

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

        private void PersistNodeAndDownstream(Guid id)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            var visited = new HashSet<Guid>();
            var queue = new Queue<Guid>();
            queue.Enqueue(id);

            while (queue.Count > 0)
            {
                Guid currentId = queue.Dequeue();
                if (!visited.Add(currentId)) continue;

                var node = engine.GetNode(currentId);
                if (node == null) continue;

                if (currentId == id || node.Status == PipelineNodeStatus.Running || node.Status == PipelineNodeStatus.Completed)
                {
                    PersistNodeToDb(currentId);
                    foreach (var targetId in node.TargetNodeIds)
                    {
                        queue.Enqueue(targetId);
                    }
                }
            }
        }

        // Connection Management
        private async void ConnectNodeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing) return;
            try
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

                        // If the target node now receives 2+ upstream inputs, ask the user which fan-in logic to apply.
                        var targetNode = engine.GetNode(targetId);
                        if (targetNode != null && targetNode.ParentNodeIds.Count >= 2)
                        {
                            await PromptForMultiInputTriggerModeAsync(targetId, targetNode.Title, targetNode.ParentNodeIds.Count, targetNode.TriggerMode);
                        }
                    }
                    else
                    {
                        bool prevSyncing = _isSyncing;
                        _isSyncing = true;
                        try
                        {
                            cb.SelectedIndex = -1;
                        }
                        finally
                        {
                            _isSyncing = prevSyncing;
                        }

                        if (!_isDialogOpen && this.XamlRoot != null)
                        {
                            _isDialogOpen = true;
                            try
                            {
                                var dialog = new ContentDialog
                                {
                                    Title = "Cannot Create Connection",
                                    Content = "Connecting these steps would create a circular loop in the pipeline.",
                                    CloseButtonText = "OK",
                                    XamlRoot = this.XamlRoot
                                };
                                await dialog.ShowAsync();
                            }
                            finally
                            {
                                _isDialogOpen = false;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PIPELINE_CONNECT", $"Failed to connect pipeline nodes: {ex.Message}");
            }
        }

        private async Task PromptForMultiInputTriggerModeAsync(Guid targetNodeId, string targetTitle, int inputCount, PipelineTriggerMode currentMode)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;

            var waitAllRadio = new RadioButton
            {
                Content = "Wait for all input timers to finish (AND)\nStarts only after every connected input step has completed.",
                GroupName = "PipelineTriggerPolicy",
                IsChecked = currentMode == PipelineTriggerMode.WaitForAll
            };
            var firstContinueRadio = new RadioButton
            {
                Content = "Start on first input & continue (OR)\nStarts when the first input finishes; ignores later inputs while running.",
                GroupName = "PipelineTriggerPolicy",
                IsChecked = currentMode == PipelineTriggerMode.FirstInputContinue
            };
            var firstRestartRadio = new RadioButton
            {
                Content = "Start on first input & restart on next input (OR + Restart)\nStarts when the first input finishes; restarts from the beginning whenever another input finishes.",
                GroupName = "PipelineTriggerPolicy",
                IsChecked = currentMode == PipelineTriggerMode.FirstInputRestart
            };

            var contentPanel = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"'{targetTitle}' now has {inputCount} input timers feeding into it. Choose what should happen when those input timers run out:",
                        TextWrapping = TextWrapping.Wrap
                    },
                    waitAllRadio,
                    firstContinueRadio,
                    firstRestartRadio
                }
            };

            _isDialogOpen = true;
            try
            {
                var dialog = new ContentDialog
                {
                    Title = "Multiple Input Timers Behavior",
                    Content = contentPanel,
                    PrimaryButtonText = "Apply Behavior",
                    CloseButtonText = "Keep Current",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };

                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    PipelineTriggerMode chosen = PipelineTriggerMode.WaitForAll;
                    if (firstContinueRadio.IsChecked == true) chosen = PipelineTriggerMode.FirstInputContinue;
                    else if (firstRestartRadio.IsChecked == true) chosen = PipelineTriggerMode.FirstInputRestart;

                    MainWindow.Current?.PipelineEngine.SetTriggerMode(targetNodeId, chosen);
                    var targetVm = FindVm(targetNodeId);
                    if (targetVm != null)
                    {
                        targetVm.TriggerMode = chosen;
                    }
                    PersistNodeToDb(targetNodeId);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PIPELINE_TRIGGER_MODE", $"Failed to display multi-input trigger dialog: {ex.Message}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private void TriggerModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is ComboBox cb && cb.Tag is Guid id && cb.SelectedIndex >= 0 && Enum.IsDefined(typeof(PipelineTriggerMode), cb.SelectedIndex))
            {
                var mode = (PipelineTriggerMode)cb.SelectedIndex;
                var engine = MainWindow.Current?.PipelineEngine;
                var current = engine?.GetNode(id);
                if (current != null && current.TriggerMode == mode) return;

                engine?.SetTriggerMode(id, mode);
                var vm = FindVm(id);
                if (vm != null) vm.TriggerMode = mode;
                PersistNodeToDb(id);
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
            try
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
                        var engine = MainWindow.Current?.PipelineEngine;
                        engine?.SetAutomation(id, vm.ExecutablePath, vm.ExecutableArgs);
                        PersistNodeToDb(id);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PIPELINE_BROWSE", $"Failed to browse automation file: {ex.Message}");
            }
        }

        private void AutomationField_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is TextBox tb && tb.Tag is Guid id && FindVm(id) is PipelineNodeViewModel vm)
            {
                // Sync directly from tb.Text in case LostFocus fires before TwoWay binding updates VM
                string header = tb.Header?.ToString() ?? "";
                if (header.Contains("Path", StringComparison.OrdinalIgnoreCase))
                {
                    vm.ExecutablePath = tb.Text ?? "";
                }
                else if (header.Contains("Arguments", StringComparison.OrdinalIgnoreCase))
                {
                    vm.ExecutableArgs = tb.Text ?? "";
                }

                var engine = MainWindow.Current?.PipelineEngine;
                engine?.SetAutomation(id, vm.ExecutablePath, vm.ExecutableArgs);
                PersistNodeToDb(id);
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
            string trimmed = (path ?? "").Trim().Trim('"').Trim();
            try
            {
                if (string.IsNullOrWhiteSpace(trimmed)) return;

                string resolvedPath = ResolveExecutablePath(trimmed).Trim().Trim('"').Trim();
                string escapedPath = resolvedPath.Replace("\"", "\\\"");
                string safeArgs = (args ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                string? dir = Path.GetDirectoryName(resolvedPath);
                string workingDir = !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) ? dir : Environment.SystemDirectory;

                ProcessStartInfo startInfo;
                if (resolvedPath.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    string psEscapedArgs = safeArgs.Replace("\"", "\\\"");
                    startInfo = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = string.IsNullOrEmpty(psEscapedArgs)
                            ? $"-NoProfile -ExecutionPolicy Bypass -File \"{escapedPath}\""
                            : $"-NoProfile -ExecutionPolicy Bypass -File \"{escapedPath}\" {psEscapedArgs}",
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
                        Arguments = string.IsNullOrEmpty(safeArgs)
                            ? $"\"{escapedPath}\""
                            : $"\"{escapedPath}\" {safeArgs}",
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
                        Arguments = safeArgs,
                        UseShellExecute = true,
                        WorkingDirectory = workingDir,
                        CreateNoWindow = false
                    };
                }

                using var proc = Process.Start(startInfo);
                AppLogger.LogInfo("PIPELINE_EXEC", $"Launched automation: '{resolvedPath}' args='{safeArgs}'");
            }
            catch (Exception ex)
            {
                string displayName;
                try { displayName = Path.GetFileName(trimmed); }
                catch { displayName = trimmed; }
                if (string.IsNullOrWhiteSpace(displayName)) displayName = "script";

                AppLogger.LogError("PIPELINE_EXEC", $"Automation script failed for '{path}': {ex.Message}");
                NotificationService.SendTimerToast("⚠️ Automation Failed", $"Could not launch '{displayName}': {ex.Message}");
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

                if (node.Status == PipelineNodeStatus.Completed) return;

                if (node.Status != PipelineNodeStatus.Running)
                {
                    if (node.RemainingDuration <= TimeSpan.Zero)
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
                    PersistNodeToDb(id);
                }
                else
                {
                    engine.PauseNode(id);
                    PersistNodeAndDownstream(id);
                }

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
                PersistNodeAndDownstream(id);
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

        private void SoundPicker_SoundChanged(object? sender, string soundName)
        {
            if (_isSyncing) return;
            if (sender is FrameworkElement fe && fe.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm != null) vm.SelectedSound = soundName;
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
            int index = count - 1;
            int col = index % 8;
            int row = (index / 8) % 5;
            int layer = index / 40;
            double posX = Math.Clamp(100 + col * 420 + (layer % 4) * 30, MinNodeMargin, MaxNodeX);
            double posY = Math.Clamp(120 + row * 480 + (layer % 4) * 30, MinNodeMargin, MaxNodeY);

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