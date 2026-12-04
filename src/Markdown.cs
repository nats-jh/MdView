using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Reflection;

namespace MdView
{
    // 변환 상태는 문서마다 유지하며 화면과 파일 감시에 의존하지 않는다.
    internal sealed class Markdown
    {
        internal const int MaxFileBytes = 8 * 1024 * 1024;
        readonly string directory;
        int imageBytes;
        internal readonly List<string> Warnings = new List<string>();
        static readonly Regex Item = new Regex(@"^( *)([-*]|\d+\.) +(.*)$");
        static readonly Regex Heading = new Regex(@"^ {0,3}(#{1,4})\s+(.+?)\s*#*\s*$");
        static readonly Regex Fence = new Regex(@"^ {0,3}(`{3,})(.*)$");
        static readonly Regex Rule = new Regex(@"^ {0,3}([-*_])(?:\s*\1){2,}\s*$");

        internal Markdown(string directory) { this.directory = directory; }
        internal static string Escape(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
        }
        internal static string Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }
        internal string Html(string markdown, string title, bool native, bool dark, int zoom)
        {
            string body = Render(markdown);
            return "<!doctype html><html lang=\"ko\"><head><meta charset=\"utf-8\"><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>" + Escape(title) + "</title><style>" + Resource("document.css") + "</style></head><body" + (dark ? " class=\"dark\"" : "") + " style=\"font-size:" + (16.0 * zoom / 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "px\">" + (native ? "" : "<div class=\"share-bar\"><button id=\"theme-toggle\" class=\"theme-toggle\" onclick=\"toggleTheme()\">" + (dark ? "밝은 화면" : "어두운 화면") + "</button></div>") + "<main id=\"document\">" + body + "</main><script>window.mdviewNative=" + (native ? "true" : "false") + ";" + Resource("document.js") + "</script></body></html>";
        }
        internal string Render(string markdown)
        {
            imageBytes = 0; Warnings.Clear();
            return Blocks(markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'), 0);
        }
        static int Indent(string s) { int i = 0; while (i < s.Length && s[i] == ' ') i++; return i; }
        static bool Blank(string s) { return String.IsNullOrWhiteSpace(s); }
        internal static string Slug(string s) { return Regex.Replace(s.Trim().ToLowerInvariant(), @"[^\p{L}\p{N}_-]+", "-").Trim('-'); }
        string Blocks(string[] lines, int depth)
        {
            if (depth > 32) throw new InvalidDataException("목록과 인용의 중첩은 32단계까지 지원합니다.");
            StringBuilder o = new StringBuilder(); int i = 0;
            while (i < lines.Length)
            {
                string l = lines[i]; if (Blank(l)) { i++; continue; }
                Match m = Fence.Match(l);
                if (m.Success)
                {
                    int n = m.Groups[1].Length; List<string> code = new List<string>(); i++;
                    while (i < lines.Length && !Regex.IsMatch(lines[i], @"^ {0,3}`{" + n + @",}\s*$")) code.Add(lines[i++]);
                    if (i < lines.Length) i++;
                    o.Append("<div class=\"code\"><button type=\"button\" class=\"copy\" aria-label=\"명령 복사\">복사</button><pre><code>").Append(Escape(String.Join("\n", code.ToArray()))).Append("</code></pre></div>\n"); continue;
                }
                m = Heading.Match(l);
                if (m.Success) { string level = m.Groups[1].Length.ToString(); o.Append("<h" + level + " id=\"" + Escape(Slug(m.Groups[2].Value)) + "\">" + Inline(m.Groups[2].Value, 0) + "</h" + level + ">\n"); i++; continue; }
                if (Rule.IsMatch(l)) { o.Append("<hr>\n"); i++; continue; }
                if (Regex.IsMatch(l, @"^ {0,3}>"))
                {
                    List<string> quoted = new List<string>();
                    while (i < lines.Length && Regex.IsMatch(lines[i], @"^ {0,3}>")) quoted.Add(Regex.Replace(lines[i++], @"^ {0,3}> ?", ""));
                    o.Append("<blockquote>" + Blocks(quoted.ToArray(), depth + 1) + "</blockquote>\n"); continue;
                }
                if (i + 1 < lines.Length && IsTable(lines[i], lines[i + 1]))
                {
                    string[] header = Cells(lines[i]), align = Cells(lines[i + 1]); i += 2;
                    o.Append("<div class=\"table-wrap\"><table><thead><tr>");
                    for (int c = 0; c < header.Length; c++) o.Append("<th" + Alignment(align[c]) + ">" + Inline(header[c], 0) + "</th>");
                    o.Append("</tr></thead><tbody>");
                    while (i < lines.Length && !Blank(lines[i]) && lines[i].Contains("|"))
                    {
                        string[] cells = Cells(lines[i++]); o.Append("<tr>");
                        for (int c = 0; c < header.Length; c++) o.Append("<td" + Alignment(align[c]) + ">" + Inline(c < cells.Length ? cells[c] : "", 0) + "</td>");
                        o.Append("</tr>");
                    }
                    o.Append("</tbody></table></div>\n"); continue;
                }
                m = Item.Match(l);
                if (m.Success)
                {
                    int baseIndent = m.Groups[1].Length; bool ordered = m.Groups[2].Value.EndsWith(".", StringComparison.Ordinal);
                    string tag = ordered ? "ol" : "ul"; int start = 1;
                    if (ordered && !Int32.TryParse(m.Groups[2].Value.TrimEnd('.'), out start)) start = 1;
                    o.Append("<" + tag + (ordered && start != 1 ? " start=\"" + start + "\"" : "") + ">");
                    while (i < lines.Length)
                    {
                        m = Item.Match(lines[i]);
                        if (!m.Success || m.Groups[1].Length != baseIndent || m.Groups[2].Value.EndsWith(".", StringComparison.Ordinal) != ordered) break;
                        int contentIndent = m.Groups[3].Index; List<string> item = new List<string>();
                        string first = m.Groups[3].Value, check = "";
                        Match task = Regex.Match(first, @"^\[([ xX])\]\s+(.*)$");
                        if (task.Success) { check = "<input type=\"checkbox\" disabled" + (task.Groups[1].Value == " " ? "" : " checked") + ">"; first = task.Groups[2].Value; }
                        i++;
                        while (i < lines.Length)
                        {
                            if (Blank(lines[i]))
                            {
                                int next = i; while (next < lines.Length && Blank(lines[next])) next++;
                                if (next == lines.Length) { i = next; break; }
                                Match sibling = Item.Match(lines[next]);
                                if (sibling.Success && sibling.Groups[1].Length == baseIndent && sibling.Groups[2].Value.EndsWith(".", StringComparison.Ordinal) == ordered) { i = next; break; }
                                if (Indent(lines[next]) <= baseIndent) break;
                                item.Add(""); i++; continue;
                            }
                            int spaces = Indent(lines[i]); if (spaces <= baseIndent) break;
                            item.Add(lines[i].Substring(Math.Min(contentIndent, spaces))); i++;
                        }
                        o.Append("<li>" + check + Inline(first, 0) + (item.Count > 0 ? "\n" + Blocks(item.ToArray(), depth + 1) : "") + "</li>");
                    }
                    o.Append("</" + tag + ">\n"); continue;
                }
                List<string> para = new List<string>(); para.Add(l.Trim()); i++;
                while (i < lines.Length && !Blank(lines[i]) && !StartsBlock(lines, i)) para.Add(lines[i++].Trim());
                o.Append("<p>" + Inline(String.Join(" ", para.ToArray()), 0) + "</p>\n");
            }
            return o.ToString();
        }
        static bool StartsBlock(string[] lines, int i)
        {
            string l = lines[i]; return Fence.IsMatch(l) || Heading.IsMatch(l) || Rule.IsMatch(l) || Item.IsMatch(l) || Regex.IsMatch(l, @"^ {0,3}>") || (i + 1 < lines.Length && IsTable(l, lines[i + 1]));
        }
        static string[] Cells(string s)
        {
            s = s.Trim(); if (s.StartsWith("|")) s = s.Substring(1); if (s.EndsWith("|") && !s.EndsWith(@"\|")) s = s.Substring(0, s.Length - 1);
            List<string> cells = new List<string>(); StringBuilder b = new StringBuilder(); bool code = false;
            for (int k = 0; k < s.Length; k++)
            {
                if (s[k] == '\\' && k + 1 < s.Length && s[k + 1] == '|') { b.Append('|'); k++; }
                else if (s[k] == '`') { code = !code; b.Append(s[k]); }
                else if (s[k] == '|' && !code) { cells.Add(b.ToString().Trim()); b.Length = 0; }
                else b.Append(s[k]);
            }
            cells.Add(b.ToString().Trim()); return cells.ToArray();
        }
        static bool IsTable(string a, string b)
        {
            if (!a.Contains("|")) return false; string[] h = Cells(a), s = Cells(b); if (h.Length != s.Length) return false;
            foreach (string x in s) if (!Regex.IsMatch(x, @"^:?-{3,}:?$")) return false; return true;
        }
        static string Alignment(string s)
        {
            string a = s.StartsWith(":") ? (s.EndsWith(":") ? "center" : "left") : (s.EndsWith(":") ? "right" : "left"); return " style=\"text-align:" + a + "\"";
        }
        string Inline(string s, int depth)
        {
            if (depth > 16 || s.Length > 65536) return Escape(s); StringBuilder b = new StringBuilder(); int i = 0;
            while (i < s.Length)
            {
                if (s[i] == '\\' && i + 1 < s.Length && @"\`*_{}[]()#+-.!|".IndexOf(s[i + 1]) >= 0) { b.Append(Escape(s.Substring(i + 1, 1))); i += 2; continue; }
                if (s[i] == '`')
                {
                    int n = 1; while (i + n < s.Length && s[i + n] == '`') n++;
                    string delimiter = new string('`', n); int end = s.IndexOf(delimiter, i + n, StringComparison.Ordinal);
                    if (end >= 0) { b.Append("<code>" + Escape(s.Substring(i + n, end - i - n)) + "</code>"); i = end + n; continue; }
                }
                if (s[i] == '[' || (s[i] == '!' && i + 1 < s.Length && s[i + 1] == '['))
                {
                    bool image = s[i] == '!'; int labelStart = i + (image ? 2 : 1); int end = s.IndexOf("](", labelStart, StringComparison.Ordinal);
                    if (end >= 0)
                    {
                        int close = end + 2, nesting = 1;
                        for (; close < s.Length; close++) { if (s[close] == '(') nesting++; if (s[close] == ')' && --nesting == 0) break; }
                        // 닫는 괄호에서만 깊이를 줄인다.
                        if (close < s.Length)
                        {
                            string label = s.Substring(labelStart, end - labelStart), url = s.Substring(end + 2, close - end - 2).Trim();
                            if (url.StartsWith("<") && url.EndsWith(">")) url = url.Substring(1, url.Length - 2);
                            if (image) b.Append(ImageHtml(label, url));
                            else { string href = Link(url); b.Append(href == null ? Escape(label) : "<a href=\"" + Escape(href) + "\">" + Inline(label, depth + 1) + "</a>"); }
                            i = close + 1; continue;
                        }
                    }
                }
                if (s[i] == '*' || s[i] == '_')
                {
                    char marker = s[i]; int n = i + 1 < s.Length && s[i + 1] == marker ? 2 : 1;
                    bool insideWord = marker == '_' && i > 0 && Char.IsLetterOrDigit(s[i - 1]);
                    string delim = new string(marker, n); int end = s.IndexOf(delim, i + n, StringComparison.Ordinal);
                    if (!insideWord && end > i + n && !Char.IsWhiteSpace(s[i + n])) { string tag = n == 2 ? "strong" : "em"; b.Append("<" + tag + ">" + Inline(s.Substring(i + n, end - i - n), depth + 1) + "</" + tag + ">"); i = end + n; continue; }
                }
                b.Append(Escape(s.Substring(i, 1))); i++;
            }
            return b.ToString();
        }
        string Link(string value)
        {
            if (value.StartsWith("#")) return value;
            Uri absolute;
            if (Uri.TryCreate(value, UriKind.Absolute, out absolute))
                return absolute.Scheme == "http" || absolute.Scheme == "https" || absolute.Scheme == "mailto" || absolute.IsFile ? absolute.AbsoluteUri : null;
            try { return new Uri(new Uri(Path.GetFullPath(directory) + Path.DirectorySeparatorChar), value.Replace('\\', '/')).AbsoluteUri; }
            catch (UriFormatException) { return null; }
            catch (ArgumentException) { return null; }
        }
        string ImageHtml(string label, string value)
        {
            try
            {
                string href = Link(value); Uri uri;
                if (href == null || !Uri.TryCreate(href, UriKind.Absolute, out uri) || !uri.IsFile || uri.IsUnc) throw new InvalidDataException("로컬 그림만 지원합니다.");
                string extension = Path.GetExtension(uri.LocalPath).ToLowerInvariant();
                string mime = extension == ".png" ? "image/png" : extension == ".jpg" || extension == ".jpeg" ? "image/jpeg" : extension == ".gif" ? "image/gif" : extension == ".bmp" ? "image/bmp" : null;
                if (mime == null) throw new InvalidDataException("PNG, JPG, GIF, BMP 그림만 지원합니다.");
                FileInfo file = new FileInfo(uri.LocalPath); if (file.Length > MaxFileBytes || imageBytes + file.Length > 32 * 1024 * 1024) throw new InvalidDataException("그림 용량 제한을 넘었습니다.");
                byte[] bytes = File.ReadAllBytes(uri.LocalPath); imageBytes += bytes.Length;
                return "<img alt=\"" + Escape(label) + "\" src=\"data:" + mime + ";base64," + Convert.ToBase64String(bytes) + "\">";
            }
            catch (Exception e) { Warnings.Add("그림: " + label + ", " + e.Message); return "<span class=\"image-note\" title=\"" + Escape(e.Message) + "\">그림: " + Escape(label.Length == 0 ? value : label) + "</span>"; }
        }
    }
}
