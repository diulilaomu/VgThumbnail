using System;
using System.Drawing;
using System.Windows.Forms;

namespace VgThumbnail
{
    internal sealed class JobWindow : Form
    {
        internal static void Pick(Form parent, bool generate)
        {
            using (var picker = new FolderBrowserDialog())
            {
                picker.Description = generate ? "生成此文件夹和子文件夹的 JCD 缩略图" :
                    "只清理此文件夹和子文件夹中已有的 JCD 缩略图";
                picker.ShowNewFolderButton = false;
                if (picker.ShowDialog(parent) == DialogResult.OK)
                    ShowJob(parent, generate, picker.SelectedPath);
            }
        }

        internal static void ShowJob(Form parent, bool generate, string folder)
        {
            RunJob(parent, new ThumbnailJob(generate, folder));
        }

        internal static void RunJob(Form parent, ThumbnailJob job)
        {
            using (var form = new JobWindow(parent == null ? Icon.ExtractAssociatedIcon(Application.ExecutablePath) : parent.Icon, job))
                form.ShowDialog(parent);
        }

        JobWindow(Icon icon, ThumbnailJob job)
        {
            Icon = icon;
            Text = job.Generate ? "生成 JCD 缩略图" : "清理 JCD 缩略图";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(22, 37, 62);
            Font = new Font("Microsoft YaHei UI", 10.5f);
            ClientSize = new Size(520, 272);
            var title = new Label { Bounds = new Rectangle(24, 17, 472, 37),
                Text = job.Rebuild ? "正在为已有预览重新取图…" : job.Generate ? "正在生成 JCD 缩略图…" : "正在清理当前账户的 JCD 缩略图…",
                Font = new Font("Microsoft YaHei UI", 13, FontStyle.Bold) };
            var progress = new ProgressBar { Bounds = new Rectangle(26, 65, 465, 7), Style = ProgressBarStyle.Marquee };
            var stats = new Label { Bounds = new Rectangle(24, 90, 478, 98) };
            var hint = new Label { Bounds = new Rectangle(24, 196, 332, 61),
                ForeColor = Color.FromArgb(80, 100, 125), Text = "可随时停止，已处理的项目会保留。不会修改原文件。" };
            var button = new Button { Bounds = new Rectangle(361, 196, 132, 42), Text = "停止",
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(25, 90, 203), ForeColor = Color.White };
            button.FlatAppearance.BorderSize = 0;
            Controls.AddRange(new Control[] { title, stats, progress, button, hint });
            var timer = new Timer { Interval = 200 };
            timer.Tick += delegate
            {
                stats.Text = job.Summary;
                if (!job.Done) return;
                timer.Stop();
                progress.Style = ProgressBarStyle.Continuous;
                progress.Value = job.Cancel || job.Error != null ? 0 : 100;
                title.Text = job.Error != null ? "未能完成任务" : job.Cancel ? "已停止" :
                    job.Failed != 0 ? "处理结束，部分文件未成功" : "处理结束";
                hint.Text = "返回资源管理器按 F5。离线文件和无权访问的目录会被跳过。";
                button.Text = "关闭";
                button.Enabled = true;
            };
            button.Click += delegate { Close(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (job.Done || e.CloseReason != CloseReason.UserClosing) return;
                job.Cancel = true;
                e.Cancel = true;
                button.Enabled = false;
                title.Text = "正在停止…";
            };
            FormClosed += delegate { timer.Dispose(); };
            Shown += delegate { timer.Start(); job.Start(); };
            CancelButton = button;
        }
    }
}
