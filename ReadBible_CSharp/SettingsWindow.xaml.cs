using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ReadBible
{
    /// <summary>
    /// Windows 11 스타일 설정 플라이아웃.
    /// 모든 변경은 즉시 위젯에 반영되고 자동 저장된다.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly MainWindow _main;
        private readonly BibleSettings _settings;
        private bool _loading = true;

        public SettingsWindow(MainWindow main)
        {
            InitializeComponent();
            _main = main;
            _settings = main.Settings;
            Owner = main;
            Loaded += (s, e) => PositionNearWidget();

            LoadValues();
            _loading = false;
        }

        // ─── 초기값 로드 ───────────────────────────────────────────
        private void LoadValues()
        {
            FontSizeSlider.Value = _settings.FontSize;
            OpacitySlider.Value = _settings.Opacity;
            FontSizeValueLabel.Text = $"{_settings.FontSize}px";
            OpacityValueLabel.Text = $"{_settings.Opacity}%";
            SkipSundayToggle.IsChecked = _settings.SkipSunday;
            TaskbarToggle.IsChecked = _settings.ShowInTaskbar;
            AutoStartToggle.IsChecked = _settings.AutoStart;
            AutoAdvanceToggle.IsChecked = _settings.AutoAdvance;
            IntervalSlider.Value = _settings.AutoAdvanceSeconds;
            IntervalValueLabel.Text = $"{_settings.AutoAdvanceSeconds}초";

            StartDatePicker.SelectedDate = _settings.GetStartDate();

            // 계획 파일 목록 (앱 디렉터리의 plan*.json)
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var planFiles = Directory.GetFiles(baseDir, "plan*.json")
                                     .Select(Path.GetFileName)
                                     .Where(f => f != null)
                                     .OrderBy(f => f)
                                     .ToList();
            foreach (var f in planFiles)
                PlanComboBox.Items.Add(f);

            string current = _settings.SelectedPlanFile ?? "plan.json";
            PlanComboBox.SelectedItem = planFiles.Contains(current)
                ? current : (planFiles.Count > 0 ? planFiles[0] : null);

            UpdateSwatchSelection(_settings.FontColor);
        }

        // 위젯 오른쪽에 배치하되 화면을 벗어나면 왼쪽/안쪽으로 보정
        private void PositionNearWidget()
        {
            var area = SystemParameters.WorkArea;
            double left = _main.Left + _main.Width + 4;
            if (left + ActualWidth > area.Right)
                left = _main.Left - ActualWidth - 4;
            if (left < area.Left) left = area.Left;

            double top = _main.Top;
            if (top + ActualHeight > area.Bottom) top = area.Bottom - ActualHeight;
            if (top < area.Top) top = area.Top;

            Left = left;
            Top = top;
        }

        // ─── 즉시 적용 헬퍼 ────────────────────────────────────────
        private void ApplyAndSave()
        {
            if (_loading) return;
            _main.ApplyVisualSettings();
            _main.SaveSettingsToDisk();
        }

        // ─── 이벤트 핸들러 ─────────────────────────────────────────
        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (FontSizeValueLabel == null) return;
            FontSizeValueLabel.Text = $"{(int)e.NewValue}px";
            if (_loading) return;
            _settings.FontSize = (int)e.NewValue;
            ApplyAndSave();
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (OpacityValueLabel == null) return;
            OpacityValueLabel.Text = $"{(int)e.NewValue}%";
            if (_loading) return;
            _settings.Opacity = (int)e.NewValue;
            ApplyAndSave();
        }

        private void Color_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Background is not SolidColorBrush brush) return;
            string hex = brush.Color.ToString();          // #AARRGGBB
            hex = "#" + hex.Substring(3);                 // → #RRGGBB
            _settings.FontColor = hex;
            UpdateSwatchSelection(hex);
            ApplyAndSave();
        }

        private void UpdateSwatchSelection(string hex)
        {
            foreach (var child in ColorPanel.Children.OfType<Button>())
            {
                bool selected = child.Background is SolidColorBrush b &&
                                ("#" + b.Color.ToString().Substring(3))
                                    .Equals(hex, StringComparison.OrdinalIgnoreCase);
                child.Tag = selected ? "Selected" : null;
            }
        }

        private void PlanComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || PlanComboBox.SelectedItem is not string plan) return;
            if (plan == _settings.SelectedPlanFile) return;
            _settings.SelectedPlanFile = plan;
            _main.ReloadPlan();
            _main.SaveSettingsToDisk();
        }

        private void StartDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || StartDatePicker.SelectedDate is not DateTime date) return;
            _settings.StartDate = date.ToString("yyyy-MM-dd");
            _main.RecalculateToday();
            _main.SaveSettingsToDisk();
        }

        private void AutoAdvance_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.AutoAdvance = AutoAdvanceToggle.IsChecked ?? false;
            ApplyAndSave();
        }

        private void IntervalSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IntervalValueLabel == null) return;
            IntervalValueLabel.Text = $"{(int)e.NewValue}초";
            if (_loading) return;
            _settings.AutoAdvanceSeconds = (int)e.NewValue;
            ApplyAndSave();
        }

        private void SkipSunday_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.SkipSunday = SkipSundayToggle.IsChecked ?? true;
            _main.RecalculateToday();
            _main.SaveSettingsToDisk();
        }

        private void Taskbar_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.ShowInTaskbar = TaskbarToggle.IsChecked ?? false;
            ApplyAndSave();
        }

        private void AutoStart_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.AutoStart = AutoStartToggle.IsChecked ?? true;
            _main.SetStartup(_settings.AutoStart);
            _main.SaveSettingsToDisk();
        }

        // ─── 창 조작 ───────────────────────────────────────────────
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                try { DragMove(); } catch { }
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
