using RAR.IdCard.Sdk.Reader;
using RAR.IdCard.Sdk.Reader.HN212;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IdCard.Hanel
{
    /// <summary>
    /// Popup lấy mẫu vân tay: chọn ngón (mặc định ngón ưu tiên) → Bắt đầu thu thập → Thu lại / Hoàn tất.
    /// Trả về DialogResult.OK khi bấm Hoàn tất (đã thu thành công ít nhất ngón đang chọn).
    /// </summary>
    public partial class FingerForm : Form
    {
        private static readonly log4net.ILog _log = log4net.LogManager.GetLogger("App");

        /// <summary>Thứ tự ưu tiên ngón (mã ISO/IEC 19794): cái phải, cái trái, trỏ phải, trỏ trái, ...</summary>
        public static readonly int[] FingerPriority = { 1, 6, 2, 7, 3, 8, 4, 9, 5, 10 };

        private enum CaptureState { Idle, Capturing, Failed, Success }

        private readonly VnHn212Reader _reader;
        private bool _capturing;
        // Đã nhận sự kiện START của lần quét hiện tại. StopFingerCapture không huỷ được lần quét đang chạy,
        // nên kết quả của lần quét cũ (đến trước START mới) phải bỏ qua
        private bool _scanStarted;
        private int _session;
        private CaptureState _state;
        private Font? _msgRegular, _msgBold;

        /// <summary>Mã ngón đã chọn (1-10, chuẩn ISO/IEC 19794).</summary>
        public int SelectedFinger => fingerPicker.SelectedFinger;
        public string SelectedFingerName => FingerPicker.GetFingerName(fingerPicker.SelectedFinger);
        /// <summary>Ảnh vân tay thu được của ngón đang thu, null nếu chưa thu thành công.</summary>
        public byte[]? FingerImage { get; private set; }
        /// <summary>Các ngón đã thu thập: mã ngón (1-10) → ảnh vân tay. Thu thành công là lưu ngay.</summary>
        public Dictionary<int, byte[]> Fingers { get; }

        public FingerForm(VnHn212Reader reader, IReadOnlyDictionary<int, byte[]>? captured = null)
        {
            _reader = reader;
            Fingers = captured != null ? new Dictionary<int, byte[]>(captured) : new Dictionary<int, byte[]>();
            InitializeComponent();
            DoubleBuffered = true;
            // Form không viền: kéo phần tiêu đề để di chuyển
            MouseDown += DragForm;
            lblTitle.MouseDown += DragForm;
            lbMessage.Paint += lbMessage_Paint;
        }

        private void FingerForm_Load(object sender, EventArgs e)
        {
            FitToScreen();
            _reader.OnStatusChanged += _reader_OnStatusChanged;
            fingerPicker.SetCapturedFingers(Fingers.Keys);
            // Đã thu từ trước thì chọn ngón đã thu ưu tiên nhất, chưa thì chọn ngón ưu tiên nhất (cái phải)
            int code = FingerPriority.FirstOrDefault(Fingers.ContainsKey);
            fingerPicker.SelectedFinger = code > 0 ? code : FingerPriority[0];
            ShowSelectedFinger();
        }

        private void FingerForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (WindowState == FormWindowState.Normal)
                _lastSize = Size;
            _session++;
            StopCapture();
            try
            {
                _reader.OnStatusChanged -= _reader_OnStatusChanged;
            }
            catch (Exception) { }
            pictureBoxFinger.Image?.Dispose();
            pictureBoxFinger.Image = null;
            lbMessage.Font = _msgRegular ?? lbMessage.Font;
            _msgBold?.Dispose();
        }


        /// <summary>Kích thước người dùng đã chỉnh, dùng lại cho lần mở sau trong cùng phiên chạy.</summary>
        private static Size? _lastSize;

        /// <summary>
        /// Đặt kích thước ban đầu (kích thước đã chỉnh lần trước nếu có), không vượt quá vùng làm việc của màn hình,
        /// rồi căn giữa lại theo form cha.
        /// </summary>
        private void FitToScreen()
        {
            Rectangle wa = Screen.FromControl(Owner ?? (Control)this).WorkingArea;
            MinimumSize = new Size(LogicalToDeviceUnits(460), LogicalToDeviceUnits(540));
            Size size = _lastSize ?? Size;
            int maxH = wa.Height - LogicalToDeviceUnits(8);
            size = new Size(Math.Min(size.Width, wa.Width), Math.Max(MinimumSize.Height, Math.Min(size.Height, maxH)));
            Size = size;
            LayoutContent();

            // Đổi kích thước sau khi đã định vị CenterParent → căn giữa lại và giữ trong màn hình
            Rectangle anchor = Owner?.Bounds ?? wa;
            int x = anchor.Left + (anchor.Width - Width) / 2;
            int y = anchor.Top + (anchor.Height - Height) / 2;
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(x, y);
        }

        /// <summary>
        /// Xếp lại các phần theo kích thước form: nút ở đáy, phần còn lại chia cho hình bàn tay (45%) và
        /// khung thu vân tay; ảnh vân tay giữ tỉ lệ 210:250 và lấp đầy khoảng trống giữa tiêu đề và thông báo.
        /// </summary>
        private void LayoutContent()
        {
            if (btnRight is null || cardCapture is null)
                return;   // OnResize gọi từ constructor của Form, trước InitializeComponent
            int w = ClientSize.Width, h = ClientSize.Height;
            int m = LogicalToDeviceUnits(20), gap = LogicalToDeviceUnits(16);

            btnClose.Left = w - m - btnClose.Width;
            pnlHeaderLine.Width = pnlFooterLine.Width = w;

            int btnH = btnRight.Height;
            int btnTop = h - gap - btnH;
            int btnW = (w - 2 * m - LogicalToDeviceUnits(20)) / 2;
            btnLeft.SetBounds(m, btnTop, btnW, btnH);
            btnRight.SetBounds(w - m - btnW, btnTop, btnW, btnH);
            pnlFooterLine.Top = btnTop - gap;

            int top = pnlHeaderLine.Bottom + gap - 1;
            int bottom = pnlFooterLine.Top - gap;
            int avail = Math.Max(0, bottom - top - gap);
            int cardW = w - 2 * m;
            cardHands.SetBounds(m, top, cardW, avail * 45 / 100);
            cardCapture.SetBounds(m, cardHands.Bottom + gap, cardW, Math.Max(0, bottom - cardHands.Bottom - gap));

            int cw = cardCapture.ClientSize.Width, ch = cardCapture.ClientSize.Height;
            lblCaptureTitle.SetBounds(1, LogicalToDeviceUnits(10), cw - 2, LogicalToDeviceUnits(30));
            int msgH = Math.Min(LogicalToDeviceUnits(66), Math.Max(LogicalToDeviceUnits(44), ch / 6));
            lbMessage.SetBounds(LogicalToDeviceUnits(12), ch - LogicalToDeviceUnits(10) - msgH, cw - LogicalToDeviceUnits(24), msgH);
            lbMessage.Invalidate();   // thông báo tự vẽ (có chữ đậm) cần xuống dòng lại theo bề rộng mới
            int picTop = lblCaptureTitle.Bottom + LogicalToDeviceUnits(6);
            int picH = Math.Max(LogicalToDeviceUnits(60), lbMessage.Top - LogicalToDeviceUnits(8) - picTop);
            int picW = picH * 210 / 250;
            int maxPicW = cw - LogicalToDeviceUnits(24);
            if (picW > maxPicW)
            {
                picW = maxPicW;
                picH = picW * 250 / 210;
            }
            pictureBoxFinger.SetBounds((cw - picW) / 2, picTop, picW, picH);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutContent();
            Invalidate();   // vẽ lại viền và nút kéo góc
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            _lastSize = Size;
        }

        /// <summary>Form không viền: tự trả vùng viền/góc cho Windows để kéo chỉnh to nhỏ.</summary>
        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            base.WndProc(ref m);
            if (m.Msg != WM_NCHITTEST || WindowState != FormWindowState.Normal)
                return;
            long lp = m.LParam.ToInt64();
            Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int grip = LogicalToDeviceUnits(6), corner = LogicalToDeviceUnits(16);
            bool left = p.X < grip, right = p.X >= ClientSize.Width - grip;
            bool top = p.Y < grip, bottom = p.Y >= ClientSize.Height - grip;
            // Góc phải dưới có biểu tượng kéo, vùng bắt rộng hơn
            if (p.X >= ClientSize.Width - corner && p.Y >= ClientSize.Height - corner)
                right = bottom = true;
            int hit = (top, bottom, left, right) switch
            {
                (true, _, true, _) => 13,   // HTTOPLEFT
                (true, _, _, true) => 14,   // HTTOPRIGHT
                (_, true, true, _) => 16,   // HTBOTTOMLEFT
                (_, true, _, true) => 17,   // HTBOTTOMRIGHT
                (true, _, _, _) => 12,      // HTTOP
                (_, true, _, _) => 15,      // HTBOTTOM
                (_, _, true, _) => 10,      // HTLEFT
                (_, _, _, true) => 11,      // HTRIGHT
                _ => 0
            };
            if (hit != 0)
                m.Result = (IntPtr)hit;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // Viền đậm 2px
            using var pen = new Pen(Color.FromArgb(120, 130, 145), 2F);
            e.Graphics.DrawRectangle(pen, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);

            // Biểu tượng kéo chỉnh kích thước ở góc phải dưới (3 vạch chéo)
            using var grip = new Pen(Color.FromArgb(160, 168, 180), 1.5F);
            int s = LogicalToDeviceUnits(4), r = ClientSize.Width - LogicalToDeviceUnits(5), b = ClientSize.Height - LogicalToDeviceUnits(5);
            for (int i = 1; i <= 3; i++)
                e.Graphics.DrawLine(grip, r - i * s, b, r, b - i * s);
        }

        private void DragForm(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;
            NativeDrag.Begin(this);
        }

        private void fingerPicker_SelectedFingerChanged(object? sender, EventArgs e)
        {
            if (!IsHandleCreated)
                return;
            _session++;
            StopCapture();
            ShowSelectedFinger();
        }

        /// <summary>Ngón đang chọn đã thu thì hiện ảnh và trạng thái thành công, chưa thì về trạng thái chờ thu.</summary>
        private void ShowSelectedFinger()
        {
            int code = fingerPicker.SelectedFinger;
            lblPriority.Text = code == FingerPriority[0] || code <= 0
                ? $"Ưu tiên: {FingerPicker.GetFingerName(FingerPriority[0])}"
                : $"Đã chọn: {SelectedFingerName}";
            if (Fingers.TryGetValue(code, out var bts))
            {
                FingerImage = bts;
                SetImage(bts);
                SetState(CaptureState.Success);
            }
            else
            {
                FingerImage = null;
                SetImage(null);
                SetState(CaptureState.Idle);
            }
        }

        private void SetState(CaptureState state)
        {
            _state = state;
            switch (state)
            {
                case CaptureState.Idle:
                    SetMessage(SelectedFinger > 0
                        ? "Vui lòng đặt **ngón tay ưu tiên** lên vị trí quét vân tay để tiếp tục."
                        : "Bấm vào ngón tay để chọn ngón cần thu thập.", Theme.TextPrimary, false);
                    SetButtons("Hủy", "Bắt đầu thu thập", SelectedFinger > 0);
                    break;
                case CaptureState.Capturing:
                    SetButtons("Hủy", "Đang thu thập...", false);
                    break;
                case CaptureState.Failed:
                    SetButtons("Hủy", "Thu thập lại", true);
                    break;
                case CaptureState.Success:
                    SetMessage("Đã thu thập vân tay thành công!", Theme.Success, true);
                    SetButtons("Thu lại", "Hoàn tất", true);
                    break;
            }
        }

        private void SetButtons(string left, string right, bool rightEnabled)
        {
            btnLeft.Text = left;
            btnRight.Text = right;
            btnRight.Enabled = rightEnabled;
            btnRight.BackColor = rightEnabled ? Theme.Success : Color.FromArgb(165, 196, 167);
        }

        /// <summary>
        /// Hiện thông báo. Phần nằm giữa **...** được in đậm (khi đó tự vẽ chữ trong lbMessage_Paint,
        /// vì Label không hỗ trợ trộn font).
        /// </summary>
        private void SetMessage(string text, Color color, bool bold)
        {
            lbMessage.ForeColor = color;
            _msgRegular ??= lbMessage.Font;
            _msgBold ??= new Font(_msgRegular, FontStyle.Bold);
            lbMessage.Font = bold ? _msgBold : _msgRegular;
            if (text.Contains("**"))
            {
                // Tách theo "**": các đoạn lẻ (1, 3, ...) là đoạn in đậm
                _msgRuns = text.Split("**").Select((s, i) => (s, bold || i % 2 == 1)).ToArray();
                lbMessage.Text = string.Empty;
                lbMessage.AccessibleName = text.Replace("**", "");
            }
            else
            {
                _msgRuns = null;
                lbMessage.Text = text;
                lbMessage.AccessibleName = null;
            }
            lbMessage.Invalidate();
        }

        private (string Text, bool Bold)[]? _msgRuns;

        /// <summary>Vẽ thông báo có đoạn in đậm: tự xuống dòng theo từ, căn giữa ngang và dọc như Label.</summary>
        private void lbMessage_Paint(object? sender, PaintEventArgs e)
        {
            if (_msgRuns == null || _msgRegular == null || _msgBold == null)
                return;
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Graphics g = e.Graphics;
            int maxW = lbMessage.ClientSize.Width;
            int spaceW = TextRenderer.MeasureText(g, "a a", _msgRegular, Size.Empty, flags).Width
                       - TextRenderer.MeasureText(g, "aa", _msgRegular, Size.Empty, flags).Width;

            var lines = new List<List<(string Word, Font Font, int X, int W)>> { new() };
            int lineW = 0;
            bool pendingSpace = false;
            foreach (var (runText, runBold) in _msgRuns)
            {
                Font font = runBold ? _msgBold : _msgRegular;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(runText, @"\S+|\s+"))
                {
                    if (char.IsWhiteSpace(m.Value[0]))
                    {
                        pendingSpace = true;
                        continue;
                    }
                    int w = TextRenderer.MeasureText(g, m.Value, font, Size.Empty, flags).Width;
                    var line = lines[^1];
                    int x = line.Count > 0 && pendingSpace ? lineW + spaceW : lineW;
                    if (line.Count > 0 && x + w > maxW)
                    {
                        line = new();
                        lines.Add(line);
                        x = 0;
                    }
                    line.Add((m.Value, font, x, w));
                    lineW = x + w;
                    pendingSpace = false;
                }
            }

            int lineH = Math.Max(_msgRegular.Height, _msgBold.Height);
            int y = (lbMessage.ClientSize.Height - lines.Count * lineH) / 2;
            foreach (var line in lines)
            {
                if (line.Count > 0)
                {
                    int width = line[^1].X + line[^1].W;
                    int x0 = (maxW - width) / 2;
                    foreach (var (word, font, x, _) in line)
                        TextRenderer.DrawText(g, word, font, new Point(x0 + x, y + (lineH - font.Height) / 2), lbMessage.ForeColor, flags);
                }
                y += lineH;
            }
        }

        private void SetImage(byte[]? bts)
        {
            var old = pictureBoxFinger.Image;
            pictureBoxFinger.Image = bts != null ? ImageUtils.BytesToBitmap(bts) : null;
            old?.Dispose();
            pictureBoxFinger.Invalidate();
        }

        private void btnLeft_Click(object? sender, EventArgs e)
        {
            if (_state == CaptureState.Success)
                StartCapture();   // Thu lại
            else
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        private void btnRight_Click(object? sender, EventArgs e)
        {
            switch (_state)
            {
                case CaptureState.Idle:
                case CaptureState.Failed:
                    if (SelectedFinger > 0)
                        StartCapture();
                    break;
                case CaptureState.Success:
                    DialogResult = DialogResult.OK;
                    Close();
                    break;
            }
        }

        private async void StartCapture()
        {
            int session = ++_session;
            FingerImage = null;
            SetImage(null);
            SetState(CaptureState.Capturing);
            SetMessage("Vui lòng chờ...", Theme.Info, false);

            // Luôn đóng phiên trước (kể cả đã thu xong) rồi chờ thiết bị giải phóng cảm biến
            StopCapture();
            await Task.Delay(500);
            if (session != _session || IsDisposed)
                return;

            try
            {
                _scanStarted = false;
                _capturing = true;
                _reader.StartFingerCapture(10000);
            }
            catch (Exception ex)
            {
                _log.Error("StartFingerCapture", ex);
                _capturing = false;
                SetState(CaptureState.Failed);
                SetMessage(ErrorText.Translate(ex.Message), Theme.Danger, true);
            }
        }

        private void StopCapture()
        {
            // Sự kiện đến sau khi dừng (của phiên cũ) sẽ bị bỏ qua vì _capturing = false
            _capturing = false;
            try
            {
                _reader.StopFingerCapture();
            }
            catch (Exception) { }
        }

        private void _reader_OnStatusChanged(object sender, RAR.IdCard.Sdk.Reader.StatusEventArgs e)
        {
            if (e.EventName != EVENT_NAMES.FINGER_PRINT || e is not FingerPrintEventArgs f)
                return;
            // SDK dùng lại MỘT đối tượng sự kiện cho mọi bước, đẩy qua hàng đợi và vẫn sửa nó trên luồng thiết bị.
            // Phải chụp giá trị ngay khi nhận, nếu không có lúc đọc được trạng thái lẫn lộn
            // (Step = FINISH nhưng Status/Message còn của bước trước, vd "Done") → báo lỗi không xác định.
            var step = f.Step;
            var status = f.Status;
            var message = f.Message;
            var data = f.FrameData;
            if (IsDisposed)
                return;
            //Call from other thread
            if (this.InvokeRequired)
            {
                this.Invoke((MethodInvoker)(() => ProcessFingerPrintEvent(step, status, message, data)));
            }
            else
            {
                ProcessFingerPrintEvent(step, status, message, data);
            }
        }

        private void ProcessFingerPrintEvent(FINGER_PRINT_STEPS step, FINGER_PRINT_STATUS status, string? message, byte[]? data)
        {
            if (!_capturing || IsDisposed)
                return;
            if (step == FINGER_PRINT_STEPS.START)
            {
                _scanStarted = true;
                SetMessage("Nhận mẫu vân tay", Theme.Info, false);
                return;
            }
            if (!_scanStarted)
                return;
            if (step == FINGER_PRINT_STEPS.FINISH)
            {
                // Trạng thái chưa ghi xong (SDK đang sửa dở) thì chờ sự kiện FINISH thật đến sau
                if (status == FINGER_PRINT_STATUS.SUCCESS && data == null)
                    return;
                if (status != FINGER_PRINT_STATUS.SUCCESS && status != FINGER_PRINT_STATUS.TIMEOUT && status != FINGER_PRINT_STATUS.FAILURE)
                    return;

                _capturing = false;
                if (status == FINGER_PRINT_STATUS.SUCCESS)
                {
                    var bts = data!;
                    _log.Info($"Finger header: {BitConverter.ToString(bts, 0, Math.Min(8, bts.Length))}, length={bts.Length}");
                    FingerImage = bts;
                    Fingers[SelectedFinger] = bts;
                    fingerPicker.SetCapturedFingers(Fingers.Keys);
                    SetImage(bts);
                    SetState(CaptureState.Success);
                    return;
                }
                SetState(CaptureState.Failed);
                if (status == FINGER_PRINT_STATUS.TIMEOUT)
                {
                    SetMessage("Hết thời gian, vui lòng bấm Thu thập lại!", Theme.Danger, true);
                    return;
                }
                _log.Warn($"FingerCapture failed: {message}");
                SetMessage(FingerErrorText(message), Theme.Danger, true);
                return;
            }
            if (step == FINGER_PRINT_STEPS.CAPTURING)
            {
                string text = status switch
                {
                    FINGER_PRINT_STATUS.WaitForSensorInitialization => "Đang khởi tạo...",
                    FINGER_PRINT_STATUS.LiftFinger => "Nhấc tay ra và đặt lại...",
                    FINGER_PRINT_STATUS.PutFingerOnSensor => $"Đặt {SelectedFingerName.ToLower()} lên vị trí quét vân tay...",
                    FINGER_PRINT_STATUS.KeepFingerOnSensor => "Giữ tay trên cảm biến...",
                    _ => "Vui lòng chờ..."
                };
                SetMessage(text, Theme.Info, true);
            }
        }

        /// <summary>Chưa có ảnh thì vẽ biểu tượng vân tay mờ (viền bo góc + các vòng vân).</summary>
        private void pictureBoxFinger_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rc = pictureBoxFinger.ClientRectangle;
            using (var border = new Pen(Theme.Border, 1.5f))
            using (var path = Theme.RoundedRect(new RectangleF(1, 1, rc.Width - 3, rc.Height - 3), 8))
                g.DrawPath(border, path);
            if (pictureBoxFinger.Image != null)
                return;

            float k = DeviceDpi / 96f;
            float cx = rc.Width / 2f;
            float top = rc.Height * 0.16f;
            float bottom = rc.Height * 0.78f;
            using var pen = new Pen(Color.FromArgb(120, 130, 145), 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            // Các vòng vân hình chữ U ngược lồng nhau, càng ra ngoài càng rộng
            for (int i = 0; i < 7; i++)
            {
                float r = (6 + i * 7) * k;
                float arcTop = top + (6 - i) * 7 * k;
                float legBottom = bottom - Math.Max(0, 3 - i) * 10 * k;
                using var p = new GraphicsPath();
                p.AddLine(cx - r, legBottom, cx - r, arcTop + r);
                p.AddArc(cx - r, arcTop, r * 2, r * 2, 180, 180);
                p.AddLine(cx + r, arcTop + r, cx + r, legBottom);
                g.DrawPath(pen, p);
            }
            // Hai vệt cong phía dưới
            for (int i = 0; i < 2; i++)
            {
                float w = (60 - i * 22) * k;
                float y = bottom + (8 + i * 9) * k;
                g.DrawArc(pen, cx - w / 2, y, w, 16 * k, 200, 140);
            }
        }

        /// <summary>
        /// Thông báo lỗi thu vân tay. SDK trả về "Exception: ..." hoặc tên trạng thái của cảm biến
        /// (BadQuality, Canceled, ...), không khớp quy tắc chung của ErrorText nên xử lý riêng.
        /// </summary>
        private static string FingerErrorText(string? message)
        {
            string m = message ?? "";
            if (m.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return "Không tìm thấy cảm biến vân tay. Vui lòng kiểm tra kết nối thiết bị!";
            if (m.Contains("cancel", StringComparison.OrdinalIgnoreCase))
                return "Đã hủy thu vân tay, vui lòng bấm Thu thập lại!";
            if (m.Contains("quality", StringComparison.OrdinalIgnoreCase) || m.Contains("size", StringComparison.OrdinalIgnoreCase))
                return "Ảnh vân tay chưa rõ. Vui lòng đặt ngón tay ngay ngắn, ấn đều và bấm Thu thập lại!";
            return "Không thu được vân tay, vui lòng bấm Thu thập lại!";
        }

        /// <summary>Kéo form không viền bằng cách giả lập kéo thanh tiêu đề.</summary>
        private static class NativeDrag
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern bool ReleaseCapture();

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

            public static void Begin(Form form)
            {
                ReleaseCapture();
                SendMessage(form.Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
            }
        }
    }
}
