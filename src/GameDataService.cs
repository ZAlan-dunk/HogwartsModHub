using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HogwartsModHub
{
    public class ReShadeKeySettings
    {
        public HotkeyBinding OverlayKey { get; set; }
        public HotkeyBinding Dlss5ToggleKey { get; set; }
        public HotkeyBinding Dlss5ScreenshotKey { get; set; }
        public bool FileExists { get; set; }
    }

    public static class GameDataService
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static string GetConfigPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
        }

        public static AppConfig LoadConfig()
        {
            string path = GetConfigPath();
            try
            {
                if (File.Exists(path))
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    var cfg = Json.Deserialize<AppConfig>(raw);
                    if (cfg != null)
                    {
                        var def = AppConfig.CreateDefault();
                        if (string.IsNullOrEmpty(cfg.GameDir)) cfg.GameDir = def.GameDir;
                        if (string.IsNullOrEmpty(cfg.ModsDir)) cfg.ModsDir = def.ModsDir;
                        if (string.IsNullOrEmpty(cfg.DisabledModsDir) ||
                            cfg.DisabledModsDir.IndexOf(@"\Content\Paks\", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            cfg.DisabledModsDir = def.DisabledModsDir;
                            SaveConfig(cfg);
                        }
                        if (string.IsNullOrEmpty(cfg.SaveFile)) cfg.SaveFile = def.SaveFile;
                        if (string.IsNullOrEmpty(cfg.ReShadeIni)) cfg.ReShadeIni = def.ReShadeIni;
                        if (cfg.ToggleOverlayKey == null || cfg.ToggleOverlayKey.IsEmpty()) cfg.ToggleOverlayKey = def.ToggleOverlayKey;
                        if (cfg.FeatureHotkeys == null || cfg.FeatureHotkeys.Count == 0) cfg.FeatureHotkeys = def.FeatureHotkeys;
                        return cfg;
                    }
                }
            }
            catch { }

            var created = AppConfig.CreateDefault();
            SaveConfig(created);
            return created;
        }

        public static void SaveConfig(AppConfig cfg)
        {
            string path = GetConfigPath();
            string raw = Json.Serialize(cfg);
            File.WriteAllText(path, raw, new UTF8Encoding(false));
        }

        public static List<string> ReadActivatedBlueprintModulesOrdered(string savePath)
        {
            var result = new List<string>();
            try
            {
                if (!File.Exists(savePath)) return result;
                byte[] data = File.ReadAllBytes(savePath);
                int mapIdx = FindBytes(data, Encoding.ASCII.GetBytes("MapName\0"));
                if (mapIdx < 0) return result;
                int textPropIdx = FindBytes(data, Encoding.ASCII.GetBytes("TextProperty\0"), mapIdx);
                if (textPropIdx < 0) return result;

                // Layout: "TextProperty\0" (13 bytes) + 1 byte pad (0x00) + int32 count
                int pos = textPropIdx + 13 + 1;
                if (pos + 4 > data.Length) return result;
                int count = BitConverter.ToInt32(data, pos);
                pos += 4;

                for (int i = 0; i < count; i++)
                {
                    // FText: int32 flags(4) + byte historyType(1) + int32 hasCultureInvariant(4) + int32 strLen(4) + bytes
                    if (pos + 13 > data.Length) break;
                    int strLen = BitConverter.ToInt32(data, pos + 9);
                    pos += 13;
                    if (strLen > 0 && pos + strLen <= data.Length)
                    {
                        string s = Encoding.ASCII.GetString(data, pos, strLen - 1);
                        if (!string.IsNullOrEmpty(s)) result.Add(s);
                        pos += strLen;
                    }
                    else if (strLen < 0)
                    {
                        int charCount = -strLen;
                        int byteCount = charCount * 2;
                        if (pos + byteCount <= data.Length)
                        {
                            string s = Encoding.Unicode.GetString(data, pos, byteCount - 2);
                            if (!string.IsNullOrEmpty(s)) result.Add(s);
                            pos += byteCount;
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        public static HashSet<string> ReadActivatedBlueprintModules(string savePath)
        {
            var ordered = ReadActivatedBlueprintModulesOrdered(savePath);
            return new HashSet<string>(ordered, StringComparer.OrdinalIgnoreCase);
        }

        public static bool WriteActivatedBlueprintModules(string savePath, List<string> modules, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(savePath))
                {
                    error = "未找到 ModLoaderSaves.sav，请先在游戏中按一次 F8 生成存档文件。";
                    return false;
                }

                byte[] orig = File.ReadAllBytes(savePath);
                int mapIdx = FindBytes(orig, Encoding.ASCII.GetBytes("MapName\0"));
                int arrPropIdx = mapIdx >= 0 ? FindBytes(orig, Encoding.ASCII.GetBytes("ArrayProperty\0"), mapIdx) : -1;
                int textPropIdx = arrPropIdx >= 0 ? FindBytes(orig, Encoding.ASCII.GetBytes("TextProperty\0"), arrPropIdx) : -1;
                if (mapIdx < 0 || arrPropIdx < 0 || textPropIdx < 0)
                {
                    error = "ModLoaderSaves.sav 格式无法识别（缺少 MapName/ArrayProperty/TextProperty 标记）。";
                    return false;
                }

                // Backup original once
                string bakPath = savePath + ".bak";
                if (!File.Exists(bakPath))
                {
                    File.Copy(savePath, bakPath, false);
                }

                // Deduplicate while preserving order
                var clean = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in modules)
                {
                    if (string.IsNullOrWhiteSpace(m)) continue;
                    string trimmed = m.Trim();
                    if (seen.Add(trimmed)) clean.Add(trimmed);
                }

                // Build payload: int32 count + N * FText(CultureInvariant)
                byte[] payloadBytes;
                using (var pms = new MemoryStream())
                using (var pbw = new BinaryWriter(pms))
                {
                    pbw.Write((int)clean.Count);
                    foreach (var name in clean)
                    {
                        byte[] ascii = Encoding.ASCII.GetBytes(name);
                        pbw.Write((int)2);               // Flags = CultureInvariant
                        pbw.Write((byte)0xFF);           // HistoryType = None (-1)
                        pbw.Write((int)1);               // bHasCultureInvariantString = 1
                        pbw.Write((int)(ascii.Length + 1));
                        pbw.Write(ascii);
                        pbw.Write((byte)0);
                    }
                    payloadBytes = pms.ToArray();
                }

                // Prefix up to end of "ArrayProperty\0" (arrPropIdx + 14)
                int payloadSizeOffset = arrPropIdx + 14;
                using (var ms = new MemoryStream())
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(orig, 0, payloadSizeOffset);
                    bw.Write((long)payloadBytes.Length); // int64 payload size
                    // Inner type name: int32(13) + "TextProperty\0" + pad(0x00)
                    bw.Write((int)13);
                    bw.Write(Encoding.ASCII.GetBytes("TextProperty\0"));
                    bw.Write((byte)0);
                    // Array payload
                    bw.Write(payloadBytes);
                    // Footer: int32(5) + "None\0" + int32(0)
                    bw.Write((int)5);
                    bw.Write(Encoding.ASCII.GetBytes("None\0"));
                    bw.Write((int)0);

                    byte[] finalBytes = ms.ToArray();
                    string tmpPath = savePath + ".tmp";
                    File.WriteAllBytes(tmpPath, finalBytes);
                    File.Copy(tmpPath, savePath, true);
                    File.Delete(tmpPath);
                }

                // Verify round-trip read
                var verify = ReadActivatedBlueprintModulesOrdered(savePath);
                if (verify.Count != clean.Count)
                {
                    error = "写入校验失败：读回模块数量不一致。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static int FindBytes(byte[] haystack, byte[] needle, int startIndex = 0)
        {
            for (int i = startIndex; i <= haystack.Length - needle.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return i;
            }
            return -1;
        }

        public static List<BlueprintModCatalogItem> GetBlueprintMods(AppConfig cfg)
        {
            var activated = ReadActivatedBlueprintModules(cfg.SaveFile);
            var installedPaks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(cfg.ModsDir))
            {
                foreach (var f in Directory.GetFiles(cfg.ModsDir, "*.pak"))
                {
                    installedPaks.Add(Path.GetFileNameWithoutExtension(f));
                }
            }

            var catalog = new List<BlueprintModCatalogItem>
            {
                new BlueprintModCatalogItem
                {
                    PakPrefix = "Dek1311_UICore_P",
                    ModuleName = "DekUICore",
                    DisplayName = "Dek 公共 UI 框架（必须优先加载）",
                    Description = "SQL菜单、扫帚增强、解锁魔杖等 Dek 系列 MOD 的图形界面依赖底座",
                    DefaultUsage = "自动生效（无独立热键，需最先加载）",
                    LoadOrder = 1,
                    DependsOn = ""
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "Dek1312_SQLModMenu_P",
                    ModuleName = "DekSQLModMenu",
                    DisplayName = "SQL 综合功能菜单",
                    Description = "在主标题/选人界面下方开启，可按需开关全法术、开锁等级、数值等",
                    DefaultUsage = "选人/标题界面下方点击入口",
                    LoadOrder = 2,
                    DependsOn = "DekUICore"
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "CharacterEditor_P",
                    ModuleName = "CharacterEditor",
                    DisplayName = "角色编辑器（捏脸 / 红莲预设）",
                    Description = "随时重新捏脸、切换发型/肤色、套用红莲 002头+014发型",
                    DefaultUsage = "原生 F5（可在「快捷键设置」重映射）",
                    LoadOrder = 3,
                    DependsOn = ""
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "zSkipAlohomora-1011_P",
                    ModuleName = "SkipAlohomora",
                    DisplayName = "跳过开锁小游戏",
                    Description = "开锁时直接跳过转盘小游戏（仍需已解锁对应等级开锁咒）",
                    DefaultUsage = "加载后自动生效",
                    LoadOrder = 4,
                    DependsOn = ""
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "zStandUpStraight-1017_P",
                    ModuleName = "StandUpStraight",
                    DisplayName = "站立挺直 V2",
                    Description = "优化主角默认站姿，不再微微驼背",
                    DefaultUsage = "加载后自动生效",
                    LoadOrder = 5,
                    DependsOn = ""
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "Dek1320_BetterBroomUpgrades_P",
                    ModuleName = "DekBetterBroomUpgrades",
                    DisplayName = "扫帚升级增强",
                    Description = "增强扫帚各阶段升级的速度、爬升与加速表现",
                    DefaultUsage = "通过 Dek UI 菜单或加载后生效",
                    LoadOrder = 6,
                    DependsOn = "DekUICore"
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "pakchunk765-WalkingMod",
                    ModuleName = "WalkingMod",
                    DisplayName = "自动行走（逛城堡解放左手）",
                    Description = "一键开启/停止角色自动向前慢走",
                    DefaultUsage = "原生 Alt+W（可在「快捷键设置」改为单键）",
                    LoadOrder = 7,
                    DependsOn = ""
                },
                new BlueprintModCatalogItem
                {
                    PakPrefix = "Dek1327_UnlockAllWands_P",
                    ModuleName = "DekUnlockAllWands",
                    DisplayName = "解锁所有魔杖外观",
                    Description = "解锁全部魔杖握柄与样式供选择",
                    DefaultUsage = "加载后在装备外观中使用",
                    LoadOrder = 8,
                    DependsOn = "DekUICore"
                }
            };

            foreach (var item in catalog)
            {
                item.IsInstalled = installedPaks.Contains(item.PakPrefix);
                item.IsActivatedInSave = activated.Contains(item.ModuleName);
            }

            return catalog.Where(x => x.IsInstalled).OrderBy(x => x.LoadOrder).ToList();
        }

        private static readonly Dictionary<string, string[]> KnownAssetMeta = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "zBPApparate101_P", new[] { "蓝图加载器核心 (BP Apparate)", "核心框架", "所有 F8 蓝图功能 MOD 的运行基础，请勿停用", "CORE" } },
            { "SCARLET_P", new[] { "红莲脸型与头发 (Scarlet)", "主角外观", "替换女性主角 002 号头型 + 014 号发型（已转新版骨骼）", "" } },
            { "zBrighterEyesF_P", new[] { "女性更明亮的眼睛", "主角外观", "让女性角色瞳孔与眼神更清澈明亮", "" } },
            { "zNatsaiFace_P", new[] { "纳察·欧奈 脸模美化", "NPC 美化", "替换纳察·欧奈面部模型（已转新版骨骼）", "" } },
            { "zNatsaiHair_P", new[] { "纳察·欧奈 发型美化", "NPC 美化", "替换纳察·欧奈发型模型（已转新版骨骼）", "" } },
            { "zNoBlakkks_P", new[] { "全游戏路人 / NPC 整体美化", "NPC 美化", "大幅调整城堡与霍格莫德路人 NPC 外貌（567 MB）", "" } },
            { "z_SpicyGarlick_v1_P", new[] { "加里克教授（草药老师）性感服装+妆容", "NPC 美化", "替换加里克教授服装与面部妆容（已转新版骨骼）", "" } },
            { "zNPCOverhaul_Sebastian_P", new[] { "塞巴斯蒂安外观美化", "NPC 美化", "精修塞巴斯蒂安面部模型（已转新版骨骼）", "" } },
            { "z_SebTweak_P", new[] { "塞巴斯蒂安肤色更白皙", "NPC 美化", "优化塞巴斯蒂安皮肤材质", "" } },
            { "zNPCOverhaul_Ominis_P", new[] { "奥米尼斯·冈特外观美化", "NPC 美化", "精修奥米尼斯面部模型（已转新版骨骼）", "" } },
            { "pakchunk99-sironabugfixsubfix", new[] { "酒馆老板娘（西罗娜）女声 + 字幕修正", "音频修正", "将三把扫帚老板娘配音改为正常女声并修正字幕", "" } },
            { "z_Revelio_All_P", new[] { "显形咒消音器 (Silencio)", "音频修正", "消除频繁施放显形咒时的重复提示音和念咒声", "" } },
            { "z_MiniMapUpscale_P", new[] { "清晰小地图 (Crystal Clear MiniMap)", "界面与环境", "大幅提升右上角小地图清晰度（308 MB，如显存吃紧可关闭）", "" } },
            { "CleanBathrooms_P", new[] { "洁净浴室", "界面与环境", "美化清理城堡内浴室场景贴图", "" } },
            { "BetterBroomControl_WithRegularMouse_P", new[] { "更好的扫帚控制", "扫帚与飞行", "支持使用鼠标上下直接控制扫帚升降", "" } },
            { "zNoBroomFlightWindEffects_P", new[] { "无扫帚飞行风效", "扫帚与飞行", "去除骑扫帚高速飞行时屏幕边缘的白色风线", "" } }
        };

        private static readonly HashSet<string> BlueprintPakPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Dek1311_UICore_P", "Dek1312_SQLModMenu_P", "CharacterEditor_P",
            "zSkipAlohomora-1011_P", "zStandUpStraight-1017_P", "Dek1320_BetterBroomUpgrades_P",
            "pakchunk765-WalkingMod", "Dek1327_UnlockAllWands_P"
        };

        public static void MigrateLegacyDisabledDirIfIdle(AppConfig cfg)
        {
            try
            {
                if (NativeInputManager.IsGameRunning()) return;
                string legacyDir = Path.Combine(Path.GetDirectoryName(cfg.ModsDir), "~mods_disabled");
                if (!Directory.Exists(legacyDir)) return;
                if (!Directory.Exists(cfg.DisabledModsDir)) Directory.CreateDirectory(cfg.DisabledModsDir);
                foreach (var file in Directory.GetFiles(legacyDir))
                {
                    string dst = Path.Combine(cfg.DisabledModsDir, Path.GetFileName(file));
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(file, dst);
                }
                if (Directory.GetFiles(legacyDir).Length == 0 && Directory.GetDirectories(legacyDir).Length == 0)
                {
                    Directory.Delete(legacyDir, false);
                }
            }
            catch { }
        }

        public static List<AssetModItem> GetAssetMods(AppConfig cfg)
        {
            MigrateLegacyDisabledDirIfIdle(cfg);
            var list = new List<AssetModItem>();
            ScanDirForAssetMods(cfg.ModsDir, true, list);
            ScanDirForAssetMods(cfg.DisabledModsDir, false, list);
            return list.OrderBy(x => x.IsCore ? 0 : 1).ThenBy(x => x.Category).ThenBy(x => x.DisplayName).ToList();
        }

        private static void ScanDirForAssetMods(string dir, bool isEnabled, List<AssetModItem> output)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var pakFiles = Directory.GetFiles(dir, "*.pak");
            foreach (var pak in pakFiles)
            {
                string prefix = Path.GetFileNameWithoutExtension(pak);
                if (BlueprintPakPrefixes.Contains(prefix)) continue;

                long totalBytes = 0;
                int count = 0;
                string[] exts = new[] { ".pak", ".ucas", ".utoc" };
                foreach (var ext in exts)
                {
                    string f = Path.Combine(dir, prefix + ext);
                    if (File.Exists(f))
                    {
                        totalBytes += new FileInfo(f).Length;
                        count++;
                    }
                }

                string[] meta;
                var item = new AssetModItem();
                item.PakPrefix = prefix;
                item.IsEnabled = isEnabled;
                item.TotalBytes = totalBytes;
                item.FileCount = count;

                if (KnownAssetMeta.TryGetValue(prefix, out meta))
                {
                    item.DisplayName = meta[0];
                    item.Category = meta[1];
                    item.Description = meta[2];
                    item.IsCore = meta[3] == "CORE";
                }
                else
                {
                    item.DisplayName = prefix;
                    item.Category = "其他自动 MOD";
                    item.Description = "放入 ~mods 的自定义资源包";
                    item.IsCore = false;
                }
                output.Add(item);
            }
        }

        public static bool ToggleAssetMod(AppConfig cfg, AssetModItem item, bool enable, out string message)
        {
            message = "";
            if (item.IsCore && !enable)
            {
                message = "蓝图加载器核心不能停用，否则所有功能 MOD 将失效。";
                return false;
            }
            if (NativeInputManager.IsGameRunning())
            {
                message = "游戏正在运行中，为防止文件被占用损坏，请先退出游戏再启用或停用 .pak MOD。";
                return false;
            }

            string fromDir = enable ? cfg.DisabledModsDir : cfg.ModsDir;
            string toDir = enable ? cfg.ModsDir : cfg.DisabledModsDir;
            if (!Directory.Exists(toDir)) Directory.CreateDirectory(toDir);

            string[] exts = new[] { ".pak", ".ucas", ".utoc" };
            int moved = 0;
            foreach (var ext in exts)
            {
                string src = Path.Combine(fromDir, item.PakPrefix + ext);
                string dst = Path.Combine(toDir, item.PakPrefix + ext);
                if (File.Exists(src))
                {
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(src, dst);
                    moved++;
                }
            }

            item.IsEnabled = enable;
            message = string.Format("已{0}「{1}」（移动 {2} 个文件），下次启动游戏生效。", enable ? "启用" : "停用", item.DisplayName, moved);
            return moved > 0;
        }

        public static ReShadeKeySettings ReadReShadeKeys(string iniPath)
        {
            var s = new ReShadeKeySettings
            {
                OverlayKey = new HotkeyBinding(0x24, false, false, false), // Home
                Dlss5ToggleKey = new HotkeyBinding(0x75, false, false, false), // F6
                Dlss5ScreenshotKey = new HotkeyBinding(0x74, false, false, false), // F5
                FileExists = File.Exists(iniPath)
            };
            if (!s.FileExists) return s;

            try
            {
                string section = "";
                foreach (var rawLine in File.ReadAllLines(iniPath))
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        section = line;
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (section.Equals("[INPUT]", StringComparison.OrdinalIgnoreCase) && key.Equals("KeyOverlay", StringComparison.OrdinalIgnoreCase))
                    {
                        var parts = val.Split(',');
                        int vk;
                        if (parts.Length >= 4 && int.TryParse(parts[0], out vk))
                        {
                            s.OverlayKey = new HotkeyBinding(vk, parts[1] == "1", parts[3] == "1", parts[2] == "1");
                        }
                    }
                    else if (section.Equals("[RenoDX.DLSS5]", StringComparison.OrdinalIgnoreCase))
                    {
                        int vk;
                        if (key.Equals("NRToggleKey", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out vk))
                        {
                            s.Dlss5ToggleKey = new HotkeyBinding(vk, false, false, false);
                        }
                        else if (key.Equals("NRScreenshotKey", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out vk))
                        {
                            s.Dlss5ScreenshotKey = new HotkeyBinding(vk, false, false, false);
                        }
                    }
                }
            }
            catch { }
            return s;
        }

        public static bool UpdateReShadeKey(string iniPath, string targetSection, string targetKey, string newValue, out string error)
        {
            error = "";
            if (!File.Exists(iniPath))
            {
                error = "未找到 ReShade.ini";
                return false;
            }
            try
            {
                var lines = File.ReadAllLines(iniPath).ToList();
                string section = "";
                bool updated = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                    {
                        section = trimmed;
                        continue;
                    }
                    if (section.Equals(targetSection, StringComparison.OrdinalIgnoreCase))
                    {
                        int eq = trimmed.IndexOf('=');
                        if (eq > 0 && trimmed.Substring(0, eq).Trim().Equals(targetKey, StringComparison.OrdinalIgnoreCase))
                        {
                            lines[i] = targetKey + "=" + newValue;
                            updated = true;
                            break;
                        }
                    }
                }
                if (updated)
                {
                    File.WriteAllLines(iniPath, lines.ToArray(), new UTF8Encoding(false));
                    return true;
                }
                error = "未在 ReShade.ini 中找到对应键位字段：" + targetKey;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
