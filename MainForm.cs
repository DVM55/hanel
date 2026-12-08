using AForge.Video.DirectShow;
using log4net;
using Microsoft.VisualBasic.Logging;
using Org.BouncyCastle.Crypto.Paddings;
using RAR.IdCard.Sdk.Qrcode;
using RAR.IdCard.Sdk.Reader;
using RAR.IdCard.Sdk.Reader.HN212;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace IdCard.Hanel
{
    public partial class MainForm : Form
    {
        // VnPcscReader _reader = new VnPcscReader();
        VnHn212Reader _reader = new VnHn212Reader();
        Timer _timer = new Timer();
        Stopwatch _stw = new Stopwatch();
        readonly AppSettings _settings = AppSettings.Load();
        int? _lastMatchScore;
        // Dữ liệu thẻ của lần đọc thành công gần nhất, null khi chưa đọc hoặc đã xoá form
        CardFullData? _cardData;
        string _readerSerial = "";
        // Thẻ đang nằm trong đầu đọc (theo sự kiện cắm/rút thẻ)
        bool _cardPresent;
        byte[]? _ocrFrontBts;
        byte[]? _ocrBackBts;
        // QR trên thẻ của lần cắm thẻ hiện tại (ưu tiên giải mã từ ảnh mặt sau), null khi chưa quét được
        QrResult? _qrData;
        // Vân tay đã thu: mã ngón (1-10) -> ảnh
        Dictionary<int, byte[]> _fingers = new();
        byte[]? _ChipFaceBts = null;
        byte[]? _CamFaceBts = null;
        // Kết quả so khớp hiển thị đè lên ảnh chụp
        readonly Label lblMatchResult = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Visible = false
        };
        /// <summary>Trang chính sách bảo mật mở khi bấm vào "chính sách, điều khoản" ở ô đồng ý.</summary>
        private const string PrivacyPolicyUrl = "https://softdreams.vn/chinh-sach-bao-mat";

        public MainForm()
        {
            InitializeComponent();
            // Icon trên thanh tiêu đề/taskbar lấy từ icon của exe (app.ico)
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            picCamera.Controls.Add(lblMatchResult);
            lblMatchResult.Click += btnFaceMatching_Click;
            HideNonEditableSettings();
            Resize += (s, e) => ApplyResponsiveLayout();
            _webhookPassMask = new PasswordMask(txtWebhookPass, () => _settings.GetWebhookPassword());
            _hisPassMask = new PasswordMask(txtHisPass, () => _settings.GetHisPassword());
            // Áp sau khi WinForms đã tự co giãn theo DPI để tránh nhân tỉ lệ hai lần
            Shown += (s, e) => { _layoutReady = true; ApplyResponsiveLayout(); };
            // Đăng ký sau khi có handle để BeginInvoke được; link mở app lần đầu sẽ được phát ngay lúc này
            Shown += (s, e) => DeepLink.Received += OnDeepLink;
        }

        /// <summary>
        /// Xử lý link hanelekyc://... (xem DeepLink). Không cho link đổi cấu hình webhook:
        /// trang web bất kỳ đều gọi được link nên nếu cho đổi sẽ bị lấy cắp dữ liệu CCCD.
        /// </summary>
        private void OnDeepLink(DeepLinkRequest req)
        {
            if (IsDisposed)
                return;
            if (InvokeRequired)
            {
                try { BeginInvoke(() => OnDeepLink(req)); } catch (Exception) { }
                return;
            }

            WriteLog($"DeepLink: {req.RawUrl}");
            BringToFrontWindow();
            switch (req.Action)
            {
                case "open":
                    break;
                case "read":
                    // Xoá dữ liệu lần đọc trước để sẵn sàng đọc thẻ mới
                    ResetFormInfo();
                    _transactionId = ParseTransactionId(req.Get("transactionId"));
                    WriteLog($"DeepLink: transactionId={_transactionId ?? "(null)"}");
                    break;
                default:
                    WriteLog($"DeepLink: action không hỗ trợ '{req.Action}'");
                    break;
            }
        }

        private string? _transactionId;

        private string? ParseTransactionId(string? value)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value))
                return null;
            else
                return value;
            WriteLog($"DeepLink: transactionId không hợp lệ, bỏ qua: {value}");
            return null;
        }

        private void BringToFrontWindow()
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Show();
            // Bật/tắt TopMost để Windows chịu đưa cửa sổ lên trên cùng
            TopMost = true;
            TopMost = false;
            Activate();
        }

        private bool _layoutReady;
        private bool? _compactHeight;
        private bool? _compactWidth;

        /// <summary>
        /// Thu gọn bố cục cho màn hình laptop (cửa sổ thấp/hẹp), giữ nguyên bố cục gốc trên màn hình lớn.
        /// </summary>
        private void ApplyResponsiveLayout()
        {
            if (!_layoutReady || WindowState == FormWindowState.Minimized)
                return;
            float k = DeviceDpi / 96f;
            int S(int v) => (int)Math.Round(v * k);
            bool shortH = ClientSize.Height < S(820);
            bool narrow = ClientSize.Width < S(1300);
            if (_compactHeight == shortH && _compactWidth == narrow)
                return;
            _compactHeight = shortH;
            _compactWidth = narrow;

            SuspendLayout();
            pnlBody.Padding = new Padding(S(shortH ? 10 : 20));
            cardMain.Padding = shortH ? new Padding(S(20), S(8), S(20), S(10)) : new Padding(S(28), S(16), S(28), S(20));

            tlpMain.RowStyles[0].Height = S(shortH ? 48 : 56);
            tlpMain.RowStyles[1].Height = S(shortH ? 13 : 21);
            pnlSeparator.Margin = new Padding(0, S(shortH ? 6 : 10), 0, S(shortH ? 6 : 10));

            int btnTop = S(shortH ? 2 : 6);
            btnSend.Margin = new Padding(0, btnTop, 0, 0);
            btnFingerMain.Margin = new Padding(0, btnTop, S(8), 0);
            btnSettings.Margin = new Padding(0, btnTop, S(8), 0);
            lbStatusMessage.Margin = new Padding(0, S(shortH ? 6 : 10), S(16), 0);
            spinner.Margin = new Padding(0, S(shortH ? 6 : 10), 0, 0);

            tlpInfo.RowStyles[0].Height = S(shortH ? 30 : 40);
            tlpInfo.RowStyles[6].Height = S(shortH ? 30 : 40);
            tlpInfo.ColumnStyles[0].Width = S(narrow ? 190 : 240);
            tlpFields.RowStyles[0].Height = S(shortH ? 30 : 40);
            tlpFields.RowStyles[3].Height = S(shortH ? 30 : 40);
            tlpFields.ColumnStyles[0].Width = S(narrow ? 130 : 160);
            tlpFields.ColumnStyles[3].Width = S(narrow ? 130 : 160);
            ResumeLayout(true);
            LayoutStatusPair(pnlDevice, label4, lbDeviceState);
            LayoutStatusPair(pnlSerial, label6, lbReaderStatus);
            LayoutStatusPair(pnlCamera, lblCamera, lbCameraName, cbFaceCameras);
        }

        /// <summary>Nhãn vừa khít chữ, giá trị đặt ngay sau với khoảng cách cố định và giãn theo độ rộng cột.</summary>
        private void LayoutStatusPair(Panel pnl, Label caption, params Control[] values)
        {
            int gap = (int)Math.Round(12 * DeviceDpi / 96f);
            int h = pnl.ClientSize.Height;
            caption.SetBounds(0, 0, caption.PreferredWidth, h);
            int left = caption.Right + gap;
            int width = Math.Max(0, pnl.ClientSize.Width - left - gap);
            foreach (var v in values)
            {
                v.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
                if (v is ComboBox)
                    v.SetBounds(left, (h - v.Height) / 2, width, v.Height);
                else
                    v.SetBounds(left, 0, width, h);
            }
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            cbOcrMode.SelectedIndex = 0; //ThanhNV test vietin
            cbReaderTypes.SelectedIndex = 0;
            cbAntiSpoofing.SelectedIndex = 0;
            // Chụp ảnh 2 mặt mỗi lần cắm thẻ để lấy QR mặt sau, bổ sung các trường chip còn thiếu
            cbProcessStep.SelectedIndex = 2;
            _timer.Tick += _timer_Tick;
            _timer.Interval = 5;
            ResetFormInfo();
            txtWebhookUrl.Text = _settings.WebhookUrl;
            txtWebhookUser.Text = _settings.WebhookUser;
            txtWebhookUrlV2.Text = _settings.WebhookUrlV2;
            txtHisUser.Text = _settings.HisUser;
            chkAutoCompare.Checked = _settings.AutoCompareFace;
            numMatchThreshold.Value = Math.Clamp(_settings.FaceMatchThreshold, (int)numMatchThreshold.Minimum, (int)numMatchThreshold.Maximum);
            chkAutocapture.Checked = _settings.AutoCaptureFace;
            numFaceDurationTime.Value = Math.Clamp(_settings.AutoCaptureFaceMinimumMs, (int)numFaceDurationTime.Minimum, (int)numFaceDurationTime.Maximum);
            numFaceDurationTime.Enabled = chkAutocapture.Checked;
            chkDetectFace.Checked = _settings.CaptureFaceDetectFace;
            chkShowTimeout.Checked = _settings.CaptureFaceShowTimeout;
            numFaceTimeout.Value = Math.Clamp(_settings.CaptureFaceTimeoutMs, (int)numFaceTimeout.Minimum, (int)numFaceTimeout.Maximum);
            chkRegisterCert.Checked = _settings.RegisterCertificate;
            chkCollectFinger.Checked = _settings.CollectFingerprint;
            chkAutoCloseTool.Checked = _settings.AutoCloseTool;
            chkSendToHis.Checked = _settings.SendToHis;
            LayoutCertOptions();
            ApplyCollectMode();
            ShowPasswordMask();
            SetStatusMessage("ĐANG TÌM THIẾT BỊ...", Theme.Navy, true);
            InitReader();
            ActiveControl = null;
            // Load camera list
            // btnRefreshCamera_Click(new object(), new EventArgs());
        }

        private void _timer_Tick(object? sender, EventArgs e)
        {
            lbTime.Text = $"{_stw.Elapsed.ToString(@"ss\.fff")} s";
            LoadExternalCameras();
        }

        private void ResetFormInfo()
        {
            _timer.Stop();
            _stw.Stop();
            lbTime.Text = "00.000 s";


            //Personal infor
            txtDocumentNumber.Text = "Số CCCD: ";
            txtDateOfBirth.Text = "Ngày sinh: ";
            txtIssueDate.Text = "Ngày cấp: ";
            txtPreviousNumber.Text = "Số CMND: ";
            txtName.Text = "Họ và tên: ";
            txtSex.Text = "Giới tính: ";
            txtNationality.Text = "Quốc tịch: ";
            txtNation.Text = "Dân tộc: ";
            txtReligion.Text = "Tôn giáo: ";
            txtHometown.Text = "Quê quán: ";
            txtAddress.Text = "Địa chỉ: ";
            txtCharacter.Text = "Nhận dạng: ";
            txtExpiredDate.Text = "Ngày hết hạn: ";
            txtFatherName.Text = "Họ tên bố: ";
            txtMotherName.Text = "Họ tên mẹ: ";
            txtPartnerName.Text = "Vợ/Chồng: ";
            txtMRZ.Text = "MRZ: ";
            txtDSCert.Text = "";

            //Chip image
            picChipImage.Image = null;
            _fingers.Clear();
            picIdcardFront.Image = null;
            pictureIdcardBack.Image = null;
            _ChipFaceBts = null;
            _cardData = null;
            _ocrFrontBts = null;
            _ocrBackBts = null;
            _qrData = null;

            lblMatchResult.Visible = false;
        }

        private void SetStatusMessage(string text, Color color, bool busy)
        {
            lbStatusMessage.Text = text;
            lbStatusMessage.ForeColor = color;
            spinner.Active = busy;
        }

        /// <summary>
        /// Màn Cài đặt chỉ cho sửa cấu hình gửi dữ liệu (eKYC/HIS): ẩn mục Đọc thẻ, Camera khuôn mặt
        /// (vẫn lấy theo .env / settings.json) và đẩy các mục gửi dữ liệu lên chỗ trống.
        /// </summary>
        private void HideNonEditableSettings()
        {
            var editable = new HashSet<Control>
            {
                pnlSettingsLine, lblSettingsTitle,
                lblSecWebhook, lblWebhookUrl, txtWebhookUrl, lblWebhookUser, txtWebhookUser, lblWebhookPass, txtWebhookPass
                // Mục HIS (url / tài khoản / mật khẩu) đặt dưới ô tích "Gửi thông tin dữ liệu về HIS", ẩn hiện theo ô tích
            };
            // Khoảng cách giữa các mục lấy theo bố cục sẵn có (đã co giãn theo DPI)
            int sectionGap = lblSecHis.Top - txtWebhookPass.Top;
            int headerGap = lblWebhookUrlV2.Top - lblSecHis.Top;
            int shift = lblSecWebhook.Top - lblSecRead.Top;
            foreach (Control c in pnlSettings.Controls)
            {
                if (!editable.Contains(c))
                    c.Visible = false;
                else if (c != pnlSettingsLine && c != lblSettingsTitle)
                    c.Top -= shift;
            }

            // Mục so khớp khuôn mặt: cho chỉnh tỷ lệ so khớp tối thiểu, đặt dưới mục eKYC
            lblSecCamera.Text = "SO KHỚP KHUÔN MẶT";
            lblSecCamera.Visible = true;
            lblSecCamera.Location = new Point(lblSecWebhook.Left, txtWebhookPass.Top + sectionGap);
            lblMatchThreshold.Visible = true;
            lblMatchThreshold.Location = new Point(lblWebhookUrlV2.Left, lblSecCamera.Top + headerGap);
            lblMatchThreshold.Width = txtWebhookUrlV2.Right - numMatchThreshold.Width - lblWebhookUrlV2.Left - 8;
            numMatchThreshold.Visible = true;
            numMatchThreshold.Location = new Point(txtWebhookUrlV2.Right - numMatchThreshold.Width, lblMatchThreshold.Top);
            numMatchThreshold.Maximum = 100;

            // Đăng ký chứng thư số (bỏ tích = chỉ thu thập thông tin), bên trong có tùy chọn thu thập vân tay:
            // đặt dưới tỷ lệ so khớp khuôn mặt, ô vân tay thụt vào như mục con
            chkRegisterCert.AutoSize = true;
            chkRegisterCert.Font = chkAutoCompare.Font;
            chkRegisterCert.Location = new Point(lblWebhookUrlV2.Left, numMatchThreshold.Bottom + headerGap / 2);
            pnlSettings.Controls.Add(chkRegisterCert);
            chkCollectFinger.AutoSize = true;
            chkCollectFinger.Font = chkAutoCompare.Font;
            chkCollectFinger.Location = new Point(chkRegisterCert.Left + 24, chkRegisterCert.Top + chkRegisterCert.PreferredSize.Height + 6);
            pnlSettings.Controls.Add(chkCollectFinger);
            // Gửi dữ liệu về HIS: mục con của Đăng ký chứng thư số, thụt vào ngang ô vân tay
            chkSendToHis.AutoSize = true;
            chkSendToHis.Font = chkAutoCompare.Font;
            chkSendToHis.Location = new Point(chkCollectFinger.Left, chkCollectFinger.Top + chkCollectFinger.PreferredSize.Height + 6);
            pnlSettings.Controls.Add(chkSendToHis);
            // Cấu hình HIS (Webhook url / Tài khoản / Mật khẩu): thụt vào theo ô Gửi HIS, ô nhập giữ cột như mục eKYC,
            // giãn dòng theo bố cục sẵn có (đã co giãn theo DPI)
            _hisRowGap = lblHisUser.Top - lblWebhookUrlV2.Top;
            foreach (var (lbl, txt) in new[] { (lblWebhookUrlV2, txtWebhookUrlV2), (lblHisUser, txtHisUser), (lblHisPass, txtHisPass) })
            {
                lbl.Left = chkSendToHis.Left + 18;
                lbl.Width = Math.Max(0, txt.Left - lbl.Left - 4);
            }
            // Tự động đóng tool khi hoàn tất: ngang hàng ô Đăng ký chứng thư số, vị trí tính trong LayoutCertOptions
            chkAutoCloseTool.AutoSize = true;
            chkAutoCloseTool.Font = chkAutoCompare.Font;
            chkAutoCloseTool.Left = chkRegisterCert.Left;
            pnlSettings.Controls.Add(chkAutoCloseTool);

            chkRegisterCert.CheckedChanged += (s, e) => LayoutCertOptions();
            chkSendToHis.CheckedChanged += (s, e) => LayoutCertOptions();
            LayoutCertOptions();
        }

        private int _hisRowGap;

        /// <summary>Bật đăng ký chứng thư số và tích gửi dữ liệu về HIS: cần cấu hình HIS.</summary>
        private bool HisSettingsActive => chkRegisterCert.Checked && chkSendToHis.Checked;

        /// <summary>
        /// Bố cục mục Đăng ký chứng thư số: bỏ tích thì khóa các mục con (vân tay, gửi HIS);
        /// ô cấu hình HIS chỉ hiện khi đăng ký chứng thư số + tích gửi HIS (ẩn vẫn giữ giá trị đã lưu);
        /// ô tự động đóng tool đặt dưới cùng.
        /// </summary>
        private void LayoutCertOptions()
        {
            chkCollectFinger.Enabled = chkRegisterCert.Checked;
            chkSendToHis.Enabled = chkRegisterCert.Checked;
            bool show = HisSettingsActive;
            int rowGap = _hisRowGap;
            int top = chkSendToHis.Top + chkSendToHis.PreferredSize.Height + 8;
            foreach (var (lbl, txt) in new[] { (lblWebhookUrlV2, txtWebhookUrlV2), (lblHisUser, txtHisUser), (lblHisPass, txtHisPass) })
            {
                lbl.Visible = txt.Visible = show;
                lbl.Top = txt.Top = top;
                if (show)
                    top += rowGap;
            }
            chkAutoCloseTool.Top = top;
            // Màn Cài đặt đang mở thì co giãn chiều cao theo nội dung
            if (pnlSettings.Parent is Form dlg && dlg != this)
                dlg.ClientSize = new Size(dlg.ClientSize.Width, SettingsDialogHeight);
        }

        /// <summary>Chiều cao màn Cài đặt: vừa đủ nội dung (mục cuối là ô tự động đóng tool) + thanh nút Lưu.</summary>
        private int SettingsDialogHeight =>
            Math.Max(340, chkAutoCloseTool.Top + chkAutoCloseTool.PreferredSize.Height + 24 + 54);

        /// <summary>Checkbox cài đặt: hoàn tất (đăng ký chứng thư số / thu thập thông tin thành công) thì tự đóng tool, bỏ tích thì reset để quét người tiếp theo.</summary>
        private readonly CheckBox chkAutoCloseTool = new()
        {
            Text = "Tự động đóng tool khi hoàn tất",
            UseVisualStyleBackColor = true
        };

        /// <summary>Checkbox cài đặt: gửi thông tin dữ liệu về HIS sau khi gửi eKYC thành công.</summary>
        private readonly CheckBox chkSendToHis = new()
        {
            Text = "Gửi thông tin dữ liệu về HIS",
            UseVisualStyleBackColor = true
        };

        /// <summary>Checkbox cài đặt: đăng ký chứng thư số. Bỏ tích thì chỉ gửi thông tin thẻ (không chụp ảnh, không vân tay, không ký), vẫn hỏi đồng ý chính sách.</summary>
        private readonly CheckBox chkRegisterCert = new()
        {
            Text = "Đăng ký chứng thư số",
            UseVisualStyleBackColor = true
        };

        /// <summary>Checkbox cài đặt (con của Đăng ký chứng thư số): bắt buộc thu thập vân tay trước khi gửi.</summary>
        private readonly CheckBox chkCollectFinger = new()
        {
            Text = "Thu thập vân tay",
            UseVisualStyleBackColor = true
        };

        /// <summary>Không đăng ký chứng thư số: chỉ thu thập thông tin thẻ.</summary>
        private bool CollectInfoOnly => !_settings.RegisterCertificate;

        /// <summary>Thu vân tay chỉ khi đăng ký chứng thư số và bật tùy chọn thu thập vân tay.</summary>
        private bool FingerprintEnabled => _settings.RegisterCertificate && _settings.CollectFingerprint;

        private string SendButtonText => CollectInfoOnly ? "THU THẬP THÔNG TIN" : "ĐĂNG KÝ CHỨNG THƯ SỐ";

        /// <summary>Theo cấu hình: ẩn nút Vân tay khi không thu vân tay, đổi nhãn nút gửi.</summary>
        private void ApplyCollectMode()
        {
            btnFingerMain.Visible = FingerprintEnabled;
            if (!_sending)
                btnSend.Text = SendButtonText;
        }

        private void btnSettings_Click(object sender, EventArgs e)
        {
            using var dlg = new Form
            {
                Text = "Cài đặt cấu hình",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = Color.White,
                Font = this.Font,
                ClientSize = new Size(560, 340)
            };
            dlg.ClientSize = new Size(dlg.ClientSize.Width, SettingsDialogHeight);

            var btnCloseDlg = new Button
            {
                Text = "Lưu",
                DialogResult = DialogResult.OK,
                BackColor = Color.FromArgb(21, 101, 192),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                Size = new Size(100, 34),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnCloseDlg.FlatAppearance.BorderSize = 0;
            var pnlFooter = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.FromArgb(243, 246, 250) };
            btnCloseDlg.Location = new Point(pnlFooter.Width - btnCloseDlg.Width - 16, 10);
            pnlFooter.Controls.Add(btnCloseDlg);
            dlg.AcceptButton = btnCloseDlg;
            dlg.CancelButton = btnCloseDlg;

            // Mượn panel cài đặt sẵn có để giữ nguyên control, giá trị và sự kiện
            Controls.Remove(pnlSettings);
            pnlSettingsLine.Visible = false;
            pnlSettings.Dock = DockStyle.Fill;
            pnlSettings.Visible = true;
            dlg.Controls.Add(pnlSettings);
            dlg.Controls.Add(pnlFooter);
            try
            {
                dlg.FormClosing += (s, ev) =>
                {
                    foreach (var (box, name) in new[] { (txtWebhookUrl, "Webhook v1"), (txtWebhookUrlV2, "Webhook v2") })
                    {
                        string url = box.Text.Trim();
                        if (url.Length > 0 && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
                        {
                            MessageBox.Show(dlg, $"{name} không hợp lệ (phải bắt đầu bằng http:// hoặc https://)!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            box.Focus();
                            ev.Cancel = true;
                            return;
                        }
                    }
                    // Tích gửi dữ liệu về HIS thì bắt buộc nhập đủ url, tài khoản, mật khẩu HIS
                    if (HisSettingsActive)
                    {
                        var missing = new List<string>();
                        if (string.IsNullOrWhiteSpace(txtWebhookUrlV2.Text)) missing.Add("- Webhook url HIS");
                        if (string.IsNullOrWhiteSpace(txtHisUser.Text)) missing.Add("- Tài khoản HIS");
                        if (string.IsNullOrEmpty(_hisPassMask.CurrentPassword)) missing.Add("- Mật khẩu HIS");
                        if (missing.Count > 0)
                        {
                            MessageBox.Show(dlg, "Đã tích gửi dữ liệu về HIS, vui lòng nhập:\n" + string.Join("\n", missing),
                                "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            (missing[0].Contains("url") ? txtWebhookUrlV2 : missing[0].Contains("Tài khoản") ? txtHisUser : txtHisPass).Focus();
                            ev.Cancel = true;
                            return;
                        }
                    }
                };
                dlg.ShowDialog(this);
                SaveWebhookSettings();
            }
            finally
            {
                dlg.Controls.Remove(pnlSettings);
                pnlSettings.Visible = false;
                Controls.Add(pnlSettings);
            }
        }

        private void SaveWebhookSettings()
        {
            _settings.WebhookUrl = txtWebhookUrl.Text.Trim();
            _settings.WebhookUser = txtWebhookUser.Text.Trim();
            _settings.WebhookUrlV2 = txtWebhookUrlV2.Text.Trim();
            _settings.HisUser = txtHisUser.Text.Trim();
            _settings.AutoCompareFace = chkAutoCompare.Checked;
            _settings.FaceMatchThreshold = (int)numMatchThreshold.Value;
            _settings.AutoCaptureFace = chkAutocapture.Checked;
            _settings.AutoCaptureFaceMinimumMs = (int)numFaceDurationTime.Value;
            _settings.CaptureFaceDetectFace = chkDetectFace.Checked;
            _settings.CaptureFaceShowTimeout = chkShowTimeout.Checked;
            _settings.CaptureFaceTimeoutMs = (int)numFaceTimeout.Value;
            _settings.RegisterCertificate = chkRegisterCert.Checked;
            _settings.CollectFingerprint = chkCollectFinger.Checked;
            _settings.SendToHis = chkSendToHis.Checked;
            _settings.AutoCloseTool = chkAutoCloseTool.Checked;
            ApplyCollectMode();
            _settings.SetWebhookPassword(_webhookPassMask.CurrentPassword);
            _settings.SetHisPassword(_hisPassMask.CurrentPassword);
            _settings.UserConfigured = true;
            try
            {
                _settings.Save();
                ShowPasswordMask();
            }
            catch (Exception ex)
            {
                WriteLog($"SaveSettings: {ex}");
                MessageBox.Show("Không lưu được cấu hình: " + ErrorText.Translate(ex.Message), "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private PasswordMask _webhookPassMask = null!;
        private PasswordMask _hisPassMask = null!;

        private void ShowPasswordMask()
        {
            _webhookPassMask.Show();
            _hisPassMask.Show();
        }

        /// <summary>
        /// Ô mật khẩu đã lưu chỉ hiển thị dạng 8 dấu *, không lộ nội dung và độ dài;
        /// gõ ký tự / dán thì thay toàn bộ mặt nạ bằng mật khẩu mới, Backspace / Delete thì xóa mật khẩu đã lưu.
        /// </summary>
        private sealed class PasswordMask
        {
            private const string Mask = "********";
            private readonly TextBox _box;
            private readonly Func<string> _getSaved;
            private bool _masked;

            public PasswordMask(TextBox box, Func<string> getSaved)
            {
                _box = box;
                _getSaved = getSaved;
                box.ContextMenuStrip = new ContextMenuStrip();
                box.Enter += (_, _) =>
                {
                    if (_masked)
                        box.BeginInvoke(new Action(box.SelectAll));
                };
                box.KeyDown += (_, e) =>
                {
                    if (!_masked)
                        return;
                    if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
                    {
                        Clear();
                        e.SuppressKeyPress = true;
                    }
                    else if ((e.Control && e.KeyCode == Keys.V) || (e.Shift && e.KeyCode == Keys.Insert))
                        Clear();
                };
                box.KeyPress += (_, e) =>
                {
                    if (_masked && !char.IsControl(e.KeyChar))
                        Clear();
                };
            }

            /// <summary>
            /// Mật khẩu cần lưu: ô đang hiện mặt nạ nghĩa là người dùng không đổi mật khẩu,
            /// vẫn trả về mật khẩu hiện tại (có thể đang lấy từ .env) vì sau khi lưu sẽ không đọc .env nữa.
            /// </summary>
            public string CurrentPassword => _masked ? _getSaved() : _box.Text;

            public void Show()
            {
                _masked = !string.IsNullOrEmpty(_getSaved());
                _box.Text = _masked ? Mask : "";
            }

            private void Clear()
            {
                _masked = false;
                _box.Text = "";
            }
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            this.Close();
        }
        private void OnEvent(object sender, StatusEventArgs e)
        {
            switch (e.EventName)
            {
                case EVENT_NAMES.READER:
                    ProcessReaderEvent(e as StatusEventReaderArgs);
                    break;
                case EVENT_NAMES.CARD:
                    ProcessCardEvent(e as StatusEventCardArgs);
                    break;
                case EVENT_NAMES.READ:
                    ProcessReadEvent(e as StatusEventReadArgs);
                    break;
                case EVENT_NAMES.SCAN:
                    ProcessScanEvent(e as ScanEventArgs);
                    break;
                case EVENT_NAMES.READER_CAMERA:
                    ProcessCameraEvent(e as StatusEventCameraArgs);
                    break;
                case EVENT_NAMES.FINGER_PRINT:
                    break;
            }
        }
        private void InitReader()
        {
            /*Register all reader status event*/
            _reader.OnStatusChanged += Reader_OnStatusChanged;

            // var config = new VnPcscsConfig();
            var config = new VnHn212Config();

            /* set this to false: input access code or scan & read as required
             * true: Auto scan card & read data*/
            // config.AutoReadWhenPresent = false;

            /*Set this flag to process VerifySOD*/
            config.DoVerifySOD = !txtFastRead.Checked;

            /*Set this flag to process AA/CA Authen*/
            config.CheckAACAAuthen = !txtFastRead.Checked;

            /* Capture face, Minimum time have real face*/
            /* Lấy từ cấu hình (.env / settings.json), mặc định 200ms */
            config.AutoCaptureFaceEnabled = chkAutocapture.Checked;
            config.AutoCaptureFaceMinimumMs = (int)numFaceDurationTime.Value;
            /* Spoofing mode */
            config.SpoofingMode = (HN212SpoofMode)(cbAntiSpoofing.SelectedIndex);

            /* Retry count */
            config.ReadCardRetryCount = 2;

            /* Seq */
            if (cbProcessStep.SelectedIndex == 1)
                config.ProcessSequence = HN212ProSeq.CardThenFace;
            else if (cbProcessStep.SelectedIndex == 2)
                config.ProcessSequence = HN212ProSeq.CardAndCapture2Side;
            else
                config.ProcessSequence = HN212ProSeq.CardOnly;

            config.OcrMode = (HN212OcrMode)(cbOcrMode.SelectedIndex + 1);

            config.HidLibUsed = HN212HidLibrary.HidApi; //ThanhNV test

            config.CaptureFaceUseFirstCamAvaiable = true;

            config.internalDecodeQrcodeType = InternalDecodeQrcodeType.DECODE_ONCE;

            config.EnableFingerPrint = true;

            /*Start reader monitoring ...*/
            _reader.StartMonitor(config);
        }
        // Logger "App" khai báo trong reader.log4net.config, ghi ra Logs\App.log cạnh file exe
        static readonly ILog _log = LogManager.GetLogger("App");

        private static void WriteLog(string log)
        {
            System.Diagnostics.Debug.WriteLine(log);
            _log.Info(log);
        }
        private void ProcessReaderEvent(StatusEventReaderArgs? ev)
        {
            if (ev == null)
                return;
            WriteLog($"----> [{DateTime.Now.ToString("HH:mm:ss")}] Device {ev.ReaderSerialNumber} change stated from: {ev.LastState} to: {ev.NewState}.");
            bool connected = ev.NewState == READER_STATUS.ADDED;
            _readerSerial = connected ? ev.ReaderSerialNumber ?? "" : "";
            lbDeviceState.Text = connected ? "ĐÃ KẾT NỐI" : "CHƯA KẾT NỐI";
            lbDeviceState.ForeColor = connected ? Theme.Success : Theme.Danger;
            lbReaderStatus.Text = connected ? $"{ev.ReaderSerialNumber}" : "KHÔNG CÓ";
            lbReaderStatus.ForeColor = connected ? Theme.Info : Theme.Danger;
            if (connected)
                SetStatusMessage("CHỜ CẮM THẺ...", Theme.Navy, true);
            else
            {
                _cardPresent = false;
                cbFaceCameras.DataSource = null;
                UpdateCameraDisplay();
                SetStatusMessage("CHƯA KẾT NỐI THIẾT BỊ", Theme.Danger, false);
            }
        }

        private void ProcessCameraEvent(StatusEventCameraArgs? ev)
        {
            if (ev == null)
                return;
            WriteLog($"----> [{DateTime.Now.ToString("HH:mm:ss")}] {ev.Message}.");
            btnRefreshCamera_Click(new object(), new EventArgs());
        }

        private void ProcessCardEvent(StatusEventCardArgs? ev)
        {
            if (ev == null)
                return;
            WriteLog($"----> [{DateTime.Now.ToString("HH:mm:ss")}] Card in Device {ev.ReaderSerialNumber} change stated from: {ev.LastState} to: {ev.NewState}.");
            _cardPresent = ev.NewState != CARD_STATUS.EMPTY;

            //Have new card, start timer to show time processing
            if (ev.NewState == CARD_STATUS.PRESENT)
            {
                //Clear form
                ResetFormInfo();
                SetStatusMessage("ĐANG ĐỌC THẺ...", Theme.Info, true);
                //Start counter if auto read
                if (_reader.ReaderConfig.AutoReadWhenPresent)
                {
                    _stw.Restart();
                    _timer.Start();
                }
                else //Show form input Access code
                {
                    //Test for ePassport
                    if (cbReaderTypes.SelectedIndex == 1)
                    {
                        _reader.Hn212Device.PowerOnOffLight(true, true, 200);
                        _reader.StartReadCard("150559");

                        _stw.Restart();
                        _timer.Start();
                    }
                    /*
                    InputAccessCode frm = new InputAccessCode();
                    if (frm.ShowDialog() != DialogResult.OK)
                        return;
                    _stw.Restart();
                    _timer.Start();
                    _reader.StartReadCard(frm.AccessCode);
                    */
                }
            }
            if (ev.NewState == CARD_STATUS.EMPTY)
            {
                // Rút thẻ: xóa hết thông tin quét (thẻ, ảnh chụp, vân tay, SĐT, email)
                ResetAllScanInfo();
                SetStatusMessage("CHỜ CẮM THẺ...", Theme.Navy, true);
            }
        }
        private void OnScancardEvent(StatusEventReadArgs ev)
        {
        }
        private void OnReadCardFinish(StatusEventReadArgs ev)
        {
            _stw.Stop();
            _timer.Stop();
            //Check error
            if (ev.Status != READ_CARD_STATUS.SUCCESS)
            {
                SetStatusMessage("ĐỌC THẺ THẤT BẠI", Theme.Danger, false);
                MessageBox.Show("Đọc thẻ thất bại: " + ErrorText.Translate(ev.Message), "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Thẻ đã hết hạn: báo lỗi, không hiển thị dữ liệu thẻ
            if (IsCardExpired(_reader.CardData?.Dg13File?.ExpiredDate))
            {
                WriteLog($"Thẻ đã hết hạn: ngày hết hạn {_reader.CardData?.Dg13File?.ExpiredDate}");
                ResetFormInfo();
                SetStatusMessage("THẺ ĐÃ HẾT HẠN", Theme.Danger, false);
                MessageBox.Show("Thẻ đã hết hạn, vui lòng sử dụng thẻ còn hạn!", "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _cardData = _reader.CardData;
            SetStatusMessage("ĐỌC THẺ THÀNH CÔNG", Theme.Success, false);

            //Show data
            if (_reader.CardData.Dg2File != null && !string.IsNullOrEmpty(_reader.CardData.Dg2File.FaceImage))
            {
                //Chip image
                var faceStr = _reader.CardData.Dg2File.FaceImage;
                var chipFaceBase64 = faceStr[(faceStr.IndexOf(',') + 1)..];
                _ChipFaceBts = Convert.FromBase64String(chipFaceBase64);
                using (var ms = new MemoryStream(_ChipFaceBts))
                {
                    picChipImage.Image = Image.FromStream(ms);
                }
                // Đã chụp khuôn mặt trước khi đọc thẻ thì so khớp luôn
                // (có CCCD thì bước tự gửi bên dưới sẽ so khớp, tránh so 2 lần)
                if (chkAutoCompare.Checked && _CamFaceBts != null && _reader.CardData.Dg13File == null)
                    CompareFaces();
            }
            if (cbReaderTypes.SelectedIndex == 1) //Test display info
            {
                txtDocumentNumber.Text = "Số HC: " + "E01150559";
                txtDateOfBirth.Text = "Ngày sinh: " + "31/10/1978";
                txtIssueDate.Text = "Ngày cấp: " + "29/11/2023";
                txtName.Text = "Họ và tên: " + "NGUYEN VAN THANH";
            }

            if (_reader.CardData.Dg13File != null)
            {
                //Personal info
                txtDocumentNumber.Text = "Số CCCD: " + _reader.CardData.Dg13File.DocumentNumber;
                txtDateOfBirth.Text = "Ngày sinh: " + _reader.CardData.Dg13File.DateOfBirth;
                txtIssueDate.Text = "Ngày cấp: " + _reader.CardData.Dg13File.IssueDate;
                txtPreviousNumber.Text = "Số CMND: " + _reader.CardData.Dg13File.PreviousNumber;
                txtName.Text = "Họ và tên: " + _reader.CardData.Dg13File.Name;
                txtSex.Text = "Giới tính: " + _reader.CardData.Dg13File.Sex;
                txtNationality.Text = "Quốc tịch: " + _reader.CardData.Dg13File.Nationality;
                txtNation.Text = "Dân tộc: " + _reader.CardData.Dg13File.Nation;
                txtReligion.Text = "Tôn giáo: " + _reader.CardData.Dg13File.Religion;
                txtHometown.Text = "Quê quán: " + _reader.CardData.Dg13File.Hometown;
                txtAddress.Text = "Địa chỉ: " + _reader.CardData.Dg13File.Address;
                txtCharacter.Text = "Nhận dạng: " + _reader.CardData.Dg13File.Character;
                txtExpiredDate.Text = "Ngày hết hạn: " + _reader.CardData.Dg13File.ExpiredDate;
                txtFatherName.Text = "Họ tên bố: " + _reader.CardData.Dg13File.FatherName;
                txtMotherName.Text = "Họ tên mẹ: " + _reader.CardData.Dg13File.MotherName;
                txtPartnerName.Text = "Vợ/Chồng: " + _reader.CardData.Dg13File.PartnerName;
                //MRZ
                if (_reader.CardData.Dg1File != null)
                {
                    txtMRZ.Text = "MRZ: " + _reader.CardData.Dg1File.Mrz;
                }
                txtDSCert.Text = "DSCert: " + _reader.CardData.DSCert;
                //VerifySOD
                WriteLog($"Verify SOD: {_reader.CardData.VerifySOD}");

                //Active/Chip Authentication
                WriteLog($"Chip Authen: {_reader.CardData.AaCaAuthen}");

                //Raw DATA
                /*
                _reader.CardData.EfCom
                _reader.CardData.Dg1 ...
                _reader.CardData.Dg15
                _reader.CardData.Sod
                */
            }
            //Thẻ đảng
            if (_reader.CardData.Dg13PartyMemFile != null)
            {
                //Personal info
                txtName.Text = "Họ và tên: " + _reader.CardData.Dg13PartyMemFile.Name;
                txtPartnerName.Text = ""; // "Ngày cấp: " + _reader.CardData.Dg13PartyMemFile.IssueDate;

                txtDocumentNumber.Text = "Số thẻ: " + _reader.CardData.Dg13PartyMemFile.DocumentNumber;
                txtPreviousNumber.Text = ""; // "Dân tộc: " + _reader.CardData.Dg13PartyMemFile.Nation;

                txtSex.Text = "Giới tính: " + _reader.CardData.Dg13PartyMemFile.Sex;
                txtNationality.Text = ""; // "Tôn giáo: " + _reader.CardData.Dg13PartyMemFile.Religion;

                txtExpiredDate.Text = "Ngày vào Đảng: " + _reader.CardData.Dg13PartyMemFile.PartyJoinDate;
                txtReligion.Text = "Ngày chính thức: " + _reader.CardData.Dg13PartyMemFile.PartyJoinDate2;

                txtFatherName.Text = "Ngày sinh: " + _reader.CardData.Dg13PartyMemFile.DateOfBirth;
                txtMotherName.Text = ""; // "Ngày cấp: " + _reader.CardData.Dg13PartyMemFile.IssueDate;

                txtDateOfBirth.Text = "Ngày cấp: " + _reader.CardData.Dg13PartyMemFile.IssueDate;
                txtNation.Text = "Đơn vị: " + _reader.CardData.Dg13PartyMemFile.PartyCommittee;

                txtCharacter.Text = "Dân tộc: " + _reader.CardData.Dg13PartyMemFile.Nation;
                txtHometown.Text = "Tôn giáo: " + _reader.CardData.Dg13PartyMemFile.Religion;
                txtAddress.Text = "Quê quán: " + _reader.CardData.Dg13PartyMemFile.Hometown;

                txtIssueDate.Text = "";
                
                //MRZ
                if (_reader.CardData.Dg1File != null)
                {
                    txtMRZ.Text = "MRZ: " + _reader.CardData.Dg1File.Mrz;
                }
                txtDSCert.Text = "DSCert: " + _reader.CardData.DSCert;
                //VerifySOD
                WriteLog($"Verify SOD: {_reader.CardData.VerifySOD}");

                //Active/Chip Authentication
                WriteLog($"Chip Authen: {_reader.CardData.AaCaAuthen}");
            }

#if DEBUG
            // Dump chuỗi trong DG13 thô để đối chiếu với các trường SDK parse được (chỉ bản Debug, có dữ liệu cá nhân)
            if (_reader.CardData.Dg13 is { Length: > 0 } dg13Raw)
                WriteLog($"DG13 raw ({dg13Raw.Length} bytes): {System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(dg13Raw), @"[\x00-\x1F�]+", " | ")}");
#endif
            // Chưa giải mã được QR từ ảnh quét thì dùng kết quả QR do SDK tự đọc (nếu có)
            if (_qrData == null && _reader.CardQrcodeData is { rawtext.Length: > 0 } sdkQr)
            {
                _qrData = sdkQr;
                WriteLog($"QR (đầu đọc): {sdkQr.rawtext}");
            }
            FillMissingFromQr();

            // Đọc CCCD thành công thì tự mở popup chụp ảnh khuôn mặt (sau khi xử lý xong sự kiện của SDK);
            // đã chụp ảnh từ trước thì gửi đăng ký luôn (bước gửi hỏi đồng ý nếu chưa đồng ý)
            if (_cardData?.Dg13File != null)
                BeginInvoke(new Action(async () =>
                {
                    if (_cardData?.Dg13File == null || _sending)
                        return;
                    // Chỉ thu thập thông tin: không mở chụp ảnh, gửi luôn (vẫn hỏi đồng ý chính sách)
                    if (CollectInfoOnly)
                        await SendCardInfoAsync();
                    else if (_CamFaceBts == null)
                        btnFaceMatching_Click(this, EventArgs.Empty);
                    else if (_ChipFaceBts != null)
                        await SendCardInfoAsync();
                }));
        }

        /// <summary>Ngày hết hạn dạng dd/MM/yyyy đã qua thì là hết hạn; "Không thời hạn" hoặc không đọc được thì coi như còn hạn.</summary>
        private static bool IsCardExpired(string? expiredDate)
        {
            string value = expiredDate?.Trim() ?? "";
            string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "ddMMyyyy", "yyyy-MM-dd" };
            return DateTime.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && date.Date < DateTime.Today;
        }

        private void ProcessReadEvent(StatusEventReadArgs? ev)
        {
            try
            {
                if (ev == null)
                    return;
                WriteLog($"----> [{DateTime.Now.ToString("HH:mm:ss")}] Device {ev.ReaderSerialNumber} do step: {ev.Step}; status: {ev.Status}; message={ev.Message}.");
                switch (ev.Step)
                {
                    case READ_CARD_STEPS.SCANCARD:
                        OnScancardEvent(ev);
                        break;
                    case READ_CARD_STEPS.START:
                    case READ_CARD_STEPS.CONNECT_CARD:
                    case READ_CARD_STEPS.PACE:
                    case READ_CARD_STEPS.READ_DGS:
                    case READ_CARD_STEPS.VERIFY_SOD:
                    case READ_CARD_STEPS.AACA_AUTHEN:
                        break;
                    case READ_CARD_STEPS.FINISH:
                        OnReadCardFinish(ev);
                        break;
                }
            }
            catch (Exception)
            {

            }
        }
        private void ProcessScanEvent(ScanEventArgs? args)
        {
            //Display Scan image
            try
            {
                if (args == null)
                    return;
                if (args.FrontData != null)
                {
                    _ocrFrontBts = args.FrontData;
                    using (var ms = new MemoryStream(args.FrontData))
                    {
                        picIdcardFront.Image = Image.FromStream(ms);
                        picIdcardFront.Visible = true;
                    }
                }
                if (args.BackData != null)
                {
                    _ocrBackBts = args.BackData;
                    using (var ms = new MemoryStream(args.BackData))
                    {
                        pictureIdcardBack.Image = Image.FromStream(ms);
                        pictureIdcardBack.Visible = true;
                    }
                }
                WriteLog($"Scan: front={args.FrontData?.Length ?? 0} bytes, back={args.BackData?.Length ?? 0} bytes");
#if DEBUG
                SaveScanImage("front", args.FrontData);
                SaveScanImage("back", args.BackData);
#endif
                // Mỗi lần cắm thẻ là một lần chụp mới: luôn lấy QR từ ảnh mới nhất (thẻ căn cước mới có QR ở mặt sau)
                var qr = DecodeCardQr(args.BackData) ?? DecodeCardQr(args.FrontData);
                if (qr != null)
                {
                    _qrData = qr;
                    WriteLog($"QR (ảnh quét): {qr.rawtext}");
                    FillMissingFromQr();
                }
                else
                    WriteLog("QR (ảnh quét): không tìm thấy mã QR trong ảnh");
            }
            catch (Exception ex)
            {
                WriteLog($"ProcessScanEvent: {ex}");
            }
        }

        /// <summary>Giải mã và tách trường QR CCCD từ ảnh quét (jpg/png), null khi không đọc được.</summary>
        private static QrResult? DecodeCardQr(byte[]? image)
        {
            if (image == null || image.Length == 0)
                return null;
            try
            {
                using var gray = OpenCvSharp.Cv2.ImDecode(image, OpenCvSharp.ImreadModes.Grayscale);
                if (gray.Empty())
                    return null;
                using var detector = new OpenCvSharp.QRCodeDetector();
                string text = detector.DetectAndDecode(gray, out _);
                if (string.IsNullOrEmpty(text))
                {
                    // QR CCCD dày, OpenCV hay trượt trên ảnh 1280x720 -> thử lại bằng ZXing (TryHarder)
                    gray.GetArray(out byte[] pixels);
                    var reader = new ZXing.BarcodeReaderGeneric
                    {
                        AutoRotate = true,
                        Options = { TryHarder = true, CharacterSet = "UTF-8", PossibleFormats = new[] { ZXing.BarcodeFormat.QR_CODE } }
                    };
                    text = reader.Decode(new ZXing.RGBLuminanceSource(pixels, gray.Width, gray.Height, ZXing.RGBLuminanceSource.BitmapFormat.Gray8))?.Text ?? "";
                }
                if (string.IsNullOrEmpty(text))
                    return null;
                return QrParser.Parser(Encoding.UTF8.GetBytes(text));
            }
            catch (Exception ex)
            {
                WriteLog($"DecodeCardQr: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Bổ sung các trường chip (DG13) bị trống bằng dữ liệu QR, chỉ khi QR cùng số thẻ với chip.
        /// Gọi cả khi có ảnh quét và khi đọc chip xong vì hai sự kiện không cố định thứ tự.
        /// </summary>
        private void FillMissingFromQr()
        {
            var dg = _cardData?.Dg13File;
            var qr = _qrData;
            if (dg == null || qr == null)
            {
                WriteLog($"QR: chưa bổ sung (chip={(dg != null ? "có" : "chưa")}, QR={(qr != null ? "có" : "chưa")})");
                return;
            }
            string? QrField(string name) => qr.FindId(name)?.FileValue is { Length: > 0 } v ? v.Trim() : null;
            if (QrField(QrParser.KEY_DEF_IDNUMBER) != dg.DocumentNumber)
            {
                WriteLog($"QR: số thẻ QR {QrField(QrParser.KEY_DEF_IDNUMBER)} khác số thẻ chip {dg.DocumentNumber}, bỏ qua");
                return;
            }

            var filled = new List<string>();
            if (string.IsNullOrWhiteSpace(dg.Sex) && QrField(QrParser.KEY_DEF_GENDER) is { } sex)
            {
                dg.Sex = sex;
                txtSex.Text = "Giới tính: " + sex;
                filled.Add("giới tính");
            }
            if (string.IsNullOrWhiteSpace(dg.Address) && QrField(QrParser.KEY_DEF_ADDRESS) is { } address)
            {
                dg.Address = address;
                txtAddress.Text = "Địa chỉ: " + address;
                filled.Add("địa chỉ");
            }
            if (string.IsNullOrWhiteSpace(dg.IssueDate) && QrField(QrParser.KEY_DEF_ISSUE) is { } issue)
            {
                dg.IssueDate = FormatQrDate(issue);
                txtIssueDate.Text = "Ngày cấp: " + dg.IssueDate;
                filled.Add("ngày cấp");
            }
            if (string.IsNullOrWhiteSpace(dg.PreviousNumber) && QrField(QrParser.KEY_DEF_OLD_ID) is { } oldId)
            {
                dg.PreviousNumber = oldId;
                txtPreviousNumber.Text = "Số CMND: " + oldId;
                filled.Add("số CMND");
            }
            if (string.IsNullOrWhiteSpace(dg.FatherName) && QrField(QrParser.KEY_DEF_FATHER_NAME) is { } father)
            {
                dg.FatherName = father;
                txtFatherName.Text = "Họ tên bố: " + father;
                filled.Add("họ tên bố");
            }
            if (string.IsNullOrWhiteSpace(dg.MotherName) && QrField(QrParser.KEY_DEF_MOTHER_NAME) is { } mother)
            {
                dg.MotherName = mother;
                txtMotherName.Text = "Họ tên mẹ: " + mother;
                filled.Add("họ tên mẹ");
            }
            if (filled.Count > 0)
                WriteLog($"QR: bổ sung {string.Join(", ", filled)}");
        }

#if DEBUG
        /// <summary>Lưu ảnh quét vào Logs\Scan để kiểm tra khi không đọc được QR.</summary>
        private static void SaveScanImage(string side, byte[]? image)
        {
            if (image == null || image.Length == 0)
                return;
            try
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "Logs", "Scan");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{side}.jpg"), image);
            }
            catch (Exception ex)
            {
                WriteLog($"SaveScanImage: {ex.Message}");
            }
        }
#endif

        /// <summary>Ngày trong QR dạng ddMMyyyy, đổi sang dd/MM/yyyy như dữ liệu chip.</summary>
        private static string FormatQrDate(string value) =>
            DateTime.TryParseExact(value, "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                : value;
        private void Reader_OnStatusChanged(object sender, StatusEventArgs e)
        {
            //Call from other thread
            if (this.InvokeRequired)
            {
                this.Invoke((MethodInvoker)(() =>
                {
                    OnEvent(sender, e);
                }));
            }
            else
            {
                OnEvent(sender, e);
            }
        }

        private void picCamera_Resize(object? sender, EventArgs e)
        {
            btnCaptureFace.Location = new Point((picCamera.ClientSize.Width - btnCaptureFace.Width) / 2,
                (picCamera.ClientSize.Height - btnCaptureFace.Height) / 2);
        }

        private void btnFaceMatching_Click(object? sender, EventArgs e)
        {
            picCamera.Image = null;
            lblMatchResult.Visible = false;
            btnCaptureFace.Visible = true;
            _CamFaceBts = null;
            if (cbFaceCameras.SelectedIndex < 0)
            {
                MessageBox.Show("Vui lòng chọn Camera chụp ảnh khuôn mặt!", "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            //Change config
            _reader.ReaderConfig.CaptureFaceDetectFace = chkDetectFace.Checked;
            _reader.ReaderConfig.CaptureFaceDisplayTimeout = chkShowTimeout.Checked;
            _reader.ReaderConfig.AutoCaptureFaceEnabled = chkAutocapture.Checked;
            _reader.ReaderConfig.AutoCaptureFaceMinimumMs = (int)numFaceDurationTime.Value;
            _reader.ReaderConfig.CaptureFaceCameraPath = ((CameraDevice)cbFaceCameras.SelectedItem).Id;
            _reader.ReaderConfig.CaptureFaceTimeout = (int)numFaceTimeout.Value;

            using CaptureFace frm = new CaptureFace(_reader);
            frm.ShowDialog(this);
            //Show Face
            try
            {
                if (frm.FaceImage != null)
                {
                    _CamFaceBts = frm.FaceImage.ToArray();
                    using (var ms = new MemoryStream(frm.FaceImage))
                    {
                        picCamera.Image = Image.FromStream(ms);
                    }
                }
            }
            catch (Exception) { }
            // Có ảnh thì ẩn icon, bấm vào ảnh để chụp lại
            btnCaptureFace.Visible = picCamera.Image == null;

            if (frm.Status != FACE_CAPTURE_STATAUS.SUCCESS)
            {
                string reason = "không xác định";
                switch (frm.FaceType)
                {
                    case FACE_DETECT_TYPES.FAIL_SPOOR_FACE:
                        reason = "không phải người thật";
                        break;
                    case FACE_DETECT_TYPES.FAIL_NO_FACE:
                        reason = "không có khuôn mặt";
                        break;
                    case FACE_DETECT_TYPES.FAIL_MULTI_FACE:
                        reason = "nhiều khuôn mặt";
                        break;
                    default:
                        break;
                }

                WriteLog($"FaceCapture: {frm.Message} ({reason})");
                MessageBox.Show(ErrorText.Translate(frm.Message), "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            // Đã đọc thẻ và đã chụp ảnh: tự gửi đăng ký chứng thư số (bước gửi hỏi đồng ý nếu chưa đồng ý và tự so khớp khuôn mặt)
            if (_cardData?.Dg13File != null && _ChipFaceBts != null && _CamFaceBts != null)
            {
                BeginInvoke(new Action(async () => await SendCardInfoAsync()));
                return;
            }
            // Chưa đọc thẻ thì chờ, sẽ so khớp khi đọc thẻ xong
            if (chkAutoCompare.Checked && _ChipFaceBts != null)
                CompareFaces();
        }

        /// <summary>Reset toàn bộ thông tin quét (thẻ, ảnh chụp, vân tay, SĐT, email) để quét người tiếp theo.</summary>
        private void ResetAllScanInfo()
        {
            ResetFormInfo();
            ResetPortrait();
            inpPhone.Text = "";
            inpEmail.Text = "";
            _lastMatchScore = null;
        }

        private void btnClearForm_Click(object sender, EventArgs e)
        {
            ResetFormInfo();
        }

        private void btnReadQR_Click(object sender, EventArgs e)
        {
            if (_reader == null || !_reader.IsDeviceConnected())
                return;
           var rest = _reader.StartAA(Encoding.UTF8.GetBytes("12345678"));
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            DeepLink.Received -= OnDeepLink;
            _reader.StopMonitor();
        }

        private void txtFastRead_CheckedChanged(object sender, EventArgs e)
        {
            _reader.ReaderConfig.DoVerifySOD = !txtFastRead.Checked;
            _reader.ReaderConfig.CheckAACAAuthen = !txtFastRead.Checked;
        }

        private void chkAutocapture_CheckedChanged(object sender, EventArgs e)
        {
            numFaceDurationTime.Enabled = chkAutocapture.Checked;
        }
        private void LoadExternalCameras()
        {
            if (_reader.Hn212Device == null || _reader.Hn212Device.OcrCam.IsEmpty())
                return;
            if (cbFaceCameras.Items.Count > 0)
                return;
            btnRefreshCamera_Click(new object(), new EventArgs());
        }
        private void btnRefreshCamera_Click(object sender, EventArgs e)
        {
            if (_reader.Hn212Device == null)
                return;
            cbFaceCameras.DataSource = null;
            var cams = _reader.GetCameraList(false);
            cbFaceCameras.DataSource = cams;
            cbFaceCameras.DisplayMember = "Name";
            cbFaceCameras.ValueMember = "Id";
            if (cbFaceCameras.Items.Count > 0)
            {
                cbFaceCameras.SelectedIndex = 0;
                //set facecam id
                _reader.FaceCaptureCamId = (cams[0].Id);
            }
            UpdateCameraDisplay();
        }

        /// <summary>1 camera thì hiện tên, nhiều camera thì hiện danh sách để chọn.</summary>
        private void UpdateCameraDisplay()
        {
            int count = cbFaceCameras.Items.Count;
            bool multi = count > 1;
            cbFaceCameras.Visible = multi;
            lbCameraName.Visible = !multi;
            if (count == 1)
            {
                lbCameraName.Text = cbFaceCameras.GetItemText(cbFaceCameras.Items[0]);
                lbCameraName.ForeColor = Theme.Info;
            }
            else
            {
                lbCameraName.Text = "KHÔNG CÓ";
                lbCameraName.ForeColor = Theme.Danger;
            }
        }

        private void btnCompare_Click(object sender, EventArgs e)
        {
            if (_ChipFaceBts == null || _CamFaceBts == null)
            {
                MessageBox.Show("Vui lòng chụp ảnh và đọc thẻ chip trước!", "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            CompareFaces();
        }

        /// <summary>So khớp ảnh chụp với ảnh chip; dưới ngưỡng thì báo chụp lại. Trả về true nếu khớp.</summary>
        private bool CompareFaces()
        {
            if (_ChipFaceBts == null || _CamFaceBts == null)
                return false;
            try
            {
                int score = _reader.CompareFace(_ChipFaceBts, _CamFaceBts);
                _lastMatchScore = score;
                int threshold = (int)numMatchThreshold.Value;
                bool matched = score >= threshold;
                if (!matched)
                {
                    SetStatusMessage("ẢNH CHÂN DUNG KHÔNG KHỚP", Theme.Danger, false);
                    var retake = MessageBox.Show($"Ảnh chân dung không khớp với ảnh trong CCCD (độ khớp {score}%).\n" +
                        "Bấm OK để mở camera chụp lại.", "Chụp lại", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                    // Mở camera sau khi luồng hiện tại kết thúc, tránh gọi lồng trong btnFaceMatching_Click
                    if (retake == DialogResult.OK)
                        BeginInvoke(() => btnFaceMatching_Click(this, EventArgs.Empty));
                }
                return matched;
            }
            catch (Exception ex)
            {
                WriteLog($"CompareFace: {ex}");
                MessageBox.Show(ErrorText.Translate(ex.Message), "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private async void btnSend_Click(object sender, EventArgs e)
        {
            await SendCardInfoAsync();
        }

        bool _sending = false;

        /// <summary>Gửi dữ liệu thẻ qua webhook khi bấm nút Gửi, không bắt buộc chụp ảnh, không hỏi xác nhận.</summary>
        private async Task SendCardInfoAsync()
        {
            if (_sending)
                return;
            var dg13 = _cardData?.Dg13File;
            if (dg13 == null || _ChipFaceBts == null)
            {
                MessageBox.Show("Vui lòng đọc thẻ CCCD trước khi gửi!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool collectOnly = CollectInfoOnly;
            // Chụp ảnh không bắt buộc; có ảnh thì so khớp lại, không đạt ngưỡng thì dừng để chụp lại
            // (chế độ chỉ thu thập thông tin: bỏ qua ảnh chụp và vân tay)
            if (collectOnly)
                _lastMatchScore = null;
            else if (_CamFaceBts != null)
            {
                if (!CompareFaces())
                    return;
            }
            else
                _lastMatchScore = null;

            // Sau khi chụp và so khớp khuôn mặt đạt: hiện popup lấy mẫu vân tay (chưa thu ngón nào thì bắt buộc thu),
            // bấm Hủy / đóng popup thì dừng, thu xong bấm Hoàn tất mới hỏi đồng ý chính sách
            bool useFinger = FingerprintEnabled;
            bool fingerCancelled = useFinger && _fingers.Count == 0 && !CollectFingerprint();
            if (fingerCancelled && PickFingerprint() != null)
            {
                // Đã thu được ngón nhưng bấm Hủy / đóng popup: dừng như cũ, bấm Gửi để làm tiếp
                SetStatusMessage("CHƯA THU THẬP VÂN TAY", Theme.Danger, false);
                return;
            }
            // Tích thu thập vân tay mà chưa có ảnh vân tay (hủy / đóng popup, thu lỗi, chưa kết nối thiết bị) thì cảnh báo và dừng
            if (useFinger && PickFingerprint() == null)
            {
                SetStatusMessage("CHƯA THU THẬP VÂN TAY", Theme.Danger, false);
                MessageBox.Show(this, "Vui lòng thực hiện lấy vân tay!", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Đồng ý chính sách bắt buộc, hỏi sau khi thu thập vân tay xong (trước khi kiểm tra cấu hình / SĐT / email):
            // mỗi lần gửi đăng ký (tự động, bấm Gửi hay đăng ký lại) đều hiện popup xác nhận, bấm Hủy thì dừng
            using (var prompt = new ConsentPromptForm(owner =>
            {
                using var policy = new PolicyViewerForm("Chính sách bảo vệ dữ liệu cá nhân", PrivacyPolicyUrl);
                policy.ShowDialog(owner);
            }))
            {
                if (prompt.ShowDialog(this) != DialogResult.Yes)
                    return;
            }
            // Bắt buộc cấu hình đủ cả Webhook v1 (eKYC: URL + tài khoản + mật khẩu) và v2 (HIS), thiếu thì báo lỗi và dừng
            var configErrors = new List<string>();
            if (string.IsNullOrWhiteSpace(_settings.WebhookUrl))
                configErrors.Add("- Chưa cấu hình Webhook URL (gửi dữ liệu eKYC).");
            if (string.IsNullOrWhiteSpace(_settings.WebhookUser))
                configErrors.Add("- Chưa nhập tài khoản Webhook.");
            if (string.IsNullOrEmpty(_settings.GetWebhookPassword()))
                configErrors.Add("- Chưa nhập mật khẩu Webhook.");
            // Bật gửi dữ liệu về HIS thì bắt buộc đủ cấu hình HIS (để lấy token)
            // Gửi HIS là mục con của Đăng ký chứng thư số: chỉ thu thập thông tin thì không gửi HIS
            bool sendToHis = _settings.RegisterCertificate && _settings.SendToHis;
            if (sendToHis)
            {
                if (string.IsNullOrWhiteSpace(_settings.WebhookUrlV2))
                    configErrors.Add("- Chưa cấu hình Webhook URL HIS.");
                if (string.IsNullOrWhiteSpace(_settings.HisUser))
                    configErrors.Add("- Chưa nhập tài khoản HIS.");
                if (string.IsNullOrEmpty(_settings.GetHisPassword()))
                    configErrors.Add("- Chưa nhập mật khẩu HIS.");
            }
            if (configErrors.Count > 0)
            {
                MessageBox.Show("Thiếu cấu hình gửi dữ liệu:\n" + string.Join("\n", configErrors) + "\nVui lòng vào Cài đặt để bổ sung.",
                    "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            // SĐT, email không bắt buộc nhưng có nhập thì phải đúng định dạng: lỗi thì dừng, sửa xong bấm Gửi để gửi lại
            string? phoneErr = ValidatePhone();
            string? emailErr = ValidateEmail();
            var inputErrors = new[] { phoneErr, emailErr }.Where(x => x != null).ToList();
            if (inputErrors.Count > 0)
            {
                MessageBox.Show(string.Join("\n", inputErrors), "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                (phoneErr != null ? inpPhone : inpEmail).Focus();
                return;
            }

            _sending = true;
            btnSend.Enabled = false;
            btnSend.Text = "ĐANG GỬI...";
            SetStatusMessage("ĐANG GỬI THÔNG TIN...", Theme.Info, true);
            var errors = new List<string>();
            var cardData = new WebhookCardData(_cardData!, _ChipFaceBts!, collectOnly ? null : _CamFaceBts, _ocrFrontBts, _ocrBackBts,
                useFinger ? PickFingerprint() : null, _readerSerial, Phone, Email);
            string? sessionId = null;
            string? v1Token = null;
            string? hisToken = null;
            try
            {
                if (sendToHis)
                {
                    // Bật gửi dữ liệu về HIS: bắt buộc lấy token HIS trước, lỗi thì dừng, không gửi eKYC
                    try
                    {
                        var hisAuth = await HisClient.AuthenticateAsync(_settings.WebhookUrlV2, _settings.HisUser, _settings.GetHisPassword());
                        hisToken = hisAuth.Data!.AccessToken!;
                        WriteLog("AuthenticateHis: lấy token HIS thành công.");
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"AuthenticateHis: {ex}");
                        errors.Add("Lỗi HIS: Không lấy được token - " + HisClient.DescribeSendError(ex));
                    }
                }
                // Không lấy được token HIS thì không gửi eKYC
                if (errors.Count == 0)
                {
                    try
                    {
                        // Không có token thì AuthenticateAsync ném lỗi luôn, không gửi tiếp về HIS
                        var ekycAuth = await EasyCAClient.AuthenticateAsync(
                            _settings.WebhookUrl, _settings.WebhookUser, _settings.GetWebhookPassword());
                        string ekycToken = ekycAuth.Data!.Token!;
                        var ekycNfcInfo = await EasyCAClient.RegisterNfcInfoAsync(
                            _settings.WebhookUrl, ekycToken, _settings.Username, cardData);
                        WriteLog($"SendNfcInfo: userId={ekycAuth.Data.UserId}, sessionId={ekycNfcInfo.Data?.SessionId}");
                        sessionId = ekycNfcInfo.Data?.SessionId;
                        v1Token = ekycToken;
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"SendNfcInfo: {ex}");
                        errors.Add("Lỗi Ekyc: " + EasyCAClient.DescribeSendError(ex));
                    }
                }
                // HIS bắt buộc transactionId (HIS truyền khi mở tool) và sessionId (phiên đăng ký CTS trả về từ eKYC)
                if (!sendToHis)
                {
                    // Bỏ tích "Gửi thông tin dữ liệu về HIS" trong Cài đặt: chỉ gửi eKYC
                    WriteLog("SendIdentificationV2: bỏ qua (đã tắt gửi dữ liệu về HIS trong Cài đặt).");
                }
                else if (hisToken == null || string.IsNullOrEmpty(_transactionId) || sessionId == null)
                {
                    // Tạm comment bắt lỗi HIS: không có token (đã báo lỗi) / transactionId / sessionId thì bỏ qua bước gửi HIS
                    WriteLog("SendIdentificationV2: bỏ qua (không có token HIS, transactionId hoặc sessionId).");
                    //if (string.IsNullOrEmpty(_transactionId))
                    //    errors.Add("Lỗi HIS: Không có transactionId, vui lòng mở công cụ từ HIS.");
                    //else if (sessionId == null && errors.Count == 0)
                    //    errors.Add("Lỗi HIS: eKYC không trả về sessionId, không gửi được dữ liệu về HIS.");
                }
                else
                {
                    try
                    {
                        var hisNfcInfo = await HisClient.SendIdentificationAsync(_settings.WebhookUrlV2, hisToken,
                            _transactionId, sessionId, cardData);
                        WriteLog($"SendIdentificationV2: transactionId={_transactionId}, sessionId={sessionId}, status={hisNfcInfo.Status}");
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"SendIdentificationV2: {ex}");
                        // Tạm comment bắt lỗi HIS: chỉ ghi log, không chặn luồng đăng ký eKYC
                        //errors.Add("Lỗi HIS: " + HisClient.DescribeSendError(ex));
                    }
                }
            }
            finally
            {
                _sending = false;
                btnSend.Enabled = true;
                btnSend.Text = SendButtonText;
            }

            if (errors.Count > 0)
            {
                SetStatusMessage("GỬI THẤT BẠI", Theme.Danger, false);
                MessageBox.Show("Gửi thông tin thất bại:\n" + string.Join("\n", errors), "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (collectOnly && sessionId != null)
            {
                // Chỉ thu thập thông tin: gửi xong là xong, không vào màn ký chứng thư số
                SetStatusMessage("THU THẬP THÔNG TIN THÀNH CÔNG", Theme.Success, false);
                if (_settings.AutoCloseTool)
                {
                    WriteLog("Thu thập thông tin thành công, tự động đóng ứng dụng.");
                    AutoCloseMessageBox.Show(this, "Thu thập thông tin thành công.", "Thông báo", TimeSpan.FromSeconds(2));
                    Close();
                    return;
                }
                MessageBox.Show(this, "Thu thập thông tin thành công.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                // Không tự đóng tool: reset toàn bộ thông tin quét để quét người tiếp theo
                ResetAllScanInfo();
                SetStatusMessage("THU THẬP THÔNG TIN THÀNH CÔNG", Theme.Success, false);
                return;
            }
            if (sessionId != null && v1Token != null)
            {
                SetStatusMessage("GỬI THÀNH CÔNG", Theme.Success, false);
                // Webhook v1 thành công: hiển thị thông tin đăng ký, xem phiếu đăng ký và ký tay
                var dg = _cardData!.Dg13File!;
                var customer = new RegisterCustomerInfo(dg.Name, dg.DocumentNumber, dg.DateOfBirth, dg.Sex, dg.IssueDate, dg.Hometown, dg.Address);
                using var registerForm = new RegisterInfoForm(customer, _settings.WebhookUrl, v1Token, sessionId);
                if (registerForm.ShowDialog(this) == DialogResult.OK)
                {
                    if (_settings.AutoCloseTool)
                    {
                        // Đăng ký chứng thư số thành công: báo người dùng, bấm OK hoặc sau 2 giây thì tự đóng tool
                        WriteLog("Đăng ký chứng thư số thành công, tự động đóng ứng dụng.");
                        AutoCloseMessageBox.Show(this, "Đăng ký chứng thư số thành công.", "Thông báo", TimeSpan.FromSeconds(2));
                        Close();
                        return;
                    }
                    // Không tự đóng tool: vẽ chữ ký và đăng ký thành công mới reset toàn bộ thông tin quét
                    // (thẻ, ảnh chụp, vân tay, SĐT, email) để quét người tiếp theo
                    WriteLog("Đăng ký chứng thư số thành công, reset thông tin quét.");
                    MessageBox.Show(this, "Đăng ký chứng thư số thành công.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    ResetAllScanInfo();
                    SetStatusMessage("ĐĂNG KÝ THÀNH CÔNG", Theme.Success, false);
                }
                // Bấm X ở màn ký (chưa đăng ký thành công) thì giữ nguyên thông tin quét
                return;
            }
            // Thiếu token / sessionId thì không vào được màn ký: báo lỗi thay vì báo gửi thành công
            SetStatusMessage("GỬI THẤT BẠI", Theme.Danger, false);
            MessageBox.Show("Gửi thông tin thất bại:\nLỗi Ekyc: " + (v1Token == null ? "Không có token đăng nhập." : "Máy chủ không trả về sessionId."),
                "Thông báo lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void chkAutoRead_CheckedChanged(object sender, EventArgs e)
        {
            _reader.ReaderConfig.AutoReadWhenPresent = chkAutoRead.Checked;
        }

        //Change reader type
        private void cbReaderTypes_SelectedIndexChanged(object sender, EventArgs e)
        {
            /*
            picIdcardFront.Visible = cbReaderTypes.SelectedIndex > 0;
            pictureIdcardBack.Visible = cbReaderTypes.SelectedIndex > 0;
            btnRejectCard.Visible = cbReaderTypes.SelectedIndex > 0;
            _reader.Hn212Device.SetSupportDeviceType(cbReaderTypes.SelectedIndex == 0 ? DeviceTypes.DeviceTypesHN212 : DeviceTypes.DeviceTypesScan);
            */
            if (cbReaderTypes.SelectedIndex == 0)
            {
                _reader.ReaderConfig.AutoReadWhenPresent = true;
                _reader.ReaderConfig.AllowCardType = SupportCardType.SP_TYPE_ALL;
            }
            if (cbReaderTypes.SelectedIndex == 1)
            {
                _reader.ReaderConfig.AutoReadWhenPresent = false;
                _reader.ReaderConfig.AllowCardType = SupportCardType.SP_TYPE_PASSPORT;
            }
            if (cbReaderTypes.SelectedIndex == 2)
            {
                _reader.ReaderConfig.AutoReadWhenPresent = true;
                _reader.ReaderConfig.AllowCardType = SupportCardType.SP_TYPE_PARTY_MEMBER;
            }
        }

        private void btnRejectCard_Click(object sender, EventArgs e)
        {
            // _reader.RejectCard(true, true);
        }

        private void cbAntiSpoofing_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbAntiSpoofing.SelectedIndex >= 0 && cbAntiSpoofing.SelectedIndex <= (int)HN212SpoofMode.HIGH)
                _reader.FaceAntiSpoofMode = ((HN212SpoofMode)cbAntiSpoofing.SelectedIndex);
        }

        private void cbFaceCameras_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbFaceCameras.SelectedValue is string)
                _reader.FaceCaptureCamId = cbFaceCameras.SelectedValue.ToString();
        }

        private void cbProcessStep_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (cbProcessStep.SelectedIndex)
            {
                case 0:
                    _reader.ReaderConfig.ProcessSequence = HN212ProSeq.CardOnly;
                    break;
                case 1:
                    _reader.ReaderConfig.ProcessSequence = HN212ProSeq.CardThenFace;
                    break;
                case 2:
                    _reader.ReaderConfig.ProcessSequence = HN212ProSeq.CardAndCapture2Side;
                    break;
                default:
                    _reader.ReaderConfig.ProcessSequence = HN212ProSeq.CardOnly;
                    break;
            }
        }

        private void chkPaused_CheckedChanged(object sender, EventArgs e)
        {
            if (chkPaused.Checked)
                _reader.Pause();
            else
                _reader.Resume();
        }

        private void numFaceDurationTime_ValueChanged(object sender, EventArgs e)
        {
        }

        private void cbOcrMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            _reader.OcrMode = (HN212OcrMode)(cbOcrMode.SelectedIndex + 1);
        }

        private void btnTest_Click(object sender, EventArgs e)
        {
            _reader.Transaction(true);
        }

        private void btnCompareTest_Click(object sender, EventArgs e)
        {
            EKycForm frm = new EKycForm();
            frm.ShowDialog();
        }

        private void chkPauseIntCam_CheckedChanged(object sender, EventArgs e)
        {
            _reader.ReqInternalCamToPause(chkPauseIntCam.Checked, chkPauseIntCam.Checked ? 5000 : 0);
        }
        private void btnFinger_Click(object sender, EventArgs e)
        {
            CollectFingerprint();
        }

        /// <summary>
        /// Mở popup lấy mẫu vân tay. Ngón thu thành công được lưu ngay (giữ lại kể cả khi đóng bằng Hủy).
        /// Trả về true khi bấm Hoàn tất và đã có ít nhất một ngón.
        /// </summary>
        private bool CollectFingerprint()
        {
            if (!_reader.IsDeviceConnected() || !_reader.Hn212Device.IsReady())
            {
                MessageBox.Show("Chưa kết nối thiết bị đọc thẻ hoặc thiết bị chưa sẵn sàng!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            using FingerForm dlg = new FingerForm(_reader, _fingers);
            var result = dlg.ShowDialog(this);
            _fingers = dlg.Fingers;
            return result == DialogResult.OK && _fingers.Count > 0;
        }

        /// <summary>Ảnh vân tay gửi về eKYC: ngón đã thu có ưu tiên cao nhất (theo FingerForm), null nếu chưa thu ngón nào.</summary>
        private byte[]? PickFingerprint() =>
            FingerForm.FingerPriority.Where(_fingers.ContainsKey).Select(c => _fingers[c]).FirstOrDefault()
            ?? _fingers.Values.FirstOrDefault();

        private static readonly Regex PhoneRegex =new(ValidationConstants.PhonePattern);
        private static readonly Regex EmailRegex = new(ValidationConstants.EmailPattern);

        /// <summary>Số điện thoại đã nhập (đã bỏ khoảng trắng), rỗng nếu chưa nhập.</summary>
        private string Phone => inpPhone.Text.Trim();
        /// <summary>Email đã nhập (đã bỏ khoảng trắng), rỗng nếu chưa nhập.</summary>
        private string Email => inpEmail.Text.Trim();

        private void inpPhone_KeyPress(object? sender, KeyPressEventArgs e)
        {
            // Chỉ cho nhập số, dấu + chỉ ở đầu
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar))
                return;
            if (e.KeyChar == '+' && inpPhone.SelectionStart == 0 && !inpPhone.Text.Contains('+'))
                return;
            e.Handled = true;
        }

        /// <summary>SĐT không bắt buộc: để trống thì hợp lệ, có nhập thì phải đúng định dạng. Trả về thông báo lỗi, null nếu hợp lệ.</summary>
        private string? ValidatePhone() =>
            Phone.Length == 0 || PhoneRegex.IsMatch(Phone) ? null : ValidationConstants.PhoneInvalid;

        /// <summary>Email không bắt buộc: để trống thì hợp lệ (gửi email mặc định), có nhập thì phải đúng định dạng.</summary>
        private string? ValidateEmail() =>
            Email.Length == 0 || EmailRegex.IsMatch(Email) ? null : ValidationConstants.EmailInvalid;

        private void ResetPortrait()
        {
            picCamera.Image = null;
            btnCaptureFace.Visible = true;
            _CamFaceBts = null;
            lblMatchResult.Visible = false;
        }

        private void btnRereadcard1_Click(object sender, EventArgs e)
        {
            ResetFormInfo();
            _reader.StartReadCard("", true);
            _stw.Restart();
            _timer.Start();
        }

        private void btnRereadcard2_Click(object sender, EventArgs e)
        {
            ResetFormInfo();
            _reader.StartReadCard("", false);
            _stw.Restart();
            _timer.Start();
        }
    }
}