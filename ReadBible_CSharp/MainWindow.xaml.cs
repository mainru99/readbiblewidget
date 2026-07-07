using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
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
        private int _currentDayIndex = 0;
        private int _currentVersePointer = 0;
        private bool _pendingDayAdvance = false;   // 마지막 구절에서 한 번 더 넘기면 다음 날

        // ── 경로 ───────────────────────────────────────────────────
        private readonly string _settingsDir;
        private readonly string _settingsPath;
        private readonly string _logPath;

        // ── 타이머 ─────────────────────────────────────────────────
        private readonly DispatcherTimer _saveTimer;   // 설정 저장 디바운스
        private readonly DispatcherTimer _autoTimer;   // 자동 넘김

        // ── 기타 ──────────────────────────────────────────────────
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private SettingsWindow _settingsWindow;

        /// <summary>설정 창에서 공유하는 설정 객체</summary>
        public BibleSettings Settings => _settings;

        // ═══════════════════════════════════════════════════════════
        public MainWindow()
        {
            _settingsDir  = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReadBible");
            _settingsPath = Path.Combine(_settingsDir, "settings.json");
            _logPath      = Path.Combine(_settingsDir, "error_log.txt");

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); WriteSettingsFile(); };

            _autoTimer = new DispatcherTimer();
            _autoTimer.Tick += (s, e) =>
            {
                // 사용자가 읽는 중(마우스 오버)이거나 숨김 상태면 건너뜀
                if (!IsMouseOver && IsVisible) AdvanceVerse(wrap: true);
            };

            try
            {
                InitializeComponent();

                try
                {
                    this.Icon = new System.Windows.Media.Imaging.BitmapImage(
                        new Uri("pack://application:,,,/icon.png"));
                }
                catch { }

                if (!Directory.Exists(_settingsDir))
                    Directory.CreateDirectory(_settingsDir);

                LoadSettings();
                ApplyWindowPosition();
                InitTrayIcon();
                ApplyVisualSettings();

                // 자동 시작 경로 자가 복구: 앱을 새 위치로 업데이트/이동해도
                // 시작 시 레지스트리를 현재 실행 경로로 갱신한다
                if (_settings.AutoStart) SetStartup(true);

                // 무거운 데이터(성경 4.5MB)는 창을 띄운 뒤 백그라운드에서 로드
                Loaded += async (s, e) => await LoadDataAsync();
                LocationChanged += (s, e) => SaveCurrentState();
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
            menu.Items.Add("설정", null, (s, e) =>
                Dispatcher.Invoke(OpenSettings));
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
            _saveTimer.Stop();
            _autoTimer.Stop();
            WriteSettingsFile();   // 대기 중인 변경 사항 즉시 저장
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

        // ─── 설정 로드 / 창 위치 ───────────────────────────────────
        private void LoadSettings()
        {
            if (!File.Exists(_settingsPath)) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<BibleSettings>(
                    File.ReadAllText(_settingsPath));
                if (loaded != null) _settings = loaded;
            }
            catch { _settings = new BibleSettings(); }
        }

        // 저장된 위치가 모니터 해제 등으로 화면 밖이면 보이는 범위로 보정
        private void ApplyWindowPosition()
        {
            if (_settings.X == 0 && _settings.Y == 0) return;

            double vl = SystemParameters.VirtualScreenLeft;
            double vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth;
            double vb = vt + SystemParameters.VirtualScreenHeight;

            this.Left = Math.Min(Math.Max(_settings.X, vl), vr - this.Width);
            this.Top  = Math.Min(Math.Max(_settings.Y, vt), vb - this.Height);
        }

        // ─── 데이터 로딩 (백그라운드) ──────────────────────────────
        private async Task LoadDataAsync()
        {
            string baseDir   = AppDomain.CurrentDomain.BaseDirectory;
            string bibleFile = Path.Combine(baseDir, "bible_data.json");

            string planFileName = _settings.SelectedPlanFile ?? "plan.json";
            string planFile     = Path.Combine(baseDir, planFileName);
            if (!File.Exists(planFile))
            {
                planFile = Path.Combine(baseDir, "plan.json");
                _settings.SelectedPlanFile = "plan.json";
            }

            try
            {
                if (!File.Exists(bibleFile) || !File.Exists(planFile))
                    throw new FileNotFoundException(
                        $"필수 데이터 파일을 찾을 수 없습니다.\n경로: {baseDir}");

                var (bible, plan) = await Task.Run(() =>
                {
                    var b = JsonSerializer.Deserialize<
                        Dictionary<string, Dictionary<string, List<string>>>>(
                            File.ReadAllText(bibleFile))
                        ?? new Dictionary<string, Dictionary<string, List<string>>>();

                    var weeks = JsonSerializer.Deserialize<List<PlanWeek>>(
                        File.ReadAllText(planFile));
                    var flat = new List<PlanDay>();
                    if (weeks != null)
                        foreach (var w in weeks)
                            if (w.daily != null) flat.AddRange(w.daily);

                    return (b, flat);
                });

                _bibleData = bible;
                _flatPlan  = plan;

                _currentDayIndex     = CalculateTodayIndex();
                _currentVersePointer = _settings.CurrentVerseIndex.GetValueOrDefault(0);
                UpdateDisplay();
            }
            catch (Exception ex)
            {
                LogError("DataLoad", ex);
                VerseTextBlock.Text     = "데이터를 불러오지 못했습니다.\n트레이 아이콘에서 종료 후 재설치를 확인해 주세요.";
                ReferenceTextBlock.Text = "오류";
            }
        }

        // 계획 파일만 다시 로드 (선택 변경 시 사용)
        public void ReloadPlan()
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
                _pendingDayAdvance   = false;
                UpdateDisplay();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"계획 파일을 불러오는 데 실패했습니다.\n{ex.Message}",
                    "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>시작일/일요일 설정 변경 시 오늘 위치 재계산</summary>
        public void RecalculateToday()
        {
            _currentDayIndex     = CalculateTodayIndex();
            _currentVersePointer = 0;
            _pendingDayAdvance   = false;
            UpdateDisplay();
        }

        // ─── 날짜 인덱스 계산 ──────────────────────────────────────
        private int CalculateTodayIndex()
        {
            DateTime today     = DateTime.Today;
            DateTime startDate = _settings.GetStartDate();
            if (today < startDate) return 0;

            int diff = (int)(today - startDate).TotalDays;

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
            int planPercent = (int)((idx + 1) * 100.0 / _flatPlan.Count);
            PlanInfoTextBlock.Text  =
                $"{di.Label} ({di.DateStr}) | {_currentVersePointer + 1}/{verses.Count} | 전체 {planPercent}%";

            DayProgressScale.ScaleX = (_currentVersePointer + 1) / (double)verses.Count;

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
            DateTime startDate = _settings.GetStartDate();
            if (_settings.SkipSunday)
            {
                // 6일/주 형식: 일요일을 건너뛴 실제 달력 날짜 계산
                DateTime dt = startDate.AddDays(((idx / 6) * 7) + (idx % 6));
                return ($"{(idx / 6) + 1}주 {(idx % 6) + 1}일", $"{dt.Month}/{dt.Day}");
            }
            else
            {
                DateTime dt = startDate.AddDays(idx);
                return ($"{idx + 1}일차", $"{dt.Month}/{dt.Day}");
            }
        }

        // ─── 설정 적용 / 저장 ──────────────────────────────────────
        /// <summary>설정(글자·투명도·작업표시줄·자동 넘김)을 위젯에 즉시 반영</summary>
        public void ApplyVisualSettings()
        {
            VerseTextBlock.FontSize = _settings.FontSize;
            this.Opacity            = _settings.Opacity / 100.0;
            this.ShowInTaskbar      = _settings.ShowInTaskbar;

            string color = string.IsNullOrEmpty(_settings.FontColor)
                ? "#FFFFFF" : _settings.FontColor;
            UpdateFontColor(color);

            ConfigureAutoAdvance();
        }

        private void ConfigureAutoAdvance()
        {
            _autoTimer.Stop();
            if (_settings.AutoAdvance && _settings.AutoAdvanceSeconds >= 3)
            {
                _autoTimer.Interval = TimeSpan.FromSeconds(_settings.AutoAdvanceSeconds);
                _autoTimer.Start();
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

        public void SaveSettingsToDisk() => SaveCurrentState();

        // 변경 직후 400ms 안에 추가 변경이 없을 때만 실제 파일 쓰기 (디바운스)
        private void SaveCurrentState()
        {
            _settings.CurrentDayIndex   = _currentDayIndex;
            _settings.CurrentVerseIndex = _currentVersePointer;
            _settings.X = this.Left;
            _settings.Y = this.Top;

            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void WriteSettingsFile()
        {
            try { File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings)); }
            catch { }
        }

        // ─── 마우스 이벤트 ─────────────────────────────────────────
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            // 드래그면 이동, 제자리 클릭이면 다음 구절
            double startX = this.Left, startY = this.Top;
            try { this.DragMove(); } catch { }

            if (Math.Abs(this.Left - startX) < 2 && Math.Abs(this.Top - startY) < 2)
                AdvanceVerse();
        }

        private void Window_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            PreviousVerse();
            e.Handled = true;
        }

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // 본문이 넘쳐 스크롤이 필요한 경우엔 스크롤 우선
            if (VerseScrollViewer.ScrollableHeight > 0) return;

            if (e.Delta < 0) AdvanceVerse();
            else             PreviousVerse();
            e.Handled = true;
        }

        private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            ControlPanel.Opacity   = 1;
            MainBorder.BorderBrush =
                new SolidColorBrush(Color.FromRgb(255, 255, 255)) { Opacity = 0.2 };
            MainBorder.Background  =
                new SolidColorBrush(Color.FromRgb(0, 0, 0)) { Opacity = 0.08 };
        }

        private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            ControlPanel.Opacity   = 0;
            MainBorder.BorderBrush = Brushes.Transparent;
            MainBorder.Background  =
                new SolidColorBrush(Color.FromRgb(0, 0, 0)) { Opacity = 0.01 };
        }

        // ─── 네비게이션 ────────────────────────────────────────────
        /// <summary>다음 구절. wrap=true면 마지막 구절에서 처음으로 순환(자동 넘김용)</summary>
        private void AdvanceVerse(bool wrap = false)
        {
            if (_flatPlan.Count == 0) return;
            var verses = GetDayVerses(_flatPlan[_currentDayIndex]);
            if (verses.Count == 0) return;

            if (_currentVersePointer < verses.Count - 1)
            {
                _currentVersePointer++;
                _pendingDayAdvance = false;
                UpdateDisplay();
            }
            else if (wrap)
            {
                _currentVersePointer = 0;
                UpdateDisplay();
            }
            else if (_currentDayIndex < _flatPlan.Count - 1)
            {
                // 모달 대신 인라인 안내: 한 번 더 넘기면 다음 날로
                if (_pendingDayAdvance)
                {
                    _pendingDayAdvance = false;
                    NextDay_Click(null, null);
                }
                else
                {
                    _pendingDayAdvance = true;
                    PlanInfoTextBlock.Text = "오늘 분량 완료 ✓ 한 번 더 넘기면 다음 날";
                }
            }
        }

        private void PreviousVerse()
        {
            _pendingDayAdvance = false;
            if (_currentVersePointer > 0)
            { _currentVersePointer--; UpdateDisplay(); }
            else PrevDay(toLast: true);
        }

        private void NextVerse_Click(object sender, RoutedEventArgs e) => AdvanceVerse();

        private void PrevVerse_Click(object sender, RoutedEventArgs e) => PreviousVerse();

        private void NextDay_Click(object sender, RoutedEventArgs e)
        {
            _pendingDayAdvance = false;
            if (_currentDayIndex < _flatPlan.Count - 1)
            { _currentDayIndex++; _currentVersePointer = 0; UpdateDisplay(); }
        }

        private void PrevDay_Click(object sender, RoutedEventArgs e)
            => PrevDay(toLast: false);

        private void PrevDay(bool toLast)
        {
            _pendingDayAdvance = false;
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

        private void Today_Click(object sender, RoutedEventArgs e) => RecalculateToday();

        // ─── 설정 UI ───────────────────────────────────────────────
        private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

        private void OpenSettings()
        {
            if (_settingsWindow != null && _settingsWindow.IsLoaded)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (s, ev) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
            => System.Windows.Application.Current.Shutdown();

        public void SetStartup(bool enable)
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
        public const string DefaultStartDate = "2026-01-19";

        public int    FontSize           { get; set; } = 18;
        public int    Opacity            { get; set; } = 100;
        public string FontColor          { get; set; } = "#FFFFFF";
        public bool   ShowInTaskbar      { get; set; } = false;
        public bool   AutoStart          { get; set; } = true;
        // 읽기 계획 설정
        public string SelectedPlanFile   { get; set; } = "plan.json";
        public bool   SkipSunday         { get; set; } = true;
        public string StartDate          { get; set; } = DefaultStartDate;
        // 자동 넘김
        public bool   AutoAdvance        { get; set; } = false;
        public int    AutoAdvanceSeconds { get; set; } = 15;
        // 현재 위치
        public int?   CurrentDayIndex    { get; set; }
        public int?   CurrentVerseIndex  { get; set; }
        public double X                  { get; set; }
        public double Y                  { get; set; }

        public DateTime GetStartDate()
        {
            if (DateTime.TryParse(StartDate, out var dt)) return dt.Date;
            return DateTime.Parse(DefaultStartDate);
        }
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
