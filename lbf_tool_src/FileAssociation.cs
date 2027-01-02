using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BioShockLbfViewer
{
    public static class FileAssociation
    {
        public const string Extension = ".lbf";
        public const string ProgId = "BioShockLBFTool.lbf";
        private const string ClassesRootKey = @"Software\Classes";
        private const string FileExtsLbfKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.lbf";

        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST = 0x0000;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static string GetExecutablePath()
        {
            return Path.GetFullPath(Application.ExecutablePath);
        }

        public static void RefreshExplorerIcons()
        {
            try
            {
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        public static bool IsAssociated()
        {
            try
            {
                string exePath = GetExecutablePath();

                using (RegistryKey extKey = Registry.CurrentUser.OpenSubKey(ClassesRootKey + @"\" + Extension))
                {
                    if (extKey == null) return false;
                    string defProgId = extKey.GetValue(null) as string;
                    if (!string.Equals(defProgId, ProgId, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                using (RegistryKey cmdKey = Registry.CurrentUser.OpenSubKey(ClassesRootKey + @"\" + ProgId + @"\shell\open\command"))
                {
                    if (cmdKey == null) return false;
                    string cmd = cmdKey.GetValue(null) as string;
                    if (string.IsNullOrEmpty(cmd) || cmd.IndexOf(exePath, StringComparison.OrdinalIgnoreCase) < 0)
                        return false;
                }

                using (RegistryKey ucKey = Registry.CurrentUser.OpenSubKey(FileExtsLbfKey + @"\UserChoice"))
                {
                    if (ucKey != null)
                    {
                        string exeName = Path.GetFileName(exePath);
                        string ucProg = ucKey.GetValue("ProgId") as string;
                        if (!string.IsNullOrEmpty(ucProg) &&
                            !string.Equals(ucProg, ProgId, StringComparison.OrdinalIgnoreCase) &&
                            ucProg.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Associates .lbf files for the current Windows user (no Administrator privileges required):
        /// - Sets file icon to embedded Icon Index 1 (LBF document pixel-art icon inside lbf_tool.exe)
        /// - Sets double-click open command to: "path\to\lbf_tool.exe" --gui "%1"
        /// </summary>
        public static void Associate(out string warningNote)
        {
            warningNote = null;
            string exePath = GetExecutablePath();
            string exeName = Path.GetFileName(exePath);
            string appIconSpec = "\"" + exePath + "\",0";
            string docIconSpec = "\"" + exePath + "\",1";
            string openCommand = "\"" + exePath + "\" --gui \"%1\"";

            // 1. HKCU\Software\Classes\.lbf
            using (RegistryKey extKey = Registry.CurrentUser.CreateSubKey(ClassesRootKey + @"\" + Extension))
            {
                if (extKey == null)
                    throw new InvalidOperationException("无法写入注册表 HKCU\\Software\\Classes\\.lbf。");

                extKey.SetValue(null, ProgId, RegistryValueKind.String);
                using (RegistryKey owp = extKey.CreateSubKey("OpenWithProgids"))
                {
                    if (owp != null)
                        owp.SetValue(ProgId, string.Empty, RegistryValueKind.String);
                }
            }

            // 2. HKCU\Software\Classes\BioShockLBFTool.lbf
            using (RegistryKey progKey = Registry.CurrentUser.CreateSubKey(ClassesRootKey + @"\" + ProgId))
            {
                if (progKey == null)
                    throw new InvalidOperationException("无法写入注册表 HKCU\\Software\\Classes\\" + ProgId + "。");

                progKey.SetValue(null, "BioShock 本地化归档文件 (.lbf)", RegistryValueKind.String);

                using (RegistryKey iconKey = progKey.CreateSubKey("DefaultIcon"))
                {
                    if (iconKey != null)
                        iconKey.SetValue(null, docIconSpec, RegistryValueKind.String);
                }

                using (RegistryKey openKey = progKey.CreateSubKey(@"shell\open"))
                {
                    if (openKey != null)
                    {
                        openKey.SetValue(null, "使用 BioShock LBF Tool 打开", RegistryValueKind.String);
                        openKey.SetValue("Icon", appIconSpec, RegistryValueKind.String);
                    }
                }

                using (RegistryKey cmdKey = progKey.CreateSubKey(@"shell\open\command"))
                {
                    if (cmdKey != null)
                        cmdKey.SetValue(null, openCommand, RegistryValueKind.String);
                }
            }

            // 3. HKCU\Software\Classes\Applications\lbf_tool.exe (for Windows 10/11 "Open With" menu)
            using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(ClassesRootKey + @"\Applications\" + exeName))
            {
                if (appKey != null)
                {
                    appKey.SetValue("FriendlyAppName", "BioShock LBF Tool & Viewer", RegistryValueKind.String);
                    using (RegistryKey iconKey = appKey.CreateSubKey("DefaultIcon"))
                    {
                        if (iconKey != null)
                            iconKey.SetValue(null, docIconSpec, RegistryValueKind.String);
                    }
                    using (RegistryKey supKey = appKey.CreateSubKey("SupportedTypes"))
                    {
                        if (supKey != null)
                            supKey.SetValue(Extension, string.Empty, RegistryValueKind.String);
                    }
                    using (RegistryKey cmdKey = appKey.CreateSubKey(@"shell\open\command"))
                    {
                        if (cmdKey != null)
                            cmdKey.SetValue(null, openCommand, RegistryValueKind.String);
                    }
                }
            }

            // 4. Check Windows 10/11 Explorer UserChoice override if user previously locked .lbf to another app
            try
            {
                using (RegistryKey feKey = Registry.CurrentUser.OpenSubKey(FileExtsLbfKey, true))
                {
                    if (feKey != null)
                    {
                        using (RegistryKey ucKey = feKey.OpenSubKey("UserChoice", false))
                        {
                            if (ucKey != null)
                            {
                                string ucProg = ucKey.GetValue("ProgId") as string;
                                if (!string.IsNullOrEmpty(ucProg) &&
                                    !string.Equals(ucProg, ProgId, StringComparison.OrdinalIgnoreCase) &&
                                    ucProg.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) < 0)
                                {
                                    try
                                    {
                                        feKey.DeleteSubKeyTree("UserChoice", false);
                                    }
                                    catch
                                    {
                                        warningNote = "检测到 Windows 曾手动锁定过 .lbf 的其他打开方式 (" + ucProg + ")。\n" +
                                                      "如文件图标未立即切换，请右键任意 .lbf 文件 ->“打开方式”-> 选择“BioShock LBF Tool & Viewer”并勾选“始终使用”。";
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            RefreshExplorerIcons();
        }

        /// <summary>
        /// Removes .lbf file association created by BioShock LBF Tool for the current Windows user.
        /// </summary>
        public static void Unassociate()
        {
            string exeName = Path.GetFileName(GetExecutablePath());

            // 1. Remove ProgId & Applications registration
            try { Registry.CurrentUser.DeleteSubKeyTree(ClassesRootKey + @"\" + ProgId, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(ClassesRootKey + @"\Applications\" + exeName, false); } catch { }

            // 2. Clean HKCU\Software\Classes\.lbf
            try
            {
                using (RegistryKey classesKey = Registry.CurrentUser.OpenSubKey(ClassesRootKey, true))
                {
                    if (classesKey != null)
                    {
                        bool canDeleteExtKey = false;
                        using (RegistryKey extKey = classesKey.OpenSubKey(Extension, true))
                        {
                            if (extKey != null)
                            {
                                string defVal = extKey.GetValue(null) as string;
                                if (string.Equals(defVal, ProgId, StringComparison.OrdinalIgnoreCase))
                                    extKey.DeleteValue("", false);

                                using (RegistryKey owp = extKey.OpenSubKey("OpenWithProgids", true))
                                {
                                    if (owp != null)
                                    {
                                        owp.DeleteValue(ProgId, false);
                                        if (owp.ValueCount == 0 && owp.SubKeyCount == 0)
                                        {
                                            owp.Close();
                                            extKey.DeleteSubKey("OpenWithProgids", false);
                                        }
                                    }
                                }

                                if (extKey.ValueCount == 0 && extKey.SubKeyCount == 0)
                                    canDeleteExtKey = true;
                            }
                        }

                        if (canDeleteExtKey)
                            classesKey.DeleteSubKey(Extension, false);
                    }
                }
            }
            catch { }

            // 3. Clean Explorer FileExts\.lbf references if writable
            try
            {
                using (RegistryKey feKey = Registry.CurrentUser.OpenSubKey(FileExtsLbfKey, true))
                {
                    if (feKey != null)
                    {
                        using (RegistryKey owp = feKey.OpenSubKey("OpenWithProgids", true))
                        {
                            if (owp != null)
                                owp.DeleteValue(ProgId, false);
                        }
                        using (RegistryKey ucKey = feKey.OpenSubKey("UserChoice", false))
                        {
                            if (ucKey != null)
                            {
                                string ucProg = ucKey.GetValue("ProgId") as string;
                                if (!string.IsNullOrEmpty(ucProg) &&
                                    (string.Equals(ucProg, ProgId, StringComparison.OrdinalIgnoreCase) ||
                                     ucProg.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) >= 0))
                                {
                                    try { feKey.DeleteSubKeyTree("UserChoice", false); } catch { }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            RefreshExplorerIcons();
        }
    }
}
