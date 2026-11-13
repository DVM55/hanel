namespace IdCard.Hanel
{
    /// <summary>
    /// Popup hỏi xác nhận đồng ý chính sách xử lý dữ liệu cá nhân, hiện khi gửi đăng ký chứng thư số mà chưa đồng ý.
    /// Đoạn "CHÍNH SÁCH ĐIỀU KHOẢN" màu đỏ, gạch chân; bấm vào để xem chính sách.
    /// Trả về DialogResult.Yes khi người dùng bấm "TÔI ĐỒNG Ý".
    /// </summary>
    internal sealed class ConsentPromptForm : Form
    {
        private const string Message =
            "VUI LÒNG XÁC NHẬN ĐỒNG Ý VỚI CHÍNH SÁCH ĐIỀU KHOẢN XỬ LÝ BẢO VỆ DỮ LIỆU CÁ NHÂN CỦA EASYCA ĐỂ THỰC HIỆN ĐĂNG KÝ CHỨNG THƯ SỐ";
        private const string LinkText = "CHÍNH SÁCH ĐIỀU KHOẢN";

        public ConsentPromptForm(Action<IWin32Window>? openPolicy)
        {
            Text = "Xác nhận đồng ý";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Surface;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = new Font("Segoe UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
            ClientSize = new Size(900, 340);

            var lbl = new LinkLabel
            {
                Text = Message,
                Font = new Font("Segoe UI", 20F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = Theme.TextPrimary,
                LinkColor = Theme.Danger,
                ActiveLinkColor = Theme.Danger,
                VisitedLinkColor = Theme.Danger,
                LinkBehavior = LinkBehavior.AlwaysUnderline,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(30, 20),
                Size = new Size(840, 210),
                UseCompatibleTextRendering = true
            };
            int start = Message.IndexOf(LinkText, StringComparison.Ordinal);
            lbl.LinkArea = new LinkArea(start, LinkText.Length);
            lbl.LinkClicked += (_, _) => openPolicy?.Invoke(this);

            var btnAgree = MakeButton("TÔI ĐỒNG Ý", Theme.Primary, Color.White);
            btnAgree.Location = new Point(ClientSize.Width / 2 - 230, 250);
            btnAgree.DialogResult = DialogResult.Yes;

            var btnCancel = MakeButton("HỦY", Theme.SurfaceAlt, Theme.TextPrimary);
            btnCancel.Location = new Point(ClientSize.Width / 2 + 10, 250);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.FlatAppearance.BorderSize = 1;
            btnCancel.FlatAppearance.BorderColor = Theme.Border;

            Controls.Add(lbl);
            Controls.Add(btnAgree);
            Controls.Add(btnCancel);
            AcceptButton = btnAgree;
            CancelButton = btnCancel;
        }

        private static Button MakeButton(string text, Color back, Color fore)
        {
            var b = new Button
            {
                Text = text,
                BackColor = back,
                ForeColor = fore,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 15F, FontStyle.Bold, GraphicsUnit.Point),
                Size = new Size(220, 60),
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }
    }
}
