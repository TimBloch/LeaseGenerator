using System.Text.Json;
using System.Windows.Forms;
using Docnet.Core;
using Docnet.Core.Models;
using PdfSharpCore.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LeasePdfGeneratorPOC;

public sealed class PdfRectangleMapEditorForm : Form
{
    private sealed class PageInfo
    {
        public int Number { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    private enum DragMode
    {
        None,
        Drawing,
        Moving,
        Resizing
    }

    private readonly string _basePdfPath;
    private string _boxesPath;
    private string _overlayOutputPath;
    private readonly List<PageInfo> _pages;
    private readonly List<SlotBox> _boxes = new();
    private readonly JsonSerializerOptions _jsonOpts = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private readonly Panel _canvas;
    private readonly ComboBox _pagePicker;
    private readonly ListBox _boxList;
    private readonly TextBox _labelText;
    private readonly NumericUpDown _idEditor;
    private readonly Label _status;
    private readonly bool _loadBoxesOnStart;
    private readonly Dictionary<int, Bitmap> _pageBitmapCache = new();

    private RectangleF _pageViewport;
    private SlotBox? _selected;
    private DragMode _dragMode = DragMode.None;
    private Point _mouseStart;
    private SlotBox? _activeBox;
    private (double x0, double y0, double x1, double y1) _startRect;

    public PdfRectangleMapEditorForm(string basePdfPath, string boxesPath, string overlayOutputPath, bool loadBoxesOnStart = false)
    {
        _basePdfPath = basePdfPath;
        _boxesPath = boxesPath;
        _overlayOutputPath = overlayOutputPath;
        _loadBoxesOnStart = loadBoxesOnStart;
        _pages = LoadPages(basePdfPath);
        if (_pages.Count == 0)
            throw new InvalidOperationException("PDF has no pages.");

        Text = "PDF Rectangle Mapper";
        Width = 1400;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 320,
            FixedPanel = FixedPanel.Panel1
        };
        Controls.Add(split);

        _canvas = new DoubleBufferedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(240, 240, 240),
            TabStop = true
        };
        _canvas.Paint += CanvasOnPaint;
        _canvas.MouseDown += CanvasOnMouseDown;
        _canvas.MouseMove += CanvasOnMouseMove;
        _canvas.MouseUp += CanvasOnMouseUp;
        split.Panel2.Controls.Add(_canvas);

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 10,
            Padding = new Padding(8)
        };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        split.Panel1.Controls.Add(left);

        left.Controls.Add(new Label { Text = "Page", AutoSize = true }, 0, 0);
        _pagePicker = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        _pagePicker.Items.AddRange(_pages.Select(p => (object)$"Page {p.Number} ({p.Width:0} x {p.Height:0})").ToArray());
        _pagePicker.SelectedIndexChanged += (_, _) =>
        {
            RefreshBoxList();
            _canvas.Invalidate();
        };
        left.Controls.Add(_pagePicker, 0, 1);

        left.Controls.Add(new Label { Text = "Rectangles", AutoSize = true }, 0, 2);
        _boxList = new ListBox { Dock = DockStyle.Fill };
        _boxList.SelectedIndexChanged += (_, _) =>
        {
            _selected = (_boxList.SelectedItem as DisplaySlotBox)?.Box;
            PullSelectionIntoEditors();
            _canvas.Invalidate();
        };
        left.Controls.Add(_boxList, 0, 4);

        var idRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        idRow.Controls.Add(new Label { Text = "Id", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
        _idEditor = new NumericUpDown { Width = 90, Minimum = 1, Maximum = 100000 };
        _idEditor.ValueChanged += (_, _) =>
        {
            if (_selected is null)
                return;
            _selected.Id = (int)_idEditor.Value;
            RefreshBoxList(keepSelection: _selected);
            _canvas.Invalidate();
        };
        idRow.Controls.Add(_idEditor);
        left.Controls.Add(idRow, 0, 5);

        left.Controls.Add(new Label { Text = "Label", AutoSize = true }, 0, 6);
        _labelText = new TextBox { Dock = DockStyle.Top };
        _labelText.TextChanged += (_, _) =>
        {
            if (_selected is null)
                return;
            _selected.Label = _labelText.Text.Trim();
            RefreshBoxList(keepSelection: _selected);
            _canvas.Invalidate();
        };
        left.Controls.Add(_labelText, 0, 7);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var btnSave = new Button { Text = "Save JSON", AutoSize = true };
        btnSave.Click += (_, _) => SaveBoxes();
        var btnLoad = new Button { Text = "Load JSON", AutoSize = true };
        btnLoad.Click += (_, _) =>
        {
            LoadBoxes(fromPicker: true);
            RefreshBoxList();
            _canvas.Invalidate();
        };
        var btnDelete = new Button { Text = "Delete", AutoSize = true };
        btnDelete.Click += (_, _) => DeleteSelected();
        var btnExport = new Button { Text = "Export PDF", AutoSize = true };
        btnExport.Click += (_, _) => ExportOverlayPdf();
        buttons.Controls.Add(btnSave);
        buttons.Controls.Add(btnLoad);
        buttons.Controls.Add(btnDelete);
        buttons.Controls.Add(btnExport);
        left.Controls.Add(buttons, 0, 8);

        _status = new Label
        {
            Text = "Drag to draw. Drag inside to move. Drag lower-right handle to resize. Ctrl+S saves JSON.",
            AutoSize = true,
            MaximumSize = new Size(300, 0)
        };
        left.Controls.Add(_status, 0, 9);

        _pagePicker.SelectedIndex = 0;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                DeleteSelected();
                e.Handled = true;
            }
            if (e.Control && e.KeyCode == Keys.S)
            {
                SaveBoxes();
                e.Handled = true;
            }
        };

        if (_loadBoxesOnStart)
            LoadBoxes(fromPicker: false);
        else
            _status.Text = $"Started with no rectangles. Save path: {_boxesPath}";
        RefreshBoxList();

        FormClosed += (_, _) =>
        {
            foreach (var kv in _pageBitmapCache)
                kv.Value.Dispose();
            _pageBitmapCache.Clear();
        };
    }

    private static List<PageInfo> LoadPages(string basePdfPath)
    {
        var pages = new List<PageInfo>();
        using var form = XPdfForm.FromFile(basePdfPath);
        for (var i = 0; i < form.PageCount; i++)
        {
            var pageNumber = i + 1;
            form.PageNumber = pageNumber;
            pages.Add(new PageInfo
            {
                Number = pageNumber,
                Width = form.PointWidth,
                Height = form.PointHeight
            });
        }
        return pages;
    }

    private PageInfo CurrentPage => _pages[Math.Max(0, _pagePicker.SelectedIndex)];
    private int CurrentPageNumber => CurrentPage.Number;

    private void LoadBoxes(bool fromPicker)
    {
        var targetPath = _boxesPath;
        if (fromPicker)
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                FileName = Path.GetFileName(_boxesPath),
                InitialDirectory = Path.GetDirectoryName(_boxesPath)
            };
            if (ofd.ShowDialog(this) != DialogResult.OK)
                return;
            targetPath = ofd.FileName;
            _boxesPath = targetPath;
        }

        _boxes.Clear();
        if (!File.Exists(targetPath))
        {
            _status.Text = $"JSON not found: {targetPath}";
            return;
        }

        var json = File.ReadAllText(targetPath);
        var loaded = JsonSerializer.Deserialize<List<SlotBox>>(json, _jsonOpts) ?? new List<SlotBox>();
        foreach (var b in loaded)
        {
            if (b.Page < 1 || b.Page > _pages.Count)
                continue;
            NormalizeBox(b);
            _boxes.Add(b);
        }
        _status.Text = $"Loaded {_boxes.Count} rectangles: {targetPath}";
    }

    private void SaveBoxes()
    {
        foreach (var b in _boxes)
            NormalizeBox(b);

        var dir = Path.GetDirectoryName(_boxesPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(_boxesPath, JsonSerializer.Serialize(_boxes.OrderBy(b => b.Page).ThenBy(b => b.Id), _jsonOpts));
        _status.Text = $"Saved {_boxes.Count} rectangles: {_boxesPath}";
    }

    private void ExportOverlayPdf()
    {
        if (string.IsNullOrWhiteSpace(_overlayOutputPath))
        {
            using var sfd = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = "mapping_rectangles_preview.pdf"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK)
                return;
            _overlayOutputPath = sfd.FileName;
        }

        var outPath = RectangleOverlayPdfExporter.Export(_basePdfPath, _boxes, _overlayOutputPath);
        _status.Text = $"Exported overlay PDF: {outPath}";
    }

    private void RefreshBoxList(SlotBox? keepSelection = null)
    {
        var pageItems = _boxes.Where(b => b.Page == CurrentPageNumber)
            .OrderBy(b => b.Id)
            .ThenBy(b => b.Y0)
            .ToList();

        _boxList.BeginUpdate();
        _boxList.Items.Clear();
        foreach (var b in pageItems)
        {
            var name = string.IsNullOrWhiteSpace(b.Label) ? "(unlabeled)" : b.Label;
            _boxList.Items.Add(new DisplaySlotBox(b, $"S{b.Id} {name}"));
        }
        _boxList.EndUpdate();

        var target = keepSelection ?? _selected;
        if (target is not null)
        {
            for (var i = 0; i < _boxList.Items.Count; i++)
            {
                if (_boxList.Items[i] is DisplaySlotBox d && ReferenceEquals(d.Box, target))
                {
                    _boxList.SelectedIndex = i;
                    break;
                }
            }
        }
    }

    private void PullSelectionIntoEditors()
    {
        if (_selected is null)
        {
            _idEditor.Value = 1;
            _labelText.Text = "";
            return;
        }

        var idValue = (decimal)_selected.Id;
        if (idValue < _idEditor.Minimum)
            idValue = _idEditor.Minimum;
        if (idValue > _idEditor.Maximum)
            idValue = _idEditor.Maximum;
        _idEditor.Value = idValue;
        _labelText.Text = _selected.Label ?? "";
    }

    private void CanvasOnPaint(object? sender, PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var page = CurrentPage;
        var margin = 16f;
        var area = new RectangleF(margin, margin, _canvas.ClientSize.Width - (2 * margin), _canvas.ClientSize.Height - (2 * margin));
        if (area.Width <= 0 || area.Height <= 0)
            return;

        var scale = Math.Min((float)(area.Width / page.Width), (float)(area.Height / page.Height));
        var width = (float)(page.Width * scale);
        var height = (float)(page.Height * scale);
        var x = area.X + ((area.Width - width) / 2f);
        var y = area.Y + ((area.Height - height) / 2f);
        _pageViewport = new RectangleF(x, y, width, height);

        using var pageBrush = new SolidBrush(Color.White);
        using var pagePen = new Pen(Color.Black, 1f);
        e.Graphics.FillRectangle(pageBrush, _pageViewport);
        e.Graphics.DrawRectangle(pagePen, _pageViewport.X, _pageViewport.Y, _pageViewport.Width, _pageViewport.Height);
        DrawPdfBackground(e.Graphics, CurrentPageNumber);

        using var rectPen = new Pen(Color.Red, 1.8f);
        using var fillBrush = new SolidBrush(Color.FromArgb(40, 255, 0, 0));
        using var selectedPen = new Pen(Color.DarkRed, 2.6f);
        using var labelBrush = new SolidBrush(Color.DarkRed);
        using var labelFont = new Font(FontFamily.GenericSansSerif, 8f, FontStyle.Bold);

        foreach (var b in _boxes.Where(b => b.Page == CurrentPageNumber))
        {
            var r = ToScreenRect(b);
            e.Graphics.FillRectangle(fillBrush, r);
            e.Graphics.DrawRectangle(ReferenceEquals(b, _selected) ? selectedPen : rectPen, r.X, r.Y, r.Width, r.Height);
            var text = string.IsNullOrWhiteSpace(b.Label) ? $"S{b.Id}" : $"S{b.Id} {b.Label}";
            e.Graphics.DrawString(text, labelFont, labelBrush, r.Left + 2, Math.Max(_pageViewport.Top + 2, r.Top - 14));

            if (ReferenceEquals(b, _selected))
            {
                var h = ResizeHandle(r);
                e.Graphics.FillRectangle(Brushes.DarkRed, h);
            }
        }
    }

    private void CanvasOnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        if (!_pageViewport.Contains(e.Location))
            return;

        _canvas.Focus();
        _mouseStart = e.Location;

        if (_selected is not null)
        {
            var selectedRect = ToScreenRect(_selected);
            if (ResizeHandle(selectedRect).Contains(e.Location))
            {
                _dragMode = DragMode.Resizing;
                _activeBox = _selected;
                _startRect = (_selected.X0, _selected.Y0, _selected.X1, _selected.Y1);
                return;
            }
        }

        var hit = HitTest(e.Location);
        if (hit is not null)
        {
            Select(hit);
            _dragMode = DragMode.Moving;
            _activeBox = hit;
            _startRect = (hit.X0, hit.Y0, hit.X1, hit.Y1);
            return;
        }

        var pdfPoint = ScreenToPdf(e.Location);
        if (pdfPoint is null)
            return;

        var nextId = NextId();
        var box = new SlotBox
        {
            Id = nextId,
            Page = CurrentPageNumber,
            X0 = pdfPoint.Value.X,
            Y0 = pdfPoint.Value.Y,
            X1 = pdfPoint.Value.X,
            Y1 = pdfPoint.Value.Y,
            Label = $"Field{nextId}"
        };
        _boxes.Add(box);
        Select(box);
        _dragMode = DragMode.Drawing;
        _activeBox = box;
        _startRect = (box.X0, box.Y0, box.X1, box.Y1);
        _canvas.Invalidate();
    }

    private void CanvasOnMouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragMode == DragMode.None || _activeBox is null)
            return;

        var fromPdf = ScreenToPdf(_mouseStart);
        var toPdf = ScreenToPdf(e.Location);
        if (fromPdf is null || toPdf is null)
            return;

        var dx = toPdf.Value.X - fromPdf.Value.X;
        var dy = toPdf.Value.Y - fromPdf.Value.Y;

        switch (_dragMode)
        {
            case DragMode.Drawing:
                _activeBox.X0 = _startRect.x0;
                _activeBox.Y0 = _startRect.y0;
                _activeBox.X1 = toPdf.Value.X;
                _activeBox.Y1 = toPdf.Value.Y;
                NormalizeBox(_activeBox);
                break;

            case DragMode.Moving:
                _activeBox.X0 = _startRect.x0 + dx;
                _activeBox.Y0 = _startRect.y0 + dy;
                _activeBox.X1 = _startRect.x1 + dx;
                _activeBox.Y1 = _startRect.y1 + dy;
                ClampToPage(_activeBox);
                break;

            case DragMode.Resizing:
                _activeBox.X1 = _startRect.x1 + dx;
                _activeBox.Y1 = _startRect.y1 + dy;
                ClampToPage(_activeBox);
                NormalizeBox(_activeBox);
                break;
        }

        RefreshBoxList(keepSelection: _activeBox);
        _canvas.Invalidate();
    }

    private void CanvasOnMouseUp(object? sender, MouseEventArgs e)
    {
        if (_dragMode == DragMode.Drawing && _activeBox is not null)
        {
            var w = Math.Abs(_activeBox.X1 - _activeBox.X0);
            var h = Math.Abs(_activeBox.Y1 - _activeBox.Y0);
            if (w < 2 || h < 2)
            {
                _boxes.Remove(_activeBox);
                _selected = null;
            }
        }

        _dragMode = DragMode.None;
        _activeBox = null;
        RefreshBoxList(keepSelection: _selected);
        _canvas.Invalidate();
    }

    private void DeleteSelected()
    {
        if (_selected is null)
            return;
        _boxes.Remove(_selected);
        _selected = null;
        RefreshBoxList();
        PullSelectionIntoEditors();
        _canvas.Invalidate();
    }

    private void Select(SlotBox? box)
    {
        _selected = box;
        if (_selected is null)
        {
            _boxList.ClearSelected();
            PullSelectionIntoEditors();
            return;
        }

        for (var i = 0; i < _boxList.Items.Count; i++)
        {
            if (_boxList.Items[i] is DisplaySlotBox d && ReferenceEquals(d.Box, _selected))
            {
                _boxList.SelectedIndex = i;
                break;
            }
        }
        PullSelectionIntoEditors();
    }

    private SlotBox? HitTest(Point p)
    {
        foreach (var b in _boxes.Where(b => b.Page == CurrentPageNumber).OrderByDescending(x => x.Id))
        {
            var r = ToScreenRect(b);
            if (r.Contains(p))
                return b;
        }
        return null;
    }

    private RectangleF ToScreenRect(SlotBox b)
    {
        var page = CurrentPage;
        var x0 = Math.Min(b.X0, b.X1);
        var x1 = Math.Max(b.X0, b.X1);
        var y0 = Math.Min(b.Y0, b.Y1);
        var y1 = Math.Max(b.Y0, b.Y1);

        var sx0 = PdfToScreenX(x0, page.Width);
        var sx1 = PdfToScreenX(x1, page.Width);
        var sy0 = PdfToScreenY(y1, page.Height);
        var sy1 = PdfToScreenY(y0, page.Height);

        return RectangleF.FromLTRB(sx0, sy0, sx1, sy1);
    }

    private float PdfToScreenX(double x, double pageWidth) => _pageViewport.Left + (float)(x / pageWidth * _pageViewport.Width);
    private float PdfToScreenY(double y, double pageHeight) => _pageViewport.Bottom - (float)(y / pageHeight * _pageViewport.Height);

    private PointF? ScreenToPdf(Point p)
    {
        if (!_pageViewport.Contains(p))
            return null;

        var page = CurrentPage;
        var nx = (p.X - _pageViewport.Left) / _pageViewport.Width;
        var nyTop = (p.Y - _pageViewport.Top) / _pageViewport.Height;
        var pdfX = (float)(Math.Clamp(nx, 0, 1) * page.Width);
        var pdfY = (float)((1 - Math.Clamp(nyTop, 0, 1)) * page.Height);
        return new PointF(pdfX, pdfY);
    }

    private void NormalizeBox(SlotBox b)
    {
        var x0 = Math.Min(b.X0, b.X1);
        var y0 = Math.Min(b.Y0, b.Y1);
        var x1 = Math.Max(b.X0, b.X1);
        var y1 = Math.Max(b.Y0, b.Y1);
        b.X0 = x0;
        b.Y0 = y0;
        b.X1 = x1;
        b.Y1 = y1;
        ClampToPage(b);
    }

    private void ClampToPage(SlotBox b)
    {
        var page = _pages[b.Page - 1];
        b.X0 = Math.Clamp(b.X0, 0, page.Width);
        b.Y0 = Math.Clamp(b.Y0, 0, page.Height);
        b.X1 = Math.Clamp(b.X1, 0, page.Width);
        b.Y1 = Math.Clamp(b.Y1, 0, page.Height);
    }

    private int NextId()
    {
        if (_boxes.Count == 0)
            return 1;
        return _boxes.Max(b => b.Id) + 1;
    }

    private void DrawPdfBackground(Graphics g, int pageNumber)
    {
        if (!_pageBitmapCache.TryGetValue(pageNumber, out var bmp))
        {
            bmp = RenderPdfPage(pageNumber);
            if (bmp is not null)
                _pageBitmapCache[pageNumber] = bmp;
        }

        if (bmp is null)
            return;

        g.DrawImage(bmp, _pageViewport);
    }

    private Bitmap? RenderPdfPage(int pageNumber)
    {
        try
        {
            var page = _pages[pageNumber - 1];
            var renderScale = 2.0;
            var targetWidth = Math.Max(1, (int)Math.Round(page.Width * renderScale));
            var targetHeight = Math.Max(1, (int)Math.Round(page.Height * renderScale));

            using var docReader = DocLib.Instance.GetDocReader(_basePdfPath, new PageDimensions(targetWidth, targetHeight));
            using var pageReader = docReader.GetPageReader(pageNumber - 1);
            var rawBytes = pageReader.GetImage();
            var width = pageReader.GetPageWidth();
            var height = pageReader.GetPageHeight();
            if (rawBytes.Length == 0 || width <= 0 || height <= 0)
                return null;

            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, width, height);
            var bits = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                Marshal.Copy(rawBytes, 0, bits.Scan0, Math.Min(rawBytes.Length, Math.Abs(bits.Stride) * height));
            }
            finally
            {
                bitmap.UnlockBits(bits);
            }

            return bitmap;
        }
        catch (Exception ex)
        {
            _status.Text = $"Could not render PDF page {pageNumber}: {ex.Message}";
            return null;
        }
    }

    private static RectangleF ResizeHandle(RectangleF rect)
    {
        const float size = 8f;
        return new RectangleF(rect.Right - size, rect.Bottom - size, size, size);
    }

    private sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    private sealed class DisplaySlotBox
    {
        public DisplaySlotBox(SlotBox box, string text)
        {
            Box = box;
            Text = text;
        }

        public SlotBox Box { get; }
        public string Text { get; }
        public override string ToString() => Text;
    }
}
