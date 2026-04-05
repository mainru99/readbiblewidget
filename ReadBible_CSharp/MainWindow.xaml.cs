using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ReadBible
{
    public partial class MainWindow : Window
    {
        // ── 상태 필드 ──────────────────────────────────────────────
        private BibleSettings _settings = new BibleSettings();
        private Dictionary<string, Dictionary<string, List<string>>> _bibleData
            = new Dictionary<string, Dictionary<string, List<string>>>();
        private List<PlanDay> _flatPlan = new List<PlanDay>();
        private readonly DateTime _startDate = new DateTime(2026, 1, 19);
        private int _currentDayIndex = 0;
        private int _currentVersePointer = 0;

        // ── 경로 ───────────────────────────────────────────────────
        private readonly string _settingsDir;
        private readonly string _settingsPath;
        private readonly string _logPath;

        // ── 기타 ──────────────────────────────────────────────────
        private string _tempColor = "#FFFFFF";
        private System.Windows.Forms.NotifyIcon _trayIcon;

        // ═══════════════════════════════════════════════════════════
        public MainWindow()
        {
            _settingsDir  = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReadBible");
            _settingsPath = Path.Combine(_settingsDir, "settings.json");
            _logPath      = Path.Combine(_settingsDir, "error_log.txt");

            try
            {
                InitializeComponent();

                FontSizeSlider.ValueChanged += OnSliderChanged;
                OpacitySlider.ValueChanged  += OnSliderChanged;

                try
                {
                    this.Icon = new System.Windows.Media.Imaging.BitmapImage(
                        new Uri("pack://application:,,,/icon.png"));
                }
                catch { }

                if (!Directory.Exists(_settingsDir))
                    Directory.CreateDirectory(_settingsDir);

                LoadInitialData();
                InitTrayIcon();
                ApplySettings();
                UpdateDisplay();
            }
            catch (Exception ex)
            {
                LogError("Startup", ex);
                System.Windows.MessageBox.Show(
                    $"프로그램 초기화 중 오류가 발생했습니다.\n\n{ex.Message}",
                    "초기화 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                System.Windows.Application.Current.Shutdown();
            }
        }

        // ─── 슬라이더 ──────────────────────────────────────────────
        private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (FontSizeValueLabel != null && FontSizeSlider != null)
                FontSizeValueLabel.Text = $"{(int)FontSizeSlider.Value}px";
            if (OpacityValueLabel != null && OpacitySlider != null)
                OpacityValueLabel.Text = $"{(int)OpacitySlider.Value}%";
        }

        // ─── 트레이 아이콘 ─────────────────────────────────────────
        private void InitTrayIcon()
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon();
            _trayIcon.Text = "ReadBible Widget";

            try
            {
                var res = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/icon.png"));
                if (res != null)
                {
                    using (var bmp = new System.Drawing.Bitmap(res.Stream))
                        _trayIcon.Icon = System.Drawing.Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { }

            _trayIcon.Visible = true;

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("위젯 보이기/숨기기", null, (s, e) =>
                Dispatcher.Invoke(() =>
                {
                    if (this.Visibility == Visibility.Visible) this.Hide();
                    else { this.Show(); this.Activate(); }
                }));
            menu.Items.Add("-");
            menu.Items.Add("종료", null, (s, e) =>
                System.Windows.Application.Current.Shutdown());

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (s, e) =>
                Dispatcher.Invoke(() =>
                {
                    if (this.Visibility == Visibility.Visible) this.Hide();
                    else { this.Show(); this.Activate(); }
                });
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            base.OnClosed(e);
        }

        // ─── 로그 ──────────────────────────────────────────────────
        private void LogError(string context, Exception ex)
        {
            try
            {
                if (!Directory.Exists(_settingsDir)) Directory.CreateDirectory(_settingsDir);
                File.AppendAllText(_logPath, $"[{DateTime.Now}][{context}] {ex}\n");
            }
            catch { }
        }

        // ─── 데이터 로딩 ───────────────────────────────────────────
        private void LoadInitialData()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string bibleFile = Path.Combine(baseDir, "bible_data.json");

            // 선택된 계획 파일 결정
            string planFileName = _settings.SelectedPlanFile ?? "plan.json";
            string planFile     = Path.Combine(baseDir, planFileName);
            if (!File.Exists(planFile))
            {
                planFile     = Path.Combine(baseDir, "plan.json");
                planFileName = "plan.json";
                _settings.SelectedPlanFile = planFileName;
            }

            if (!File.Exists(bibleFile) || !File.Exists(planFile))
                throw new FileNotFoundException(
                    $"필수 데이터 파일을 찾을 수 없습니다.\n경로: {baseDir}");

            // 설정 로드
            if (File.Exists(_settingsPath))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<BibleSettings>(
                        File.ReadAllText(_settingsPath));
                    if (loaded != null) _settings = loaded;
                }
                catch { _settings = new BibleSettings(); }
            }

            // 성경 데이터 로드
            try
            {
                var bibleData = JsonSerializer.Deserialize<
                    Dictionary<string, Dictionary<string, List<string>>>>(
                        File.ReadAllText(bibleFile));
                if (bibleData != null) _bibleData = bibleData;

                var weeks = JsonSerializer.Deserialize<List<PlanWeek>>(File.ReadAllText(planFile));
                _flatPlan.Clear();
                if (weeks != null)
                    foreach (var w in weeks)
                        if (w.daily != null) _flatPlan.AddRange(w.daily);
            }
            catch (Exception ex)
            {
                throw new Exception("JSON 데이터를 파싱하는 중 오류가 발생했습니다.", ex);
            }

            if (_settings.X != 0 || _settings.Y != 0)
            {
                this.Left = _settings.X;
                this.Top  = _settings.Y;
            }

            _currentDayIndex     = CalculateTodayIndex();
            _currentVersePointer = _settings.CurrentVerseIndex.GetValueOrDefault(0);
        }

        // 계획 파일만 다시 로드 (선택 변경 시 사용)
        private void ReloadPlan()
        {
            string baseDir    = AppDomain.CurrentDomain.BaseDirectory;
            string planFile   = Path.Combine(baseDir, _settings.SelectedPlanFile ?? "plan.json");
            if (!File.Exists(planFile)) planFile = Path.Combine(baseDir, "plan.json");

            try
            {
                var weeks = JsonSerializer.Deserialize<List<PlanWeek>>(File.ReadAllText(planFile));
                _flatPlan.Clear();
                if (weeks != null)
                    foreach (var w in weeks)
                        if (w.daily != null) _flatPlan.AddRange(w.daily);

                _currentDayIndex     = CalculateTodayIndex();
                _currentVersePointer = 0;
                UpdateDisplay();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"계획 파일을 불러오는 데 실패했습니다.\n{ex.Message}",
                    "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─── 날짜 인덱스 계산 ──────────────────────────────────────
        private int CalculateTodayIndex()
        {
            DateTime today = DateTime.Today;
            if (today < _startDate) return 0;

            int diff = (int)(today - _startDate).TotalDays;

            int idx;
            if (_settings.SkipSunday)
                // 6일/주 형식: 7일 중 6일 읽기 (일요일 제외)
                idx = ((diff / 7) * 6) + Math.Min(diff % 7, 5);
            else
                // 7일/주 형식: 매일 읽기 (60일 계획 등)
                idx = diff;

            return Math.Max(0, Math.Min(idx, _flatPlan.Count - 1));
        }

        // ─── 화면 업데이트 ─────────────────────────────────────────
        private void UpdateDisplay()
        {
            if (_flatPlan.Count == 0) return;
            int idx = Math.Max(0, Math.Min(_currentDayIndex, _flatPlan.Count - 1));

            var verses = GetDayVerses(_flatPlan[idx]);
            if (verses.Count == 0) return;

            if (_currentVersePointer >= verses.Count) _currentVersePointer = 0;
            var v = verses[_currentVersePointer];

            VerseTextBlock.Text     = v.Text;
            ReferenceTextBlock.Text = $"{v.Book} {v.Chapter}:{v.Verse}";

            var di = GetPlanDateInfo(idx);
            PlanInfoTextBlock.Text  =
                $"{di.Label} ({di.DateStr}) | {_currentVersePointer + 1}/{verses.Count}";

            SaveCurrentState();
        }

        private List<VerseInfo> GetDayVerses(PlanDay day)
        {
            var result = new List<VerseInfo>();
            if (string.IsNullOrEmpty(day.book)) return result;
            if (!_bibleData.TryGetValue(day.book, out var bookData)) return result;

            try
            {
                string[] r = day.range.Split('-');
                int start  = int.Parse(r[0]);
                int end    = r.Length > 1 ? int.Parse(r[1]) : start;

                for (int c = start; c <= end; c++)
                {
                    if (bookData.TryGetValue(c.ToString(), out var cv))
                        for (int i = 0; i < cv.Count; i++)
                            result.Add(new VerseInfo
                            {
                                Book    = day.book,
                                Chapter = c,
                                Verse   = i + 1,
                                Text    = cv[i]
                            });
                }
            }
            catch { }

            return result;
        }

        private (string Label, string DateStr) GetPlanDateInfo(int idx)
        {
            DateTime dt = _startDate.AddDays(((idx / 6) * 7) + (idx % 6));
            return ($"{(idx / 6) + 1}주 {(idx % 6) + 1}일", $"{dt.Month}/{dt.Day}");
        }

        // ─── 설정 적용 / 저장 ──────────────────────────────────────
        private void ApplySettings()
        {
            VerseTextBlock.FontSize = _settings.FontSize;
            this.Opacity            = _settings.Opacity / 100.0;
            this.ShowInTaskbar      = _settings.ShowInTaskbar;

            _tempColor = string.IsNullOrEmpty(_settings.FontColor)
                ? "#FFFFFF" : _settings.FontColor;
            UpdateFontColor(_tempColor);

            if (FontSizeSlider     != null) FontSizeSlider.Value        = _settings.FontSize;
            if (OpacitySlider      != null) OpacitySlider.Value         = _settings.Opacity;
            if (TaskbarCheckBox    != null) TaskbarCheckBox.IsChecked   = _settings.ShowInTaskbar;
            if (AutoStartCheckBox  != null) AutoStartCheckBox.IsChecked = _settings.AutoStart;
            if (FontSizeValueLabel != null) FontSizeValueLabel.Text     = $"{_settings.FontSize}px";
            if (OpacityValueLabel  != null) OpacityValueLabel.Text      = $"{_settings.Opacity}%";
            if (SkipSundayCheckBox != null) SkipSundayCheckBox.IsChecked= _settings.SkipSunday;

            // 읽기 계획 ComboBox 채우기 (앱 디렉터리의 plan*.json 파일 목록)
            if (PlanComboBox != null)
            {
                PlanComboBox.Items.Clear();
                string baseDir   = AppDomain.CurrentDomain.BaseDirectory;
                var planFiles    = Directory.GetFiles(baseDir, "plan*.json")
                                            .Select(Path.GetFileName)
                                            .Where(f => f != null)
                                            .OrderBy(f => f)
                                            .ToList();

                foreach (var f in planFiles)
                    PlanComboBox.Items.Add(f);

                string current = _settings.SelectedPlanFile ?? "plan.json";
                PlanComboBox.SelectedItem = planFiles.Contains(current)
                    ? current : (planFiles.Count > 0 ? planFiles[0] : null);
            }
        }

        private void UpdateFontColor(string hex)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                VerseTextBlock.Foreground = new SolidColorBrush(c);
            }
            catch { VerseTextBlock.Foreground = Brushes.White; }
        }

        private void SaveCurrentState()
        {
            _settings.CurrentDayIndex   = _currentDayIndex;
            _settings.CurrentVerseIndex = _currentVersePointer;
            _settings.X = this.Left;
            _settings.Y = this.Top;
            try { File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings)); }
            catch { }
        }

        // ─── 마우스 이벤트 ─────────────────────────────────────────
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left) this.DragMove();
        }

        private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (SettingsModal.Visibility != Visibility.Visible)
            {
                ControlPanel.Opacity   = 1;
                MainBorder.BorderBrush =
                    new SolidColorBrush(Color.FromRgb(255, 255, 255)) { Opacity = 0.2 };
                MainBorder.Background  =
                    new SolidColorBrush(Color.FromRgb(0, 0, 0)) { Opacity = 0.08 };
            }
        }

        private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            ControlPanel.Opacity   = 0;
            MainBorder.BorderBrush = Brushes.Transparent;
            MainBorder.Background  =
                new SolidColorBrush(Color.FromRgb(0, 0, 0)) { Opacity = 0.01 };
        }

        // ─── 네비게이션 ────────────────────────────────────────────
        private void NextVerse_Click(object sender, RoutedEventArgs e)
        {
            if (_flatPlan.Count == 0) return;
            var verses = GetDayVerses(_flatPlan[_currentDayIndex]);

            if (_currentVersePointer < verses.Count - 1)
            {
                _currentVersePointer++;
                UpdateDisplay();
            }
            else
            {
                // 오늘 마지막 구절 → 다음 날 이동 확인
                if (_currentDayIndex >= _flatPlan.Count - 1) return;

                var result = System.Windows.MessageBox.Show(
                    "오늘 분량을 모두 읽으셨습니다.\n다음 날로 넘어가시겠습니까?",
                    "다음 날로 이동",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                    NextDay_Click(null, null);
            }
        }

        private void PrevVerse_Click(object sender, RoutedEventArgs e)
        {
            if (_currentVersePointer > 0)
            { _currentVersePointer--; UpdateDisplay(); }
            else PrevDay_Click(null, true);
        }

        private void NextDay_Click(object sender, RoutedEventArgs e)
        {
            if (_currentDayIndex < _flatPlan.Count - 1)
            { _currentDayIndex++; _currentVersePointer = 0; UpdateDisplay(); }
        }

        private void PrevDay_Click(object sender, RoutedEventArgs e)
            => PrevDay_Click(sender, false);

        private void PrevDay_Click(object sender, bool toLast)
        {
            if (_currentDayIndex <= 0) return;
            _currentDayIndex--;
            if (toLast)
            {
                var v = GetDayVerses(_flatPlan[_currentDayIndex]);
                _currentVersePointer = Math.Max(0, v.Count - 1);
            }
            else _currentVersePointer = 0;
            UpdateDisplay();
        }

        // ─── 설정 UI ───────────────────────────────────────────────
        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            ApplySettings(); // 열기 전 최신 상태 반영
            SettingsModal.Visibility = Visibility.Visible;
            ControlPanel.Opacity     = 0;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
            => System.Windows.Application.Current.Shutdown();

        private void Color_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string hex)
            { _tempColor = hex; UpdateFontColor(hex); }
        }

        private void SaveSettings_Click(object sender, RoutedEventArgs e)
        {
            _settings.FontSize      = (int)FontSizeSlider.Value;
            _settings.Opacity       = (int)OpacitySlider.Value;
            _settings.FontColor     = _tempColor;
            _settings.ShowInTaskbar = TaskbarCheckBox.IsChecked ?? true;
            _settings.AutoStart     = AutoStartCheckBox.IsChecked ?? true;
            _settings.SkipSunday    = SkipSundayCheckBox.IsChecked ?? true;

            // 읽기 계획 변경 여부 확인
            string newPlan    = PlanComboBox.SelectedItem as string ?? "plan.json";
            bool   planChanged = newPlan != _settings.SelectedPlanFile;
            _settings.SelectedPlanFile = newPlan;

            SetStartup(_settings.AutoStart);
            ApplySettings();
            SaveCurrentState();
            SettingsModal.Visibility = Visibility.Collapsed;

            // 계획이 바뀌면 데이터 다시 로드
            if (planChanged) ReloadPlan();
        }

        private void SetStartup(bool enable)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(
                    "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (rk == null) return;
                    string exePath = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory, "ReadBible.exe");
                    if (enable) rk.SetValue("ReadBibleWidget", exePath);
                    else        rk.DeleteValue("ReadBibleWidget", false);
                }
            }
            catch { }
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 데이터 모델
    // ═══════════════════════════════════════════════════════════════
    public class BibleSettings
    {
        public int    FontSize           { get; set; } = 18;
        public int    Opacity            { get; set; } = 100;
        public string FontColor          { get; set; } = "#FFFFFF";
        public bool   ShowInTaskbar      { get; set; } = false;
        public bool   AutoStart          { get; set; } = true;
        // 읽기 계획 설정
        public string SelectedPlanFile   { get; set; } = "plan.json";
        public bool   SkipSunday         { get; set; } = true;
        // 현재 위치
        public int?   CurrentDayIndex    { get; set; }
        public int?   CurrentVerseIndex  { get; set; }
        public double X                  { get; set; }
        public double Y                  { get; set; }
    }

    public class PlanWeek
    {
        public int           week  { get; set; }
        public List<PlanDay> daily { get; set; } = new List<PlanDay>();
    }

    public class PlanDay
    {
        public int    day   { get; set; }
        public string book  { get; set; } = string.Empty;
        public string range { get; set; } = string.Empty;
    }

    public class VerseInfo
    {
        public string Book    { get; set; } = string.Empty;
        public int    Chapter { get; set; }
        public int    Verse   { get; set; }
        public string Text    { get; set; } = string.Empty;
    }
}
