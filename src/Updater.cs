using System;
using System.IO;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MdView
{
    internal sealed class UpdateHttpException : IOException
    {
        internal readonly int StatusCode;
        internal UpdateHttpException(int statusCode, Exception inner) : base("업데이트 서버 응답: HTTP " + statusCode, inner) { StatusCode = statusCode; }
    }
    internal sealed class UpdateRelease
    {
        internal string Version, Notes, Url, Hash;
        internal long Size;
    }
    internal static class Updater
    {
        internal const string Repository = "nats-jh/MdView";
        const int MaxDownload = 16 * 1024 * 1024;
        internal static UpdateRelease Check(CancellationToken cancellation)
        {
            string json = Encoding.UTF8.GetString(Fetch("https://api.github.com/repos/" + Repository + "/releases/latest", 1024 * 1024, cancellation));
            return ParseRelease(json);
        }
        internal static UpdateRelease ParseRelease(string json)
        {
            Dictionary<string, object> release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            if (Convert.ToBoolean(release["draft"]) || Convert.ToBoolean(release["prerelease"])) return null;
            string tag = Convert.ToString(release["tag_name"]); Version version;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out version)) throw new InvalidDataException("릴리스 버전 형식이 올바르지 않습니다.");
            if (version <= new Version(Program.Version)) return null;
            foreach (object item in (System.Collections.IEnumerable)release["assets"])
            {
                Dictionary<string, object> asset = item as Dictionary<string, object>;
                if (asset == null || Convert.ToString(asset["name"]) != "MdView.exe") continue;
                string url = Convert.ToString(asset["browser_download_url"]), digest = asset.ContainsKey("digest") ? Convert.ToString(asset["digest"]) : "";
                if (!TrustedAsset(url) || !System.Text.RegularExpressions.Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$")) throw new InvalidDataException("공식 배포 경로나 SHA256 해시를 확인할 수 없습니다.");
                long size = Convert.ToInt64(asset["size"]); if (size <= 0 || size > MaxDownload) throw new InvalidDataException("업데이트 파일 크기가 올바르지 않습니다.");
                string notes = Convert.ToString(release["body"]); if (notes.Length > 2200) notes = notes.Substring(0, 2200) + "\n이하 생략";
                return new UpdateRelease { Version = version.ToString(), Notes = notes, Url = url, Hash = digest.Substring(7).ToLowerInvariant(), Size = size };
            }
            throw new InvalidDataException("새 릴리스에 MdView.exe가 없습니다.");
        }
        internal static bool TrustedAsset(string value)
        {
            Uri uri; return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.Host == "github.com" && uri.Port == 443 && uri.AbsolutePath.StartsWith("/" + Repository + "/releases/download/", StringComparison.Ordinal) && String.IsNullOrEmpty(uri.UserInfo);
        }
        internal static string FailureMessage(Exception error, bool downloading)
        {
            UpdateHttpException http = error as UpdateHttpException;
            if (http != null)
            {
                if (http.StatusCode == 404) return downloading
                    ? "업데이트 파일을 찾을 수 없습니다.\n배포 파일이 이동되었거나 삭제되었을 수 있습니다."
                    : "업데이트 배포 정보를 찾을 수 없습니다.\n저장소 주소와 공개 릴리스 등록 상태를 확인해 주세요.";
                if (http.StatusCode == 403 || http.StatusCode == 429) return "업데이트 서버의 접근 권한 또는 요청 제한으로 확인하지 못했습니다.\n잠시 후 다시 시도해 주세요.";
                if (http.StatusCode >= 500) return "업데이트 서버가 일시적으로 응답하지 못했습니다.\n잠시 후 다시 시도해 주세요.";
                return "업데이트 서버가 요청을 처리하지 못했습니다.\n상세 정보를 확인해 주세요.";
            }
            WebException network = error as WebException;
            if (network != null) return network.Status == WebExceptionStatus.Timeout
                ? "업데이트 서버의 응답 시간이 초과되었습니다.\n잠시 후 다시 시도해 주세요."
                : "업데이트 서버에 연결하지 못했습니다.\n인터넷 연결과 방화벽 설정을 확인해 주세요.";
            if (error is InvalidDataException) return "업데이트 파일 또는 배포 정보를 검증하지 못했습니다.\n안전을 위해 업데이트를 중단했습니다.";
            if (error is UnauthorizedAccessException || error is IOException) return "업데이트 파일을 저장하거나 교체하지 못했습니다.\n실행 폴더의 쓰기 권한과 저장 공간을 확인해 주세요.";
            return "업데이트를 완료하지 못했습니다.\n상세 정보를 확인한 뒤 다시 시도해 주세요.";
        }
        static byte[] Fetch(string url, int limit, CancellationToken cancellation)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url); request.UserAgent = "MdView/" + Program.Version; request.Accept = "application/vnd.github+json"; request.Timeout = 15000; request.ReadWriteTimeout = 15000;
            try
            {
                using (cancellation.Register(request.Abort))
                using (WebResponse response = request.GetResponse())
                using (Stream input = response.GetResponseStream())
                using (MemoryStream output = new MemoryStream())
                {
                    if (response.ContentLength > limit) throw new InvalidDataException("다운로드 용량 제한을 넘었습니다.");
                    Stopwatch watch = Stopwatch.StartNew(); byte[] buffer = new byte[16384]; int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    { cancellation.ThrowIfCancellationRequested(); if (watch.Elapsed.TotalSeconds > 90 || output.Length + read > limit) throw new InvalidDataException("다운로드 시간 또는 용량 제한을 넘었습니다."); output.Write(buffer, 0, read); }
                    return output.ToArray();
                }
            }
            catch (WebException error)
            {
                cancellation.ThrowIfCancellationRequested();
                HttpWebResponse response = error.Response as HttpWebResponse;
                if (response == null) throw;
                int status = (int)response.StatusCode; response.Dispose(); throw new UpdateHttpException(status, error);
            }
        }
        internal static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create()) using (Stream stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        internal static string Download(UpdateRelease release, CancellationToken cancellation)
        {
            if (!TrustedAsset(release.Url)) throw new InvalidDataException("공식 배포 경로가 아닙니다.");
            byte[] bytes = Fetch(release.Url, MaxDownload, cancellation);
            if (bytes.LongLength != release.Size || bytes.Length < 2 || bytes[0] != 'M' || bytes[1] != 'Z') throw new InvalidDataException("실행 파일 형식이나 크기가 올바르지 않습니다.");
            string folder = Path.Combine(Path.GetTempPath(), "MdView-update-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "MdView.exe"); File.WriteAllBytes(file, bytes);
            VerifyFile(file, release);
            return file;
        }
        internal static void VerifyFile(string file, UpdateRelease release)
        {
            if (!String.Equals(Hash(file), release.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("업데이트 SHA256 해시가 일치하지 않습니다.");
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
            Version actual = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart), expected = new Version(release.Version);
            if (info.ProductName != "MdView" || actual.Major != expected.Major || actual.Minor != expected.Minor || actual.Build != Math.Max(expected.Build, 0)) throw new InvalidDataException("실행 파일 제품과 버전이 릴리스와 다릅니다.");
        }
        static string Quote(string value) { if (value.IndexOf('"') >= 0) throw new ArgumentException("경로에 따옴표를 사용할 수 없습니다."); return "\"" + value + "\""; }
        internal static void StartWorker(string file, string hash)
        {
            // 교체 전에 원래 폴더의 쓰기 권한을 확인한다. 임시 작업 파일만 생성한다.
            string probe = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), ".mdview-update-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream s = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) s.WriteByte(0);
            Process.Start(new ProcessStartInfo(file, "--apply-update " + Process.GetCurrentProcess().Id + " " + Quote(Application.ExecutablePath) + " " + hash) { UseShellExecute = false, CreateNoWindow = true });
        }
        internal static void Apply(string pidText, string target, string expectedHash)
        {
            string staged = null, backup = null;
            try
            {
                int pid; if (!Int32.TryParse(pidText, out pid) || pid == Process.GetCurrentProcess().Id) throw new InvalidDataException("업데이트 대상 프로세스가 올바르지 않습니다.");
                target = Path.GetFullPath(target); string self = Application.ExecutablePath;
                if (String.Equals(target, self, StringComparison.OrdinalIgnoreCase) || !String.Equals(Hash(self), expectedHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("업데이트 파일 검증에 실패했습니다.");
                try { using (Process original = Process.GetProcessById(pid)) { if (!String.Equals(original.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("교체 대상 프로세스 경로가 다릅니다."); if (!original.WaitForExit(20000)) throw new TimeoutException("실행 중인 MdView가 종료되지 않았습니다."); } }
                catch (ArgumentException) { }
                if (!File.Exists(target) || FileVersionInfo.GetVersionInfo(target).ProductName != "MdView") throw new InvalidDataException("교체 대상이 MdView가 아닙니다.");
                staged = target + ".new-" + Guid.NewGuid().ToString("N"); backup = target + ".previous-" + Guid.NewGuid().ToString("N");
                File.Copy(self, staged); File.Move(target, backup);
                try { File.Move(staged, target); }
                catch { if (!File.Exists(target)) File.Move(backup, target); throw; }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                File.Delete(backup);
            }
            catch (Exception e)
            {
                if (backup != null && File.Exists(backup) && !File.Exists(target)) { try { File.Move(backup, target); } catch (Exception restore) { e = new IOException(e.Message + "\n원본 복원 실패: " + restore.Message + "\n백업: " + backup, e); } }
                AppDialog.Show(null, false, "업데이트를 완료하지 못했습니다", "기존 앱의 복원 상태를 확인해 주세요.", e.Message);
            }
            finally { if (staged != null && File.Exists(staged)) { try { File.Delete(staged); } catch (IOException) { } } }
        }
    }
}
