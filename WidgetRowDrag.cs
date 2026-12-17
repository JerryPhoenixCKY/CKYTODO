using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Dayfold
{
    internal sealed partial class DesktopWidget
    {
        const int HoldMilliseconds = 350;
        readonly DispatcherTimer rowTimer = new DispatcherTimer(DispatcherPriority.Input);
        readonly List<AgendaRow> agendaRows = new List<AgendaRow>();
        RowDragSession rowDrag;

        sealed class RowDragSession
        {
            public AgendaRow Source, Target;
            public Point Origin;
            public bool Active, After, Moved;
        }

        void WireRowPress(AgendaRow face, Grid contents)
        {
            face.DropLine = new Border { Height = 3, Background = accent,
                Visibility = Visibility.Hidden, IsHitTestVisible = false };
            AutomationProperties.SetAutomationId(face.DropLine, "WidgetDropLine");
            contents.Children.Add(face.DropLine);
            var edit = face.Edit;
            edit.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (rowDrag != null || dragging || resize != null || stopped || !requested) return;
                // Keep the button's normal press/click behavior until the hold expires.
                rowDrag = new RowDragSession { Source = face, Origin = e.GetPosition(agendaScroll) };
                ToolTipService.SetIsEnabled(edit, false);
                rowTimer.Interval = TimeSpan.FromMilliseconds(HoldMilliseconds);
                rowTimer.Start();
            };
            edit.LostMouseCapture += delegate {
                if (rowDrag != null && rowDrag.Source == face && !rowDrag.Active) EndRowDrag(false);
            };
        }

        void WireRowDrag(ScrollViewer viewer)
        {
            viewer.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (rowDrag == null || !rowDrag.Active || !viewer.IsMouseCaptured) return;
                TrackRowDrag(e.GetPosition(viewer), false);
                e.Handled = true;
            };
            viewer.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (rowDrag == null || !rowDrag.Active) return;
                e.Handled = true;
                TrackRowDrag(e.GetPosition(viewer), false);
                EndRowDrag(true);
            };
            viewer.LostMouseCapture += delegate(object sender, MouseEventArgs e) {
                if (e.OriginalSource == viewer && rowDrag != null && rowDrag.Active) EndRowDrag(false);
            };
        }

        void ActivateRowDrag()
        {
            var session = rowDrag;
            if (session == null || session.Active) return;
            if (!session.Source.Edit.IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed ||
                !requested || stopped || agendaScroll == null) {
                EndRowDrag(false);
                return;
            }
            // Transferring capture cancels ButtonBase's click on mouse-up.
            session.Active = true;
            if (!agendaScroll.CaptureMouse() || rowDrag != session) { EndRowDrag(false); return; }
            session.Source.Background = hero;
            session.Source.BorderBrush = Ink;
            agendaScroll.Cursor = Cursors.SizeNS;
            agendaScroll.ForceCursor = true;
            rowTimer.Interval = TimeSpan.FromMilliseconds(40);
            TrackRowDrag(Mouse.GetPosition(agendaScroll), false);
        }

        void RowDragTick()
        {
            if (rowDrag == null) { rowTimer.Stop(); return; }
            if (!rowDrag.Active) { ActivateRowDrag(); return; }
            if (!agendaScroll.IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed ||
                Keyboard.IsKeyDown(Key.Escape)) {
                EndRowDrag(false);
                return;
            }
            TrackRowDrag(Mouse.GetPosition(agendaScroll), true);
        }

        void TrackRowDrag(Point pointer, bool scroll)
        {
            var session = rowDrag;
            // A stationary hold near an edge must not scroll other rows under the cursor.
            if (!session.Moved && (pointer - session.Origin).LengthSquared < 9) return;
            session.Moved = true;
            AgendaRow target = null;
            bool after = false;
            double height = agendaScroll.ViewportHeight;
            if (pointer.X >= 0 && pointer.X < agendaScroll.ViewportWidth && pointer.Y >= 0 && pointer.Y < height)
            {
                if (scroll && agendaScroll.ScrollableHeight > 0) {
                    double edge = Math.Min(20, height / 4);
                    if (pointer.Y < edge) agendaScroll.ScrollToVerticalOffset(agendaScroll.VerticalOffset - 9);
                    if (pointer.Y > height - edge) agendaScroll.ScrollToVerticalOffset(agendaScroll.VerticalOffset + 9);
                }
                int from = agendaRows.IndexOf(session.Source);
                for (int i = 0; i < agendaRows.Count; i++) {
                    var row = agendaRows[i];
                    double y = pointer.Y - row.TranslatePoint(new Point(), agendaScroll).Y;
                    if (y < -1 || y > row.ActualHeight + 2) continue;
                    double mid = row.ActualHeight / 2;
                    after = Math.Abs(y - mid) < 2 ? i > from : y > mid;
                    int insertion = i + (after ? 1 : 0);
                    if (insertion != from && insertion != from + 1) target = row;
                    break;
                }
            }
            if (session.Target == target && session.After == after) return;
            if (session.Target != null) session.Target.DropLine.Visibility = Visibility.Hidden;
            session.Target = target;
            session.After = after;
            if (target != null) {
                target.DropLine.VerticalAlignment = after ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                target.DropLine.Visibility = Visibility.Visible;
            }
        }

        void EndRowDrag(bool commit, bool refresh = true)
        {
            var session = rowDrag;
            if (session == null) return;
            rowDrag = null;
            rowTimer.Stop();
            ToolTipService.SetIsEnabled(session.Source.Edit, true);
            if (session.Active) {
                if (session.Target != null) session.Target.DropLine.Visibility = Visibility.Hidden;
                session.Source.MarkSelected(selectedRow == session.Source);
                agendaScroll.ForceCursor = false;
                agendaScroll.Cursor = null;
                if (agendaScroll.IsMouseCaptured) agendaScroll.ReleaseMouseCapture();
            }
            if (!refresh || stopped || !requested || timer.Dispatcher.HasShutdownStarted) return;
            if (commit && session.Target != null)
            {
                var visible = renderedAgenda.Preview.Select(entry => entry.Key).ToArray();
                var now = DateTime.Now;
                // A task may have been edited, removed or filtered out during the drag.
                if ((refreshPending || now.Date != renderedAt.Date) &&
                    !visible.SequenceEqual(Entries(now).Preview.Select(entry => entry.Key))) {
                    RefreshView();
                    return;
                }
                int from = agendaRows.IndexOf(session.Source), target = agendaRows.IndexOf(session.Target);
                if (from >= 0 && target >= 0)
                    app.MoveWidgetRow(visible, visible[from], visible[target], session.After);
            }
            if (refreshPending) RefreshView();
        }
    }
}
