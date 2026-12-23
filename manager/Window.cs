using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VgThumbnail
{
    internal sealed class Window : Form
    {
        static readonly Color Ink = Color.FromArgb(22, 37, 62);
        static readonly Color Muted = Color.FromArgb(80, 100, 125);
        static readonly Color Accent = Color.FromArgb(25, 90, 203);
        static readonly Color Edge = Color.FromArgb(217, 225, 235);
        static readonly Color Paper = Color.FromArgb(241, 246, 252);

        readonly Label state, caption, note, description;
        readonly Button change, choose, check;
        readonly PictureBox preview;
        readonly Button refresh;
        string currentFile;
        int? lastRefresh;
        bool busy;

        internal Window(string file)
        {
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Face(14, false);
            BackColor = Color.White;
            ForeColor = Ink;
            Text = "VgThumbnail";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(692, 438);
            DoubleBuffered = true;
            KeyPreview = true;

            var logo = new PictureBox { Bounds = new Rectangle(27, 23, 36, 34), SizeMode = PictureBoxSizeMode.Zoom };
            using (var stream = GetType().Assembly.GetManifestResourceStream("logo"))
            using (var source = Image.FromStream(stream))
                logo.Image = new Bitmap(source);
            logo.Disposed += delegate { if (logo.Image != null) logo.Image.Dispose(); };
            Controls.Add(logo);
            AddText("JCD 立体缩略图", 76, 18, 300, 42, 23, Ink, true);
            check = new Button { Bounds = new Rectangle(391, 22, 111, 34), Text = "检测与修复",
                FlatStyle = FlatStyle.Flat, ForeColor = Accent, BackColor = Paper, Cursor = Cursors.Hand, Font = Face(14, true) };
            check.FlatAppearance.BorderSize = 0;
            check.Click += delegate
            {
                bool hadLegacy = Integration.HasLegacy;
                using (var dialog = new CheckWindow(Icon, lastRefresh)) dialog.ShowDialog(this);
                UpdateState();
                if (hadLegacy && !Integration.HasLegacy) RebuildPending();
            };
            Controls.Add(check);
            state = AddText("", 506, 23, 154, 31, 14, Ink, true);
            state.TextAlign = ContentAlignment.MiddleRight;

            Panel gallery = new Panel { Bounds = new Rectangle(30, 80, 304, 293), BackColor = Paper };
            Controls.Add(gallery);
            preview = new PictureBox { Bounds = new Rectangle(38, 13, 228, 228), SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand };
            gallery.Controls.Add(preview);
            using (var stream = GetType().Assembly.GetManifestResourceStream("demo"))
            using (var source = Image.FromStream(stream))
                preview.Image = new Bitmap(source);
            caption = AddText("示例 · 蓝宝石戒指", 0, 0, 0, 0, 13, Muted, false);
            gallery.Controls.Add(caption);
            caption.Bounds = new Rectangle(10, 249, 284, 32);
            caption.TextAlign = ContentAlignment.MiddleCenter;
            caption.AutoEllipsis = true;
            caption.UseMnemonic = false;

            AddText("在资源管理器中查看", 367, 87, 306, 34, 18, Ink, true);
            description = AddText("", 368, 129, 298, 76, 15, Muted, false);
            description.TextAlign = ContentAlignment.TopLeft;
            choose = MakeButton("选择 JCD 文件预览", 218);
            change = MakeButton("", 272);
            refresh = new Button { Bounds = new Rectangle(369, 322, 291, 25),
                Text = "刷新此文件的缩略图", Font = Face(13, true), ForeColor = Accent, Visible = false,
                BackColor = Paper, Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat };
            refresh.FlatAppearance.BorderSize = 0;
            refresh.Click += delegate
            {
                if (busy) return;
                if (currentFile != null && Integration.Current) RefreshThumbnail();
                else JobWindow.Pick(this, Integration.Current);
            };
            Controls.Add(refresh);
            note = AddText("", 349, 347, 332, 26, 13, Muted, false);
            note.TextAlign = ContentAlignment.MiddleCenter;

            var divider = new Panel { Bounds = new Rectangle(30, 395, 632, 1), BackColor = Edge };
            Controls.Add(divider);
            AddText("所有用户  ·  保留原来的双击打开方式", 29, 398, 434, 37, 12, Muted, false);
            var version = AddText("VgThumbnail   " + GetType().Assembly.GetName().Version.ToString(3), 471, 398, 191, 37, 12, Muted, false);
            version.TextAlign = ContentAlignment.MiddleRight;
            UpdateState();

            choose.Click += delegate { Open(); };
            preview.Click += delegate { Open(); };
            change.Click += delegate
            {
                bool enable = !Integration.Managed;
                string prompt = enable ? "启用 JCD 缩略图需要管理员权限，会影响这台电脑上的所有用户。继续吗？"
                    : "将为所有用户停用 JCD 缩略图，并扫描本机固定磁盘，清理当前账户的 JCD 预览。可随时停止扫描。原文件和其他类型的缩略图将保留。继续吗？";
                if (MessageBox.Show(this, prompt, "系统缩略图", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try
                {
                    Integration.RequestChange(enable);
                    if (!enable)
                    {
                        ClearPreview();
                        Integration.FinishDisable();
                        UpdateState();
                        JobWindow.ShowJob(this, false, null);
                    }
                }
                catch (Exception ex) { Warn(ex.Message); }
                UpdateState();
            };
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) ShowFile(files[0]);
            };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                if (e.Control && e.KeyCode == Keys.O) { e.Handled = true; Open(); }
            };
            FormClosed += delegate { if (preview.Image != null) preview.Image.Dispose(); };
            if (!Integration.Managed) ClearPreview();
            Shown += delegate
            {
                RebuildPending();
                if (file != null) ShowFile(file);
            };
        }

        void RebuildPending()
        {
            try { PostInstall.Pending(this, false); }
            catch (Exception) { Warn("未能自动刷新，请选择“按文件夹生成缩略图”。"); }
        }

        void ClearPreview()
        {
            var old = preview.Image;
            preview.Image = null;
            if (old != null) old.Dispose();
            currentFile = null;
            lastRefresh = null;
            caption.Text = "尚未选择模型";
        }

        static Font Face(int size, bool bold)
        {
            return new Font("Microsoft YaHei UI", size * 0.75f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }
        Label AddText(string text, int x, int y, int width, int height, int size, Color color, bool bold)
        {
            Label l = new Label { Text = text, Bounds = new Rectangle(x, y, width, height), Font = Face(size, bold),
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = color, BackColor = Color.Transparent };
            Controls.Add(l);
            return l;
        }
        Button MakeButton(string text, int y)
        {
            var b = new Button { Bounds = new Rectangle(369, y, 291, 43), Text = text, Font = Face(15, true),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            Controls.Add(b);
            return b;
        }
        static void Style(Button button, bool primary)
        {
            button.ForeColor = primary ? Color.White : Ink;
            button.BackColor = primary ? Accent : Color.White;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Edge;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(21, 73, 172) : Paper;
        }
        void UpdateState()
        {
            bool legacy = Integration.HasLegacy;
            bool active = Integration.Current && !legacy;
            bool managed = Integration.Managed;
            bool icons = Integration.IconsOnly;
            state.ForeColor = active && !icons ? Color.FromArgb(12, 126, 90) : Muted;
            state.Text = active ? (icons ? "●  系统仅显示图标" : "●  已启用") : (managed ? "●  待修复" : "○  未启用");
            description.Text = icons ? "请在文件夹选项的“查看”中取消勾选“始终显示图标，从不显示缩略图”。"
                : legacy && managed ? "检测到当前账户的旧版用户注册。请点击上方“检测与修复”处理旧版关联。"
                : active ? "打开存放 JCD 的文件夹，在“查看”中选择“大图标”或“超大图标”。首次加载后可按 F5 刷新。"
                : managed ? "系统的缩略图组件或关联不完整。请点击上方“检测与修复”。"
                : "已停用。可单独清理共享盘或其他文件夹中的 JCD 预览。手动预览不会写入文件夹缓存。";
            change.Text = managed ? "停用缩略图（管理员）" : "启用缩略图（管理员）";
            choose.Top = (managed ? 218 : 272) * ClientSize.Height / 438;
            change.Top = (managed ? 272 : 218) * ClientSize.Height / 438;
            Style(change, !managed);
            Style(choose, managed);
            refresh.Visible = !managed || (active && !icons);
            refresh.Text = !managed ? "按文件夹清理 JCD 预览" : currentFile == null ? "按文件夹生成缩略图" : "刷新此文件的缩略图";
            note.Text = !managed ? "仅清理当前账户的 JCD 缩略图" :
                !refresh.Visible ? "请先点击“检测与修复”" :
                currentFile == null ? "也可将 .jcd 文件拖入窗口预览" : "只刷新所选文件，保留其他缩略图缓存";
            AcceptButton = choose;
        }
        void Warn(string message)
        {
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        void Open()
        {
            if (busy) return;
            using (var d = new OpenFileDialog { Filter = "JewelCAD 模型 (*.jcd)|*.jcd", Title = "选择要预览的模型" })
                if (d.ShowDialog(this) == DialogResult.OK) ShowFile(d.FileName);
        }
        async void RefreshThumbnail()
        {
            if (busy || currentFile == null) return;
            busy = true;
            check.Enabled = choose.Enabled = change.Enabled = refresh.Enabled = false;
            note.Text = "正在请求 Windows 重新取图…";
            try
            {
                int hr = await Task.Run(() => Diagnostics.Request(currentFile, true));
                if (IsDisposed) return;
                lastRefresh = hr;
                note.Text = hr == 0 ? "Windows 已重新取图，请返回文件夹按 F5" :
                    "取图失败 0x" + hr.ToString("X8") + "，请点“检测与修复”";
            }
            catch (Exception e) { if (!IsDisposed) Warn(e.Message); }
            finally
            {
                busy = false;
                if (!IsDisposed) check.Enabled = choose.Enabled = change.Enabled = refresh.Enabled = true;
            }
        }
        async void ShowFile(string path)
        {
            if (busy) return;
            check.Enabled = choose.Enabled = change.Enabled = false;
            busy = true;
            refresh.Visible = false;
            note.Text = "正在生成立体图…";
            try
            {
                Bitmap next = await Task.Run(() => Payload.Preview(path, 512));
                if (IsDisposed) { next.Dispose(); return; }
                var old = preview.Image;
                preview.Image = next;
                if (old != null) old.Dispose();
                currentFile = Path.GetFullPath(path);
                lastRefresh = null;
                caption.Text = Path.GetFileName(path);
            }
            catch (Exception e) { if (!IsDisposed) Warn(e.Message); }
            finally
            {
                busy = false;
                if (!IsDisposed) { check.Enabled = choose.Enabled = change.Enabled = true; UpdateState(); }
            }
        }
    }
}
