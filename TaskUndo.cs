using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        readonly DispatcherTimer undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        readonly System.Diagnostics.Stopwatch undoAge = new System.Diagnostics.Stopwatch();
        Button undoButton;
        Func<bool> undoToggle;

        void InstallUndo(Grid commands)
        {
            undoButton = ActionButton("undo", "", UndoLastToggle);
            undoButton.Visibility = Visibility.Collapsed;
            undoButton.Margin = new Thickness(0, 0, 9, 0);
            undoButton.Padding = new Thickness(8, 6, 8, 6);
            Put(commands, undoButton, 0, 2);
            commands.SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                if (undoToggle != null && (e.PreviousSize.Width < 450) != (e.NewSize.Width < 450))
                    SetUndoLabel(commands);
            };
            undoTimer.Tick += delegate { ForgetUndo(); };
            app.Changed += ForgetUndo;
            IsVisibleChanged += delegate { if (!IsVisible) ForgetUndo(); };
            Closed += delegate { ForgetUndo(); app.Changed -= ForgetUndo; };
        }

        void SetUndoLabel(Grid commands)
        {
            string label = UiLang.Pick("撤销", "Undo");
            undoButton.Content = commands.ActualWidth < 450 ? (object)Glyph("undo", Link, 16) : ActionLabel("undo", label, false);
            AutomationProperties.SetName(undoButton, label);
        }

        void ToggleRow(TodoItem task)
        {
            var undo = app.ToggleWithUndo(task);
            if (undo == null) return;
            undoToggle = undo;
            SetUndoLabel((Grid)undoButton.Parent);
            var action = task.Done ? UiLang.Pick("撤销重新打开", "Undo reopening") : UiLang.Pick("撤销完成", "Undo completion");
            var tip = Text(action + "  ·  Ctrl+Z\n" + task.Title, 12, Ink);
            tip.MaxWidth = 320;
            undoButton.ToolTip = new ToolTip { Content = tip, Background = B(CardPaper), BorderBrush = B(Theme.Outline) };
            AutomationProperties.SetHelpText(undoButton, action + " · " + task.Title);
            undoButton.Visibility = Visibility.Visible;
            undoAge.Restart();
            undoTimer.Start();
        }

        void UndoLastToggle()
        {
            if (undoAge.Elapsed >= undoTimer.Interval) { ForgetUndo(); return; }
            if (undoToggle != null) undoToggle();
        }

        void ForgetUndo()
        {
            undoTimer.Stop();
            undoAge.Reset();
            undoToggle = null;
            undoButton.Visibility = Visibility.Collapsed;
            undoButton.ToolTip = null;
            AutomationProperties.SetHelpText(undoButton, "");
        }
    }
}
