using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VgThumbnail
{
    internal sealed class CheckWindow : Form
    {
        readonly Label title;
        readonly TextBox details;
        readonly Button action, copy, close;
        readonly int? lastRefresh;
        Diagnostics last;
        bool running;

        internal CheckWindow(Icon icon, int? priorRefresh)
        {
            lastRefresh = priorRefresh;
            Text = "检测与修复 · VgThumbnail";
            Icon = icon;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 10.5f);
            BackColor = Color.White;
            ForeColor = Color.FromArgb(22, 37, 62);
            ClientSize = new Size(526, 462);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;

            title = new Label { Bounds = new Rectangle(23, 15, 480, 41), TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Microsoft YaHei UI", 14, FontStyle.Bold) };
            details = new TextBox { Bounds = new Rectangle(26, 71, 475, 307), ReadOnly = true, Multiline = true,
                BackColor = Color.FromArgb(245, 248, 253), ForeColor = ForeColor, BorderStyle = BorderStyle.FixedSingle,
                ScrollBars = ScrollBars.Vertical, WordWrap = true, TabStop = false };
            action = new Button { Bounds = new Rectangle(23, 394, 185, 42), Text = "正在检测",
                ForeColor = Color.White, BackColor = Color.FromArgb(25, 90, 203), FlatStyle = FlatStyle.Flat };
            action.FlatAppearance.BorderSize = 0;
            copy = new Button { Bounds = new Rectangle(222, 394, 150, 42), Text = "复制检测结果", FlatStyle = FlatStyle.Flat };
            close = new Button { Bounds = new Rectangle(387, 394, 115, 42), Text = "关闭", FlatStyle = FlatStyle.Flat };
            copy.FlatAppearance.BorderColor = close.FlatAppearance.BorderColor = Color.FromArgb(201, 212, 230);
            Controls.AddRange(new Control[]{title, details, action, copy, close});
            close.Click += delegate { Close(); };
            copy.Click += delegate
            {
                try { Clipboard.SetText(title.Text + Environment.NewLine + details.Text); copy.Text = "已复制"; }
                catch (Exception) { details.Focus(); details.SelectAll(); }
            };
            action.Click += delegate
            {
                if (last != null && last.CanFill)
                {
                    JobWindow.Pick(this, true);
                }
                else if (last != null && last.Status == 14)
                {
                    if (MessageBox.Show(this, "是否让 Windows 显示缩略图？此设置影响当前用户的所有文件类型。",
                        "文件夹设置", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Run(2);
                }
                else if (last != null && last.Status == 17)
                {
                    if (MessageBox.Show(this, "仅清理此账户中由旧版 VgThumbnail 保存的缩略图注册。旧版文件可稍后通过“已安装的应用”卸载。继续吗？",
                        "清理旧版关联", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Run(3);
                }
                else if (last != null && last.CanRepair)
                {
                    if (MessageBox.Show(this, "修复需要管理员权限，会重新为所有用户注册 JCD 缩略图。继续吗？",
                        "管理员修复", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Run(1);
                }
                else Run(0);
            };
            Shown += delegate { Run(0); };
            CancelButton = close;
        }

        async void Run(int operation)
        {
            if (running) return;
            running = true;
            action.Enabled = copy.Enabled = false;
            copy.Text = "复制检测结果";
            title.Text = operation == 0 ? "正在检查缩略图…" : "正在修复并复检…";
            details.Text = "使用内置戒指模型检查本地渲染和 Windows 取图。" + Environment.NewLine +
                "检测不会读取你的模型，也不会上传数据。";
            try
            {
                var result = await Task.Run(() =>
                {
                    if (operation == 1) Integration.RequestChange(true);
                    if (operation == 3) Integration.ReleaseLegacy();
                    if (operation == 2) Integration.EnableThumbnails();
                    return Diagnostics.Run();
                });
                if (IsDisposed) return;
                last = result;
                title.Text = result.Heading;
                details.Text = result.Report;
                if (lastRefresh.HasValue)
                    details.AppendText(Environment.NewLine + Environment.NewLine + "上次单文件刷新    " +
                        (lastRefresh.Value == 0 ? "成功" : "失败  0x" + lastRefresh.Value.ToString("X8")));
                details.Select(0, 0);
                details.ScrollToCaret();
                action.Text = result.CanFill ? "按文件夹生成" : result.Status == 14 ? "开启系统缩略图" :
                    result.Status == 17 ? "清理旧版关联" : result.CanRepair ? "管理员修复" : "重新检测";
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                title.Text = "操作未完成";
                details.Text = ex is InvalidOperationException ? ex.Message :
                    "请检查安装目录和当前账户的写入权限。错误码 0x" + ex.HResult.ToString("X8");
                action.Text = "重新检测";
                last = null;
            }
            finally
            {
                running = false;
                if (!IsDisposed) { action.Enabled = copy.Enabled = true; close.Focus(); }
            }
        }
    }
}
