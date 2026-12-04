using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MdView
{
    // 실제 앱의 문서 엔진과 메시지 루프를 사용하는 기능 시험이다.
    internal static class Integration
    {
        static int count;
        static readonly string Executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MdView.exe");
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr handle, IntPtr dc, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
        static void Drop(IntPtr window, params string[] paths)
        {
            byte[] file = Encoding.Unicode.GetBytes(String.Join("\0", paths) + "\0\0"); IntPtr handle = GlobalAlloc(0x42, new UIntPtr((uint)(20 + file.Length))); IntPtr memory = GlobalLock(handle);
            Marshal.WriteInt32(memory, 0, 20); Marshal.WriteInt32(memory, 16, 1); Marshal.Copy(file, 0, IntPtr.Add(memory, 20), file.Length); GlobalUnlock(handle);
            SendMessage(window, 0x233, handle, IntPtr.Zero);
        }
        static void Check(bool ok, string name) { count++; if (!ok) throw new Exception(name); Console.WriteLine("성공: " + name); }
        static void Pump(int milliseconds)
        {
            Stopwatch watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
        }
        static void Wait(Viewer viewer, string text)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 10000)
            {
                Application.DoEvents();
                if (viewer.DocumentReady && viewer.DocumentBrowser.Document.Body.InnerText.Contains(text)) { Pump(200); return; }
                System.Threading.Thread.Sleep(25);
            }
            throw new Exception("현재 탭 표시 시간 초과: " + text);
        }
        static void WaitBrowser(WebBrowser browser, string text)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 10000) { Application.DoEvents(); if (browser.ReadyState == WebBrowserReadyState.Complete && browser.Document != null && browser.Document.Body != null && browser.Document.Body.InnerText.Contains(text)) { Pump(200); return; } System.Threading.Thread.Sleep(25); }
            throw new Exception("문서 표시 시간 초과: " + text);
        }
        static void Capture(Form viewer, string target)
        {
            viewer.Activate(); viewer.BringToFront(); Pump(250);
            using (Bitmap bitmap = new Bitmap(viewer.Width, viewer.Height))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc(); bool ok;
                try { ok = PrintWindow(viewer.Handle, dc, 2); if (!ok) ok = PrintWindow(viewer.Handle, dc, 0); }
                finally { graphics.ReleaseHdc(dc); }
                if (!ok) throw new Exception("창 캡처 실패"); bitmap.Save(target, ImageFormat.Png);
            }
        }
        static ToolStripButton Button(Viewer viewer, string text)
        {
            return viewer.Controls.OfType<ToolStrip>().SelectMany(x => x.Items.OfType<ToolStripButton>()).First(x => x.Text == text);
        }
        static void Appearance(Viewer viewer, bool dark)
        {
            string suffix = dark ? "dark" : "light";
            ToolStripDropDownButton menu = viewer.Controls.OfType<ToolStrip>().SelectMany(x => x.Items.OfType<ToolStripDropDownButton>()).Single();
            menu.ShowDropDown(); menu.DropDownItems[0].Select(); Pump(100);
            Check(menu.Pressed && (!dark || menu.DropDown.BackColor.GetBrightness() < .3F), "메뉴 눌림 상태와 " + suffix + " 배경");
            foreach (ToolStripItem item in menu.DropDownItems)
                if (!(item is ToolStripSeparator)) Check(dark ? item.ForeColor.GetBrightness() > .7F : item.ForeColor.GetBrightness() < .4F, "메뉴 글자 대비 " + suffix + ": " + item.Text);
            using (Bitmap popup = new Bitmap(menu.DropDown.Width, menu.DropDown.Height))
            {
                menu.DropDown.DrawToBitmap(popup, new Rectangle(Point.Empty, popup.Size));
                popup.Save("docs/mdview-menu-" + suffix + ".png", ImageFormat.Png);
            }
            using (Bitmap toolbar = new Bitmap(menu.Owner.Width, menu.Owner.Height))
            {
                menu.Owner.DrawToBitmap(toolbar, new Rectangle(Point.Empty, toolbar.Size));
                toolbar.Save("docs/mdview-toolbar-" + suffix + ".png", ImageFormat.Png);
                if (dark) Check(toolbar.GetPixel(menu.Bounds.Left + 3, menu.Bounds.Top + 3).GetBrightness() < .5F, "다크모드에서 눌린 메뉴의 흰 배경 회귀 방지");
            }
            menu.HideDropDown();
            using (System.Windows.Forms.Timer capture = new System.Windows.Forms.Timer())
            {
                Exception failure = null; capture.Interval = 150;
                capture.Tick += delegate
                {
                    capture.Stop(); Form dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.Name == "aboutDialog");
                    try
                    {
                        Check(dialog != null, "정보 창 열기 " + suffix);
                        if (dialog != null)
                        {
                            Check(dialog.Controls.OfType<Label>().Any(x => x.Text == "by kangjoonhyuk"), "정보 창의 작은 제작자 표기");
                            Capture(dialog, "docs/mdview-about-" + suffix + ".png");
                        }
                    }
                    catch (Exception e) { failure = e; }
                    finally { if (dialog != null) dialog.Close(); }
                };
                capture.Start(); menu.DropDownItems.Cast<ToolStripItem>().Single(x => x.Text == "정보").PerformClick();
                if (failure != null) throw failure;
            }
            ErrorDialog(viewer, dark);
            SelectionCopyTests(viewer, dark);
        }
        static void SelectionCopyTests(Viewer viewer, bool dark)
        {
            WebBrowser browser = viewer.DocumentBrowser; string saved = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            string clear = "var cleared=document.createRange();cleared.selectNodeContents(document.body);cleared.collapse(true);var selection=window.getSelection();selection.removeAllRanges();selection.addRange(cleared);";
            string select = "var r=document.createRange();var text=document.getElementsByTagName('h1')[0].firstChild;r.setStart(text,3);r.setEnd(text,5);var selected=window.getSelection();selected.removeAllRanges();selected.addRange(r);window.getSelectionText();";
            try
            {
                viewer.Activate(); browser.Focus(); Pump(80);
                Check(browser.WebBrowserShortcutsEnabled, "문서 복사 단축키 활성화");
                Check(Convert.ToString(browser.Document.InvokeScript("eval", new object[] { select })) == "반영", "한글 부분 선택");
                browser.Document.InvokeScript("eval", new object[] { "document.onkeydown({ctrlKey:true,keyCode:67,returnValue:true})" });
                Pump(80);
                string notice = viewer.Controls.OfType<StatusStrip>().Single().Items[0].Text;
                Check(Clipboard.ContainsText() && Clipboard.GetText() == "반영", "Ctrl+C 선택 영역 실제 클립보드 복사 (" + notice + ")");
                Check(viewer.CopySelection() && Clipboard.GetText() == "반영", "C# 선택 복사 경로와 선택 유지");
                browser.Document.InvokeScript("eval", new object[] { "document.oncontextmenu({screenX:0,screenY:0,returnValue:true})" }); Pump(80);
                ContextMenuStrip menu = viewer.DocumentMenu;
                Check(menu.Visible && menu.Items.Count == 2 && menu.Items[0].Enabled, "문서 우클릭의 복사/전체 선택 메뉴");
                using (Bitmap image = new Bitmap(menu.Width, menu.Height)) { menu.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save("docs/mdview-copy-menu-" + (dark ? "dark" : "light") + ".png", ImageFormat.Png); }
                menu.Items[0].PerformClick(); menu.Close();
                Check(Clipboard.GetText() == "반영", "메뉴로 포커스가 이동해도 선택 영역 복사");
                Pump(80);
                Clipboard.SetText("mdview-empty-selection-fixture");
                browser.Document.InvokeScript("eval", new object[] { clear });
                Check(Convert.ToString(browser.Document.InvokeScript("getSelectionText")).Length == 0, "표준 DOM 선택 해제");
                Check(!viewer.CopySelection(), "선택이 없으면 복사를 수행하지 않음");
                Check(Clipboard.GetText() == "mdview-empty-selection-fixture", "선택 없는 복사는 기존 클립보드 보존");
                browser.Document.InvokeScript("eval", new object[] { "document.oncontextmenu({screenX:0,screenY:0,returnValue:true})" }); Pump(80);
                Check(menu.Visible && !menu.Items[0].Enabled, "선택이 없으면 우클릭 복사 비활성화");
                menu.Items[1].PerformClick(); menu.Close(); Pump(80);
                string all = Convert.ToString(browser.Document.InvokeScript("getSelectionText"));
                Check(all.Contains("운영 반영 문서") && all.Contains("점검 목록"), "우클릭 전체 선택");
                browser.Document.InvokeScript("eval", new object[] { clear + "document.onkeydown({ctrlKey:true,keyCode:65,returnValue:true});document.onkeydown({ctrlKey:true,keyCode:67,returnValue:true})" }); Pump(80);
                Check(Clipboard.GetText().Contains("점검 목록") && Clipboard.GetText().Contains("Get-Location"), "Ctrl+A 후 Ctrl+C 전체 문서 복사");
                browser.Document.InvokeScript("eval", new object[] { clear });
                Check(browser.ScriptErrorsSuppressed, "기본 스크립트 오류 팝업 억제");
                browser.Document.InvokeScript("eval", new object[] { "setTimeout(function(){throw new Error('selection-test-error');},0)" }); Pump(100);
                Check(viewer.Controls.OfType<StatusStrip>().Single().Items[0].Text.Contains("selection-test-error"), "스크립트 오류를 숨기지 않고 상태 줄로 안내");
            }
            finally { viewer.DocumentMenu.Close(); if (saved == null) Clipboard.Clear(); else Clipboard.SetText(saved); }
        }
        static void ErrorDialog(Viewer viewer, bool dark)
        {
            Exception failure = null; string original = viewer.CurrentPath; string suffix = dark ? "dark" : "light";
            using (System.Windows.Forms.Timer capture = new System.Windows.Forms.Timer())
            {
                capture.Interval = 150;
                capture.Tick += delegate
                {
                    capture.Stop(); Form dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.Name == "appDialog");
                    try
                    {
                        Check(dialog != null, "404의 커스텀 팝업 열기 " + suffix);
                        if (dialog == null) return;
                        TextBox message = dialog.Controls.OfType<TextBox>().Single(x => x.Name == "message");
                        TextBox details = dialog.Controls.OfType<TextBox>().Single(x => x.Name == "details");
                        Check(message.Text.Contains("배포 정보") && message.Text.Contains("계속 사용할 수") && !details.Visible, "친절한 404 안내와 기본 상세 정보 숨김");
                        Check(dark ? dialog.BackColor.GetBrightness() < .3F && message.ForeColor.GetBrightness() > .7F : dialog.BackColor.GetBrightness() > .9F, "커스텀 팝업 테마 대비 " + suffix);
                        Capture(dialog, "docs/mdview-update-error-" + suffix + ".png");
                        int height = dialog.Height; LinkLabel link = dialog.Controls.OfType<LinkLabel>().Single();
                        typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                            .Invoke(link, new object[] { new LinkLabelLinkClickedEventArgs(link.Links[0]) });
                        Check(details.Visible && details.Text.Contains("404") && dialog.Height > height && details.Bottom < ((Control)dialog.AcceptButton).Top, "상세 정보 확장과 버튼 겹침 방지");
                        Capture(dialog, "docs/mdview-update-details-" + suffix + ".png");
                        ((Button)dialog.AcceptButton).PerformClick();
                    }
                    catch (Exception e) { failure = e; }
                    finally { if (dialog != null && !dialog.IsDisposed) dialog.Close(); }
                };
                capture.Start(); viewer.ShowUpdateFailure(new UpdateHttpException(404, new Exception("fixture 404")), false);
            }
            if (failure != null) throw failure;
            Check(viewer.CurrentPath == original && !viewer.IsDisposed, "업데이트 오류 후 열린 문서 유지");
            using (System.Windows.Forms.Timer cancel = new System.Windows.Forms.Timer())
            {
                cancel.Interval = 150;
                cancel.Tick += delegate
                {
                    cancel.Stop(); Form dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x.Name == "appDialog");
                    if (dialog != null) ((Button)dialog.CancelButton).PerformClick();
                };
                cancel.Start();
                Check(AppDialog.Show(viewer, dark, "새 버전", "업데이트 확인 시험", null, true, "업데이트") == DialogResult.Cancel, "커스텀 확인 창의 취소 결과");
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length > 0 && args[0] == "--associations") { AssociationTests(); Console.WriteLine("연결 프로그램 시험 성공: " + count + "개"); return 0; }
                string root = Directory.GetCurrentDirectory(); string work = Path.Combine(root, "tests", "work"); Directory.CreateDirectory(work);
                string file = Path.Combine(work, "예시.md"); string next = Path.Combine(work, "next.md");
                File.WriteAllText(next, "# 다음 문서", Encoding.UTF8);
                string initial = File.ReadAllText("examples/예시.md", Encoding.UTF8) + "\n\n[다음 문서](next.md)\n\n" + String.Join("\n\n", Enumerable.Range(0, 30).Select(x => "문단 " + x + " 스크롤 확인").ToArray());
                File.WriteAllText(file, initial, Encoding.UTF8);
                using (BrowserMode mode = new BrowserMode())
                using (Viewer viewer = new Viewer(file))
                {
                    viewer.StartPosition = FormStartPosition.Manual; viewer.Location = new Point(40, 30); viewer.Size = new Size(1060, 840); viewer.Show();
                    Wait(viewer, "운영 반영 문서"); WebBrowser browser = viewer.DocumentBrowser;
                    Check(Convert.ToInt32(browser.Document.InvokeScript("eval", new object[] { "document.documentMode" })) == 11, "IE11 문서 모드");
                    Check(browser.Document.GetElementsByTagName("table").Count == 1 && browser.Document.GetElementsByTagName("ol")[0].Children.Count == 3, "표와 연속 번호 목록 표시");
                    Check(!viewer.TopMost, "처음 실행 시 상단 고정 해제");
                    Button(viewer, "상단 고정").PerformClick(); Check(viewer.TopMost, "상단 고정 활성화");
                    Button(viewer, "고정 해제").PerformClick(); Check(!viewer.TopMost, "상단 고정 해제");
                    Capture(viewer, "docs/mdview-light.png");
                    Appearance(viewer, false);
                    HtmlElement copy = browser.Document.GetElementsByTagName("button").Cast<HtmlElement>().First(x => x.GetAttribute("className") == "copy");
                    object savedClipboard = null; try { if (Clipboard.ContainsText()) savedClipboard = Clipboard.GetText(); } catch (ExternalException) { }
                    try { copy.InvokeMember("click"); Pump(100); Check(Clipboard.ContainsText() && Clipboard.GetText().Replace("\r", "") == "Get-Location\nGet-ChildItem", "복사 버튼에서 실제 클립보드 전달"); Check(copy.InnerText == "복사됨", "복사 완료 표시"); Pump(1600); Check(copy.InnerText == "복사", "복사 버튼 문구 복원"); }
                    finally { if (savedClipboard is string) Clipboard.SetText((string)savedClipboard); }
                    Button(viewer, "어두운 화면").PerformClick(); Pump(150);
                    Check(browser.Document.Body.GetAttribute("className") == "dark", "다크모드 전환"); Capture(viewer, "docs/mdview-dark.png");
                    Appearance(viewer, true);
                    Button(viewer, "밝은 화면").PerformClick(); Pump(100);
                    browser.Document.InvokeScript("eval", new object[] { "window.scrollTo(0,600)" }); Pump(100);
                    int before = Convert.ToInt32(browser.Document.InvokeScript("eval", new object[] { "window.pageYOffset" }));
                    File.WriteAllText(file, initial + "\n\n자동 갱신 확인", Encoding.UTF8); Wait(viewer, "자동 갱신 확인");
                    int after = Convert.ToInt32(browser.Document.InvokeScript("eval", new object[] { "window.pageYOffset" }));
                    Check(before > 0 && Math.Abs(after - before) < 4, "파일 수정 자동 반영과 스크롤 유지");
                    File.WriteAllText(file, initial + "\n\n원자적 교체 확인", Encoding.UTF8); Wait(viewer, "원자적 교체 확인");
                    string replacement = file + ".replacement"; File.WriteAllText(replacement, initial + "\n\n교체 저장 확인", Encoding.UTF8); File.Replace(replacement, file, null); Wait(viewer, "교체 저장 확인"); Check(true, "편집기의 파일 교체 저장 감지");
                    viewer.Shortcut("zoomIn"); Pump(100); Check(browser.Document.Body.Style.Contains("17.6"), "글자 크기 조절");
                    bool found = Convert.ToBoolean(browser.Document.InvokeScript("findText", new object[] { "점검 목록" })); Check(found, "한글 문서 찾기");
                    HtmlElement link = browser.Document.GetElementsByTagName("a").Cast<HtmlElement>().First(x => x.InnerText == "다음 문서"); link.InvokeMember("click"); Wait(viewer, "다음 문서"); Check(viewer.CurrentPath == next, "상대 경로 마크다운 링크");
                    Drop(browser.Handle, file); Wait(viewer, "운영 반영 문서"); Check(viewer.CurrentPath == file, "문서 영역의 Windows 파일 드롭 전달");
                    browser.Document.InvokeScript("eval", new object[] { "document.onmousewheel({ctrlKey:true,wheelDelta:120,returnValue:true})" }); Pump(100); Check(browser.Document.Body.Style.Contains("19.2"), "Ctrl 휠 이벤트의 글자 크기 변경");
                    if (args.Length > 0 && File.Exists(args[0]))
                    {
                        if (!viewer.LoadFile(args[0], false)) throw new Exception("외부 문서 읽기 실패");
                        Stopwatch ready = Stopwatch.StartNew();
                        while (ready.ElapsedMilliseconds < 10000) { Application.DoEvents(); if (browser.ReadyState == WebBrowserReadyState.Complete && browser.Document.Title == Path.GetFileName(args[0])) break; System.Threading.Thread.Sleep(20); }
                        Check(ready.ElapsedMilliseconds < 10000, "외부 문서 표시 완료"); viewer.Shortcut("zoomReset"); Pump(150); Capture(viewer, "docs/local-release-readme-top.png");
                        HtmlElement firstCode = browser.Document.GetElementsByTagName("pre").Cast<HtmlElement>().First(); firstCode.ScrollIntoView(true); Pump(150); Capture(viewer, "docs/local-release-readme-commands.png");
                        Check(browser.Document.GetElementsByTagName("table").Count > 0 && browser.Document.GetElementsByTagName("pre").Count > 0, "지정 운영 README 렌더링");
                    }
                    using (Bitmap pixel = new Bitmap(8, 8)) { pixel.SetPixel(0, 0, Color.Navy); pixel.Save(Path.Combine(work, "embedded.png"), ImageFormat.Png); }
                    string shared = new Markdown(work).Html("# 공유 문서\n\n![그림](embedded.png)\n\n```\n명령\n```", "공유 문서", false, true, 110);
                    string sharedFile = Path.Combine(work, "shared.html"); File.WriteAllText(sharedFile, shared, new UTF8Encoding(false));
                    using (Form sharedWindow = new Form())
                    using (WebBrowser sharedBrowser = new WebBrowser())
                    {
                        sharedBrowser.Dock = DockStyle.Fill; sharedWindow.Controls.Add(sharedBrowser); sharedWindow.Show();
                        sharedBrowser.DocumentText = File.ReadAllText(sharedFile, Encoding.UTF8); WaitBrowser(sharedBrowser, "공유 문서");
                        Check(Convert.ToInt32(sharedBrowser.Document.InvokeScript("eval", new object[] { "document.images[0].naturalWidth" })) == 8, "독립 HTML의 포함된 그림 표시");
                        sharedBrowser.Document.GetElementById("theme-toggle").InvokeMember("click"); Pump(100);
                        Check(String.IsNullOrEmpty(sharedBrowser.Document.Body.GetAttribute("className")) && sharedBrowser.Document.Body.Style.Contains("17.6"), "공유 HTML 테마 전환과 글자 크기 유지");
                        sharedWindow.Close();
                    }
                    viewer.Close(); Pump(150);
                }
                TabTests(work);
                if (args.Length > 0 && args[0] == "--ui-only") { Console.WriteLine("UI 통합 시험 성공: " + count + "개 (별도 프로세스 실행/교체 시험 제외)"); return 0; }
                PortableTest(root, file);
                WorkerTest(root);
                Console.WriteLine("통합 시험 성공: " + count + "개"); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
        }
        static void TabTests(string work)
        {
            string first = Path.Combine(work, "운영 절차.md"), second = Path.Combine(work, "명령어 모음.md"), third = Path.Combine(work, "작업 메모.md");
            string body = "# 운영 절차\n\n" + String.Join("\n\n", Enumerable.Range(0, 55).Select(x => "단계 " + x + ": 작업 상태와 결과를 확인합니다.").ToArray());
            File.WriteAllText(first, body, Encoding.UTF8);
            File.WriteAllText(second, "# 명령어 모음\n\n```\nGet-Location\nGet-ChildItem\n```", Encoding.UTF8);
            File.WriteAllText(third, "# 작업 메모\n\n- 서버 상태 확인\n- 변경사항 검토\n- 실행 결과 확인", Encoding.UTF8);
            using (Viewer viewer = new Viewer(first))
            {
                viewer.Show(); Wait(viewer, "운영 절차"); WebBrowser browser = viewer.DocumentBrowser;
                viewer.Shortcut("zoomIn"); Pump(100); browser.Document.InvokeScript("eval", new object[] { "window.scrollTo(0,600)" }); Pump(100);
                int before = Convert.ToInt32(browser.Document.InvokeScript("eval", new object[] { "window.pageYOffset" }));
                viewer.LoadFile(second, false); Wait(viewer, "명령어 모음");
                Check(viewer.DocumentCount == 2 && browser.Document.Body.Style.Contains("16px"), "새 탭의 독립적인 기본 배율");
                browser.Document.InvokeScript("eval", new object[] { "document.onkeydown({ctrlKey:true,keyCode:9,shiftKey:false,returnValue:true})" }); Wait(viewer, "운영 절차");
                int after = Convert.ToInt32(browser.Document.InvokeScript("eval", new object[] { "window.pageYOffset" }));
                Check(viewer.CurrentPath == first && browser.Document.Body.Style.Contains("17.6") && before > 0 && Math.Abs(after - before) < 4, "Ctrl+Tab 전환과 탭별 배율/스크롤 복원");
                browser.Document.InvokeScript("eval", new object[] { "document.onkeydown({ctrlKey:true,keyCode:9,shiftKey:true,returnValue:true})" }); Wait(viewer, "명령어 모음");
                Check(viewer.CurrentPath == second, "Ctrl+Shift+Tab 역방향 전환");
                viewer.LoadFile(second.ToUpperInvariant(), false); Check(viewer.DocumentCount == 2, "이미 열린 파일의 중복 탭 방지");
                Check(!viewer.LoadFile(Path.Combine(work, "없는 문서.md"), false) && viewer.DocumentCount == 2 && viewer.CurrentPath == second, "파일 열기 실패 시 기존 탭 보존");
                File.WriteAllText(first, body + "\n\n뒤쪽 탭 변경 확인", Encoding.UTF8); Pump(500);
                Check(viewer.CurrentPath == second && browser.Document.Body.InnerText.Contains("명령어 모음"), "뒤쪽 파일 변경이 현재 탭을 바꾸지 않음");
                viewer.SwitchTab(1); Wait(viewer, "뒤쪽 탭 변경 확인"); Check(viewer.DocumentCount == 2, "뒤쪽 탭 전환 후 변경된 파일 자동 반영");
                for (int i = 0; i < 8; i++) viewer.SwitchTab(1);
                Wait(viewer, "뒤쪽 탭 변경 확인");
                Check(viewer.CurrentPath == first && browser.Document.Body.Style.Contains("17.6"), "빠른 연속 전환에도 탭 상태 유지");
                Drop(browser.Handle, second, third); Wait(viewer, "작업 메모"); Check(viewer.DocumentCount == 3 && viewer.CurrentPath == third, "여러 파일 드롭과 기존 탭 재사용");
                Button(viewer, "어두운 화면").PerformClick(); Pump(100); Capture(viewer, "docs/mdview-tabs-dark.png");
                Check(browser.Document.Body.GetAttribute("className") == "dark", "다중 탭 다크모드");
                DocumentTabButton firstButton = viewer.Controls.OfType<ToolStrip>().SelectMany(x => x.Items.OfType<DocumentTabButton>()).First(x => x.ToolTipText == first);
                firstButton.PerformClick(); Wait(viewer, "뒤쪽 탭 변경 확인");
                Check(viewer.CurrentPath == first && browser.Document.Body.GetAttribute("className") == "dark", "탭 클릭과 전체 테마 유지");
                viewer.LoadFile(third, false); Wait(viewer, "작업 메모");
                DocumentTabButton secondButton = viewer.Controls.OfType<ToolStrip>().SelectMany(x => x.Items.OfType<DocumentTabButton>()).First(x => x.ToolTipText == second);
                CloseTabByMouse(secondButton, MouseButtons.Left);
                Check(viewer.DocumentCount == 2 && viewer.CurrentPath == third, "뒤쪽 탭 X 클릭 시 현재 탭 유지");
                CloseTabByMouse(firstButton, MouseButtons.Middle);
                Check(viewer.DocumentCount == 1 && viewer.CurrentPath == third, "가운데 클릭으로 뒤쪽 탭 닫기");
                browser.Document.InvokeScript("eval", new object[] { "document.onkeydown({ctrlKey:true,keyCode:87,returnValue:true})" });
                Wait(viewer, "마크다운 파일을 여기로 끌어 놓으세요"); Check(viewer.DocumentCount == 0 && viewer.CurrentPath == null, "Ctrl+W로 마지막 탭 닫기 후 빈 화면");
                viewer.LoadFile(second, false); Wait(viewer, "명령어 모음"); Check(viewer.DocumentCount == 1, "모든 탭을 닫은 뒤 다시 열기");
                Button(viewer, "밝은 화면").PerformClick(); Pump(100); viewer.LoadFile(third, false); Wait(viewer, "작업 메모"); Capture(viewer, "docs/mdview-tabs-light.png");
                string otherFolder = Path.Combine(work, "다른 폴더"); Directory.CreateDirectory(otherFolder);
                string sameName = Path.Combine(otherFolder, "작업 메모.md"); File.WriteAllText(sameName, "# 다른 폴더의 같은 파일명", Encoding.UTF8);
                viewer.LoadFile(sameName, false); Wait(viewer, "다른 폴더의 같은 파일명");
                Check(viewer.DocumentCount == 3 && viewer.CurrentPath == sameName, "같은 파일명이라도 폴더가 다르면 별도 탭");
                viewer.LoadFile(third, false); Wait(viewer, "서버 상태 확인");
                Check(viewer.CurrentPath == third && viewer.DocumentCount == 3, "파일명이 같은 탭 사이 정확한 문서 전환");
                viewer.CloseCurrentTab(); Wait(viewer, "다른 폴더의 같은 파일명");
                Check(viewer.DocumentCount == 2 && viewer.CurrentPath == sameName, "현재 탭을 닫으면 옆 탭으로 전환");
                viewer.Close();
            }
        }
        static void CloseTabByMouse(DocumentTabButton button, MouseButtons mouse)
        {
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            MouseEventArgs e = new MouseEventArgs(mouse, 1, button.Width - 10, button.Height / 2, 0);
            typeof(DocumentTabButton).GetMethod("OnMouseDown", flags).Invoke(button, new object[] { e });
            typeof(DocumentTabButton).GetMethod("OnMouseUp", flags).Invoke(button, new object[] { e }); Pump(100);
        }
        static void AssociationTests()
        {
                Associations.ExecutablePath = Executable;
                // 기존 등록이 있으면 사용자의 설정을 건드리지 않고 시험을 중단한다.
                using (RegistryKey existing = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Associations.ProgId))
                { if (existing != null) throw new Exception("기존 MdView 등록이 있어 연결 프로그램 시험을 안전하게 실행할 수 없습니다."); }
                string beforeDefault;
                using (RegistryKey md = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.md")) beforeDefault = md == null ? null : md.GetValue("") as string;
                try
                {
                    Associations.Register(); Check(Associations.IsRegistered(), "HKCU 연결 프로그램 등록");
                    using (RegistryKey icon = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Associations.ProgId + @"\DefaultIcon")) Check((string)icon.GetValue("") == "\"" + Associations.ExecutablePath + "\",0", "실제 exe의 문서 아이콘 등록");
                }
                finally { if (Associations.IsRegistered()) Associations.Unregister(); }
                using (RegistryKey own = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Associations.ProgId)) Check(own == null, "연결 프로그램 키 해제");
                using (RegistryKey md = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.md")) Check((md == null ? null : md.GetValue("") as string) == beforeDefault, "기존 기본 연결 복원");
                Check(File.ReadAllText("src/Platform.cs").IndexOf("Registry.LocalMachine", StringComparison.Ordinal) < 0, "연결 프로그램에 HKLM 접근 없음");
        }
        static void PortableTest(string root, string document)
        {
            string folder = Path.Combine(root, "tests", "work", "휴대용 폴더 " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "MdViewPortableTest.exe"); File.Copy(Executable, target);
            Check(Directory.GetFiles(folder).Length == 1, "휴대용 폴더에 exe만 복사");
            using (Process app = Process.Start(new ProcessStartInfo(target, "\"" + document + "\"") { UseShellExecute = false }))
            {
                try { Check(app.WaitForInputIdle(10000) && !app.HasExited, "다른 한글 경로에서 단일 exe 실행"); }
                finally { Pump(300); CloseTestProcess(app); }
            }
        }
        static void WorkerTest(string root)
        {
            string folder = Path.Combine(root, "tests", "work", "업데이트 시험 " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "MdViewUpdateTest.exe"), workerPath = Path.Combine(folder, "UpdateWorker.exe");
            File.Copy(Executable, target); File.Copy(Executable, workerPath);
            Process relaunched = null;
            using (Process original = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false }))
            {
                original.WaitForInputIdle(10000); Pump(500); original.Refresh();
                using (Process worker = Process.Start(new ProcessStartInfo(workerPath, "--apply-update " + original.Id + " \"" + target + "\" " + Updater.Hash(workerPath)) { UseShellExecute = false }))
                {
                    try
                    {
                        CloseTestProcess(original);
                        if (!worker.WaitForExit(10000)) { worker.Kill(); throw new Exception("교체 작업 완료 시간 초과"); }
                        Pump(500);
                        relaunched = Process.GetProcessesByName("MdViewUpdateTest").FirstOrDefault(p => { try { return p.MainModule.FileName == target; } catch { return false; } });
                        Check(relaunched != null && Updater.Hash(target) == Updater.Hash(workerPath) && Directory.GetFiles(folder, "*.previous-*").Length == 0, "임시 exe의 교체와 재실행, 백업 정리");
                    }
                    finally
                    {
                        if (!original.HasExited) original.Kill();
                        if (relaunched != null) { CloseTestProcess(relaunched); relaunched.Dispose(); }
                    }
                }
            }
        }
        static void CloseTestProcess(Process process)
        {
            if (process.HasExited) return;
            process.Refresh(); IntPtr window = process.MainWindowHandle;
            if (window != IntPtr.Zero) PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
            if (!process.WaitForExit(5000)) { process.Kill(); process.WaitForExit(5000); }
        }
    }
}
