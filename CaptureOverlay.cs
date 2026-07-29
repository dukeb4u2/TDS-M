using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TDSMacroStudio;

public sealed record TemplateCapture(Bitmap Bitmap, Rectangle ScreenRectangle);

public sealed class CaptureOverlay : Form
{
    private readonly Bitmap _screenshot;
    private Point _start;
    private Rectangle _selection;
    private bool _dragging;
    public TemplateCapture? Result { get; private set; }

    private CaptureOverlay()
    {
        var screen = SystemInformation.VirtualScreen;
        _screenshot = VisionService.CaptureScreen(screen);
        Bounds = screen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
    }

    public static TemplateCapture? Pick(IWin32Window owner)
    {
        using var overlay = new CaptureOverlay();
        return overlay.ShowDialog(owner) == DialogResult.OK ? overlay.Result : null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.DrawImageUnscaled(_screenshot, 0, 0);
        using var dim = new SolidBrush(Color.FromArgb(115, 0, 0, 0));
        e.Graphics.FillRectangle(dim, ClientRectangle);
        if (_selection.Width > 0 && _selection.Height > 0)
        {
            e.Graphics.SetClip(_selection);
            e.Graphics.DrawImageUnscaled(_screenshot, 0, 0);
            e.Graphics.ResetClip();
            using var outline = new Pen(Color.FromArgb(255, 80, 200, 255), 2);
            outline.DashStyle = DashStyle.Dash;
            e.Graphics.DrawRectangle(outline, _selection);
        }
        using var banner = new SolidBrush(Color.FromArgb(210, 15, 19, 27));
        e.Graphics.FillRectangle(banner, 20, 20, 575, 46);
        TextRenderer.DrawText(e.Graphics, "Drag around one distinct TDS button, label, or end screen.  Esc cancels.",
            Font, new Point(34, 34), Color.White);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _start = e.Location;
        _selection = Rectangle.Empty;
        _dragging = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        _selection = Normalize(_start, e.Location);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging || e.Button != MouseButtons.Left) return;
        _dragging = false;
        _selection = Normalize(_start, e.Location);
        if (_selection.Width < 8 || _selection.Height < 8) return;
        var bitmap = new Bitmap(_selection.Width, _selection.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.DrawImage(_screenshot, new Rectangle(Point.Empty, _selection.Size), _selection, GraphicsUnit.Pixel);
        Result = new TemplateCapture(bitmap,
            new Rectangle(Left + _selection.Left, Top + _selection.Top, _selection.Width, _selection.Height));
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _screenshot.Dispose();
        base.Dispose(disposing);
    }

    private static Rectangle Normalize(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}
