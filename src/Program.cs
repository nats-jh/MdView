using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Collections.Generic;

namespace MdView
{
    internal static class Program
    {
        internal const string Version = "1.0.1";
        internal const string Author = "kangjoonhyuk";
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 4 && args[0] == "--apply-update") { Updater.Apply(args[1], args[2], args[3]); return; }
            using (BrowserMode mode = new BrowserMode())
            using (Viewer form = new Viewer(args.Length == 0 ? null : args[0]))
            {
                form.Shown += delegate { for (int i = 1; i < args.Length; i++) form.LoadFile(args[i], false); };
                if (mode.Warning != null) form.Notice(mode.Warning); Application.Run(form);
            }
        }
    }

    [ComVisible(true)]
    [Guid("70677C90-4305-47E4-A2BE-D871C2AE0C76")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IDocumentBridge
    {
        [DispId(1)] bool Copy(string value);
        [DispId(2)] void Shortcut(string action);
        [DispId(3)] void OpenLink(string href);
        [DispId(4)] void OpenContextMenu(string selection, int screenX, int screenY);
        [DispId(5)] void ReportError(string message, int line);
    }
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class DocumentBridge : IDocumentBridge
    {
        readonly Viewer owner;
        internal DocumentBridge(Viewer owner) { this.owner = owner; }
        public bool Copy(string value)
        {
            try
            {
                if (value == null || value.Length > Markdown.MaxFileBytes) return false;
                DataObject data = new DataObject(); data.SetData(DataFormats.UnicodeText, value);
                Clipboard.SetDataObject(data, true, 5, 60); owner.Notice("복사했습니다."); return true;
            }
            catch (Exception e) { owner.Notice("클립보드 복사 실패: " + e.Message); return false; }
        }
        public void Shortcut(string action) { owner.Shortcut(action); }
        public void OpenLink(string href) { owner.OpenLink(href); }
        public void OpenContextMenu(string selection, int screenX, int screenY) { owner.OpenContextMenu(selection, screenX, screenY); }
        public void ReportError(string message, int line) { owner.ReportDocumentError(message, line); }
    }

    internal sealed class Viewer : Form
    {
        readonly WebBrowser browser = new WebBrowser();
        readonly ContextMenuStrip documentMenu = new ContextMenuStrip();
        readonly ToolStripMenuItem copySelectionItem = new ToolStripMenuItem("복사");
        readonly DocumentBridge bridge;
        HtmlWindow scriptWindow;
        string contextSelection;
        bool contextMenuQueued;
        readonly ToolStrip tools = new ToolStrip();
        readonly ToolStrip tabBar = new ToolStrip();
        readonly List<DocumentTab> documents = new List<DocumentTab>();
        readonly ToolStrip search = new ToolStrip();
        readonly ToolStripTextBox query = new ToolStripTextBox();
        readonly ToolStripLabel zoomText = new ToolStripLabel("100%");
        readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        readonly StatusStrip statusBar = new StatusStrip();
        readonly System.Windows.Forms.Timer reloadTimer = new System.Windows.Forms.Timer();
        readonly List<NativeDrop> dropTargets = new List<NativeDrop>();
        readonly ToolStripButton themeButton;
        readonly ToolStripDropDownButton menu;
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
        DocumentTab active = new DocumentTab();
        string path { get { return active.Path; } }
        string source { get { return active.Source; } }
        string pendingFragment { get { return active.Fragment; } set { active.Fragment = value; } }
        int zoom { get { return active.Zoom; } set { active.Zoom = value; } }
        int scrollX { get { return active.ScrollX; } set { active.ScrollX = value; } }
        int scrollY { get { return active.ScrollY; } set { active.ScrollY = value; } }
        bool dark, updating;
        internal string CurrentPath { get { return path; } }
        internal WebBrowser DocumentBrowser { get { return browser; } }
        internal int DocumentCount { get { return documents.Count; } }
        internal bool DocumentReady { get { return IsCurrentDocument(); } }
        internal ContextMenuStrip DocumentMenu { get { return documentMenu; } }

        internal Viewer(string initial)
        {
            Text = "MdView " + Program.Version; Width = 1060; Height = 820; MinimumSize = new Size(640, 420);
            StartPosition = FormStartPosition.CenterScreen; Font = new Font("Malgun Gothic", 9F); AutoScaleMode = AutoScaleMode.Dpi; KeyPreview = true;
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("app.ico")) { if (stream != null) Icon = new Icon(stream); }
            tools.GripStyle = ToolStripGripStyle.Hidden; tools.AutoSize = false; tools.Height = 46; tools.Padding = new Padding(10, 4, 10, 4); tools.ImageScalingSize = new Size(18, 18);
            AddButton("열기", "open", delegate { OpenDialog(); }, "파일 열기 (Ctrl+O)");
            AddButton("HTML로 저장", "save", delegate { Export(false); }, "그림을 포함한 독립 HTML 저장");
            AddButton("브라우저로 열기", "browser", delegate { Export(true); }, "임시 HTML을 기본 브라우저로 열기");
            tools.Items.Add(new ToolStripSeparator());
            AddButton("찾기", "find", delegate { ShowFind(); }, "문서에서 찾기 (Ctrl+F)");
            tools.Items.Add(new ToolStripSeparator());
            AddButton("-", null, delegate { ChangeZoom(-10); }, "글자 작게 (Ctrl+-)"); tools.Items.Add(zoomText);
            AddButton("+", null, delegate { ChangeZoom(10); }, "글자 크게 (Ctrl++)");
            menu = new ToolStripDropDownButton("메뉴"); menu.Alignment = ToolStripItemAlignment.Right;
            menu.DropDownItems.Add(".md 더블클릭으로 열기 등록", null, delegate { Association(true); });
            menu.DropDownItems.Add("등록 해제", null, delegate { Association(false); });
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add("업데이트 확인", null, async delegate { await CheckUpdate(); });
            menu.DropDownItems.Add("정보", null, delegate { ShowAbout(); });
            tools.Items.Add(menu);
            themeButton = new ToolStripButton("어두운 화면", Glyph("moon", false)); themeButton.Alignment = ToolStripItemAlignment.Right; themeButton.ToolTipText = "밝은 화면과 어두운 화면 전환";
            themeButton.Click += delegate { dark = !dark; ApplyTheme(); ApplyView(); }; tools.Items.Add(themeButton);
            ToolStripButton pinButton = new ToolStripButton("상단 고정", Glyph("pin", false));
            pinButton.DisplayStyle = ToolStripItemDisplayStyle.Image; pinButton.Tag = "pin";
            pinButton.Padding = new Padding(4, 2, 4, 2); pinButton.AccessibleName = "상단 고정";
            pinButton.Alignment = ToolStripItemAlignment.Right; pinButton.CheckOnClick = true;
            pinButton.ToolTipText = "터미널 등 다른 창을 사용해도 MdView를 위에 표시";
            pinButton.CheckedChanged += delegate
            {
                TopMost = pinButton.Checked;
                pinButton.Text = TopMost ? "고정 해제" : "상단 고정";
                pinButton.AccessibleName = pinButton.Text; pinButton.ToolTipText = TopMost ? "상단 고정 해제" : "항상 위에 표시";
                pinButton.Tag = TopMost ? "pinActive" : "pin";
                Image previous = pinButton.Image; pinButton.Image = Glyph((string)pinButton.Tag, dark); if (previous != null) previous.Dispose();
                Notice(TopMost ? "상단 고정을 켰습니다. 다시 누르면 해제됩니다." : "상단 고정을 해제했습니다.");
            };
            tools.Items.Add(pinButton);
            tabBar.GripStyle = ToolStripGripStyle.Hidden; tabBar.AutoSize = false; tabBar.Height = 28;
            tabBar.Padding = new Padding(6, 2, 6, 2); tabBar.ShowItemToolTips = true; tabBar.Visible = false;
            ToolStripButton addTab = new ToolStripButton("+");
            addTab.ToolTipText = "파일을 새 탭으로 열기 (Ctrl+O)"; addTab.Click += delegate { OpenDialog(); }; tabBar.Items.Add(addTab);
            search.GripStyle = ToolStripGripStyle.Hidden; search.Padding = new Padding(14, 4, 10, 4); search.Visible = false;
            search.Items.Add(new ToolStripLabel("찾을 내용")); query.AutoSize = false; query.Width = 240; search.Items.Add(query);
            search.Items.Add(new ToolStripButton("다음", null, delegate { FindNext(); })); search.Items.Add(new ToolStripButton("닫기", null, delegate { search.Visible = false; browser.Focus(); }));
            query.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { FindNext(); e.SuppressKeyPress = true; } if (e.KeyCode == Keys.Escape) { search.Visible = false; browser.Focus(); e.SuppressKeyPress = true; } };
            status.Spring = true; status.TextAlign = ContentAlignment.MiddleLeft; statusBar.Items.Add(status); statusBar.SizingGrip = false;
            browser.Dock = DockStyle.Fill; browser.ScriptErrorsSuppressed = true; browser.AllowWebBrowserDrop = false; browser.IsWebBrowserContextMenuEnabled = false; browser.WebBrowserShortcutsEnabled = true;
            bridge = new DocumentBridge(this); browser.ObjectForScripting = bridge;
            documentMenu.Name = "documentMenu"; documentMenu.Font = Font; documentMenu.ShowImageMargin = false;
            copySelectionItem.ShortcutKeyDisplayString = "Ctrl+C"; copySelectionItem.Click += delegate { documentMenu.Close(); if (!String.IsNullOrEmpty(contextSelection)) bridge.Copy(contextSelection); };
            ToolStripMenuItem selectAll = new ToolStripMenuItem("전체 선택"); selectAll.ShortcutKeyDisplayString = "Ctrl+A"; selectAll.Click += delegate { documentMenu.Close(); BeginInvoke((Action)SelectAllText); };
            documentMenu.Items.AddRange(new ToolStripItem[] { copySelectionItem, selectAll });
            browser.Navigating += Navigate; browser.NewWindow += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = true; };
            browser.DocumentCompleted += delegate
            {
                if (!IsCurrentDocument()) return;
                if (scriptWindow == null) { scriptWindow = browser.Document.Window; scriptWindow.Error += DocumentScriptError; }
                ApplyView(); ApplyFragment();
            };
            Controls.Add(browser); Controls.Add(tabBar); Controls.Add(search); Controls.Add(tools); Controls.Add(statusBar); tabBar.Dock = search.Dock = tools.Dock = DockStyle.Top; statusBar.Dock = DockStyle.Bottom;
            reloadTimer.Interval = 400;
            reloadTimer.Tick += delegate
            {
                DocumentTab document = active;
                if (Interlocked.Exchange(ref document.PendingReload, 0) != 0)
                {
                    if (!LoadFile(path, true) && document.Retries++ < 4) Interlocked.Exchange(ref document.PendingReload, 1);
                    else document.Retries = 0;
                }
            }; reloadTimer.Start();
            ApplyTheme();
            RenderActive(); Notice("파일을 열어 주세요.");
            Shown += delegate
            {
                Action<string> drop = delegate(string file) { BeginInvoke((Action)delegate { LoadFile(file, false); }); };
                dropTargets.Add(new NativeDrop(Handle, drop)); dropTargets.Add(new NativeDrop(browser.Handle, drop));
                if (!String.IsNullOrWhiteSpace(initial)) LoadFile(initial, false);
            };
        }
        string EmptyHtml()
        {
            return "<!doctype html><html lang=\"ko\"><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><style>" + Markdown.Resource("document.css") + "</style></head><body><main class=\"empty\"><div class=\"paper\">MD</div><h1>마크다운 파일을 여기로 끌어 놓으세요</h1><p>열기 버튼 또는 Ctrl+O로 파일을 선택할 수도 있습니다.</p></main><script>window.mdviewNative=true;" + Markdown.Resource("document.js") + "</script></body></html>";
        }
        void AddButton(string text, string glyph, EventHandler click, string tip)
        {
            ToolStripButton b = new ToolStripButton(text, glyph == null ? null : Glyph(glyph, false), click); b.Padding = new Padding(5, 3, 5, 3); b.ToolTipText = tip; if (glyph != null) b.Tag = glyph; tools.Items.Add(b);
        }
        internal void Notice(string message) { status.Text = message; status.ToolTipText = message; Trace.WriteLine(message); }
        void DocumentScriptError(object sender, HtmlElementErrorEventArgs e)
        {
            e.Handled = true; ReportDocumentError(e.Description, e.LineNumber);
        }
        internal void ReportDocumentError(string message, int line)
        {
            message = message ?? "알 수 없는 스크립트 오류"; if (message.Length > 500) message = message.Substring(0, 500);
            Notice("문서 작업 오류: " + message); Trace.WriteLine("문서 스크립트 오류, 줄=" + line + ", 내용=" + message);
        }
        string SelectedText()
        {
            try { return IsCurrentDocument() ? Convert.ToString(browser.Document.InvokeScript("getSelectionText")) : ""; }
            catch (Exception error) { Notice("선택 영역 확인 실패: " + error.Message); return ""; }
        }
        internal bool CopySelection()
        {
            string selection = SelectedText();
            if (String.IsNullOrEmpty(selection)) { Notice("복사할 내용을 선택해 주세요."); return false; }
            return bridge.Copy(selection);
        }
        internal void SelectAllText()
        {
            if (!IsCurrentDocument()) return;
            try { browser.Focus(); browser.Document.ExecCommand("SelectAll", false, null); }
            catch (Exception error) { Notice("전체 선택 실패: " + error.Message); }
        }
        internal void OpenContextMenu(string selection, int screenX, int screenY)
        {
            if (contextMenuQueued || IsDisposed || Disposing) return;
            if (selection == null || selection.Length > Markdown.MaxFileBytes) selection = "";
            contextSelection = selection; copySelectionItem.Enabled = selection.Length > 0;
            contextMenuQueued = true; string token = active.RenderToken; Point location = new Point(screenX, screenY);
            BeginInvoke((Action)delegate
            {
                contextMenuQueued = false;
                if (!IsDisposed && !Disposing && active.RenderToken == token) documentMenu.Show(location);
            });
        }
        void ShowAbout()
        {
            using (Form dialog = new Form())
            using (Font heading = new Font(Font.FontFamily, 18F, FontStyle.Bold))
            {
                dialog.Name = "aboutDialog"; dialog.Text = "MdView 정보"; dialog.Icon = Icon;
                dialog.ClientSize = new Size(420, 290); dialog.Font = Font; dialog.AutoScaleMode = AutoScaleMode.Dpi;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog; dialog.MaximizeBox = dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false; dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.BackColor = dark ? Color.FromArgb(29, 37, 50) : Color.FromArgb(248, 250, 252);
                dialog.ForeColor = dark ? Color.FromArgb(225, 234, 247) : Color.FromArgb(35, 55, 82);
                using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("app.ico"))
                using (Icon logo = new Icon(stream, 64, 64))
                using (Bitmap image = logo.ToBitmap())
                {
                    PictureBox mark = new PictureBox(); mark.Image = image; mark.Bounds = new Rectangle(26, 25, 64, 64); mark.SizeMode = PictureBoxSizeMode.Zoom;
                    Label title = new Label(); title.Text = "MdView"; title.Font = heading; title.Bounds = new Rectangle(106, 26, 270, 36);
                    Label version = new Label(); version.Text = "버전 " + Program.Version; version.Bounds = new Rectangle(109, 65, 260, 24);
                    Label description = new Label(); description.Text = "설치 없이 사용하는 마크다운 문서 보기\n\nCtrl+O 열기, Ctrl+F 찾기\nCtrl+휠 / Ctrl +/- 글자 크기, F5 새로고침"; description.Bounds = new Rectangle(30, 110, 360, 106);
                    Label credit = new Label(); credit.Text = "by " + Program.Author; credit.AutoSize = true; credit.Location = new Point(30, 246);
                    credit.ForeColor = dark ? Color.FromArgb(167, 182, 202) : Color.FromArgb(100, 116, 139);
                    Button close = new Button(); close.Text = "닫기"; close.DialogResult = DialogResult.OK; close.Bounds = new Rectangle(306, 236, 84, 32);
                    close.FlatStyle = FlatStyle.Flat; close.BackColor = dialog.BackColor; close.ForeColor = dialog.ForeColor;
                    close.FlatAppearance.BorderSize = 0; close.BackColor = dark ? Color.FromArgb(43, 56, 75) : Color.FromArgb(229, 236, 244); dialog.AcceptButton = close; dialog.CancelButton = close;
                    dialog.Controls.AddRange(new Control[] { mark, title, version, description, credit, close }); dialog.ShowDialog(this);
                }
            }
        }
        void OpenDialog()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Filter = "마크다운 파일 (*.md;*.markdown)|*.md;*.markdown|모든 파일 (*.*)|*.*"; dialog.Multiselect = true;
                if (path != null) dialog.InitialDirectory = Path.GetDirectoryName(path);
                if (dialog.ShowDialog(this) == DialogResult.OK) foreach (string file in dialog.FileNames) LoadFile(file, false);
            }
        }
        internal static string ReadDocument(string file)
        {
            using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > Markdown.MaxFileBytes) throw new InvalidDataException("문서 크기는 8MB까지 지원합니다.");
                using (MemoryStream snapshot = new MemoryStream())
                {
                    byte[] buffer = new byte[8192]; int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) { if (snapshot.Length + read > Markdown.MaxFileBytes) throw new InvalidDataException("문서 크기는 8MB까지 지원합니다."); snapshot.Write(buffer, 0, read); }
                    snapshot.Position = 0;
                    using (StreamReader reader = new StreamReader(snapshot, new UTF8Encoding(false, true), true)) return reader.ReadToEnd();
                }
            }
        }
        internal bool LoadFile(string file, bool preserve)
        {
            if (String.IsNullOrEmpty(file)) return true;
            try
            {
                file = Path.GetFullPath(file);
                if (new Uri(file).IsUnc) throw new InvalidDataException("휴대용 보기를 위해 로컬 파일만 열 수 있습니다.");
                string extension = Path.GetExtension(file); if (!String.Equals(extension, ".md", StringComparison.OrdinalIgnoreCase) && !String.Equals(extension, ".markdown", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("마크다운 파일을 선택해 주세요.");
                if (!preserve)
                {
                    DocumentTab existing = documents.Find(delegate(DocumentTab document) { return String.Equals(document.Path, file, StringComparison.OrdinalIgnoreCase); });
                    if (existing != null) { SelectDocument(existing); return true; }
                    if (documents.Count >= 32) throw new InvalidDataException("문서는 한 창에서 최대 32개까지 열 수 있습니다.");
                }
                else if (!String.Equals(path, file, StringComparison.OrdinalIgnoreCase)) return LoadFile(file, false);
                string next = ReadDocument(file), watchWarning = null;
                CaptureScroll();
                if (!preserve)
                {
                    SaveSearch(); DocumentTab document = new DocumentTab(); document.Path = file; document.Source = next;
                    document.Button = new DocumentTabButton(Path.GetFileName(file), delegate { SelectDocument(document); }, delegate { CloseDocument(document); });
                    document.Button.ToolTipText = file; documents.Add(document); tabBar.Items.Insert(tabBar.Items.Count - 1, document.Button);
                    active = document; RestoreSearch();
                    try { Watch(document); }
                    catch (Exception error)
                    {
                        if (document.Watcher != null) { document.Watcher.Dispose(); document.Watcher = null; }
                        watchWarning = "파일 감시를 시작하지 못했습니다. F5로 다시 읽어 주세요: " + error.Message;
                        Trace.WriteLine(file + ": " + watchWarning);
                    }
                }
                else active.Source = next;
                RenderActive(); if (watchWarning != null) Notice(watchWarning); return true;
            }
            catch (Exception e) { Notice("파일 읽기 실패: " + file + ", " + e.Message); return false; }
        }
        void Watch(DocumentTab document)
        {
            string file = document.Path;
            FileSystemWatcher watcher = new FileSystemWatcher(Path.GetDirectoryName(file), "*"); document.Watcher = watcher;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
            FileSystemEventHandler change = delegate(object sender, FileSystemEventArgs e) { if (String.Equals(e.FullPath, file, StringComparison.OrdinalIgnoreCase)) Interlocked.Exchange(ref document.PendingReload, 1); };
            watcher.Changed += change; watcher.Created += change; watcher.Deleted += change;
            watcher.Renamed += delegate(object sender, RenamedEventArgs e) { if (String.Equals(e.FullPath, file, StringComparison.OrdinalIgnoreCase) || String.Equals(e.OldFullPath, file, StringComparison.OrdinalIgnoreCase)) Interlocked.Exchange(ref document.PendingReload, 1); };
            watcher.Error += delegate(object sender, ErrorEventArgs e) { Trace.WriteLine("파일 감시 오류: " + file + ", " + e.GetException().Message); Interlocked.Exchange(ref document.PendingReload, 1); };
            watcher.EnableRaisingEvents = true;
        }
        void SaveSearch() { active.Query = query.Text; active.FindVisible = search.Visible; }
        void RestoreSearch() { query.Text = active.Query; search.Visible = active.FindVisible; }
        void SelectDocument(DocumentTab document)
        {
            if (!documents.Contains(document)) return;
            if (active == document) { browser.Focus(); return; }
            CaptureScroll(); SaveSearch(); active = document; RestoreSearch();
            RenderActive(); browser.Focus();
        }
        internal void SwitchTab(int direction)
        {
            if (documents.Count < 2) return;
            int index = documents.IndexOf(active); SelectDocument(documents[(index + direction + documents.Count) % documents.Count]);
        }
        internal void CloseCurrentTab() { CloseDocument(active); }
        void CloseDocument(DocumentTab document)
        {
            int index = documents.IndexOf(document); if (index < 0) return;
            if (document.Watcher != null) document.Watcher.Dispose();
            documents.RemoveAt(index); tabBar.Items.Remove(document.Button); document.Button.Dispose();
            if (active != document) return;
            active = documents.Count == 0 ? new DocumentTab() : documents[Math.Min(index, documents.Count - 1)];
            RestoreSearch(); RenderActive(); browser.Focus();
        }
        void RenderActive()
        {
            documentMenu.Close(); contextSelection = null;
            if (scriptWindow != null) { scriptWindow.Error -= DocumentScriptError; scriptWindow = null; }
            string html;
            if (path == null) { html = EmptyHtml(); Text = "MdView " + Program.Version; Notice("파일을 열어 주세요."); }
            else
            {
                Markdown renderer = new Markdown(Path.GetDirectoryName(path)); html = renderer.Html(source, Path.GetFileName(path), true, dark, zoom);
                Text = Path.GetFileName(path) + " | MdView " + Program.Version; Notice(renderer.Warnings.Count > 0 ? renderer.Warnings[0] : path);
            }
            foreach (DocumentTab document in documents) document.Button.Checked = document == active;
            tabBar.Visible = documents.Count > 0; zoomText.Text = zoom + "%";
            active.RenderToken = Guid.NewGuid().ToString("N");
            browser.DocumentText = html.Replace("<body", "<body data-mdview-render=\"" + active.RenderToken + "\"");
        }
        bool IsCurrentDocument()
        {
            return browser.ReadyState == WebBrowserReadyState.Complete && browser.Document != null && browser.Document.Body != null
                && browser.Document.Body.GetAttribute("data-mdview-render") == active.RenderToken;
        }
        void ApplyFragment()
        {
            if (String.IsNullOrEmpty(pendingFragment) || !IsCurrentDocument()) return;
            HtmlElement target = browser.Document.GetElementById(pendingFragment); if (target != null) target.ScrollIntoView(true); pendingFragment = null;
        }
        void CaptureScroll()
        {
            if (!IsCurrentDocument()) return;
            try { object value = browser.Document.InvokeScript("getScroll"); string[] parts = Convert.ToString(value).Split(','); if (parts.Length == 2) { Int32.TryParse(parts[0], out active.ScrollX); Int32.TryParse(parts[1], out active.ScrollY); } }
            catch (Exception e) { Trace.WriteLine("스크롤 조회 실패: " + e.Message); }
        }
        void ApplyView()
        {
            try { if (IsCurrentDocument()) browser.Document.InvokeScript("setView", new object[] { dark, zoom, scrollX, scrollY }); }
            catch (Exception e) { Notice("화면 설정 실패: " + e.Message); }
        }
        void ChangeZoom(int step) { CaptureScroll(); zoom = Math.Max(60, Math.Min(200, zoom + step)); zoomText.Text = zoom + "%"; ApplyView(); }
        void ShowFind() { search.Visible = true; query.Focus(); query.SelectAll(); }
        void FindNext()
        {
            try { bool found = Convert.ToBoolean(browser.Document.InvokeScript("findText", new object[] { query.Text })); Notice(found ? "찾음: " + query.Text : "찾는 내용이 없습니다: " + query.Text); }
            catch (Exception e) { Notice("찾기 실패: " + e.Message); }
        }
        internal void Shortcut(string action)
        {
            // COM 콜백 중 DocumentText를 바꾸지 않도록 UI 큐에 전달한다.
            if (IsDisposed) return;
            BeginInvoke((Action)delegate
            {
                if (action == "open") OpenDialog(); else if (action == "find") ShowFind(); else if (action == "reload") LoadFile(path, true);
                else if (action == "zoomIn") ChangeZoom(10); else if (action == "zoomOut") ChangeZoom(-10); else if (action == "zoomReset") ChangeZoom(100 - zoom);
                else if (action == "tabNext") SwitchTab(1); else if (action == "tabPrevious") SwitchTab(-1); else if (action == "tabClose") CloseCurrentTab();
            });
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            Keys withoutShift = key & ~Keys.Shift;
            if (key == (Keys.Control | Keys.O)) { OpenDialog(); return true; }
            if (key == (Keys.Control | Keys.F)) { ShowFind(); return true; }
            if (browser.ContainsFocus && (key == (Keys.Control | Keys.C) || key == (Keys.Control | Keys.Insert))) { CopySelection(); return true; }
            if (browser.ContainsFocus && key == (Keys.Control | Keys.A)) { SelectAllText(); return true; }
            if (key == (Keys.Control | Keys.Tab) || key == (Keys.Control | Keys.PageDown)) { SwitchTab(1); return true; }
            if (key == (Keys.Control | Keys.Shift | Keys.Tab) || key == (Keys.Control | Keys.PageUp)) { SwitchTab(-1); return true; }
            if (key == (Keys.Control | Keys.W) || key == (Keys.Control | Keys.F4)) { CloseCurrentTab(); return true; }
            if (key == Keys.F5) { LoadFile(path, true); return true; }
            if (withoutShift == (Keys.Control | Keys.Oemplus) || key == (Keys.Control | Keys.Add)) { ChangeZoom(10); return true; }
            if (withoutShift == (Keys.Control | Keys.OemMinus) || key == (Keys.Control | Keys.Subtract)) { ChangeZoom(-10); return true; }
            if (key == (Keys.Control | Keys.D0) || key == (Keys.Control | Keys.NumPad0)) { ChangeZoom(100 - zoom); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
        void Navigate(object sender, WebBrowserNavigatingEventArgs e)
        {
            if (e.Url == null) { e.Cancel = true; return; }
            if (e.Url.Scheme == "about" && (e.Url.AbsolutePath == "blank" || e.Url.AbsolutePath == "blank/")) return;
            e.Cancel = true;
            OpenLink(e.Url.AbsoluteUri);
        }
        internal void OpenLink(string href)
        {
            try
            {
                Uri url; if (!Uri.TryCreate(href, UriKind.Absolute, out url)) { Notice("지원하지 않는 링크입니다."); return; }
                if (url.IsFile && !url.IsUnc)
                {
                    string local = url.LocalPath, fragment = Uri.UnescapeDataString(url.Fragment.TrimStart('#'));
                    BeginInvoke((Action)delegate { if (LoadFile(local, false)) { pendingFragment = fragment; ApplyFragment(); } });
                }
                else if (url.Scheme == "http" || url.Scheme == "https" || url.Scheme == "mailto") BeginInvoke((Action)delegate { try { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); } catch (Exception e) { Notice("기본 브라우저 열기 실패: " + e.Message); } });
                else Notice("지원하지 않는 링크입니다.");
            }
            catch (Exception error) { Notice("링크 열기 실패: " + error.Message); }
        }
        void Export(bool temporary)
        {
            if (path == null) { Notice("먼저 마크다운 파일을 열어 주세요."); return; }
            try
            {
                string target;
                if (temporary) { string folder = Path.Combine(Path.GetTempPath(), "MdView", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder); target = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + ".html"); }
                else
                {
                    using (SaveFileDialog dialog = new SaveFileDialog()) { dialog.Filter = "HTML 문서 (*.html)|*.html"; dialog.InitialDirectory = Path.GetDirectoryName(path); dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".html"; dialog.OverwritePrompt = true; if (dialog.ShowDialog(this) != DialogResult.OK) return; target = dialog.FileName; }
                }
                Markdown renderer = new Markdown(Path.GetDirectoryName(path));
                File.WriteAllText(target, renderer.Html(source, Path.GetFileName(path), false, dark, zoom), new UTF8Encoding(false));
                Notice("HTML 저장: " + target + (renderer.Warnings.Count == 0 ? "" : ", 일부 그림을 포함하지 못했습니다."));
                if (temporary) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception e) { Notice("HTML 저장 실패: " + e.Message); }
        }
        void Association(bool register)
        {
            try
            {
                if (register) Associations.Register(); else Associations.Unregister();
                string note = register ? "현재 사용자에 등록했습니다. 기존 기본 앱이 유지되면 Windows의 연결 프로그램에서 MdView를 선택해 주세요." : "MdView 등록을 해제했습니다.";
                if (register && new DriveInfo(Path.GetPathRoot(Application.ExecutablePath)).DriveType == DriveType.Removable) note += "\nUSB를 빼면 등록이 동작하지 않습니다.";
                Notice(note.Replace('\n', ' ')); AppDialog.Show(this, dark, "연결 프로그램", note);
            }
            catch (Exception e) { Notice("연결 프로그램 설정 실패: " + e.Message); AppDialog.Show(this, dark, "연결 프로그램 설정 실패", "연결 프로그램 설정을 변경하지 못했습니다.", e.Message); }
        }
        async System.Threading.Tasks.Task CheckUpdate()
        {
            if (updating) return; updating = true; menu.Enabled = false; bool downloading = false; Notice("업데이트를 확인하고 있습니다.");
            try
            {
                UpdateRelease release = await System.Threading.Tasks.Task.Run(() => Updater.Check(closing.Token), closing.Token);
                if (closing.IsCancellationRequested) return;
                if (release == null) { Notice("현재 최신 버전입니다: " + Program.Version); AppDialog.Show(this, dark, "최신 버전입니다", "MdView " + Program.Version + "을 사용하고 있습니다."); return; }
                if (AppDialog.Show(this, dark, "새 버전 " + release.Version, "다운로드 후 MdView를 종료하고 교체합니다.\n열린 탭 목록은 저장되지 않습니다.", release.Notes, true, "업데이트") != DialogResult.OK) { Notice("업데이트를 취소했습니다."); return; }
                downloading = true;
                Notice("새 버전을 다운로드하고 검증하고 있습니다.");
                string downloaded = await System.Threading.Tasks.Task.Run(() => Updater.Download(release, closing.Token), closing.Token);
                if (closing.IsCancellationRequested) return;
                Updater.StartWorker(downloaded, release.Hash); Close();
            }
            catch (OperationCanceledException) { if (!IsDisposed) Notice("업데이트를 취소했습니다."); }
            catch (Exception e) { if (!IsDisposed) ShowUpdateFailure(e, downloading); }
            finally { updating = false; if (!IsDisposed) menu.Enabled = true; }
        }
        internal void ShowUpdateFailure(Exception error, bool downloading)
        {
            string message = Updater.FailureMessage(error, downloading); Trace.WriteLine("업데이트 실패: " + error);
            Notice(message.Replace('\n', ' '));
            AppDialog.Show(this, dark, "업데이트 확인", message + "\n\n현재 앱과 열린 문서는 계속 사용할 수 있습니다.", error.ToString());
        }
        void ApplyTheme()
        {
            Color back = dark ? Color.FromArgb(29, 37, 50) : Color.FromArgb(248, 250, 252), fore = dark ? Color.FromArgb(225, 234, 247) : Color.FromArgb(35, 55, 82);
            BackColor = back; tabBar.BackColor = tools.BackColor = search.BackColor = statusBar.BackColor = back; tabBar.ForeColor = tools.ForeColor = search.ForeColor = statusBar.ForeColor = fore;
            tabBar.Renderer = tools.Renderer = search.Renderer = statusBar.Renderer = new ThemeRenderer(dark);
            menu.DropDown.BackColor = back; menu.DropDown.ForeColor = fore; menu.DropDown.Renderer = tools.Renderer;
            foreach (ToolStripItem item in menu.DropDownItems) { item.BackColor = back; item.ForeColor = fore; }
            documentMenu.BackColor = back; documentMenu.ForeColor = fore; documentMenu.Renderer = tools.Renderer;
            foreach (ToolStripItem item in documentMenu.Items) { item.BackColor = back; item.ForeColor = fore; }
            themeButton.Text = dark ? "밝은 화면" : "어두운 화면"; Image old = themeButton.Image; themeButton.Image = Glyph(dark ? "sun" : "moon", dark); if (old != null) old.Dispose();
            foreach (ToolStripItem item in tools.Items) if (item.Tag is string) { old = item.Image; item.Image = Glyph((string)item.Tag, dark); if (old != null) old.Dispose(); }
            query.BackColor = dark ? Color.FromArgb(38, 49, 65) : Color.White; query.ForeColor = fore;
            if (IsHandleCreated) { try { int value = dark ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref value, sizeof(int)); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { } }
            if (browser.Document != null) CaptureScroll();
        }
        static Bitmap Glyph(string name, bool dark)
        {
            Bitmap image = new Bitmap(20, 20); using (Graphics g = Graphics.FromImage(image)) using (Pen p = new Pen(dark ? Color.FromArgb(192, 214, 244) : Color.FromArgb(43, 66, 99), 1.7F))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (name == "open") { g.DrawLines(p, new Point[] { new Point(2, 16), new Point(2, 5), new Point(8, 5), new Point(10, 7), new Point(17, 7), new Point(17, 16), new Point(2, 16) }); g.DrawLine(p, 3, 10, 16, 10); }
                else if (name == "save") { g.DrawLine(p, 10, 2, 10, 13); g.DrawLines(p, new Point[] { new Point(6, 9), new Point(10, 13), new Point(14, 9) }); g.DrawLines(p, new Point[] { new Point(3, 13), new Point(3, 17), new Point(17, 17), new Point(17, 13) }); }
                else if (name == "browser") { g.DrawEllipse(p, 2, 2, 16, 16); g.DrawEllipse(p, 6, 2, 8, 16); g.DrawLine(p, 2, 10, 18, 10); }
                else if (name == "find") { g.DrawEllipse(p, 3, 2, 10, 10); g.DrawLine(p, 12, 11, 18, 17); }
                else if (name == "pin" || name == "pinActive")
                {
                    Point[] pin = new Point[] { new Point(6, 3), new Point(14, 3), new Point(13, 8), new Point(16, 12), new Point(4, 12), new Point(7, 8) };
                    if (name == "pinActive") using (Brush brush = new SolidBrush(p.Color)) g.FillPolygon(brush, pin);
                    else g.DrawPolygon(p, pin);
                    g.DrawLine(p, 10, 12, 10, 18);
                }
                else if (name == "moon") { g.DrawArc(p, 3, 2, 14, 15, 45, 280); g.DrawArc(p, 8, 0, 11, 13, 65, 180); }
                else { g.DrawEllipse(p, 6, 6, 8, 8); for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(p, (float)(10 + 6 * Math.Cos(a)), (float)(10 + 6 * Math.Sin(a)), (float)(10 + 9 * Math.Cos(a)), (float)(10 + 9 * Math.Sin(a))); } }
            } return image;
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            closing.Cancel(); reloadTimer.Stop(); foreach (DocumentTab document in documents) if (document.Watcher != null) document.Watcher.Dispose(); foreach (NativeDrop target in dropTargets) target.Dispose(); browser.ObjectForScripting = null; base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (scriptWindow != null) { scriptWindow.Error -= DocumentScriptError; scriptWindow = null; }
                documentMenu.Dispose(); reloadTimer.Dispose(); closing.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    internal sealed class ThemeRenderer : ToolStripProfessionalRenderer
    {
        readonly bool dark;
        internal ThemeRenderer(bool dark) : base(new ThemeColors(dark)) { this.dark = dark; RoundedEdges = false; }
        Color Foreground { get { return dark ? Color.FromArgb(225, 234, 247) : Color.FromArgb(35, 55, 82); } }
        Color Hover { get { return dark ? Color.FromArgb(52, 67, 88) : Color.FromArgb(227, 235, 245); } }
        Color Pressed { get { return dark ? Color.FromArgb(65, 84, 110) : Color.FromArgb(211, 225, 242); } }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Foreground : (dark ? Color.FromArgb(151, 165, 184) : Color.FromArgb(109, 119, 134));
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Foreground; base.OnRenderArrow(e); }
        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && !e.Item.Pressed) { base.OnRenderDropDownButtonBackground(e); return; }
            using (Brush brush = new SolidBrush(e.Item.Pressed ? Pressed : Hover)) e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
        }
    }
    internal sealed class ThemeColors : ProfessionalColorTable
    {
        readonly bool dark; internal ThemeColors(bool dark) { this.dark = dark; UseSystemColors = false; }
        Color Background { get { return dark ? Color.FromArgb(29, 37, 50) : Color.FromArgb(248, 250, 252); } }
        Color Hover { get { return dark ? Color.FromArgb(52, 67, 88) : Color.FromArgb(227, 235, 245); } }
        Color Pressed { get { return dark ? Color.FromArgb(65, 84, 110) : Color.FromArgb(211, 225, 242); } }
        public override Color ToolStripGradientBegin { get { return Background; } } public override Color ToolStripGradientMiddle { get { return Background; } } public override Color ToolStripGradientEnd { get { return Background; } }
        public override Color ImageMarginGradientBegin { get { return Background; } } public override Color ImageMarginGradientMiddle { get { return Background; } } public override Color ImageMarginGradientEnd { get { return Background; } }
        public override Color ToolStripDropDownBackground { get { return Background; } } public override Color ButtonSelectedGradientBegin { get { return Hover; } } public override Color ButtonSelectedGradientMiddle { get { return Hover; } } public override Color ButtonSelectedGradientEnd { get { return Hover; } }
        public override Color MenuItemSelected { get { return Hover; } } public override Color MenuItemSelectedGradientBegin { get { return Hover; } } public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Pressed; } } public override Color MenuItemPressedGradientMiddle { get { return Pressed; } } public override Color MenuItemPressedGradientEnd { get { return Pressed; } }
        public override Color ButtonPressedGradientBegin { get { return Pressed; } } public override Color ButtonPressedGradientMiddle { get { return Pressed; } } public override Color ButtonPressedGradientEnd { get { return Pressed; } }
        public override Color ButtonCheckedGradientBegin { get { return Pressed; } } public override Color ButtonCheckedGradientMiddle { get { return Pressed; } } public override Color ButtonCheckedGradientEnd { get { return Pressed; } }
        public override Color ButtonCheckedHighlight { get { return Pressed; } } public override Color ButtonCheckedHighlightBorder { get { return Hover; } }
        public override Color ButtonSelectedBorder { get { return Hover; } } public override Color ButtonPressedBorder { get { return Hover; } }
        public override Color MenuBorder { get { return Hover; } } public override Color MenuItemBorder { get { return Hover; } }
        public override Color SeparatorDark { get { return Hover; } } public override Color SeparatorLight { get { return Background; } }
        public override Color ToolStripBorder { get { return Background; } }
    }
}
