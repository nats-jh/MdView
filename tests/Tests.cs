using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Threading;

namespace MdView
{
    internal static class Tests
    {
        static int count;
        static void Check(bool ok, string message) { count++; if (!ok) throw new Exception(message); }
        static string Normalize(string s) { return s.Replace("\r", "").Trim(); }
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                string root = Directory.GetCurrentDirectory();
                string executable = args.Length == 0 ? "out/MdView.exe" : args[0];
                foreach (string file in Directory.GetFiles("tests/fixtures", "*.md"))
                {
                    Markdown converter = new Markdown(Path.GetDirectoryName(Path.GetFullPath(file)));
                    string actual = converter.Render(File.ReadAllText(file, Encoding.UTF8));
                    string expected = File.ReadAllText(Path.ChangeExtension(file, ".expected.html"), Encoding.UTF8);
                    Check(Normalize(actual) == Normalize(expected), "HTML 비교 실패: " + file + "\n실제: " + actual);
                }
                Markdown m = new Markdown(root);
                string safe = m.Render("[위험](javascript:alert(1)) ![위험](https://invalid.example/x.png) <img src=x onerror=alert(1)>\n\n```\n</code><script>alert(1)</script>\n```");
                Check(!safe.Contains("href=\"javascript:") && !safe.Contains("<script>") && !safe.Contains("src=\"http"), "HTML과 URL 실행 차단");
                Check(m.Render("[괄호](https://example.com/a(b))").Contains("https://example.com/a(b)"), "괄호 포함 URL");
                Check(m.Render("파일_name_확인").Contains("파일_name_확인"), "단어 내부 밑줄 보존");
                Check(m.Render("```\n\tcommand\tvalue\n```").Contains("\tcommand\tvalue"), "명령의 탭 문자 보존");
                string list = m.Render("1. A\n\n   ```\n   x\n   ```\n\n2. B\n\n3. C");
                Check(list.Split(new string[] { "<ol" }, StringSplitOptions.None).Length == 2 && list.Contains("<li>B</li><li>C</li>"), "빈 줄과 코드 블록 뒤 번호 유지");
                string folder = Path.Combine(root, "tests", "work"); Directory.CreateDirectory(folder);
                using (Bitmap image = new Bitmap(2, 2)) image.Save(Path.Combine(folder, "그림.png"), System.Drawing.Imaging.ImageFormat.Png);
                Markdown images = new Markdown(folder); string embedded = images.Render("![확인](그림.png)");
                Check(embedded.Contains("src=\"data:image/png;base64,") && images.Warnings.Count == 0, "상대 경로 그림 포함");
                string page = images.Html("![확인](그림.png)", "<문서>", false, true, 110);
                Check(page.Contains("IE=edge") && page.Contains("class=\"dark\"") && page.Contains("navigator.clipboard") && page.Contains("theme-toggle") && !page.Contains("<link ") && !page.Contains("<script src="), "독립 HTML 리소스와 다크모드");
                string utf16 = Path.Combine(folder, "utf16.md"); File.WriteAllText(utf16, "# 한글", Encoding.Unicode);
                Check(Viewer.ReadDocument(utf16) == "# 한글", "BOM UTF16 문서 읽기");
                Check(!Updater.TrustedAsset("http://github.com/nats-jh/MdView/releases/download/v2/MdView.exe") && !Updater.TrustedAsset("https://github.com.evil.example/nats-jh/MdView/releases/download/v2/MdView.exe"), "업데이트 배포 경로 검증");
                Check(Updater.TrustedAsset("https://github.com/nats-jh/MdView/releases/download/v1.0.1/MdView.exe"), "공식 업데이트 경로");
                Version current = new Version(Program.Version); string next = new Version(current.Major, current.Minor, current.Build + 1).ToString();
                string metadata = "{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v" + next + "\",\"body\":\"변경 내용\",\"assets\":[{\"name\":\"MdView.exe\",\"browser_download_url\":\"https://github.com/nats-jh/MdView/releases/download/v" + next + "/MdView.exe\",\"digest\":\"sha256:" + new string('a', 64) + "\",\"size\":70000}]}";
                Check(Updater.ParseRelease(metadata).Version == next, "릴리스 버전과 자산 해석");
                Check(Updater.ParseRelease(metadata.Replace("v" + next, "v" + Program.Version)) == null && Updater.ParseRelease(metadata.Replace("\"prerelease\":false", "\"prerelease\":true")) == null, "같은 버전과 시험 릴리스 제외");
                Updater.VerifyFile(executable, new UpdateRelease { Version = Program.Version, Hash = Updater.Hash(executable) }); Check(true, "업데이트 파일 제품과 버전, 해시 검증");
                bool rejected = false;
                try { Updater.VerifyFile(executable, new UpdateRelease { Version = Program.Version, Hash = new string('0', 64) }); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, "해시가 다른 업데이트 거부");
                Exception unavailable = new UpdateHttpException(404, new Exception("fixture"));
                Check(Updater.FailureMessage(unavailable, false).Contains("배포 정보") && !Updater.FailureMessage(unavailable, false).Contains("최신 버전"), "404를 최신 버전으로 오판하지 않음");
                Check(Updater.FailureMessage(unavailable, true).Contains("파일을 찾을 수"), "다운로드 404와 조회 404 구분");
                Check(Updater.FailureMessage(new UpdateHttpException(403, null), false).Contains("접근 권한") && Updater.FailureMessage(new UpdateHttpException(429, null), false).Contains("요청 제한"), "업데이트 접근/요청 제한 분류");
                Check(Updater.FailureMessage(new UpdateHttpException(503, null), false).Contains("일시적으로"), "업데이트 서버 장애 분류");
                Check(!Updater.FailureMessage(new UpdateHttpException(401, null), false).Contains("저장 공간"), "서버 인증 오류를 로컬 저장 실패로 오판하지 않음");
                Check(Updater.FailureMessage(new System.Net.WebException("timeout", System.Net.WebExceptionStatus.Timeout), false).Contains("응답 시간"), "네트워크 타임아웃 안내");
                Check(Updater.FailureMessage(new InvalidDataException("SHA256"), true).Contains("검증하지 못했습니다"), "검증 실패를 숨기지 않음");
                Check(new FileInfo(executable).Length <= 512000, "실행 파일 500KB 이하");
                Console.WriteLine("성공: " + count + "개 시험"); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
        }
    }
}
