using System.Drawing.Text;
using DComEasy.App;

internal static partial class Program
{
    // The reference is unhinted antialiased text with the ORIGINAL font/size.
    // Missing smoothing, a font substitution or changing the size must fail.
    private static void CheckFontRendering(string? screenshots)
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        var tabs = Field<TabControl>(form, "MainTabs");
        var gridType = typeof(MainForm).Assembly.GetType("DComEasy.App.TextSelectableDataGridView")!;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            form.ShowInspection(DesignReferenceSnapshot(language) with
            {
                DcomRolePermissions = CompletePermissionMatrix(),
                DcomConfigurationPermissions = CompletePermissionMatrix(),
                DcomProtocols = [new("ncacn_ip_tcp", "TCP/IP", true), new("ncacn_http", "RPC over HTTP", false)]
            });
            foreach (var (page, name, column) in new[]
                     {
                         (0, "InspectionGrid", "InspectionName"), (0, "DcomRolePermissionsGrid", "RolePrincipal"),
                         (0, "DcomRolePermissionsGrid", "RoleScope"), (1, "ProtocolsGrid", "ProtocolName"),
                         (1, "PermissionsGrid", "Principal"), (1, "PermissionsGrid", "PermissionScope")
                     })
            {
                tabs.SelectedIndex = page;
                Application.DoEvents();
                var grid = Field<DataGridView>(form, name);
                grid.CurrentCell = null;
                grid.ClearSelection();
                var cell = grid.Rows[0].Cells[column];
                // WinForms reuses its inherited-style cache during formatting.
                // Keep an independent snapshot for the reference image.
                var style = cell.InheritedStyle.Clone();
                Check(style.Font is { Name: "DComEasy Report Sans", SizeInPoints: 9.25f, Bold: true },
                    $"{language}/{name}/{column}: keep the diagnosis table font, size and weight");
                var bounds = (Rectangle)grid.GetType().GetMethod("GetTextBounds", PrivateInstance)!.Invoke(grid, [cell])!;
                using var actual = new Bitmap(grid.Width, grid.Height);
                using var expected = new Bitmap(grid.Width, grid.Height);
                using (var graphics = Graphics.FromImage(actual))
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                    gridType.GetMethod("DrawSelectableText", PrivateInstance)!.Invoke(grid, [graphics, cell, grid.ClientRectangle]);
                    Check(graphics.TextRenderingHint == TextRenderingHint.SingleBitPerPixelGridFit,
                        "grid text must restore the caller's graphics state");
                }
                using (var graphics = Graphics.FromImage(expected))
                using (var ink = new SolidBrush(style.ForeColor))
                using (var format = new StringFormat(StringFormat.GenericTypographic)
                       {
                           FormatFlags = StringFormat.GenericTypographic.FormatFlags | StringFormatFlags.MeasureTrailingSpaces
                               | (style.WrapMode == DataGridViewTriState.True ? 0 : StringFormatFlags.NoWrap),
                           Trimming = StringTrimming.EllipsisCharacter,
                           Alignment = style.Alignment == DataGridViewContentAlignment.MiddleCenter
                               ? StringAlignment.Center : StringAlignment.Near,
                           LineAlignment = StringAlignment.Center
                       })
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                    graphics.SetClip(Rectangle.Intersect(bounds, grid.ClientRectangle));
                    graphics.DrawString(Convert.ToString(cell.FormattedValue), style.Font!, ink, bounds, format);
                }
                var same = SameTextPixels(actual, expected, Rectangle.Intersect(bounds, grid.ClientRectangle));
                if (!same && screenshots is not null)
                {
                    Directory.CreateDirectory(screenshots);
                    actual.Save(Path.Combine(screenshots, $"{language}-{name}-{column}-actual.png"));
                    expected.Save(Path.Combine(screenshots, $"{language}-{name}-{column}-expected.png"));
                    Console.WriteLine($"{name}/{column}: bounds={bounds}, align={style.Alignment}, wrap={style.WrapMode}, color={style.ForeColor}");
                }
                Check(same,
                    $"{language}/{name}/{column}: body and merged text must match smooth font outlines");
                CheckMeasuredTextCopy(grid, cell, gridType);
                cell.Selected = true;
                Check(grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText)?.Contains(Convert.ToString(cell.Value)!) == true,
                    $"{name}: complete cell text must remain copyable without touching the clipboard");
                Check(grid.ContextMenuStrip?.Items.Find("CopySelection", false).Length == 1,
                    $"{name}: preserve the existing copy menu");
                grid.ClearSelection();
            }
            tabs.SelectedIndex = 1;
            Application.DoEvents();
            foreach (var radio in Descendants(tabs.SelectedTab!).OfType<RadioButton>())
            {
                var textLeft = 1 + Math.Max(14, 16 * radio.DeviceDpi / 96) + 7;
                var bounds = new Rectangle(textLeft, 0, radio.Width - textLeft, radio.Height);
                using var actual = PaintTextControl(radio, TextRenderingHint.SingleBitPerPixelGridFit);
                using var expected = new Bitmap(radio.Width, radio.Height);
                using (var graphics = Graphics.FromImage(expected))
                using (var ink = new SolidBrush(radio.ForeColor))
                using (var format = new StringFormat(StringFormat.GenericTypographic)
                       {
                           FormatFlags = StringFormat.GenericTypographic.FormatFlags | StringFormatFlags.NoWrap,
                           LineAlignment = StringAlignment.Center,
                           Trimming = StringTrimming.EllipsisCharacter
                       })
                {
                    graphics.Clear(radio.Parent!.BackColor);
                    graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                    graphics.DrawString(radio.Text, radio.Font, ink, bounds, format);
                }
                Check(SameTextPixels(actual, expected, bounds), $"{language}/{radio.Text}: choice text must match the table's smooth rendering");
                foreach (var description in radio.Parent!.Controls.OfType<Label>()) CheckSmoothLabel(description, language);
            }
            tabs.SelectedIndex = 0;
            Application.DoEvents();
            var roles = Field<DataGridView>(form, "DcomRolePermissionsGrid");
            using (var beforeScroll = CaptureGridBitmap(roles))
            {
                roles.FirstDisplayedScrollingRowIndex = 2;
                Application.DoEvents();
                roles.FirstDisplayedScrollingRowIndex = 0;
                Application.DoEvents();
                using var afterScroll = CaptureGridBitmap(roles);
                Check(SameTextPixels(beforeScroll, afterScroll, roles.ClientRectangle),
                    $"{language}: scrolling must not thicken or duplicate table glyphs");
            }
            foreach (var field in new[] { "_inspectionDetailValueLabel", "_inspectionDetailRequiredLabel", "_inspectionDetailCategoryLabel", "_inspectionDetailTextLabel" })
            {
                var label = Field<Label>(form, field);
                Check(label.Font.SizeInPoints == 11f, "sidebar numbers must keep their existing size");
                CheckSmoothLabel(label, language);
            }
            if (screenshots is not null)
            {
                Directory.CreateDirectory(screenshots);
                foreach (var page in new[] { 0, 1, 2, 3, 4 })
                {
                    tabs.SelectedIndex = page;
                    Application.DoEvents();
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, form.ClientRectangle);
                    bitmap.Save(Path.Combine(screenshots, $"{language}-page{page}.png"));
                }
            }
        }
        form.Hide();
    }

    private static void CheckMeasuredTextCopy(DataGridView grid, DataGridViewCell cell, Type gridType)
    {
        // Exercise the real glyph hit-testing/copy path without focusing a
        // window, sending mouse input or replacing the user's clipboard.
        var text = Convert.ToString(cell.FormattedValue)!;
        gridType.GetField("_textCell", PrivateInstance)!.SetValue(grid, cell);
        gridType.GetField("_text", PrivateInstance)!.SetValue(grid, text);
        using var graphics = grid.CreateGraphics();
        graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        gridType.GetMethod("MeasureGlyphs", PrivateInstance)!.Invoke(grid, [graphics, cell]);
        Check(graphics.TextRenderingHint == TextRenderingHint.SingleBitPerPixelGridFit,
            "glyph measurement must restore the caller's graphics state");
        var glyphs = ((System.Collections.IEnumerable)gridType.GetField("_glyphs", PrivateInstance)!.GetValue(grid)!).Cast<object>().ToArray();
        Check(glyphs.Length > 0, "smooth text must retain selectable glyph ranges");
        if (glyphs.Length > 0)
        {
            var last = glyphs[^1];
            var bounds = (RectangleF)last.GetType().GetProperty("Bounds")!.GetValue(last)!;
            var point = new Point((int)Math.Ceiling(bounds.Right), (int)Math.Floor(bounds.Top + bounds.Height / 2));
            var end = (int)gridType.GetMethod("HitCharacter", PrivateInstance)!.Invoke(grid, [point])!;
            gridType.GetField("_anchor", PrivateInstance)!.SetValue(grid, 0);
            gridType.GetField("_end", PrivateInstance)!.SetValue(grid, end);
            Check(end == text.Length && grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == text,
                "glyph hit-testing must select and copy the complete original text");
        }
        gridType.GetMethod("ClearTextSelection", PrivateInstance)!.Invoke(grid, []);
    }

    private static void CheckSmoothLabel(Label label, string context)
    {
        using var reference = new Label
        {
            Text = label.Text, Font = label.Font, Size = label.Size, Padding = label.Padding,
            ForeColor = label.ForeColor, BackColor = label.BackColor, AutoEllipsis = label.AutoEllipsis,
            TextAlign = label.TextAlign, UseMnemonic = label.UseMnemonic, UseCompatibleTextRendering = true
        };
        using var actual = PaintTextControl(label, TextRenderingHint.SingleBitPerPixelGridFit);
        using var expected = PaintTextControl(reference, TextRenderingHint.AntiAlias);
        Check(SameTextPixels(actual, expected, label.ClientRectangle), $"{context}/{label.Text}: label must use smooth glyphs without changing its font");
    }

    private static Bitmap PaintTextControl(Control control, TextRenderingHint hint)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.White);
        graphics.TextRenderingHint = hint;
        control.GetType().GetMethod("OnPaint", PrivateInstance)!.Invoke(control,
            [new PaintEventArgs(graphics, control.ClientRectangle)]);
        return bitmap;
    }

    private static bool SameTextPixels(Bitmap actual, Bitmap expected, Rectangle bounds)
    {
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        for (var x = bounds.Left; x < bounds.Right; x++)
            if (actual.GetPixel(x, y) != expected.GetPixel(x, y)) return false;
        return true;
    }
}
