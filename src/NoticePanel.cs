using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lounge
{
    // The notification center: a sheet that comes in from the right, over any screen of Lounge and in the overlay over a game, with everything Lounge told and what of it is new.
    class NoticePanel : Grid
    {
        const int Lines = 6; const double Line = 96, Wide = 800;
        public Action Hinted = () => { }; public Action<Notice> Follow = n => { }; public Func<bool> PadMode = () => false;

        readonly TranslateTransform slide = new TranslateTransform(); readonly Grid sheet; readonly StackPanel list = new StackPanel { Height = Lines * Line }; readonly TextBlock sub = Ui.T("", 21, Ui.Dim), foot = Ui.T("", 20, Ui.Dim), none = Ui.T("", 23, Ui.Dim);
        readonly Wordmark title = new Wordmark { LayoutTransform = new ScaleTransform(.68, .68) }; readonly Image badge = new Image { Width = 124, Height = 124, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -42, -42, 0), IsHitTestVisible = false }; readonly HashSet<Notice> fresh = new HashSet<Notice>(); readonly List<Border> rows = new List<Border>(); int at, top; bool open, sure; Point mouse = new Point(-1, -1);
        public bool Open { get { return open; } }

        public NoticePanel()
        {
            var shade = new Border { Background = Ui.B(120, 0, 0, 0) }; shade.MouseLeftButtonUp += (s, e) => { e.Handled = true; Leave(); }; Children.Add(shade);
            var head = new StackPanel { Margin = new Thickness(16, 0, 16, 18) }; sub.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(title); head.Children.Add(sub); none.TextWrapping = TextWrapping.Wrap; none.TextAlignment = TextAlignment.Center; none.VerticalAlignment = VerticalAlignment.Center; none.Margin = new Thickness(60, 0, 60, 0); foot.TextAlignment = TextAlignment.Center; foot.Margin = new Thickness(0, 10, 0, 0);
            var hold = new Grid(); hold.Children.Add(list); hold.Children.Add(none); var all = new StackPanel { Margin = new Thickness(34, 34, 34, 24) }; all.Children.Add(head); all.Children.Add(hold); all.Children.Add(foot);
            sheet = Ui.Panel(all, 38); ((Border)sheet.Children[1]).Background = Ui.Sheet; sheet.Width = Wide; sheet.Children.Add(badge); sheet.RenderTransform = slide; Children.Add(Ui.Place(sheet, 0, 186, 90, 0, HorizontalAlignment.Right)); Visibility = Visibility.Collapsed;
            Notices.Changed += () => { if (!open) return; var lit = Lit; foreach (var n in Notices.All.Where(n => !n.Seen)) { n.Seen = true; fresh.Add(n); } int i = lit == null ? 0 : Notices.All.IndexOf(lit); if (i >= 0) { top += i - at; at = i; } Fill(); };
        }
        Notice Lit { get { return at >= 0 && at < Notices.All.Count ? Notices.All[at] : null; } }

        public void Show()
        {
            if (open) return; open = true; sure = false; at = top = 0; fresh.Clear(); foreach (var n in Notices.All.Where(n => !n.Seen)) fresh.Add(n); Ui.Corners(sheet, 38); Notices.Read();
            var worn = Notices.Worn(); title.Set("Notifications", worn); badge.Source = worn.Face(); Visibility = Visibility.Visible; IsHitTestVisible = true; Fill(); Sound.Ok(); Ui.From(this, OpacityProperty, 0, 1, 160); Ui.From(slide, TranslateTransform.XProperty, Wide + 100, 0, 320); for (int i = 0; i < rows.Count; i++) Ui.SlideIn(rows[i], 70, 240, 90 + i * 28);
        }
        public void Close(bool slow = true)
        {
            if (!open) return; open = false; IsHitTestVisible = false; Hinted(); if (!slow || Ui.NoAnim) { Visibility = Visibility.Collapsed; return; }
            Ui.To(slide, TranslateTransform.XProperty, Wide + 100, 200); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(190)); a.Completed += (s, e) => { if (!open) Visibility = Visibility.Collapsed; }; BeginAnimation(OpacityProperty, a);
        }
        void Leave() { Sound.Back(); Close(); }

        void Fill()
        {
            int n = Notices.All.Count; at = Math.Max(0, Math.Min(at, n - 1)); top = Math.Max(0, Math.Min(top, n - Lines)); if (at < top) top = at; if (at >= top + Lines) top = at - Lines + 1;
            int news = fresh.Count(x => Notices.All.Contains(x)); sub.Text = sure ? "Press " + (PadMode() ? "Y" : "O") + " again to clear the whole list" : news > 0 ? news + " new" : "Nothing new"; sub.Foreground = sure ? Ui.Bright : Ui.Dim;
            none.Text = n > 0 ? "" : "No notifications. Achievements, messages and what else Lounge tells you are kept here."; foot.Text = n > Lines ? at + 1 + " of " + n : " "; list.Children.Clear(); rows.Clear(); var look = Notices.Worn();
            for (int i = top; i < Math.Min(n, top + Lines); i++) { var r = Row(Notices.All[i], i, look); rows.Add(r); list.Children.Add(r); } Hinted();
        }
        // To another line: while the list stands still only the two lines that change are made anew.
        void Step(int to)
        {
            int was = at; if (to == was && !sure) return; bool ask = sure; sure = false; var old = Lit; at = to; if (ask || old == null || Lit == null || at < top || at >= top + rows.Count || was < top || was >= top + rows.Count) { Fill(); return; }
            var look = Notices.Worn(); foreach (int i in new[] { was, at }) { var r = Row(Notices.All[i], i, look); rows[i - top] = r; list.Children.RemoveAt(i - top); list.Children.Insert(i - top, r); }
            if (Notices.All.Count > Lines) foot.Text = at + 1 + " of " + Notices.All.Count; if ((old.To == "") != (Lit.To == "")) Hinted();
        }
        // Only what is in view exists. The lit line is a filled one, as everywhere.
        Border Row(Notice n, int i, Look look)
        {
            bool lit = i == at; var g = new Grid { Margin = new Thickness(14, 0, 18, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var gem = Medallion.Make(62, n.Icon, n.Tier, true, look, n.Picture, Retro.Badge(n.Badge)); gem.HorizontalAlignment = HorizontalAlignment.Left; gem.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(gem);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var a = Ui.T(n.Title, 24, lit ? Ui.Ink : Ui.Bright, true); words.Children.Add(a);
            if (n.Text != "") { var b = Ui.T(n.Text, 19, lit ? Ui.Ink : Ui.Body); b.TextWrapping = TextWrapping.Wrap; b.MaxHeight = 48; b.Margin = new Thickness(0, 1, 0, 0); words.Children.Add(b); } Grid.SetColumn(words, 1); g.Children.Add(words);
            var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) }; var t = Ui.T(Notices.Ago(n.When), 19, lit ? Ui.Ink : Ui.Dim); t.HorizontalAlignment = HorizontalAlignment.Right; side.Children.Add(t);
            if (fresh.Contains(n)) { var c = Ui.T("New", 17, lit ? Ui.Ink : Ui.Bright, true); c.HorizontalAlignment = HorizontalAlignment.Right; c.Margin = new Thickness(0, 3, 0, 0); side.Children.Add(c); } Grid.SetColumn(side, 2); g.Children.Add(side);
            var r = new Border { Height = Line - 6, Margin = new Thickness(0, 3, 0, 3), CornerRadius = new CornerRadius(4 + 26 * look.Round), Background = lit ? Ui.Lit : Brushes.Transparent, Child = g, Cursor = Cursors.Hand };
            r.MouseMove += (s, e) => { if (Moved(e) && at != i) Step(i); }; r.MouseLeftButtonUp += (s, e) => { e.Handled = true; Step(i); Choose(); }; r.MouseRightButtonUp += (s, e) => { e.Handled = true; at = i; Remove(); }; return r;
        }
        bool Moved(MouseEventArgs e) { var p = e.GetPosition(this); bool did = mouse.X >= 0 && (p - mouse).Length > 1; mouse = p; return did; }

        void Choose() { var n = Lit; if (n == null) return; if (n.To == "") { Fill(); return; } Sound.Ok(); Close(false); Follow(n); }
        void Remove() { var n = Lit; if (n == null) return; Sound.Back(); sure = false; Notices.Drop(n); if (Notices.All.Count == 0) Fill(); }
        public string[] Hints
        {
            get { var h = new List<string>(); var n = Lit; if (n != null) { if (n.To != "") h.Add("Accept|Open"); h.Add("Fav|Remove"); h.Add("Options|Clear all"); } h.Add("Back|Close"); return h.ToArray(); }
        }
        public void Do(Act a)
        {
            int n = Notices.All.Count; bool was = sure; if (a != Act.Options && a > Act.Right) sure = false;
            if ((a == Act.Up || a == Act.Down) && n > 0) { Step((at + (a == Act.Up ? n - 1 : 1)) % n); Sound.Move(); }
            else if ((a == Act.Left || a == Act.Right) && n > Lines) { Step(Math.Max(0, Math.Min(n - 1, at + (a == Act.Left ? -Lines : Lines)))); Sound.Move(); }
            else if (a == Act.Accept) Choose(); else if (a == Act.Fav) Remove();
            else if (a == Act.Options && n > 0) { Sound.Ok(); if (was) { sure = false; Notices.Clear(); } else { sure = true; Fill(); } }
            else if (a == Act.Back || a == Act.Menu || a == Act.News) Leave();
            else if (was) { sure = false; Fill(); }
        }
    }

    // The bell beside the clock, with how many are new. Not there when nothing is.
    class NoticeBell : StackPanel
    {
        readonly TextBlock count = Ui.T("", 22, Ui.Bright, true);
        public NoticeBell(Action open)
        {
            Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; Margin = new Thickness(0, 0, 28, 0); Background = Brushes.Transparent; Cursor = Cursors.Hand; count.Margin = new Thickness(8, 0, 0, 0); count.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(new TextBlock { Text = "\uEA8F", FontFamily = Ui.Icons, FontSize = 25, Foreground = Ui.Bright, VerticalAlignment = VerticalAlignment.Center }); Children.Add(count); MouseLeftButtonUp += (s, e) => { e.Handled = true; open(); }; Notices.Changed += Set; Set();
        }
        void Set() { int n = Notices.Unseen; bool was = Visibility == Visibility.Visible; count.Text = n > 99 ? "99+" : n.ToString(); Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed; if (n > 0 && !was) Ui.From(this, OpacityProperty, 0, 1, 300); }
    }
}
