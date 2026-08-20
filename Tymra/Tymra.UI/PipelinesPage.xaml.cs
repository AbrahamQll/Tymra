using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using Tymra.Core;

namespace Tymra.UI
{
    public class PipelineNodeViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _title = "Step Node";
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        private string _formattedRemainingTime = "00:00:00";
        public string FormattedRemainingTime
        {
            get => _formattedRemainingTime;
            set { _formattedRemainingTime = value; OnPropertyChanged(nameof(FormattedRemainingTime)); }
        }

        private string _statusText = "Idle";
        public string StatusText
        {
            get => _statusText;
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        private SolidColorBrush _statusBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
        public SolidColorBrush StatusBorderBrush
        {
            get => _statusBorderBrush;
            set { _statusBorderBrush = value; OnPropertyChanged(nameof(StatusBorderBrush)); }
        }

        private SolidColorBrush _statusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
        public SolidColorBrush StatusBackgroundBrush
        {
            get => _statusBackgroundBrush;
            set { _statusBackgroundBrush = value; OnPropertyChanged(nameof(StatusBackgroundBrush)); }
        }

        public double PositionX { get; set; } = 100;
        public double PositionY { get; set; } = 100;

        public ObservableCollection<PipelineNodeViewModel> AvailableTargetNodes { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class PipelinesPage : Page
    {
        private readonly DispatcherTimer _renderTimer;
        private readonly ObservableCollection<PipelineNodeViewModel> _nodeViewModels = new();
        private readonly HashSet<Guid> _notifiedNodes = new();

        public PipelinesPage()
        {
            this.InitializeComponent();

            NodesItemsControl.ItemsSource = _nodeViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _renderTimer.Tick += RenderTimer_Tick;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreGraphFromDb();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
        }

        private void RestoreGraphFromDb()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null || repo == null) return;

            var (persistedNodes, connections) = repo.LoadGraph();

            if (persistedNodes.Count > 0 && engine.GetAllNodes().Count == 0)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                foreach (var n in persistedNodes)
                {
                    Guid id = engine.CreateNode(n.Title, n.TargetDuration, n.PositionX, n.PositionY);
                }

                foreach (var conn in connections)
                {
                    engine.ConnectNodes(conn.Source, conn.Target);
                }

                // Delta Time Recovery Evaluation
                engine.EvaluateDeltaTime(TimeSpan.FromMinutes(2));
            }

            SyncNodesFromEngine();
        }

        private void SyncNodesFromEngine()
        {
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            var nodes = engine.GetAllNodes();
            if (nodes.Count == 0)
            {
                Guid p1 = engine.CreateNode("Step 1: Prep", TimeSpan.FromMinutes(5), 100, 100);
                Guid p2 = engine.CreateNode("Step 2: Process", TimeSpan.FromMinutes(10), 450, 100);
                engine.ConnectNodes(p1, p2);
                nodes = engine.GetAllNodes();
            }

            _nodeViewModels.Clear();
            foreach (var n in nodes)
            {
                var vm = new PipelineNodeViewModel
                {
                    Id = n.Id,
                    Title = n.Title,
                    PositionX = n.PositionX,
                    PositionY = n.PositionY
                };

                UpdateVmStatus(vm, n);
                _nodeViewModels.Add(vm);
            }

            foreach (var vm in _nodeViewModels)
            {
                vm.AvailableTargetNodes.Clear();
                foreach (var other in _nodeViewModels)
                {
                    if (other.Id != vm.Id)
                    {
                        vm.AvailableTargetNodes.Add(other);
                    }
                }
            }
        }

        private void RenderTimer_Tick(object? sender, object e)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            if (engine == null) return;

            foreach (var vm in _nodeViewModels)
            {
                var item = engine.GetNode(vm.Id);
                if (item != null)
                {
                    UpdateVmStatus(vm, item);

                    if (item.Status == PipelineNodeStatus.Completed && !_notifiedNodes.Contains(item.Id))
                    {
                        _notifiedNodes.Add(item.Id);
                        StickyAlarmService.ShowStickyAlarmToast($"Pipeline: {item.Title}", "Workflow step completed!");

                        if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
                        {
                            try
                            {
                                Process.Start(new ProcessStartInfo
                                {
                                    FileName = item.ExecutablePath,
                                    Arguments = item.ExecutableArgs,
                                    UseShellExecute = true
                                });
                            }
                            catch (Exception ex)
                            {
                                Debug.WriteLine($"[Automation Exception] {ex.Message}");
                            }
                        }
                    }
                }
            }
        }

        private static void UpdateVmStatus(PipelineNodeViewModel vm, PipelineNodeItem item)
        {
            vm.FormattedRemainingTime = $"{item.RemainingDuration.Hours:D2}:{item.RemainingDuration.Minutes:D2}:{item.RemainingDuration.Seconds:D2}";
            vm.StatusText = item.Status.ToString();

            switch (item.Status)
            {
                case PipelineNodeStatus.Running:
                    vm.StatusBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212)); // Blue
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                    break;
                case PipelineNodeStatus.Completed:
                    vm.StatusBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65)); // Green
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65));
                    break;
                case PipelineNodeStatus.Failed:
                    vm.StatusBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)); // Red
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                    break;
                default:
                    vm.StatusBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128)); // Gray
                    vm.StatusBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
                    break;
            }
        }

        private void AddNodeButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.PipelineEngine;
            var repo = MainWindow.Current?.PipelineRepository;
            if (engine == null) return;

            int count = engine.GetAllNodes().Count + 1;
            double posX = 100 + ((count - 1) % 4) * 320;
            double posY = 100 + ((count - 1) / 4) * 220;

            Guid id = engine.CreateNode($"Step {count}", TimeSpan.FromMinutes(10), posX, posY);

            var item = engine.GetNode(id);
            if (item != null && repo != null)
            {
                repo.SaveNode(item, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            }

            SyncNodesFromEngine();
        }

        private void StartNode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.StartNode(id);
            }
        }

        private void MarkStepComplete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                engine?.CompleteStepEarly(id);
            }
        }

        private void ConnectNodeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid sourceId && cb.SelectedValue is Guid targetId)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var repo = MainWindow.Current?.PipelineRepository;

                engine?.ConnectNodes(sourceId, targetId);
                repo?.SaveConnection(sourceId, targetId);
            }
        }

        private void NodeTitle_LostFocus(object sender, RoutedEventArgs e)
        {
            // Title updated
        }

        private void DeleteNode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.PipelineEngine;
                var repo = MainWindow.Current?.PipelineRepository;

                engine?.CompleteStepEarly(id);
                repo?.DeleteNode(id);
                SyncNodesFromEngine();
            }
        }
    }
}