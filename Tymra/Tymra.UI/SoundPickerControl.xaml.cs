using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Tymra.UI;

public class SoundOptionItem : INotifyPropertyChanged
{
    public string Name { get; }
    public bool IsPlayable { get; }
    public Visibility PlayButtonVisibility => IsPlayable ? Visibility.Visible : Visibility.Collapsed;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
                OnPropertyChanged(nameof(SelectedCheckVisibility));
            }
        }
    }

    public Visibility SelectedCheckVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;

    private bool _isPlaying;
    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (_isPlaying != value)
            {
                _isPlaying = value;
                OnPropertyChanged(nameof(IsPlaying));
                OnPropertyChanged(nameof(PlayPauseGlyph));
                OnPropertyChanged(nameof(PlayPauseTooltip));
            }
        }
    }

    private bool _isPaused;
    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (_isPaused != value)
            {
                _isPaused = value;
                OnPropertyChanged(nameof(IsPaused));
                OnPropertyChanged(nameof(PlayPauseTooltip));
            }
        }
    }

    public string PlayPauseGlyph => IsPlaying ? "\uE769" : "\uE768"; // Pause vs Play
    public string PlayPauseTooltip => IsPlaying ? "Pause sample" : (IsPaused ? "Resume sample" : "Play sample");

    public SoundOptionItem(string name, bool isSelected)
    {
        Name = name;
        IsPlayable = !string.IsNullOrWhiteSpace(name) && !name.StartsWith("None", StringComparison.OrdinalIgnoreCase);
        _isSelected = isSelected;
        RefreshPlaybackState();
    }

    public void RefreshPlaybackState()
    {
        IsPlaying = SoundManager.IsSoundPlaying(Name);
        IsPaused = SoundManager.IsSoundPaused(Name);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed partial class SoundPickerControl : UserControl
{
    private readonly ObservableCollection<SoundOptionItem> _options = new();
    private bool _isFlyoutOpen;

    public static readonly DependencyProperty SelectedSoundProperty =
        DependencyProperty.Register(
            nameof(SelectedSound),
            typeof(string),
            typeof(SoundPickerControl),
            new PropertyMetadata("Alert_01", OnSelectedSoundChanged));

    public static readonly DependencyProperty AvailableSoundsProperty =
        DependencyProperty.Register(
            nameof(AvailableSounds),
            typeof(IReadOnlyList<string>),
            typeof(SoundPickerControl),
            new PropertyMetadata(null, OnAvailableSoundsChanged));

    public string SelectedSound
    {
        get => (string)GetValue(SelectedSoundProperty);
        set => SetValue(SelectedSoundProperty, value);
    }

    public IReadOnlyList<string>? AvailableSounds
    {
        get => (IReadOnlyList<string>?)GetValue(AvailableSoundsProperty);
        set => SetValue(AvailableSoundsProperty, value);
    }

    public event EventHandler<string>? SoundChanged;

    public SoundPickerControl()
    {
        this.InitializeComponent();
        SoundsListView.ItemsSource = _options;
        this.Loaded += SoundPickerControl_Loaded;
        this.Unloaded += SoundPickerControl_Unloaded;
    }

    private void SoundPickerControl_Loaded(object sender, RoutedEventArgs e)
    {
        SoundManager.OnPlaybackStateChanged -= HandlePlaybackStateChanged;
        SoundManager.OnPlaybackStateChanged += HandlePlaybackStateChanged;
        UpdateSelectedText();
        if (_options.Count == 0)
        {
            RebuildOptions();
        }
    }

    private void SoundPickerControl_Unloaded(object sender, RoutedEventArgs e)
    {
        SoundManager.OnPlaybackStateChanged -= HandlePlaybackStateChanged;
    }

    private static void OnSelectedSoundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SoundPickerControl ctrl)
        {
            ctrl.UpdateSelectedText();
            ctrl.SyncSelectionCheckmarks();
        }
    }

    private static void OnAvailableSoundsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SoundPickerControl ctrl)
        {
            ctrl.RebuildOptions();
        }
    }

    private void UpdateSelectedText()
    {
        if (SelectedSoundText != null)
        {
            SelectedSoundText.Text = string.IsNullOrWhiteSpace(SelectedSound) ? "Alert_01" : SelectedSound;
        }
    }

    private void RebuildOptions()
    {
        var sounds = AvailableSounds ?? SoundManager.GetAvailableSounds();
        string selected = SelectedSound ?? "";
        _options.Clear();
        foreach (var s in sounds)
        {
            _options.Add(new SoundOptionItem(s, string.Equals(s, selected, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private void SyncSelectionCheckmarks()
    {
        string selected = SelectedSound ?? "";
        foreach (var opt in _options)
        {
            opt.IsSelected = string.Equals(opt.Name, selected, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void HandlePlaybackStateChanged()
    {
        if (!_isFlyoutOpen) return;
        DispatcherQueue?.TryEnqueue(() =>
        {
            foreach (var opt in _options)
            {
                opt.RefreshPlaybackState();
            }
        });
    }

    private void SoundListFlyout_Opening(object sender, object e)
    {
        _isFlyoutOpen = true;
        if (_options.Count == 0)
        {
            RebuildOptions();
        }
        SyncSelectionCheckmarks();
        foreach (var opt in _options)
        {
            opt.RefreshPlaybackState();
        }
    }

    private void SoundListFlyout_Closed(object sender, object e)
    {
        _isFlyoutOpen = false;
        SoundManager.StopSound();
    }

    private void RowPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string soundName)
        {
            SoundManager.TogglePlayPause(soundName);
            foreach (var opt in _options)
            {
                opt.RefreshPlaybackState();
            }
        }
    }

    private void RowSelectSound_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string soundName)
        {
            SoundManager.StopSound();
            bool changed = !string.Equals(SelectedSound, soundName, StringComparison.Ordinal);
            SelectedSound = soundName;
            SoundListFlyout.Hide();
            if (changed)
            {
                SoundChanged?.Invoke(this, soundName);
            }
        }
    }
}

