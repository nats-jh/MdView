using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MdView
{
    internal sealed class AppDialog : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
        readonly bool dark;
        readonly Font headingFont, dialogFont;
        readonly Icon appIcon;
        readonly TextBox details;
        readonly Button accept, cancel;
        readonly LinkLabel detailsLink;

        internal AppDialog(bool dark, string title, string message, string detail, bool confirm, string acceptText)
        {
            this.dark = dark; Name = "appDialog"; Text = "MdView";
            ClientSize = new Size(440, 224); AutoScaleMode = AutoScaleMode.Dpi;
            dialogFont = new Font("Malgun Gothic", 9F); Font = dialogFont; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            BackColor = dark ? Color.FromArgb(29, 37, 50) : Color.FromArgb(248, 250, 252);
            ForeColor = dark ? Color.FromArgb(225, 234, 247) : Color.FromArgb(35, 55, 82);
            using (System.IO.Stream stream = typeof(Program).Assembly.GetManifestResourceStream("app.ico"))
            using (Icon icon = new Icon(stream)) { appIcon = (Icon)icon.Clone(); Icon = appIcon; }
            Label heading = new Label(); heading.Name = "heading"; heading.Text = title;
            headingFont = new Font(Font.FontFamily, 12F, FontStyle.Bold); heading.Font = headingFont; heading.Bounds = new Rectangle(24, 22, 392, 28);
            TextBox body = TextArea(message); body.Name = "message"; body.Bounds = new Rectangle(24, 62, 392, 96);
            body.ScrollBars = ScrollBars.None;
            details = TextArea(detail ?? ""); details.Name = "details"; details.Visible = false;
            details.Bounds = new Rectangle(24, 166, 392, 128); details.BorderStyle = BorderStyle.None;
            details.BackColor = dark ? Color.FromArgb(23, 29, 39) : Color.White;
            detailsLink = new LinkLabel(); detailsLink.Text = "자세히"; detailsLink.AutoSize = true; detailsLink.LinkBehavior = LinkBehavior.HoverUnderline;
            detailsLink.Visible = !String.IsNullOrWhiteSpace(detail);
            detailsLink.LinkColor = detailsLink.ActiveLinkColor = detailsLink.VisitedLinkColor = dark ? Color.FromArgb(167, 182, 202) : Color.FromArgb(82, 97, 118);
            detailsLink.LinkClicked += delegate
            {
                details.Visible = !details.Visible; detailsLink.Text = details.Visible ? "접기" : "자세히";
                ClientSize = new Size(ClientSize.Width, details.Visible ? 360 : 224); ArrangeButtons();
            };
            accept = MakeButton(String.IsNullOrEmpty(acceptText) ? "확인" : acceptText, DialogResult.OK);
            cancel = MakeButton("취소", DialogResult.Cancel); cancel.Visible = confirm;
            cancel.BackColor = BackColor; cancel.FlatAppearance.BorderSize = 0;
            AcceptButton = accept; CancelButton = confirm ? cancel : accept;
            Controls.AddRange(new Control[] { heading, body, details, detailsLink, accept, cancel }); ArrangeButtons();
        }
        TextBox TextArea(string text)
        {
            TextBox box = new TextBox(); box.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            box.Multiline = true; box.ReadOnly = true; box.BorderStyle = BorderStyle.None;
            box.ScrollBars = ScrollBars.Vertical; box.BackColor = BackColor; box.ForeColor = ForeColor; box.TabStop = false;
            return box;
        }
        Button MakeButton(string text, DialogResult result)
        {
            Button button = new Button(); button.Text = text; button.DialogResult = result;
            button.Size = new Size(84, 30); button.FlatStyle = FlatStyle.Flat; button.BackColor = dark ? Color.FromArgb(43, 56, 75) : Color.FromArgb(229, 236, 244); button.ForeColor = ForeColor;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = dark ? Color.FromArgb(52, 67, 88) : Color.FromArgb(227, 235, 245);
            return button;
        }
        void ArrangeButtons()
        {
            int y = ClientSize.Height - 50;
            accept.Location = new Point(ClientSize.Width - 108, y); cancel.Location = new Point(ClientSize.Width - 200, y);
            detailsLink.Location = new Point(24, y + 6);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int value = dark ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref value, sizeof(int)); }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { if (headingFont != null) headingFont.Dispose(); if (dialogFont != null) dialogFont.Dispose(); if (appIcon != null) appIcon.Dispose(); }
        }
        internal static DialogResult Show(IWin32Window owner, bool dark, string title, string message, string details = null, bool confirm = false, string acceptText = null)
        {
            using (AppDialog dialog = new AppDialog(dark, title, message, details, confirm, acceptText))
            {
                Form parent = owner as Form; if (parent != null) dialog.TopMost = parent.TopMost;
                return owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            }
        }
    }
}
