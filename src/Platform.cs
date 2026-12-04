using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Diagnostics;

namespace MdView
{
    internal sealed class BrowserMode : IDisposable
    {
        const string Key = @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION";
        readonly string name = Path.GetFileName(Application.ExecutablePath);
        object previous;
        bool changed;
        internal string Warning;
        internal BrowserMode()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                { previous = k.GetValue(name); k.SetValue(name, 11001, RegistryValueKind.DWord); changed = true; }
            }
            catch (Exception e) { Warning = "IE 문서 모드를 설정하지 못했습니다: " + e.Message; }
        }
        public void Dispose()
        {
            if (!changed) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    if (k == null || !Object.Equals(k.GetValue(name), 11001)) return;
                    if (previous == null) k.DeleteValue(name, false); else k.SetValue(name, previous);
                }
            }
            catch (Exception e) { Trace.WriteLine("IE 모드 복원 실패: " + e.Message); }
        }
    }

    internal static class Associations
    {
        internal const string ProgId = "MdView.Markdown";
        internal static string ExecutablePath = Application.ExecutablePath;
        const string Classes = @"Software\Classes\";
        [DllImport("shell32.dll")] static extern void SHChangeNotify(uint id, uint flags, IntPtr item1, IntPtr item2);
        internal static bool IsRegistered()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Classes + ProgId + @"\shell\open\command"))
                return k != null && String.Equals(k.GetValue("") as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        static string Command { get { return "\"" + ExecutablePath + "\" \"%1\""; } }
        internal static void Register()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Classes + ProgId))
            {
                k.SetValue("", "MdView 마크다운 문서");
                using (RegistryKey icon = k.CreateSubKey("DefaultIcon")) icon.SetValue("", "\"" + ExecutablePath + "\",0");
                using (RegistryKey command = k.CreateSubKey(@"shell\open\command")) command.SetValue("", Command);
            }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Classes + @".md\OpenWithProgids")) k.SetValue(ProgId, new byte[0], RegistryValueKind.None);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Classes + ".md"))
            {
                using (RegistryKey own = Registry.CurrentUser.CreateSubKey(Classes + ProgId))
                {
                    if (own.GetValue("HadPreviousDefault") == null)
                    {
                        string prior = k.GetValue("") as string;
                        own.SetValue("HadPreviousDefault", prior == null ? 0 : 1);
                        own.SetValue("PreviousDefault", prior ?? "");
                    }
                }
                k.SetValue("", ProgId);
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        internal static void Unregister()
        {
            // 다른 위치의 MdView 등록과 다른 프로그램의 기본값은 덮어쓰지 않는다.
            if (!IsRegistered()) throw new InvalidOperationException("이 실행 파일의 등록이 없습니다. 등록한 위치에서 해제해 주세요.");
            object had; string prior;
            using (RegistryKey own = Registry.CurrentUser.OpenSubKey(Classes + ProgId)) { had = own.GetValue("HadPreviousDefault", 0); prior = own.GetValue("PreviousDefault", "") as string; }
            using (RegistryKey md = Registry.CurrentUser.OpenSubKey(Classes + ".md", true))
            {
                if (md != null && String.Equals(md.GetValue("") as string, ProgId, StringComparison.Ordinal))
                { if (Convert.ToInt32(had) == 1) md.SetValue("", prior); else md.DeleteValue("", false); }
            }
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Classes + @".md\OpenWithProgids", true)) { if (k != null) k.DeleteValue(ProgId, false); }
            DeleteEmpty(Classes + @".md\OpenWithProgids"); DeleteEmpty(Classes + ".md");
            Registry.CurrentUser.DeleteSubKeyTree(Classes + ProgId, false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        static void DeleteEmpty(string path)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path)) { if (k == null || k.ValueCount != 0 || k.SubKeyCount != 0) return; }
            Registry.CurrentUser.DeleteSubKey(path, false);
        }
    }

    internal sealed class NativeDrop : NativeWindow, IDisposable
    {
        readonly Action<string> open;
        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr hWnd, bool accept);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder path, uint size);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
        internal NativeDrop(IntPtr handle, Action<string> open) { this.open = open; AssignHandle(handle); DragAcceptFiles(handle, true); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x233)
            {
                System.Collections.Generic.List<string> paths = new System.Collections.Generic.List<string>();
                try
                {
                    uint count = Math.Min(DragQueryFile(m.WParam, UInt32.MaxValue, null, 0), 32U);
                    for (uint index = 0; index < count; index++)
                    {
                        uint size = DragQueryFile(m.WParam, index, null, 0); if (size == 0) continue;
                        StringBuilder buffer = new StringBuilder((int)size + 1); DragQueryFile(m.WParam, index, buffer, size + 1); paths.Add(buffer.ToString());
                    }
                }
                finally { DragFinish(m.WParam); }
                foreach (string path in paths) open(path); return;
            }
            base.WndProc(ref m);
        }
        public void Dispose() { if (Handle != IntPtr.Zero) { DragAcceptFiles(Handle, false); ReleaseHandle(); } }
    }
}
