using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MdView
{
    internal sealed class DocumentTab
    {
        internal string Path, Source, Fragment, RenderToken;
        internal string Query = "";
        internal int Zoom = 100, ScrollX, ScrollY, PendingReload, Retries;
        internal bool FindVisible;
        internal FileSystemWatcher Watcher;
        internal DocumentTabButton Button;
    }

    internal sealed class DocumentTabButton : ToolStripButton
    {
        readonly Action activate, close;
        bool closeGesture, removed;
        internal DocumentTabButton(string title, Action activate, Action close)
        {
            this.activate = activate; this.close = close;
            string label = title.Length > 22 ? title.Substring(0, 19) + "..." : title;
            Text = label.Replace("&", "&&"); Padding = new Padding(6, 1, 20, 1); Margin = new Padding(0, 0, 2, 0);
            AutoToolTip = false; AccessibleName = title; AccessibleDescription = "문서 탭. Ctrl+W로 닫기";
        }
        protected override void OnClick(EventArgs e) { if (!closeGesture && !removed) { base.OnClick(e); activate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            closeGesture = e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && e.X >= Width - 18);
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (closeGesture && (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && e.X >= Width - 18))) { removed = true; close(); return; }
            closeGesture = false;
            base.OnMouseUp(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Color color = Owner == null ? ForeColor : Owner.ForeColor;
            using (Pen pen = new Pen(color, 1.1F))
            {
                int x = Width - 11, y = Height / 2;
                e.Graphics.DrawLine(pen, x - 3, y - 3, x + 3, y + 3); e.Graphics.DrawLine(pen, x + 3, y - 3, x - 3, y + 3);
            }
        }
    }
}
