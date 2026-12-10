using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace HogwartsModHub
{
    public class NativeInputManager : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int LLKHF_INJECTED = 0x00000010;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern short VkKeyScan(char ch);

        private IntPtr _hookId = IntPtr.Zero;
        private LowLevelKeyboardProc _proc;
        private bool _isRecording = false;
        private Action<HotkeyBinding, bool> _recordCallback;

        public Func<bool> IsOverlayVisibleFunc;
        public Func<HotkeyBinding> GetToggleKeyFunc;
        public Func<List<FeatureHotkeyConfig>> GetFeatureHotkeysFunc;
        public Action OnToggleOverlayRequested;
        public Action<FeatureHotkeyConfig> OnFeatureHotkeyTriggered;

        public NativeInputManager()
        {
            _proc = HookCallback;
        }

        public void StartHook()
        {
            if (_hookId != IntPtr.Zero) return;
            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        public void StopHook()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        public void BeginRecordHotkey(Action<HotkeyBinding, bool> onRecorded)
        {
            _recordCallback = onRecorded;
            _isRecording = true;
        }

        public void CancelRecordHotkey()
        {
            _isRecording = false;
            _recordCallback = null;
        }

        private static bool IsKeyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public static string GetForegroundProcessName()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";
                using (var p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        public static bool IsGameRunning()
        {
            try
            {
                var procs = Process.GetProcessesByName("HogwartsLegacy");
                bool found = procs != null && procs.Length > 0;
                if (procs != null)
                {
                    foreach (var p in procs) p.Dispose();
                }
                return found;
            }
            catch
            {
                return false;
            }
        }

        public static bool FocusGameWindow()
        {
            try
            {
                var procs = Process.GetProcessesByName("HogwartsLegacy");
                if (procs == null || procs.Length == 0) return false;
                IntPtr hwnd = IntPtr.Zero;
                foreach (var p in procs)
                {
                    if (p.MainWindowHandle != IntPtr.Zero && hwnd == IntPtr.Zero)
                    {
                        hwnd = p.MainWindowHandle;
                    }
                    p.Dispose();
                }
                if (hwnd == IntPtr.Zero) return false;
                ShowWindow(hwnd, 9); // SW_RESTORE if minimized
                SetForegroundWindow(hwnd);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                KBDLLHOOKSTRUCT kb = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));

                // Ignore our own injected keys to prevent infinite recursion
                if ((kb.flags & LLKHF_INJECTED) != 0)
                {
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                int vk = (int)kb.vkCode;
                bool ctrl = IsKeyDown(0x11);
                bool alt = IsKeyDown(0x12);
                bool shift = IsKeyDown(0x10);

                // Recording mode: capture next non-modifier key
                if (_isRecording)
                {
                    if (VkNameHelper.IsModifierVk(vk))
                    {
                        return (IntPtr)1;
                    }
                    _isRecording = false;
                    var cb = _recordCallback;
                    _recordCallback = null;
                    if (cb != null)
                    {
                        if (vk == 0x1B) // Esc cancels
                        {
                            cb(null, false);
                        }
                        else if (vk == 0x08 && !ctrl && !alt && !shift) // Backspace clears
                        {
                            cb(new HotkeyBinding(0, false, false, false), true);
                        }
                        else
                        {
                            cb(new HotkeyBinding(vk, ctrl, alt, shift), true);
                        }
                    }
                    return (IntPtr)1;
                }

                // 1. Check overlay toggle hotkey (works globally so user can summon anytime)
                if (GetToggleKeyFunc != null)
                {
                    var toggleKey = GetToggleKeyFunc();
                    if (toggleKey != null && toggleKey.Matches(vk, ctrl, alt, shift))
                    {
                        if (OnToggleOverlayRequested != null)
                        {
                            OnToggleOverlayRequested();
                        }
                        return (IntPtr)1;
                    }
                }

                // 2. Check feature remap hotkeys ONLY when game is focused and overlay is hidden
                bool overlayVisible = IsOverlayVisibleFunc != null && IsOverlayVisibleFunc();
                if (!overlayVisible && GetFeatureHotkeysFunc != null)
                {
                    string fg = GetForegroundProcessName();
                    if (string.Equals(fg, "HogwartsLegacy", StringComparison.OrdinalIgnoreCase))
                    {
                        var list = GetFeatureHotkeysFunc();
                        if (list != null)
                        {
                            foreach (var fh in list)
                            {
                                if (!fh.Enabled || fh.CustomKey == null || fh.CustomKey.IsEmpty()) continue;
                                if (fh.CustomKey.Matches(vk, ctrl, alt, shift))
                                {
                                    // If remap maps identical key to identical key, pass through directly
                                    if (fh.ActionType == "remap" && fh.NativeKey != null &&
                                        fh.NativeKey.Matches(vk, ctrl, alt, shift))
                                    {
                                        return CallNextHookEx(_hookId, nCode, wParam, lParam);
                                    }

                                    var captured = fh;
                                    if (OnFeatureHotkeyTriggered != null)
                                    {
                                        OnFeatureHotkeyTriggered(captured);
                                    }
                                    return (IntPtr)1;
                                }
                            }
                        }
                    }
                }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static bool IsExtendedKey(ushort vk)
        {
            return (vk >= 0x21 && vk <= 0x2E) || vk == 0xA3 || vk == 0xA5 || vk == 0x6F;
        }

        private static INPUT MakeKeyInput(ushort vk, bool keyUp)
        {
            uint scan = MapVirtualKey(vk, 0);
            uint flags = KEYEVENTF_SCANCODE;
            if (IsExtendedKey(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            if (keyUp) flags |= KEYEVENTF_KEYUP;

            var input = new INPUT();
            input.type = INPUT_KEYBOARD;
            input.u.ki.wVk = vk;
            input.u.ki.wScan = (ushort)scan;
            input.u.ki.dwFlags = flags;
            input.u.ki.time = 0;
            input.u.ki.dwExtraInfo = IntPtr.Zero;
            return input;
        }

        public static void SendKeyTap(ushort vk, int holdMs)
        {
            var down = new INPUT[] { MakeKeyInput(vk, false) };
            var up = new INPUT[] { MakeKeyInput(vk, true) };
            SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(holdMs);
            SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendHotkey(HotkeyBinding binding)
        {
            if (binding == null || binding.IsEmpty()) return;

            // Release any physical modifiers first if needed, press target modifiers, tap key, release
            var mods = new List<ushort>();
            if (binding.Ctrl) mods.Add(0x11);
            if (binding.Alt) mods.Add(0x12);
            if (binding.Shift) mods.Add(0x10);

            foreach (var m in mods)
            {
                SendInput(1, new INPUT[] { MakeKeyInput(m, false) }, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(15);
            }

            SendKeyTap((ushort)binding.Vk, 35);
            Thread.Sleep(20);

            for (int i = mods.Count - 1; i >= 0; i--)
            {
                SendInput(1, new INPUT[] { MakeKeyInput(mods[i], true) }, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(15);
            }
        }

        public static void TypeAsciiString(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (char ch in text)
            {
                short vkScan = VkKeyScan(ch);
                if (vkScan == -1) continue;
                ushort vk = (ushort)(vkScan & 0xFF);
                bool needShift = ((vkScan >> 8) & 1) != 0;

                if (needShift)
                {
                    SendInput(1, new INPUT[] { MakeKeyInput(0x10, false) }, Marshal.SizeOf(typeof(INPUT)));
                    Thread.Sleep(10);
                }

                SendKeyTap(vk, 18);
                Thread.Sleep(15);

                if (needShift)
                {
                    SendInput(1, new INPUT[] { MakeKeyInput(0x10, true) }, Marshal.SizeOf(typeof(INPUT)));
                    Thread.Sleep(10);
                }
            }
        }

        public static bool SendApparateLoadSequence(List<string> moduleNames, out string errorMsg)
        {
            errorMsg = "";
            if (moduleNames == null || moduleNames.Count == 0)
            {
                errorMsg = "没有需要加载的模块";
                return false;
            }
            if (!FocusGameWindow())
            {
                errorMsg = "未检测到正在运行的 HogwartsLegacy.exe 窗口，请先启动游戏并进入存档。";
                return false;
            }

            Thread.Sleep(220);
            // Press F8 to open Apparate input box
            SendKeyTap(0x77, 40);
            Thread.Sleep(260);

            for (int i = 0; i < moduleNames.Count; i++)
            {
                string mod = moduleNames[i].Trim();
                if (string.IsNullOrEmpty(mod)) continue;
                TypeAsciiString(mod);
                Thread.Sleep(80);
                SendKeyTap(0x0D, 35); // Enter
                Thread.Sleep(240);
            }

            // Press F8 again to close Apparate bar
            SendKeyTap(0x77, 40);
            return true;
        }

        public void Dispose()
        {
            StopHook();
        }
    }
}
