using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace HogwartsModHub
{
    public class OverlayWindow : Window
    {
        private AppConfig _config;
        private NativeInputManager _input;
        private DispatcherTimer _statusTimer;
        private bool _watchGame;
        private bool _gameWasSeenRunning;
        private DateTime _startTime;

        private Border _tabBtnBlueprint;
        private Border _tabBtnHotkeys;
        private Border _tabBtnAssets;
        private Border _tabBtnGuide;

        private ScrollViewer _contentHost;
        private TextBlock _gameStatusText;
        private Border _gameStatusBadge;
        private Button _toggleKeyBtn;
        private TextBlock _footerStatusText;

        private int _activeTab = 0;
        private Action _onRequestQuit;

        private static readonly Brush BgWindow = BrushFromHex("#F2111622");
        private static readonly Brush BgPanel = BrushFromHex("#FF182030");
        private static readonly Brush BgCard = BrushFromHex("#FF1E283B");
        private static readonly Brush BgCardHover = BrushFromHex("#FF25324A");
        private static readonly Brush BorderGold = BrushFromHex("#C8C8A24A");
        private static readonly Brush BorderSubtle = BrushFromHex("#FF2D3B55");
        private static readonly Brush TextPrimary = BrushFromHex("#FFF3EFE6");
        private static readonly Brush TextSecondary = BrushFromHex("#FFA6B2C8");
        private static readonly Brush AccentGold = BrushFromHex("#FFE2C068");
        private static readonly Brush AccentGoldDark = BrushFromHex("#FF3B321C");
        private static readonly Brush GreenBadgeBg = BrushFromHex("#FF163829");
        private static readonly Brush GreenText = BrushFromHex("#FF4ADE80");
        private static readonly Brush AmberBadgeBg = BrushFromHex("#FF3B2E14");
        private static readonly Brush AmberText = BrushFromHex("#FFFBBF24");
        private static readonly Brush RedBadgeBg = BrushFromHex("#FF3D1A1E");
        private static readonly Brush RedText = BrushFromHex("#FFF87171");

        private static Brush BrushFromHex(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public OverlayWindow(AppConfig config, NativeInputManager input, bool watchGame, Action onRequestQuit)
        {
            _config = config;
            _input = input;
            _watchGame = watchGame;
            _onRequestQuit = onRequestQuit;
            _startTime = DateTime.Now;

            Title = "霍格沃茨 MOD 管理器";
            Width = 980;
            Height = 670;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Microsoft YaHei UI");

            BuildUi();
            SwitchTab(0);
            StartStatusTimer();
        }

        private void BuildUi()
        {
            var outer = new Border
            {
                Margin = new Thickness(12),
                Background = BgWindow,
                BorderBrush = BorderGold,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 22,
                    ShadowDepth = 4,
                    Opacity = 0.72
                }
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });

            // Row 0: Header (draggable)
            var header = new Border
            {
                Background = BgPanel,
                CornerRadius = new CornerRadius(11, 11, 0, 0),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 0, 14, 0)
            };
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "✦ 霍格沃茨之遗 MOD 管理器",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = AccentGold,
                VerticalAlignment = VerticalAlignment.Center
            });

            _gameStatusText = new TextBlock
            {
                Text = "○ 检测中...",
                FontSize = 11.5,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _gameStatusBadge = new Border
            {
                Margin = new Thickness(14, 0, 0, 0),
                Padding = new Thickness(9, 3, 9, 3),
                CornerRadius = new CornerRadius(10),
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Child = _gameStatusText
            };
            titleStack.Children.Add(_gameStatusBadge);
            headerGrid.Children.Add(titleStack);

            var rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _toggleKeyBtn = MakeActionButton("唤出键: " + _config.ToggleOverlayKey.ToDisplayString(), AccentGoldDark, AccentGold, BorderGold);
            _toggleKeyBtn.ToolTip = "点击后按下新快捷键以修改面板唤出热键（Esc 取消）";
            _toggleKeyBtn.Margin = new Thickness(0, 0, 8, 0);
            _toggleKeyBtn.Click += delegate { RecordToggleKey(); };
            rightControls.Children.Add(_toggleKeyBtn);

            var hideBtn = MakeActionButton("隐藏面板", BgCard, TextPrimary, BorderSubtle);
            hideBtn.Margin = new Thickness(0, 0, 6, 0);
            hideBtn.Click += delegate { HideAndRefocusGame(); };
            rightControls.Children.Add(hideBtn);

            var quitBtn = MakeActionButton("退出", RedBadgeBg, RedText, RedBadgeBg);
            quitBtn.Click += delegate
            {
                if (_onRequestQuit != null) _onRequestQuit();
            };
            rightControls.Children.Add(quitBtn);

            Grid.SetColumn(rightControls, 1);
            headerGrid.Children.Add(rightControls);
            header.Child = headerGrid;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Row 1: Tabs
            var navBar = new Border
            {
                Background = BgPanel,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 6, 16, 6)
            };
            var navPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _tabBtnBlueprint = MakeTabButton("⚡ 蓝图功能 MOD (F8一键加载)", 0);
            _tabBtnHotkeys = MakeTabButton("⌨ 快捷键设置 (功能 & DLSS 5)", 1);
            _tabBtnAssets = MakeTabButton("🎨 外观 / NPC / 音效 MOD", 2);
            _tabBtnGuide = MakeTabButton("📖 红莲参数 & 速查", 3);
            navPanel.Children.Add(_tabBtnBlueprint);
            navPanel.Children.Add(_tabBtnHotkeys);
            navPanel.Children.Add(_tabBtnAssets);
            navPanel.Children.Add(_tabBtnGuide);
            navBar.Child = navPanel;
            Grid.SetRow(navBar, 1);
            root.Children.Add(navBar);

            // Row 2: Main Content ScrollViewer
            _contentHost = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(18, 14, 18, 14)
            };
            Grid.SetRow(_contentHost, 2);
            root.Children.Add(_contentHost);

            // Row 3: Footer Status
            var footer = new Border
            {
                Background = BgPanel,
                CornerRadius = new CornerRadius(0, 0, 11, 11),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 0, 16, 0)
            };
            _footerStatusText = new TextBlock
            {
                Text = "就绪 — 按 " + _config.ToggleOverlayKey.ToDisplayString() + " 可随时在游戏内唤出或隐藏此界面。",
                FontSize = 12,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Child = _footerStatusText;
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            outer.Child = root;
            Content = outer;
        }

        private Border MakeTabButton(string text, int tabIndex)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            var border = new Border
            {
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(14, 6, 14, 6),
                CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = tb
            };
            border.MouseLeftButtonUp += delegate { SwitchTab(tabIndex); };
            return border;
        }

        private Button MakeActionButton(string text, Brush bg, Brush fg, Brush borderBrush)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                Background = bg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            // Clean flat rounded template
            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);
            template.VisualTree = borderFactory;
            btn.Template = template;
            return btn;
        }

        private void StyleTab(Border tab, bool active)
        {
            var tb = (TextBlock)tab.Child;
            if (active)
            {
                tab.Background = AccentGoldDark;
                tab.BorderBrush = BorderGold;
                tb.Foreground = AccentGold;
            }
            else
            {
                tab.Background = Brushes.Transparent;
                tab.BorderBrush = Brushes.Transparent;
                tb.Foreground = TextSecondary;
            }
        }

        public void SwitchTab(int tabIndex)
        {
            _activeTab = tabIndex;
            StyleTab(_tabBtnBlueprint, tabIndex == 0);
            StyleTab(_tabBtnHotkeys, tabIndex == 1);
            StyleTab(_tabBtnAssets, tabIndex == 2);
            StyleTab(_tabBtnGuide, tabIndex == 3);

            if (tabIndex == 0) _contentHost.Content = BuildBlueprintTab();
            else if (tabIndex == 1) _contentHost.Content = BuildHotkeysTab();
            else if (tabIndex == 2) _contentHost.Content = BuildAssetsTab();
            else _contentHost.Content = BuildGuideTab();
        }

        public void SetFooterStatus(string msg, bool isWarning)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _footerStatusText.Text = msg;
                _footerStatusText.Foreground = isWarning ? AmberText : AccentGold;
            }));
        }

        public void ToggleOverlay()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (IsVisible)
                {
                    HideAndRefocusGame();
                }
                else
                {
                    RefreshCurrentTab();
                    Show();
                    Topmost = true;
                    Activate();
                    Focus();
                }
            }));
        }

        public void HideAndRefocusGame()
        {
            Hide();
            if (NativeInputManager.IsGameRunning())
            {
                NativeInputManager.FocusGameWindow();
            }
        }

        public void RefreshCurrentTab()
        {
            SwitchTab(_activeTab);
        }

        private void StartStatusTimer()
        {
            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _statusTimer.Tick += delegate
            {
                bool running = NativeInputManager.IsGameRunning();
                if (running) _gameWasSeenRunning = true;

                if (running)
                {
                    _gameStatusText.Text = "● 游戏运行中";
                    _gameStatusText.Foreground = GreenText;
                    _gameStatusBadge.Background = GreenBadgeBg;
                    _gameStatusBadge.BorderBrush = GreenText;
                }
                else
                {
                    _gameStatusText.Text = "○ 游戏未启动";
                    _gameStatusText.Foreground = TextSecondary;
                    _gameStatusBadge.Background = BgCard;
                    _gameStatusBadge.BorderBrush = BorderSubtle;

                    if (_watchGame && _gameWasSeenRunning && (DateTime.Now - _startTime).TotalSeconds > 10)
                    {
                        if (_onRequestQuit != null) _onRequestQuit();
                    }
                }
            };
            _statusTimer.Start();
        }

        // ==================== TAB 0: Blueprint F8 MODs ====================
        private UIElement BuildBlueprintTab()
        {
            var stack = new StackPanel();
            var mods = GameDataService.GetBlueprintMods(_config);
            int activatedCount = mods.Count(m => m.IsActivatedInSave);

            // Top Banner
            var banner = new Border
            {
                Background = BgCard,
                BorderBrush = BorderGold,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var bGrid = new Grid();
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var bInfo = new StackPanel();
            bInfo.Children.Add(new TextBlock
            {
                Text = string.Format("蓝图功能 MOD 管理（已写入自动加载存档：{0} / {1}）", activatedCount, mods.Count),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = AccentGold
            });
            bInfo.Children.Add(new TextBlock
            {
                Text = "直接读写 ModLoaderSaves.sav（100% 准确、不依赖 F8 模拟打字）。启用后【重新读取存档或重启游戏】即全部自动加载，以后永不再输 F8！",
                FontSize = 12,
                Foreground = TextSecondary,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            bGrid.Children.Add(bInfo);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var loadAllBtn = MakeActionButton("🚀 一键全部启用（写入存档）", AccentGoldDark, AccentGold, BorderGold);
            loadAllBtn.Margin = new Thickness(0, 0, 8, 0);
            loadAllBtn.Click += delegate { RunLoadAllUnactivated(mods); };
            btnRow.Children.Add(loadAllBtn);

            var refreshBtn = MakeActionButton("🔄 刷新状态", BgPanel, TextPrimary, BorderSubtle);
            refreshBtn.Click += delegate
            {
                RefreshCurrentTab();
                SetFooterStatus("已重新读取 ModLoaderSaves.sav 激活状态。", false);
            };
            btnRow.Children.Add(refreshBtn);

            Grid.SetColumn(btnRow, 1);
            bGrid.Children.Add(btnRow);
            banner.Child = bGrid;
            stack.Children.Add(banner);

            foreach (var m in mods)
            {
                var modCopy = m;
                var card = new Border
                {
                    Background = BgCard,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel();
                var titleLine = new StackPanel { Orientation = Orientation.Horizontal };
                titleLine.Children.Add(new TextBlock
                {
                    Text = modCopy.DisplayName,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                });

                var codeBadge = new Border
                {
                    Margin = new Thickness(8, 0, 0, 0),
                    Padding = new Thickness(6, 1, 6, 1),
                    CornerRadius = new CornerRadius(4),
                    Background = BgPanel,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = modCopy.ModuleName, FontSize = 11, Foreground = AccentGold }
                };
                titleLine.Children.Add(codeBadge);

                var stateBadge = new Border
                {
                    Margin = new Thickness(8, 0, 0, 0),
                    Padding = new Thickness(7, 1, 7, 1),
                    CornerRadius = new CornerRadius(4),
                    Background = modCopy.IsActivatedInSave ? GreenBadgeBg : AmberBadgeBg,
                    Child = new TextBlock
                    {
                        Text = modCopy.IsActivatedInSave ? "✔ 已启用(自动加载)" : "● 未启用",
                        FontSize = 11,
                        Foreground = modCopy.IsActivatedInSave ? GreenText : AmberText
                    }
                };
                titleLine.Children.Add(stateBadge);
                left.Children.Add(titleLine);

                left.Children.Add(new TextBlock
                {
                    Text = modCopy.Description + "  |  用法：" + modCopy.DefaultUsage,
                    FontSize = 12,
                    Foreground = TextSecondary,
                    Margin = new Thickness(0, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });

                g.Children.Add(left);

                var actionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };

                var copyBtn = MakeActionButton("📋 复制名", BgPanel, TextSecondary, BorderSubtle);
                copyBtn.Margin = new Thickness(0, 0, 6, 0);
                copyBtn.ToolTip = "复制模块名到剪贴板，可在左上角 Blueprint Apparate 输入框中直接 Ctrl+V 回车即时生效";
                copyBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(modCopy.ModuleName);
                        SetFooterStatus("已复制「" + modCopy.ModuleName + "」，如需不读档即时生效：点左上角 Apparate 底部黑框 → Ctrl+V → 回车。", false);
                    }
                    catch { }
                };
                actionStack.Children.Add(copyBtn);

                var toggleBtn = MakeActionButton(
                    modCopy.IsActivatedInSave ? "✖ 移出自动加载" : "⚡ 启用(写入存档)",
                    modCopy.IsActivatedInSave ? RedBadgeBg : AccentGoldDark,
                    modCopy.IsActivatedInSave ? RedText : AccentGold,
                    modCopy.IsActivatedInSave ? RedBadgeBg : BorderGold
                );
                toggleBtn.Click += delegate
                {
                    ToggleSingleBlueprintModInSave(mods, modCopy, !modCopy.IsActivatedInSave);
                };
                actionStack.Children.Add(toggleBtn);

                Grid.SetColumn(actionStack, 1);
                g.Children.Add(actionStack);

                card.Child = g;
                stack.Children.Add(card);
            }

            return stack;
        }

        private void ToggleSingleBlueprintModInSave(List<BlueprintModCatalogItem> allMods, BlueprintModCatalogItem target, bool enable)
        {
            var current = GameDataService.ReadActivatedBlueprintModulesOrdered(_config.SaveFile);
            if (enable)
            {
                if (!string.IsNullOrEmpty(target.DependsOn) &&
                    !current.Any(x => x.Equals(target.DependsOn, StringComparison.OrdinalIgnoreCase)))
                {
                    current.Insert(0, target.DependsOn);
                }
                if (!current.Any(x => x.Equals(target.ModuleName, StringComparison.OrdinalIgnoreCase)))
                {
                    current.Add(target.ModuleName);
                }
            }
            else
            {
                current = current.Where(x => !x.Equals(target.ModuleName, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            // Ensure DekUICore stays first if present
            current = SortBlueprintModules(allMods, current);

            string err;
            if (GameDataService.WriteActivatedBlueprintModules(_config.SaveFile, current, out err))
            {
                RefreshCurrentTab();
                SetFooterStatus(
                    string.Format("✔ 已{0}「{1}」并写入 ModLoaderSaves.sav！在游戏中【重新读取存档】或【重启游戏】即刻生效。",
                        enable ? "启用" : "移出", target.DisplayName),
                    false);
            }
            else
            {
                SetFooterStatus("写入 ModLoaderSaves.sav 失败：" + err, true);
            }
        }

        private List<string> SortBlueprintModules(List<BlueprintModCatalogItem> catalog, List<string> modules)
        {
            var orderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in catalog) orderMap[c.ModuleName] = c.LoadOrder;
            return modules.OrderBy(m => orderMap.ContainsKey(m) ? orderMap[m] : 999).ToList();
        }

        public void RunLoadAllUnactivated(List<BlueprintModCatalogItem> mods)
        {
            if (mods == null) mods = GameDataService.GetBlueprintMods(_config);
            var current = GameDataService.ReadActivatedBlueprintModulesOrdered(_config.SaveFile);
            foreach (var m in mods.OrderBy(x => x.LoadOrder))
            {
                if (!current.Any(x => x.Equals(m.ModuleName, StringComparison.OrdinalIgnoreCase)))
                {
                    current.Add(m.ModuleName);
                }
            }
            current = SortBlueprintModules(mods, current);

            string err;
            if (GameDataService.WriteActivatedBlueprintModules(_config.SaveFile, current, out err))
            {
                RefreshCurrentTab();
                SetFooterStatus(
                    string.Format("✔ 已将全部 {0} 个蓝图 MOD 写入 ModLoaderSaves.sav（DekUICore 已排首位）！请【重新读取存档】或【重启游戏】全部自动生效。", current.Count),
                    false);
            }
            else
            {
                SetFooterStatus("一键写入存档失败：" + err, true);
            }
        }

        public void ExecuteApparateSequenceAsync(List<string> modules)
        {
            var mods = GameDataService.GetBlueprintMods(_config);
            var current = GameDataService.ReadActivatedBlueprintModulesOrdered(_config.SaveFile);
            foreach (var m in modules)
            {
                if (!current.Any(x => x.Equals(m, StringComparison.OrdinalIgnoreCase)))
                {
                    current.Add(m);
                }
            }
            current = SortBlueprintModules(mods, current);
            string err;
            if (GameDataService.WriteActivatedBlueprintModules(_config.SaveFile, current, out err))
            {
                RefreshCurrentTab();
                SetFooterStatus("✔ 已写入 ModLoaderSaves.sav：" + string.Join(", ", modules.ToArray()) + "（重新读档或重启游戏自动生效）。", false);
            }
            else
            {
                SetFooterStatus("写入失败：" + err, true);
            }
        }

        // ==================== TAB 1: Hotkeys & ReShade ====================
        private UIElement BuildHotkeysTab()
        {
            var stack = new StackPanel();

            // Section 1: Manager Toggle Key
            stack.Children.Add(MakeSectionHeader("一、管理器唤出快捷键（随时全局生效）"));
            var toggleCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderGold,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var tg = new Grid();
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tLeft = new StackPanel();
            tLeft.Children.Add(new TextBlock { Text = "唤出 / 隐藏本 MOD 管理器悬浮窗", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
            tLeft.Children.Add(new TextBlock { Text = "支持单键或 Ctrl/Alt/Shift 组合键，点击右侧按钮后直接按下新按键即可完成改键。", FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
            tg.Children.Add(tLeft);

            var recToggle = MakeActionButton("当前：" + _config.ToggleOverlayKey.ToDisplayString() + "（点此改键）", AccentGoldDark, AccentGold, BorderGold);
            recToggle.VerticalAlignment = VerticalAlignment.Center;
            recToggle.Click += delegate { RecordToggleKey(); };
            Grid.SetColumn(recToggle, 1);
            tg.Children.Add(recToggle);
            toggleCard.Child = tg;
            stack.Children.Add(toggleCard);

            // Section 2: Feature Hotkey Remaps
            var sec2Header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            sec2Header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sec2Header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sec2Header.Children.Add(new TextBlock
            {
                Text = "二、功能 MOD 自定义快捷键（仅在游戏处于前台时生效，不影响桌面其他软件）",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = AccentGold,
                VerticalAlignment = VerticalAlignment.Center
            });
            var resetAllBtn = MakeActionButton("恢复推荐默认键位", BgPanel, TextSecondary, BorderSubtle);
            resetAllBtn.Click += delegate
            {
                var def = AppConfig.CreateDefault();
                _config.FeatureHotkeys = def.FeatureHotkeys;
                GameDataService.SaveConfig(_config);
                RefreshCurrentTab();
                SetFooterStatus("已恢复全部功能 MOD 默认推荐键位。", false);
            };
            Grid.SetColumn(resetAllBtn, 1);
            sec2Header.Children.Add(resetAllBtn);
            stack.Children.Add(sec2Header);

            foreach (var fh in _config.FeatureHotkeys)
            {
                var item = fh;
                var card = new Border
                {
                    Background = BgCard,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var cb = new CheckBox
                {
                    IsChecked = item.Enabled,
                    VerticalAlignment = VerticalAlignment.Center
                };
                cb.Checked += delegate
                {
                    item.Enabled = true;
                    GameDataService.SaveConfig(_config);
                    SetFooterStatus("已启用快捷键映射：" + item.DisplayName, false);
                };
                cb.Unchecked += delegate
                {
                    item.Enabled = false;
                    GameDataService.SaveConfig(_config);
                    SetFooterStatus("已暂停快捷键映射：" + item.DisplayName, false);
                };
                g.Children.Add(cb);

                var mid = new StackPanel { Margin = new Thickness(6, 0, 10, 0) };
                string nativeHint = (item.NativeKey != null && !item.NativeKey.IsEmpty())
                    ? "  [原生：" + item.NativeKey.ToDisplayString() + "]"
                    : "  [自动执行 F8 宏]";
                mid.Children.Add(new TextBlock
                {
                    Text = item.DisplayName + nativeHint,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = TextPrimary
                });
                mid.Children.Add(new TextBlock
                {
                    Text = item.Description,
                    FontSize = 11.5,
                    Foreground = TextSecondary,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
                Grid.SetColumn(mid, 1);
                g.Children.Add(mid);

                var btnKey = MakeActionButton(
                    item.CustomKey != null ? item.CustomKey.ToDisplayString() : "未绑定",
                    BgPanel,
                    AccentGold,
                    BorderGold
                );
                btnKey.MinWidth = 118;
                btnKey.VerticalAlignment = VerticalAlignment.Center;
                btnKey.ToolTip = "点击后按下新按键录制；按 Esc 取消，按 Backspace 清除绑定";
                btnKey.Click += delegate
                {
                    btnKey.Content = "请按新键...";
                    btnKey.Background = RedBadgeBg;
                    btnKey.Foreground = RedText;
                    SetFooterStatus("正在为「" + item.DisplayName + "」录键：请按目标键或组合键（Esc 取消 / Backspace 清除）", true);
                    _input.BeginRecordHotkey(delegate(HotkeyBinding recorded, bool confirmed)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (confirmed && recorded != null)
                            {
                                item.CustomKey = recorded;
                                if (!recorded.IsEmpty()) item.Enabled = true;
                                GameDataService.SaveConfig(_config);
                                SetFooterStatus("已将「" + item.DisplayName + "」快捷键修改为：" + recorded.ToDisplayString(), false);
                            }
                            else
                            {
                                SetFooterStatus("已取消录键。", false);
                            }
                            RefreshCurrentTab();
                        }));
                    });
                };
                Grid.SetColumn(btnKey, 2);
                g.Children.Add(btnKey);

                card.Child = g;
                stack.Children.Add(card);
            }

            // Section 3: ReShade / DLSS 5 ini Hotkeys
            stack.Children.Add(MakeSectionHeader("三、ReShade & DLSS 5 快捷键（直接写入 ReShade.ini，下次重启游戏生效）"));
            var rs = GameDataService.ReadReShadeKeys(_config.ReShadeIni);
            if (!rs.FileExists)
            {
                stack.Children.Add(new TextBlock { Text = "未检测到 ReShade.ini：" + _config.ReShadeIni, Foreground = TextSecondary, FontSize = 12 });
            }
            else
            {
                stack.Children.Add(MakeReShadeKeyCard(
                    "ReShade 设置面板唤出键 (KeyOverlay)",
                    "游戏内打开 ReShade / DLSS 5 调参界面",
                    rs.OverlayKey,
                    "[INPUT]",
                    "KeyOverlay",
                    true
                ));
                stack.Children.Add(MakeReShadeKeyCard(
                    "DLSS 5 神经渲染实时开关 (NRToggleKey)",
                    "游戏内一键切换 DLSS 5 开启/关闭对比效果",
                    rs.Dlss5ToggleKey,
                    "[RenoDX.DLSS5]",
                    "NRToggleKey",
                    false
                ));
                string ssDesc = rs.Dlss5ScreenshotKey.Vk == 0x74
                    ? "⚠️ 当前为 F5，会与角色编辑器原生键撞键！建议改为 F11 或 PrintScreen"
                    : "DLSS 5 截图快捷键（已避开 F5 角色编辑器）";
                stack.Children.Add(MakeReShadeKeyCard(
                    "DLSS 5 截图快捷键 (NRScreenshotKey)",
                    ssDesc,
                    rs.Dlss5ScreenshotKey,
                    "[RenoDX.DLSS5]",
                    "NRScreenshotKey",
                    false
                ));
            }

            return stack;
        }

        private UIElement MakeReShadeKeyCard(string title, string desc, HotkeyBinding currentKey, string section, string keyName, bool fourTupleFormat)
        {
            var card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
            left.Children.Add(new TextBlock
            {
                Text = desc,
                FontSize = 11.5,
                Foreground = desc.StartsWith("⚠️") ? AmberText : TextSecondary,
                Margin = new Thickness(0, 3, 0, 0)
            });
            g.Children.Add(left);

            var btn = MakeActionButton(currentKey.ToDisplayString(), BgPanel, AccentGold, BorderGold);
            btn.MinWidth = 118;
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.Click += delegate
            {
                btn.Content = "请按新键...";
                btn.Background = RedBadgeBg;
                btn.Foreground = RedText;
                SetFooterStatus("请按下新的 " + title + "（Esc 取消）", true);
                _input.BeginRecordHotkey(delegate(HotkeyBinding recorded, bool confirmed)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (confirmed && recorded != null)
                        {
                            string val = fourTupleFormat
                                ? string.Format("{0},{1},{2},{3}", recorded.Vk, recorded.Ctrl ? 1 : 0, recorded.Shift ? 1 : 0, recorded.Alt ? 1 : 0)
                                : recorded.Vk.ToString();
                            string err;
                            if (GameDataService.UpdateReShadeKey(_config.ReShadeIni, section, keyName, val, out err))
                            {
                                SetFooterStatus("已将 " + keyName + " 写入 ReShade.ini（" + recorded.ToDisplayString() + "），下次重启游戏生效。", false);
                            }
                            else
                            {
                                SetFooterStatus("写入 ReShade.ini 失败：" + err, true);
                            }
                        }
                        else
                        {
                            SetFooterStatus("已取消录键。", false);
                        }
                        RefreshCurrentTab();
                    }));
                });
            };
            Grid.SetColumn(btn, 1);
            g.Children.Add(btn);
            card.Child = g;
            return card;
        }

        // ==================== TAB 2: Asset / NPC / Audio MODs ====================
        private UIElement BuildAssetsTab()
        {
            var stack = new StackPanel();
            var items = GameDataService.GetAssetMods(_config);
            int enabledCount = items.Count(x => x.IsEnabled);

            var info = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            info.Child = new TextBlock
            {
                Text = string.Format("共检测到 {0} 个自动生效 MOD（已启用 {1} 个，已停用 {2} 个）。这些 MOD 无需按 F8，进游戏即自动生效；需在游戏未运行时点击开关停用/启用。",
                    items.Count, enabledCount, items.Count - enabledCount),
                FontSize = 12,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(info);

            foreach (var it in items)
            {
                var item = it;
                var card = new Border
                {
                    Background = BgCard,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 9, 14, 9),
                    Margin = new Thickness(0, 0, 0, 7)
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel();
                var row1 = new StackPanel { Orientation = Orientation.Horizontal };
                row1.Children.Add(new TextBlock
                {
                    Text = item.DisplayName,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = item.IsEnabled ? TextPrimary : TextSecondary
                });
                row1.Children.Add(new Border
                {
                    Margin = new Thickness(8, 0, 0, 0),
                    Padding = new Thickness(6, 1, 6, 1),
                    CornerRadius = new CornerRadius(4),
                    Background = BgPanel,
                    Child = new TextBlock { Text = item.Category, FontSize = 11, Foreground = AccentGold }
                });
                string sizeStr = item.TotalBytes >= 1024 * 1024
                    ? string.Format("{0:F1} MB", item.TotalBytes / (1024.0 * 1024.0))
                    : string.Format("{0:F0} KB", Math.Max(1, item.TotalBytes / 1024.0));
                row1.Children.Add(new TextBlock
                {
                    Text = "  " + sizeStr + " (" + item.PakPrefix + ")",
                    FontSize = 11,
                    Foreground = TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center
                });
                left.Children.Add(row1);

                left.Children.Add(new TextBlock
                {
                    Text = item.Description,
                    FontSize = 11.5,
                    Foreground = TextSecondary,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
                g.Children.Add(left);

                var btnText = item.IsCore ? "核心必装" : (item.IsEnabled ? "✔ 已启用 (点击停用)" : "○ 已停用 (点击启用)");
                var btn = MakeActionButton(
                    btnText,
                    item.IsEnabled ? GreenBadgeBg : BgPanel,
                    item.IsEnabled ? GreenText : TextSecondary,
                    item.IsEnabled ? GreenText : BorderSubtle
                );
                btn.VerticalAlignment = VerticalAlignment.Center;
                btn.IsEnabled = !item.IsCore;
                btn.Click += delegate
                {
                    string msg;
                    bool ok = GameDataService.ToggleAssetMod(_config, item, !item.IsEnabled, out msg);
                    SetFooterStatus(msg, !ok);
                    if (ok) RefreshCurrentTab();
                };
                Grid.SetColumn(btn, 1);
                g.Children.Add(btn);

                card.Child = g;
                stack.Children.Add(card);
            }

            return stack;
        }

        // ==================== TAB 3: Guide & Quick Tools ====================
        private UIElement BuildGuideTab()
        {
            var stack = new StackPanel();

            stack.Children.Add(MakeSectionHeader("一、红莲（SCARLET）捏脸预设参数速查"));
            var scarletCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderGold,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 14)
            };
            scarletCard.Child = new TextBlock
            {
                Text = "1. 确保「CharacterEditor」已加载（在第一页点击一键加载，只需一次）。\n" +
                       "2. 游戏中按自定义快捷键（默认已重映射为 F2，原生为 F5）弹出角色编辑器。\n" +
                       "3. 按以下参数选择：\n" +
                       "   • 头型 / 脸型：002 号\n" +
                       "   • 发型：014 号\n" +
                       "   • 眉毛 / 雀斑 / 疤痕：全部选【空白】\n" +
                       "   • 肤色滑块：拉到【最右侧】\n" +
                       "4. 点击保存即可生效。",
                FontSize = 12.5,
                Foreground = TextPrimary,
                LineHeight = 22
            };
            stack.Children.Add(scarletCard);

            stack.Children.Add(MakeSectionHeader("二、DLSS 5 防闪烁与流畅度推荐设置"));
            var dlssCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 14)
            };
            dlssCard.Child = new TextBlock
            {
                Text = "• ReShade (Home) → DLSS 5 Neural Rendering：\n" +
                       "   - Linear Unit (nits)：设为 80 ~ 106（关闭动态曝光自动缩放，消除进出背包后久闪不退）\n" +
                       "   - Chained temporal history：保持勾选（ON）\n" +
                       "   - Motion Scale X / Y：均为 1.000；Overall Intensity / Local Tone：建议 1.0 左右\n" +
                       "• 游戏内显示设置：\n" +
                       "   - DLSS 帧生成建议 X2 或关闭（不要开 X3/X4，会增加显存溢出与队列饥饿）\n" +
                       "   - 如遇远处模型加载慢，关闭光追反射/阴影或将纹理从超高降为高可立刻释放 1.5~2 GB 显存",
                FontSize = 12.5,
                Foreground = TextSecondary,
                LineHeight = 22
            };
            stack.Children.Add(dlssCard);

            stack.Children.Add(MakeSectionHeader("三、常用目录与配置文件快捷入口"));
            var toolRow = new WrapPanel { Orientation = Orientation.Horizontal };
            toolRow.Children.Add(MakeOpenPathButton("📂 打开 ~mods 目录", _config.ModsDir));
            toolRow.Children.Add(MakeOpenPathButton("📄 打开 ReShade.ini", _config.ReShadeIni));
            toolRow.Children.Add(MakeOpenPathButton("⚙ 打开管理器 config.json", GameDataService.GetConfigPath()));
            toolRow.Children.Add(MakeOpenPathButton("🎮 打开游戏根目录", _config.GameDir));
            stack.Children.Add(toolRow);

            return stack;
        }

        private Button MakeOpenPathButton(string label, string path)
        {
            var btn = MakeActionButton(label, BgCard, TextPrimary, BorderSubtle);
            btn.Margin = new Thickness(0, 0, 10, 10);
            btn.Click += delegate
            {
                try
                {
                    if (Directory.Exists(path) || File.Exists(path))
                    {
                        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    }
                    else
                    {
                        SetFooterStatus("路径不存在：" + path, true);
                    }
                }
                catch (Exception ex)
                {
                    SetFooterStatus("打开失败：" + ex.Message, true);
                }
            };
            return btn;
        }

        private UIElement MakeSectionHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = AccentGold,
                Margin = new Thickness(0, 4, 0, 8)
            };
        }

        private void RecordToggleKey()
        {
            _toggleKeyBtn.Content = "请按新唤出键...";
            _toggleKeyBtn.Background = RedBadgeBg;
            _toggleKeyBtn.Foreground = RedText;
            SetFooterStatus("请按下新的管理器唤出快捷键（支持组合键，按 Esc 取消）...", true);

            _input.BeginRecordHotkey(delegate(HotkeyBinding recorded, bool confirmed)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (confirmed && recorded != null && !recorded.IsEmpty())
                    {
                        _config.ToggleOverlayKey = recorded;
                        GameDataService.SaveConfig(_config);
                        SetFooterStatus("管理器唤出键已修改为：" + recorded.ToDisplayString(), false);
                    }
                    else
                    {
                        SetFooterStatus("已取消修改唤出键。", false);
                    }
                    _toggleKeyBtn.Content = "唤出键: " + _config.ToggleOverlayKey.ToDisplayString();
                    _toggleKeyBtn.Background = AccentGoldDark;
                    _toggleKeyBtn.Foreground = AccentGold;
                    RefreshCurrentTab();
                }));
            });
        }
    }
}
