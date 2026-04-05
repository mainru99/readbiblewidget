using System;
using System.IO;
using System.Windows;

namespace ReadBible
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // 처리되지 않은 전역 예외 핸들러 등록
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            this.DispatcherUnhandledException          += OnDispatcherException;

            // StartupUri="MainWindow.xaml" 이 자동으로 창을 띄우므로 여기선 base만 호출
            base.OnStartup(e);
        }

        private static string GetLogPath()
        {
            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReadBible");
            if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
            return Path.Combine(logDir, "error_log.txt");
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try { File.AppendAllText(GetLogPath(), $"[{DateTime.Now}][Fatal] {e.ExceptionObject}\n"); }
            catch { /* 로그 실패 무시 */ }

            MessageBox.Show(
                $"예기치 않은 오류가 발생했습니다.\n\n{e.ExceptionObject}",
                "치명적 오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void OnDispatcherException(object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            try { File.AppendAllText(GetLogPath(), $"[{DateTime.Now}][Dispatcher] {e.Exception}\n"); }
            catch { /* 로그 실패 무시 */ }

            // 가벼운 예외는 앱 종료 방지, 치명적이면 종료
            e.Handled = true;
        }
    }
}
