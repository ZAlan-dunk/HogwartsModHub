using System;
using System.Collections.Generic;

namespace HogwartsModHub
{
    public class HotkeyBinding
    {
        public int Vk { get; set; }
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Shift { get; set; }

        public HotkeyBinding() { }

        public HotkeyBinding(int vk, bool ctrl, bool alt, bool shift)
        {
            Vk = vk;
            Ctrl = ctrl;
            Alt = alt;
            Shift = shift;
        }

        public bool IsEmpty()
        {
            return Vk <= 0;
        }

        public bool Matches(int vk, bool ctrl, bool alt, bool shift)
        {
            if (Vk <= 0) return false;
            return Vk == vk && Ctrl == ctrl && Alt == alt && Shift == shift;
        }

        public HotkeyBinding Clone()
        {
            return new HotkeyBinding(Vk, Ctrl, Alt, Shift);
        }

        public string ToDisplayString()
        {
            if (Vk <= 0) return "未绑定";
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            parts.Add(VkNameHelper.GetName(Vk));
            return string.Join(" + ", parts.ToArray());
        }
    }

    public class FeatureHotkeyConfig
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string ActionType { get; set; } // "remap" | "apparate_load" | "apparate_load_and_key"
        public string ModuleName { get; set; }
        public HotkeyBinding NativeKey { get; set; }
        public HotkeyBinding CustomKey { get; set; }
        public bool Enabled { get; set; }
    }

    public class AppConfig
    {
        public string GameDir { get; set; }
        public string ModsDir { get; set; }
        public string DisabledModsDir { get; set; }
        public string SaveFile { get; set; }
        public string ReShadeIni { get; set; }
        public HotkeyBinding ToggleOverlayKey { get; set; }
        public List<FeatureHotkeyConfig> FeatureHotkeys { get; set; }

        public static AppConfig CreateDefault()
        {
            var cfg = new AppConfig();
            cfg.GameDir = @"E:\Game3A\HogWoz\GAME5406";
            cfg.ModsDir = @"E:\Game3A\HogWoz\GAME5406\Phoenix\Content\Paks\~mods";
            cfg.DisabledModsDir = @"E:\Game3A\HogWoz\HogwartsModHub\disabled_mods";
            cfg.SaveFile = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Phoenix\Saved\SaveGames\ModLoaderSaves.sav");
            cfg.ReShadeIni = @"E:\Game3A\HogWoz\GAME5406\Phoenix\Binaries\Win64\ReShade.ini";
            cfg.ToggleOverlayKey = new HotkeyBinding(0x79, false, false, false); // F10
            cfg.FeatureHotkeys = new List<FeatureHotkeyConfig>
            {
                new FeatureHotkeyConfig
                {
                    Id = "character_editor",
                    DisplayName = "角色编辑器 (捏脸/红莲)",
                    Description = "触发游戏内 CharacterEditor 界面（原生 F5，默认重映射为 F2 避免与 ReShade 截图撞键）",
                    ActionType = "remap",
                    ModuleName = "CharacterEditor",
                    NativeKey = new HotkeyBinding(0x74, false, false, false), // F5
                    CustomKey = new HotkeyBinding(0x71, false, false, false), // F2
                    Enabled = true
                },
                new FeatureHotkeyConfig
                {
                    Id = "walking_mod",
                    DisplayName = "自动行走开关",
                    Description = "开启/关闭角色自动慢走（原生 Alt+W，可改为任意单键）",
                    ActionType = "remap",
                    ModuleName = "WalkingMod",
                    NativeKey = new HotkeyBinding(0x57, false, true, false), // Alt+W
                    CustomKey = new HotkeyBinding(0x72, false, false, false), // F3
                    Enabled = true
                },
                new FeatureHotkeyConfig
                {
                    Id = "apparate_console",
                    DisplayName = "蓝图加载器输入框 (Apparate)",
                    Description = "呼出/隐藏原生蓝图加载器输入栏（原生 F8）",
                    ActionType = "remap",
                    ModuleName = "",
                    NativeKey = new HotkeyBinding(0x77, false, false, false), // F8
                    CustomKey = new HotkeyBinding(0x77, false, false, false), // F8
                    Enabled = false
                },
                new FeatureHotkeyConfig
                {
                    Id = "load_dek_sql",
                    DisplayName = "快捷加载 SQL 综合菜单",
                    Description = "自动按 F8 加载 DekUICore + DekSQLModMenu（标题/选人界面下方打开）",
                    ActionType = "apparate_load",
                    ModuleName = "DekUICore,DekSQLModMenu",
                    NativeKey = new HotkeyBinding(0, false, false, false),
                    CustomKey = new HotkeyBinding(0, false, false, false),
                    Enabled = true
                },
                new FeatureHotkeyConfig
                {
                    Id = "load_all_bp",
                    DisplayName = "一键加载全部未激活蓝图 MOD",
                    Description = "自动按顺序通过 F8 加载全部尚未写入存档的蓝图模块",
                    ActionType = "apparate_load_all",
                    ModuleName = "",
                    NativeKey = new HotkeyBinding(0, false, false, false),
                    CustomKey = new HotkeyBinding(0x78, true, false, false), // Ctrl+F9
                    Enabled = true
                }
            };
            return cfg;
        }
    }

    public class BlueprintModCatalogItem
    {
        public string PakPrefix { get; set; }
        public string ModuleName { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string DefaultUsage { get; set; }
        public int LoadOrder { get; set; }
        public string DependsOn { get; set; }
        public bool IsInstalled { get; set; }
        public bool IsActivatedInSave { get; set; }
    }

    public class AssetModItem
    {
        public string PakPrefix { get; set; }
        public string DisplayName { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public bool IsEnabled { get; set; }
        public bool IsCore { get; set; }
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
    }

    public static class VkNameHelper
    {
        public static string GetName(int vk)
        {
            if (vk <= 0) return "未绑定";
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);

            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x6A: return "Num*";
                case 0x6B: return "Num+";
                case 0x6D: return "Num-";
                case 0x6E: return "Num.";
                case 0x6F: return "Num/";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                default: return string.Format("VK_0x{0:X2}", vk);
            }
        }

        public static bool IsModifierVk(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 ||
                   vk == 0xA0 || vk == 0xA1 ||
                   vk == 0xA2 || vk == 0xA3 ||
                   vk == 0xA4 || vk == 0xA5 ||
                   vk == 0x5B || vk == 0x5C;
        }
    }
}
