
using Klavir.Properties;
using System;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Runtime.InteropServices;



// SystemTray App:
// https://stackoverflow.com/questions/995195/how-can-i-make-a-net-windows-forms-application-that-only-runs-in-the-system-tra

// LocalizationSample:
// https://www.cyberforum.ru/windows-forms/thread2363262.html

// Is it possible to hook into Hardware keyboard events at an Application level?
// https://www.iditect.com/program-example/c--is-it-possible-to-hook-into-hardware-keyboard-events-at-an-application-level.html
namespace Klavir
{
    
    internal static class Program 
    {

        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Mutex singleton = new Mutex(true, "KeyboardProg-Klavir-Highlander");

            if (!singleton.WaitOne(TimeSpan.Zero, true))
            {
                //MessageBox.Show("Приложение уже запущено!");
                singleton.Dispose();
                Application.Exit();
            }
            else
            {
                ApplicationConfiguration.Initialize();
                hookID = SetHook(procHook);
                Application.Run(new MyTrayApp());
                UnhookWindowsHookEx(hookID);
            }

        }

        // Преобразование нажатой клавиши в текст для отображения
        public static string Key2Str(KeyEventArgs e, bool kCtrl = false, bool kShift = false)
        {
            bool added = false;
            string res = "";

            if (e.Alt) 
            { 
                res += "Alt"; added = true;
            }
            if (e.Control || kCtrl)
            {
                if (added) res += "+";
                res += "Ctrl"; added = true;
            }
            if (e.Shift || kShift)
            {
                if (added) res += "+";
                res += "Shift"; added = true;
            }
            if (e.KeyCode != Keys.Menu && e.KeyCode != Keys.ControlKey && e.KeyCode != Keys.ShiftKey)
            {
                if (added) res += "+";
                res += e.KeyCode.ToString();
            }

            return res;
        }

        // Метод, выводящий окно на передний план
        private static void ForceForegroundWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;

            ShowWindow(hWnd, SW_RESTORE);

            IntPtr foreWnd = GetForegroundWindow();
            uint foreThread = GetWindowThreadProcessId(foreWnd, out _);
            uint targetThread = GetWindowThreadProcessId(hWnd, out _);
            uint curThread = GetCurrentThreadId();

            if (foreThread != curThread)
                AttachThreadInput(curThread, foreThread, true);
            if (targetThread != curThread)
                AttachThreadInput(curThread, targetThread, true);

            SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            SetWindowPos(hWnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

            BringWindowToTop(hWnd);
            SetForegroundWindow(hWnd);

            if (foreThread != curThread)
                AttachThreadInput(curThread, foreThread, false);
            if (targetThread != curThread)
                AttachThreadInput(curThread, targetThread, false);
        }

        // Запуск процесса в отдельном потоке
        private static void LaunchAndBringToFront(string pathExe)
        {
            try
            {
                var psi = new ProcessStartInfo(pathExe) { UseShellExecute = true };
                Process? p = Process.Start(psi);
                if (p == null) return;

                try { p.WaitForInputIdle(5000); } catch { /* ... */ }

                IntPtr hWnd = IntPtr.Zero;
                for (int i = 0; i < 50; i++)
                {
                    p.Refresh();
                    hWnd = p.MainWindowHandle;
                    if (hWnd != IntPtr.Zero) break;
                    Thread.Sleep(100);
                }

                if (hWnd != IntPtr.Zero)
                    ForceForegroundWindow(hWnd);
            }
            catch { }
        }

        // Для установки клавиатурного хука
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;

        private static LowLevelKeyboardProc procHook = HookCallback;
        private static IntPtr hookID = IntPtr.Zero;

        private static bool isCtrl = false;   // true, если была нажата (162=LCtrl,  163=RCtrl)
        private static bool isShift = false;  // true, если была нажата (160=LShift, 161=RShift)

        private static IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule? curModule = curProcess.MainModule)
            {
                return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            int kCode;

            if (nCode >= 0 && wParam == (IntPtr)WM_KEYUP)  // Клавиша отпущена
            {
                kCode = Marshal.ReadInt32(lParam);
                if (kCode == 162 || kCode == 163) isCtrl = false;
                else if (kCode == 160 || kCode == 161) isShift = false;
            }
            if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN) // Клавиша нажата
            {
                kCode = Marshal.ReadInt32(lParam);
                if (kCode == 162 || kCode == 163) isCtrl = true;
                else if (kCode == 160 || kCode == 161) isShift = true;
                KeyEventArgs k = new KeyEventArgs((Keys)kCode);
                string kCodeStr = Key2Str(k, isCtrl, isShift);
                //MyTrayApp.Save2Log(kCode.ToString() + "=" + kCodeStr);    // Log
                string? pathExe = MyTrayApp.SearchInKeylist(kCodeStr);
                if (pathExe != null)
                {
                    // ... hook-callback!
                    ThreadPool.QueueUserWorkItem(_ => LaunchAndBringToFront(pathExe));
                }
            }
            return CallNextHookEx(hookID, nCode, wParam, lParam);
        }

        private const uint SW_RESTORE = 0x09;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern int ShowWindow(IntPtr hWnd, uint Msg);

        [DllImport("User32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        // new 

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        // ... SetWindowPos
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002; private const uint SWP_SHOWWINDOW = 0x0040;


    }


    public class MyTrayApp : ApplicationContext
    {
        private NotifyIcon trayIcon;

        public static string configName = "Klavir.cfg";
        public static string programName = "Klavir.exe";
        public static string logPath = "";

        public static Dictionary<string, string> keylist = new Dictionary<string, string>();


        public MyTrayApp()
        {
            // Инициализация Tray Icon
            trayIcon = new NotifyIcon()
            {
                Icon = Resources.AppIcon,
                Text = "Klavir - запуск приложений",
                ContextMenuStrip = new ContextMenuStrip()
                {
                    Items = { new ToolStripMenuItem("Настройки", null, Show), new ToolStripMenuItem("Выход", null, Exit) }
                },
                Visible = true
            };

            // Загрузить данные из файла
            var path = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(path, configName);

            if (File.Exists(configPath))
            {
                using (StreamReader reader = new StreamReader(configPath))
                {
                    string text = reader.ReadToEnd();
                    Str2keylist(text);
                }
            }

            // Сформировать путь для записи лог-файла
            logPath = Path.Combine(path, "log.txt");
        }


        // Меню Exit
        void Exit(object? sender, EventArgs e)
        {
            trayIcon.Visible = false;
            Application.Exit();
        }

        // Меню Show
        void Show(object? sender, EventArgs e)
        {
            Form1 f = new Form1();
            f.Show();
        }


        // Обработчик щелчка левой кнопкой мыши
        private void notifyIcon_Click(object sender, EventArgs e)
        {
            var eventArgs = e as MouseEventArgs;
            switch (eventArgs?.Button)
            {
                case MouseButtons.Left:
                    // 
                    break;
            }
        }

        // Считанную строку - в словарь keylist
        public static void Str2keylist(string s)
        {
            if (s == null) return;
            if (s == "") return;

            keylist.Clear();

            string[] mStr = s.Replace("\r", "").Split("\n");

            foreach (string str in mStr)
            {
                if (str == "") continue;

                string[] mKey = str.Split(',');
                // mKey[0]  key
                // mKey[1]  path
                if (!keylist.ContainsKey(mKey[0])) keylist.Add(mKey[0], mKey[1]);
            }
        }


        // Вернуть по полученной комбинации клавиш либо строку для запуска либо null, если не найдено
        public static string? SearchInKeylist(string s)
        {
            string? res;

            keylist.TryGetValue(s, out res);

            return res;
        }


        // Записать строку в лог по адресу logPath, если s != ""
        public static async void Save2Log(string s)
        {
            if (s != null)
            {
                if (s != "")
                {
                    // Записать строку в файл
                    using (StreamWriter writer = new StreamWriter(logPath, true))
                    {
                        await writer.WriteLineAsync(s);
                    }
                }
            }
        }



    }
}