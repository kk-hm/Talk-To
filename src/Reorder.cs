using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TalkTo
{
    internal sealed partial class Picker
    {
        private ListBoxItem dragRow;
        private ScrollViewer dragView;
        private Point dragOrigin;
        private bool dragging;
        private readonly DispatcherTimer edgeScroll = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(45) };

        private void EnableReordering()
        {
            rows.PreviewMouseLeftButtonDown += StartDrag;
            rows.PreviewMouseMove += TrackDrag;
            rows.PreviewMouseLeftButtonUp += DropRow;
            rows.LostMouseCapture += (o,e) => { if (!rows.IsMouseCaptured) CancelDrag(); };
            win.Deactivated += (o,e) => CancelDrag();
            edgeScroll.Tick += (o,e) => {
                if (!dragging || Mouse.LeftButton!=MouseButtonState.Pressed) { CancelDrag(); return; }
                UpdateDrop(Mouse.GetPosition(rows),true);
            };
        }

        private void StartDrag(object sender,MouseButtonEventArgs e)
        {
            if (busy || inEditor || dragRow!=null) return;
            var source=e.OriginalSource as DependencyObject;
            var row=source==null ? null : ItemsControl.ContainerFromElement(rows,source) as ListBoxItem;
            if (row==null) return;
            e.Handled=true;
            rows.SelectedItem=row;
            row.Focus();
            if (e.ClickCount==2) { Use(false); return; }
            if (e.ClickCount!=1 || rows.Items.Count<2) return;
            DependencyObject parent=row;
            while (parent!=null && !(parent is ScrollViewer)) parent=VisualTreeHelper.GetParent(parent);
            if (parent==null || !rows.CaptureMouse()) return;
            dragView=(ScrollViewer)parent;
            dragRow=row;
            dragOrigin=e.GetPosition(rows);
        }

        private void TrackDrag(object sender,MouseEventArgs e)
        {
            if (dragRow==null) return;
            if (e.LeftButton!=MouseButtonState.Pressed) { CancelDrag(); return; }
            Point p=e.GetPosition(rows);
            if (!dragging) {
                if (Math.Abs(p.Y-dragOrigin.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                dragging=true;
                dragRow.Opacity=.5;
                rows.Cursor=Cursors.SizeNS;
            }
            e.Handled=true;
            UpdateDrop(p,false);
        }

        // All rows have the same height. Use the actual layout, including DPI rounding
        // and any partially scrolled first row, to find the nearest gap.
        private int UpdateDrop(Point p,bool scroll)
        {
            var line=At<Border>("DropLine");
            if (p.X<0 || p.X>=dragView.ViewportWidth || p.Y<0 || p.Y>=dragView.ViewportHeight) {
                edgeScroll.Stop();
                line.Visibility=Visibility.Collapsed;
                return -1;
            }
            double height=dragRow.ActualHeight;
            double offset=dragView.VerticalOffset;
            int direction=p.Y<24 && offset>0 ? -1 :
                p.Y>dragView.ViewportHeight-24 && offset<dragView.ScrollableHeight ? 1 : 0;
            if (direction==0) edgeScroll.Stop();
            else if (scroll) dragView.ScrollToVerticalOffset(offset+direction*height/4);
            else if (!edgeScroll.IsEnabled) edgeScroll.Start();

            var first=(ListBoxItem)rows.Items[0];
            double top=first.TranslatePoint(new Point(),rows).Y;
            int gap=Math.Max(0,Math.Min(rows.Items.Count,(int)Math.Floor((p.Y-top)/height+.5)));
            double y=Math.Max(0,Math.Min(rows.ActualHeight,top+gap*height));
            line.RenderTransform=new TranslateTransform(0,rows.TranslatePoint(new Point(0,y),(UIElement)line.Parent).Y-1);
            line.Visibility=Vis(gap!=rows.SelectedIndex && gap!=rows.SelectedIndex+1);
            return gap;
        }

        private void CancelDrag()
        {
            if (dragRow==null) return;
            edgeScroll.Stop();
            dragRow.ClearValue(UIElement.OpacityProperty);
            dragRow=null;
            dragView=null;
            dragging=false;
            rows.ClearValue(FrameworkElement.CursorProperty);
            Toggle("DropLine",false);
            if (rows.IsMouseCaptured) rows.ReleaseMouseCapture();
        }

        private void DropRow(object sender,MouseButtonEventArgs e)
        {
            if (dragRow==null) return;
            e.Handled=true;
            int from=rows.Items.IndexOf(dragRow);
            int gap=dragging ? UpdateDrop(e.GetPosition(rows),false) : -1;
            CancelDrag();
            if (gap>=0 && MoveReply(from,gap) && rows.SelectedItem!=null)
                ((ListBoxItem)rows.SelectedItem).Focus();
        }

        internal bool MoveReply(int from,int gap)
        {
            int count=rows.Items.Count;
            if (busy || inEditor || from<0 || from>=count || gap<0 || gap>count) return false;
            int to=gap>from ? gap-1 : gap;
            if (from==to) return false;

            // A filtered view can skip positions. Only its slots participate.
            var visible=rows.Items.Cast<ListBoxItem>().Select(row=>(Reply)row.Tag).ToList();
            var slots=new HashSet<Reply>(visible);
            var moved=visible[from];
            visible.RemoveAt(from);
            visible.Insert(to,moved);
            var updated=items.ToList();
            int next=0;
            for (int i=0;i<items.Count;i++)
                if (slots.Contains(items[i])) updated[i]=visible[next++].WithNumber(items[i].Number);
            if (!Commit(updated)) return false;
            Refresh(moved.Id);
            return true;
        }
    }
}
