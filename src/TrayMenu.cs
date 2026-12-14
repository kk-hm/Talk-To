using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TalkTo
{
    // A native NotifyIcon needs a WinForms menu. Draw its labels with the same
    // embedded font as WPF, keeping both the font and its bytes process-local.
    internal sealed class TrayMenu : ContextMenuStrip
    {
        private readonly PrivateFontCollection fonts = new PrivateFontCollection();
        private GCHandle pinned;
        private Font labelFont;

        internal TrayMenu()
        {
            ShowItemToolTips = false;
            using (var stream = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/fonts/exo2-regular.ttf")).Stream)
            using (var bytes = new MemoryStream())
            {
                stream.CopyTo(bytes);
                var data = bytes.ToArray();
                pinned = GCHandle.Alloc(data,GCHandleType.Pinned);
                fonts.AddMemoryFont(pinned.AddrOfPinnedObject(),data.Length);
            }
            labelFont = new Font(fonts.Families[0],10,FontStyle.Regular,GraphicsUnit.Point);
            Renderer = new LabelRenderer(labelFont);
        }

        protected override void OnItemAdded(ToolStripItemEventArgs e)
        {
            base.OnItemAdded(e);
            e.Item.Padding = new Padding(0,4,18,4);
        }

        private sealed class LabelRenderer : ToolStripProfessionalRenderer
        {
            private readonly Font font;
            internal LabelRenderer(Font font) { this.font = font; }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var rect = e.TextRectangle;
                var area = new RectangleF(rect.X,0,e.Item.Width-rect.X-3,e.Item.Height);
                using (var brush = new SolidBrush(e.TextColor))
                using (var format = new StringFormat(StringFormat.GenericTypographic))
                {
                    format.LineAlignment=StringAlignment.Center;
                    format.FormatFlags|=StringFormatFlags.NoWrap;
                    var hint=e.Graphics.TextRenderingHint;
                    try
                    {
                        e.Graphics.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                        e.Graphics.DrawString(e.Text,font,brush,area,format);
                    }
                    finally { e.Graphics.TextRenderingHint=hint; }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && pinned.IsAllocated)
            {
                if (labelFont!=null) labelFont.Dispose();
                fonts.Dispose();
                pinned.Free();
            }
            base.Dispose(disposing);
        }
    }
}
