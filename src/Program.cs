using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace HogwartsModHub
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "HogwartsModHub_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                Forms.MessageBox.Show("霍格沃茨 MOD 管理器已经在后台运行，直接按唤出快捷键（默认 F10）或点击右下角托盘图标即可显示。", "霍格沃茨 MOD 管理器", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Information);
                return;
            }

            bool startMinimized = args != null && args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("--watch-game", StringComparison.OrdinalIgnoreCase));
            bool watchGame = args != null && args.Any(a => a.Equals("--watch-game", StringComparison.OrdinalIgnoreCase));

            // Self-test CLI mode for automated verification
            if (args != null && args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
            {
                var testCfg = GameDataService.LoadConfig();
                var bps = GameDataService.GetBlueprintMods(testCfg);
                var assets = GameDataService.GetAssetMods(testCfg);
                var rs = GameDataService.ReadReShadeKeys(testCfg.ReShadeIni);
                Console.WriteLine("SELF_TEST_OK");
                Console.WriteLine("TOGGLE_KEY=" + testCfg.ToggleOverlayKey.ToDisplayString());
                Console.WriteLine("BLUEPRINT_MODS=" + bps.Count + " (ACTIVATED=" + bps.Count(x => x.IsActivatedInSave) + ")");
                Console.WriteLine("ASSET_MODS=" + assets.Count + " (ENABLED=" + assets.Count(x => x.IsEnabled) + ")");
                Console.WriteLine("RESHADE_EXISTS=" + rs.FileExists + " OVERLAY=" + rs.OverlayKey.ToDisplayString() + " DLSS5=" + rs.Dlss5ToggleKey.ToDisplayString() + " SS=" + rs.Dlss5ScreenshotKey.ToDisplayString());
                return;
            }

            var config = GameDataService.LoadConfig();
            var input = new NativeInputManager();

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            Forms.NotifyIcon trayIcon = null;
            OverlayWindow window = null;

            Action quitApp = delegate
            {
                try { input.StopHook(); } catch { }
                try
                {
                    if (trayIcon != null)
                    {
                        trayIcon.Visible = false;
                        trayIcon.Dispose();
                    }
                }
                catch { }
                try { app.Shutdown(); } catch { }
            };

            window = new OverlayWindow(config, input, watchGame, quitApp);

            input.IsOverlayVisibleFunc = delegate
            {
                bool vis = false;
                window.Dispatcher.Invoke(new Action(delegate { vis = window.IsVisible; }));
                return vis;
            };
            input.GetToggleKeyFunc = delegate { return config.ToggleOverlayKey; };
            input.GetFeatureHotkeysFunc = delegate { return config.FeatureHotkeys; };
            input.OnToggleOverlayRequested = delegate { window.ToggleOverlay(); };
            input.OnFeatureHotkeyTriggered = delegate(FeatureHotkeyConfig fh)
            {
                if (fh.ActionType == "remap" && fh.NativeKey != null && !fh.NativeKey.IsEmpty())
                {
                    var targetKey = fh.NativeKey.Clone();
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        Thread.Sleep(25);
                        NativeInputManager.SendHotkey(targetKey);
                    });
                }
                else if (fh.ActionType == "apparate_load" && !string.IsNullOrEmpty(fh.ModuleName))
                {
                    var mods = fh.ModuleName.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
                    window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        window.ExecuteApparateSequenceAsync(mods);
                    }));
                }
                else if (fh.ActionType == "apparate_load_all")
                {
                    window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        window.RunLoadAllUnactivated(null);
                    }));
                }
            };

            input.StartHook();

            // Setup System Tray Icon
            trayIcon = new Forms.NotifyIcon();
            trayIcon.Icon = SystemIcons.Shield;
            trayIcon.Text = "霍格沃茨 MOD 管理器 (" + config.ToggleOverlayKey.ToDisplayString() + " 唤出)";
            trayIcon.Visible = true;

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏面板", null, delegate { window.ToggleOverlay(); });
            menu.Items.Add("打开 ~mods 文件夹", null, delegate
            {
                try { Process.Start(new ProcessStartInfo(config.ModsDir) { UseShellExecute = true }); } catch { }
            });
            menu.Items.Add("-");
            menu.Items.Add("退出管理器", null, delegate { quitApp(); });
            trayIcon.ContextMenuStrip = menu;
            trayIcon.DoubleClick += delegate { window.ToggleOverlay(); };

            if (startMinimized)
            {
                trayIcon.ShowBalloonTip(3500, "霍格沃茨 MOD 管理器已就绪", "游戏中按 " + config.ToggleOverlayKey.ToDisplayString() + " 随时唤出中文 MOD 管理界面。", Forms.ToolTipIcon.Info);
            }
            else
            {
                window.Show();
                window.Activate();
            }

            app.Run();
            GC.KeepAlive(_singleInstanceMutex);
        }
    }
}
