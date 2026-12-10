namespace Working
{
    internal static class Program
    {
        private const string MutexName = @"Local\Working_SingleInstance_675BC0A3";
        private const string ShowEventName = @"Local\Working_ShowMainWindow_675BC0A3";

        private static Action? _crashRestoreHandler;

        [STAThread]
        static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();

            var config = new IniConfig(IniConfig.DefaultPath);
            AppLog.Initialize(args, config);

            using var mutex = new Mutex(true, MutexName, out bool created);
            if (!created)
            {
                bool notified = false;
                try
                {
                    using var existingEvent = EventWaitHandle.OpenExisting(ShowEventName);
                    notified = existingEvent.Set();
                }
                catch { }

                if (!notified)
                    MessageBox.Show("程序已运行，不能再次打开！", "Working", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => HandleUnhandledException("UI", e.Exception, exitAfter: true);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                HandleUnhandledException("AppDomain", e.ExceptionObject as Exception, exitAfter: false);

            using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            using var form = new Form1(config);
            _crashRestoreHandler = form.RestoreBrightnessOnCrash;

            RegisteredWaitHandle waitHandle = ThreadPool.RegisterWaitForSingleObject(
                showEvent,
                (_, _) => form.RequestShowFromBackground(),
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: false);

            try
            {
                Application.Run(form);
            }
            finally
            {
                waitHandle.Unregister(null);
            }
        }

        private static void HandleUnhandledException(string source, Exception? ex, bool exitAfter)
        {
            AppLog.Print("异常", $"[{source}] 未捕获异常：{ex?.Message}");
            try { _crashRestoreHandler?.Invoke(); }
            catch { }

            if (exitAfter)
            {
                try { Application.Exit(); }
                catch { }
            }
        }
    }
}
